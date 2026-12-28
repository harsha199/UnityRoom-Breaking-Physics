# bonds.py - the glue graph between fractured pieces (spec 6.2 "Offline data").
#
# Two pieces are glued where their cut faces meet. fracture2 cuts every cell MARGIN short of the bisector plane
# between two seeds, so the glued faces of pieces i and j are the faces of i lying on the i-j bisector (within
# margin/2 + 0.1 mm) and facing j. Pieces in different big chunks meet on their CHUNKS' bisector instead; there one
# face of i may touch several pieces of the other chunk, so the area is the overlap of the two pieces' faces.
# All maths is in Blender world space; manifest.write_break_json converts to Unity axes.
import numpy as np
import breaklib as bl

FACING = 0.99           # a glued face's normal is within ~8 degrees of the bisector normal
MIN_AREA = 1e-8         # m^2; anything smaller is a cell corner touching, not a glued face


def volume_centroid(ob):
    """(volume m^3, centroid) of a closed mesh in world space, by signed tetrahedra about its bounds centre."""
    me = ob.data
    me.calc_loop_triangles()
    co = bl.coords(ob)
    tri = np.array([t.vertices[:] for t in me.loop_triangles], dtype=np.int64).reshape(-1, 3)
    o = (co.min(0) + co.max(0)) / 2
    a, b, c = co[tri[:, 0]] - o, co[tri[:, 1]] - o, co[tri[:, 2]] - o
    v6 = np.einsum("ij,ij->i", a, np.cross(b, c))
    total = v6.sum()
    if abs(total) < 1e-18:
        return 0.0, tuple(float(x) for x in o)
    cen = o + (v6[:, None] * (a + b + c)).sum(0) / (4.0 * total)
    return float(abs(total) / 6.0), tuple(float(x) for x in cen)


def _triangles(ob):
    """World-space triangles (n,3,3), unit normals (n,3) and areas (n,) of a mesh object."""
    me = ob.data
    me.calc_loop_triangles()
    co = bl.coords(ob)
    tri = np.array([t.vertices[:] for t in me.loop_triangles], dtype=np.int64).reshape(-1, 3)
    P = co[tri]
    cr = np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0])
    two_a = np.linalg.norm(cr, axis=1)
    n = cr / np.maximum(two_a, 1e-30)[:, None]
    return P, n, two_a / 2


def _on_plane(P, n, area, mid_s, ns, nr, S, tol, sign):
    """Mask of triangles lying on the (stretched-space) bisector plane and facing sign * nr."""
    d = ((P * S) - mid_s) @ ns                      # (n,3) signed distances in the stretched space
    return (np.abs(d) <= tol).all(axis=1) & ((n @ nr) * sign >= FACING) & (area > 0)


def _clip(poly, clip):
    """Sutherland-Hodgman: the part of convex-or-not polygon `poly` inside convex CCW polygon `clip` (2D)."""
    out = poly
    for k in range(len(clip)):
        a, b = clip[k], clip[(k + 1) % len(clip)]
        edge = b - a
        inp, out = out, []
        if not inp:
            break
        for m in range(len(inp)):
            p, q = inp[m], inp[(m + 1) % len(inp)]
            sp = edge[0] * (p[1] - a[1]) - edge[1] * (p[0] - a[0])
            sq = edge[0] * (q[1] - a[1]) - edge[1] * (q[0] - a[0])
            if sp >= 0:
                out.append(p)
            if (sp >= 0) != (sq >= 0):
                t = sp / (sp - sq)
                out.append(p + (q - p) * t)
    return out


def _area_centroid(poly):
    if len(poly) < 3:
        return 0.0, None
    p = np.array(poly)
    x, y = p[:, 0], p[:, 1]
    x1, y1 = np.roll(x, -1), np.roll(y, -1)
    cross = x * y1 - x1 * y
    a = cross.sum() / 2
    if abs(a) < 1e-14:
        return 0.0, None
    cx = ((x + x1) * cross).sum() / (6 * a)
    cy = ((y + y1) * cross).sum() / (6 * a)
    return abs(a), np.array([cx, cy])


def _ccw(t):
    t = [np.array(v) for v in t]
    a = (t[1][0] - t[0][0]) * (t[2][1] - t[0][1]) - (t[1][1] - t[0][1]) * (t[2][0] - t[0][0])
    return t if a > 0 else [t[0], t[2], t[1]]


def _overlap(Pi, Pj, origin, nr):
    """Area and centroid (world) of the overlap of two sets of triangles on the plane through origin, normal nr."""
    helper = np.array([1.0, 0, 0]) if abs(nr[0]) < 0.9 else np.array([0, 1.0, 0])
    e1 = np.cross(nr, helper)
    e1 /= np.linalg.norm(e1)
    e2 = np.cross(nr, e1)
    B = np.stack([e1, e2], axis=1)                  # (3,2)
    Qi = (Pi - origin) @ B
    Qj = (Pj - origin) @ B
    total, acc = 0.0, np.zeros(2)
    for ti in Qi:
        lo_i, hi_i = ti.min(0), ti.max(0)
        a = _ccw(ti)
        for tj in Qj:
            if (tj.min(0) > hi_i).any() or (tj.max(0) < lo_i).any():
                continue
            area, c = _area_centroid(_clip(a, _ccw(tj)))
            if area > 0:
                total += area
                acc += area * c
    if total <= 0:
        return 0.0, None
    c2 = acc / total
    return total, origin + B @ c2


def find_bonds(pieces, seeds, margin, chunks=None, chunk_seeds=None, stretch=(1.0, 1.0, 1.0)):
    """The glue graph: [{"a", "b", "area", "centroid", "normal", "between"}], a < b, in Blender world space.
    seeds[i] is piece i's cell seed. With chunks given, pieces in different chunks meet on the bisector of
    chunk_seeds[chunk]. `stretch` is the space the cells were computed in (fracture2.stretch_for)."""
    S = np.array(stretch, dtype=np.float64)
    tol = margin / 2 + 1e-4
    tris = [_triangles(p) for p in pieces]
    lo = [t[0].reshape(-1, 3).min(0) for t in tris]
    hi = [t[0].reshape(-1, 3).max(0) for t in tris]
    reach = margin + 1e-3
    out = []
    for i in range(len(pieces)):
        for j in range(i + 1, len(pieces)):
            if (lo[j] > hi[i] + reach).any() or (lo[i] > hi[j] + reach).any():
                continue
            same = chunks is None or chunks[i] == chunks[j]
            pi, pj = (seeds[i], seeds[j]) if same else (chunk_seeds[chunks[i]], chunk_seeds[chunks[j]])
            si, sj = np.array(pi) * S, np.array(pj) * S
            ns = sj - si
            length = np.linalg.norm(ns)
            if length < 1e-9:
                continue                            # loose parts of one cell never touch each other
            ns /= length
            mid_s = (si + sj) / 2
            nr = S * ns
            nr /= np.linalg.norm(nr)
            origin = mid_s / S
            Pi, ni, ai = tris[i]
            Pj, nj, aj = tris[j]
            mi = _on_plane(Pi, ni, ai, mid_s, ns, nr, S, tol, +1)
            mj = _on_plane(Pj, nj, aj, mid_s, ns, nr, S, tol, -1)
            if not mi.any() or not mj.any():
                continue
            if same:
                area = float(ai[mi].sum())
                c = (Pi[mi].mean(axis=1) * ai[mi][:, None]).sum(0) / max(area, 1e-30)
                c = c - ((c - origin) @ nr) * nr     # onto the bisector plane
            else:
                area, c = _overlap(Pi[mi], Pj[mj], origin, nr)
            if area <= MIN_AREA:
                continue
            out.append({"a": i, "b": j, "area": float(area), "centroid": tuple(float(x) for x in c),
                        "normal": tuple(float(x) for x in nr), "between": not same})
    return out


# ------------------------------------------------------------------------------------------------ contact bonds

CONTACT_SPACING = 0.002     # m between surface samples
CONTACT_SAMPLES = (64, 6000)


def _bvh(P):
    from mathutils.bvhtree import BVHTree
    verts = P.reshape(-1, 3)
    polys = np.arange(len(verts)).reshape(-1, 3).tolist()
    return BVHTree.FromPolygons([tuple(v) for v in verts], polys, epsilon=0.0)


def _contact_side(P, n, area, lo, hi, other_bvh, tol, rng):
    """Samples i's triangles inside the overlap box; returns (contact area, contact points, their normals)."""
    tmin, tmax = P.min(axis=1), P.max(axis=1)
    m = (tmax >= lo).all(axis=1) & (tmin <= hi).all(axis=1) & (area > 0)
    if not m.any():
        return 0.0, np.zeros((0, 3)), np.zeros((0, 3))
    Pm, nm, am = P[m], n[m], area[m]
    region = float(am.sum())
    k = int(min(max(region / CONTACT_SPACING ** 2, CONTACT_SAMPLES[0]), CONTACT_SAMPLES[1]))
    pick = rng.choice(len(Pm), size=k, p=am / region)
    u, v = rng.random(k), rng.random(k)
    flip = u + v > 1
    u[flip], v[flip] = 1 - u[flip], 1 - v[flip]
    A, B, C = Pm[pick, 0], Pm[pick, 1], Pm[pick, 2]
    pts = A + (B - A) * u[:, None] + (C - A) * v[:, None]
    hit = np.zeros(k, dtype=bool)
    for s in range(k):
        loc, nor, _, dist = other_bvh.find_nearest(tuple(pts[s]))
        if loc is None:
            continue
        # touching, or inside the other part (scanned parts often sink into each other)
        hit[s] = dist <= tol or (np.array(loc) - pts[s]) @ np.array(nor) > 0
    return region * hit.mean(), pts[hit], nm[pick][hit]


def find_contact_bonds(pieces, parts, tol=0.002, seed=0, min_area=1e-6):
    """Bonds between pieces of DIFFERENT natural parts (a leg and a seat, a key and the case) wherever their
    surfaces touch or sink into each other within tol. Area: the touching surface, averaged over both sides;
    centroid: the mean touching point; normal: out of a, toward b. All flagged between (they're chunk joints)."""
    rng = np.random.default_rng(seed)
    tris = [_triangles(p) for p in pieces]
    boxes = [(t[0].reshape(-1, 3).min(0), t[0].reshape(-1, 3).max(0)) for t in tris]
    trees = {}
    out = []
    for i in range(len(pieces)):
        for j in range(i + 1, len(pieces)):
            if parts[i] == parts[j]:
                continue
            lo = np.maximum(boxes[i][0], boxes[j][0]) - tol
            hi = np.minimum(boxes[i][1], boxes[j][1]) + tol
            if (lo > hi).any():
                continue
            for k in (i, j):
                if k not in trees:
                    trees[k] = _bvh(tris[k][0])
            ai, pi, ni = _contact_side(*tris[i], lo, hi, trees[j], tol, rng)
            aj, pj, nj = _contact_side(*tris[j], lo, hi, trees[i], tol, rng)
            if not len(pi) and not len(pj):
                continue
            area = (ai + aj) / 2 if len(pi) and len(pj) else max(ai, aj)
            if area < min_area:
                continue
            pts = np.vstack([pi, pj])
            c = pts.mean(0)
            nrm = (ni.sum(0) if len(ni) else 0) - (nj.sum(0) if len(nj) else 0)
            length = np.linalg.norm(nrm)
            if length < 1e-9:
                ci, cj = volume_centroid(pieces[i])[1], volume_centroid(pieces[j])[1]
                nrm = np.array(cj) - np.array(ci)
                length = max(np.linalg.norm(nrm), 1e-12)
            nrm = nrm / length
            out.append({"a": i, "b": j, "area": float(area), "centroid": tuple(float(x) for x in c),
                        "normal": tuple(float(x) for x in nrm), "between": True})
    return out
