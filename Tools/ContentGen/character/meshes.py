"""Mesh work done by Blender's own tools: unwrap, subdivide, reduce, tangents. In and out as plain arrays."""
import bpy
import numpy as np
from scipy.spatial import cKDTree


class M:
    """v [n,3], t [m,3], uv [m,3,2], w [n,bones], tag [m] (what part a triangle belongs to), extra: per-vertex numbers."""

    def __init__(self, v, t, uv=None, w=None, tag=None, extra=None):
        self.v, self.t = np.asarray(v, float), np.asarray(t, int)
        self.uv = np.zeros((len(self.t), 3, 2)) if uv is None else np.asarray(uv, float)
        self.w, self.tag, self.extra = w, np.zeros(len(self.t), int) if tag is None else np.asarray(tag, int), extra or {}

    def flipped(self, sx=-1):
        m = M(self.v * [sx, 1, 1], self.t[:, ::-1], self.uv[:, ::-1], None if self.w is None else self.w.copy(), self.tag.copy(), {k: a.copy() for k, a in self.extra.items()})
        return m

    def part(self, mask):
        t = self.t[mask]
        used, inv = np.unique(t, return_inverse=True)
        return M(self.v[used], inv.reshape(-1, 3), self.uv[mask], None if self.w is None else self.w[used], self.tag[mask], {k: a[used] for k, a in self.extra.items()})


def join(ms):
    k = np.cumsum([0] + [len(m.v) for m in ms])
    ex = {}
    for n in set().union(*[m.extra for m in ms]):
        ex[n] = np.concatenate([m.extra.get(n, np.zeros(len(m.v))) for m in ms])
    return M(np.concatenate([m.v for m in ms]), np.concatenate([m.t + a for m, a in zip(ms, k)]), np.concatenate([m.uv for m in ms]),
             np.concatenate([m.w for m in ms]) if all(m.w is not None for m in ms) else None, np.concatenate([m.tag for m in ms]), ex)


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make(name, v, faces, uv=None, layers=None, smooth=True):
    """faces: list of index lists or an array; uv: per corner, flat."""
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(p) for p in v], [], [tuple(int(i) for i in f) for f in faces])
    if uv is not None:
        lay = me.uv_layers.new(name="UVMap")
        lay.data.foreach_set("uv", np.asarray(uv, np.float32).ravel())
    for n, a in (layers or {}).items():
        at = me.attributes.new(n, "FLOAT", "POINT")
        at.data.foreach_set("value", np.asarray(a, np.float32))
    if smooth:
        me.polygons.foreach_set("use_smooth", np.ones(len(me.polygons), bool))
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    return o


def read(o, names=(), evaluated=True):
    """Triangles, corner texture positions and point numbers of an object, modifiers applied."""
    ob = o.evaluated_get(bpy.context.evaluated_depsgraph_get()) if evaluated else o
    me = ob.to_mesh()
    me.calc_loop_triangles()
    n, m = len(me.vertices), len(me.loop_triangles)
    v = np.zeros(n * 3, np.float32)
    me.vertices.foreach_get("co", v)
    t = np.zeros(m * 3, np.int32)
    me.loop_triangles.foreach_get("vertices", t)
    lo = np.zeros(m * 3, np.int32)
    me.loop_triangles.foreach_get("loops", lo)
    uv = None
    if me.uv_layers:
        u = np.zeros(len(me.loops) * 2, np.float32)
        me.uv_layers[0].data.foreach_get("uv", u)
        uv = u.reshape(-1, 2)[lo].reshape(-1, 3, 2).astype(float)
    out = {}
    for k in names:
        a = np.zeros(n, np.float32)
        me.attributes[k].data.foreach_get("value", a)
        out[k] = a.astype(float)
    pi = np.zeros(m, np.int32)
    me.loop_triangles.foreach_get("polygon_index", pi)
    ob.to_mesh_clear()
    return v.reshape(-1, 3).astype(float), t.reshape(-1, 3).astype(int), uv, out, pi


def unwrap(v, faces, seams, method="MINIMUM_STRETCH", iterations=60, weight=None):
    """Texture positions per corner (flat), cut along 'seams' (pairs of points)."""
    o = make("unwrap", v, faces)
    me = o.data
    cut = {tuple(sorted(e)) for e in seams}
    for e in me.edges:
        e.use_seam = tuple(sorted(e.vertices)) in cut
    me.uv_layers.new(name="UVMap")
    kw = {}
    if weight is not None:
        g = o.vertex_groups.new(name="uv_importance")
        for i, x in enumerate(weight):
            g.add([i], float(x), "REPLACE")
        kw = dict(use_weights=True, weight_group="uv_importance", weight_factor=1.0)
    bpy.context.view_layer.objects.active = o
    o.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.unwrap(method=method, fill_holes=True, margin=0.0, iterations=iterations, no_flip=True, **kw)
    bpy.ops.object.mode_set(mode="OBJECT")
    u = np.zeros(len(me.loops) * 2, np.float32)
    me.uv_layers[0].data.foreach_get("uv", u)
    bpy.data.objects.remove(o)
    return u.reshape(-1, 2).astype(float)


def subdivide(v, faces, uv, levels, layers=None, crease=None):
    """A smooth surface through the cage. Returns v, t, uv per triangle corner, layers, source face of each triangle."""
    o = make("sub", v, faces, uv, layers)
    s = o.modifiers.new("s", "SUBSURF")
    s.levels = s.render_levels = levels
    s.uv_smooth = "PRESERVE_BOUNDARIES"
    s.quality = 4
    r = read(o, tuple(layers or ()))
    bpy.data.objects.remove(o)
    return r[0], r[1], r[2], r[3], r[4] // max(1, (4 ** levels) if False else 1)


def reduce(m, triangles, keep=None, factor=1.0, symmetry=False):
    """Fewer triangles, texture positions kept. keep: 0..1 per point; edges end up about in proportion to 1 / keep."""
    if len(m.t) <= triangles:
        return m
    layers = {f"w{i}": m.w[:, i] for i in range(m.w.shape[1])} if m.w is not None else {}
    layers.update(m.extra)
    layers["tag_"] = np.zeros(len(m.v))
    o = make("dec", m.v, m.t, m.uv.reshape(-1, 2), layers)
    at = o.data.attributes.new("tag", "INT", "FACE")
    at.data.foreach_set("value", m.tag.astype(np.int32))
    lo, hi = 0.0, 1.0
    d = o.modifiers.new("d", "DECIMATE")
    d.use_collapse_triangulate = True
    if keep is not None:
        g = o.vertex_groups.new(name="k")
        for i, x in enumerate(keep):
            g.add([i], float(1 - x), "REPLACE")         # Blender collapses first where the weight is high
        d.vertex_group = "k"
        d.vertex_group_factor = factor
    if symmetry:
        d.use_symmetry = True
        d.symmetry_axis = "X"
    d.ratio = min(1.0, triangles / len(m.t))
    for _ in range(7):
        ob = o.evaluated_get(bpy.context.evaluated_depsgraph_get())
        n = sum(len(p.vertices) - 2 for p in ob.data.polygons)
        if abs(n - triangles) < 0.01 * triangles:
            break
        if n > triangles:
            hi = d.ratio
        else:
            lo = d.ratio
        guess = d.ratio * triangles / max(n, 1)
        d.ratio = guess if lo < guess < hi else (lo + hi) / 2
        bpy.context.view_layer.update()
    ob = o.evaluated_get(bpy.context.evaluated_depsgraph_get())
    tags = np.zeros(len(ob.data.polygons), np.int32)
    ob.data.attributes["tag"].data.foreach_get("value", tags)
    v, t, uv, ex, pi = read(o, tuple(layers))
    bpy.data.objects.remove(o)
    w = None
    if m.w is not None:
        w = np.stack([ex[f"w{i}"] for i in range(m.w.shape[1])], 1).clip(0)
        w /= np.maximum(w.sum(1, keepdims=True), 1e-9)
    return M(v, t, uv, w, tags[pi], {k: ex[k] for k in m.extra})


def tangents(m, normals=None):
    """What Unity will compute for this mesh: smooth normals and MikkTSpace tangents per corner."""
    o = make("tan", m.v, m.t, m.uv.reshape(-1, 2))
    me = o.data
    if normals is not None:
        me.normals_split_custom_set_from_vertices([tuple(n) for n in normals])
    me.calc_tangents(uvmap="UVMap")
    k = len(me.loops)
    n, t, s = np.zeros(k * 3, np.float32), np.zeros(k * 3, np.float32), np.zeros(k, np.float32)
    me.loops.foreach_get("normal", n)
    me.loops.foreach_get("tangent", t)
    me.loops.foreach_get("bitangent_sign", s)
    bpy.data.objects.remove(o)
    return dict(v=m.v, t=m.t, uv=m.uv, normal=n.reshape(-1, 3, 3).astype(float), tangent=t.reshape(-1, 3, 3).astype(float), sign=s.reshape(-1, 3).astype(float))


def pack(m, margin=0.004, rotate=True):
    """Gives every piece of the texture the same scale and packs them into the square."""
    o = make("pack", m.v, m.t, m.uv.reshape(-1, 2))
    me = o.data
    bpy.context.view_layer.objects.active = o
    o.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.context.scene.tool_settings.use_uv_select_sync = True
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.average_islands_scale()
    bpy.ops.uv.pack_islands(rotate=rotate, scale=True, margin_method="FRACTION", margin=margin, shape_method="CONCAVE")
    bpy.ops.object.mode_set(mode="OBJECT")
    u = np.zeros(len(me.loops) * 2, np.float32)
    me.uv_layers[0].data.foreach_get("uv", u)
    bpy.data.objects.remove(o)
    m.uv = u.reshape(-1, 3, 2).astype(float)
    return m


def islands(t, uv, eps=1e-5):
    """Which piece of the texture each triangle belongs to."""
    from scipy.sparse import coo_matrix
    from scipy.sparse.csgraph import connected_components
    key = np.c_[t.reshape(-1), np.round(uv.reshape(-1, 2) / eps)]
    _, c = np.unique(key, axis=0, return_inverse=True)
    c = c.reshape(-1, 3)
    n = c.max() + 1
    g = coo_matrix((np.ones(len(c) * 2), (np.r_[c[:, 0], c[:, 1]], np.r_[c[:, 1], c[:, 2]])), shape=(n, n))
    _, lab = connected_components(g, directed=False)
    return np.unique(lab[c[:, 0]], return_inverse=True)[1]


# ---- keeping the picture right on a simplified mesh ----

def boundary(t):
    """The open edges, as pairs of points."""
    e = np.sort(np.concatenate([t[:, [0, 1]], t[:, [1, 2]], t[:, [2, 0]]]), 1)
    u, n = np.unique(e, axis=0, return_counts=True)
    return u[n == 1]


def corner_places(m):
    """The different texture positions each point has: [point] -> [k, 2]. More than one: it lies on a cut."""
    p, u = m.t.reshape(-1), m.uv.reshape(-1, 2)
    k = np.unique(np.c_[p, np.round(u * 1e6)], axis=0, return_index=True)[1]
    k = k[np.argsort(p[k], kind="stable")]
    split = np.searchsorted(p[k], np.arange(len(m.v) + 1))
    return [u[k[a:b]] for a, b in zip(split[:-1], split[1:])]


def on_the_seams(low, m, rim, places):
    """Simplifying lets points drift off the seams they lie on, which bends the painted stitches: move them back."""
    mine = np.zeros(len(low.v), bool)
    mine[boundary(low.t).ravel()] = True
    here = corner_places(low)
    flat = np.array([len(x) for x in places])
    corner = [[] for _ in low.v]
    for i, p in enumerate(low.t.reshape(-1)):
        corner[p].append(i)
    uv = low.uv.reshape(-1, 2).copy()
    v = low.v.copy()
    trees = {}
    moved = []
    for p, us in enumerate(here):
        key = (bool(mine[p]), len(us))
        if key == (False, 1) or len(us) == 0:
            continue
        if key not in trees:
            i = np.where((rim == key[0]) & (flat == key[1]))[0]
            trees[key] = (i, cKDTree(m.v[i])) if len(i) else None
        if trees[key] is None:
            continue
        ids, tree = trees[key]
        ds, js = tree.query(low.v[p], k=min(16, len(ids)))
        best = None
        for dd, j in zip(np.atleast_1d(ds), np.atleast_1d(js)):
            w = np.linalg.norm(us[:, None] - places[ids[j]][None], axis=2)
            cost = dd + 1.2 * w.min(1).max()
            if len(set(w.argmin(1))) == len(us) and (best is None or cost < best[0]):
                best = (cost, ids[j], w.argmin(1))
        if best is None or best[0] > 0.05:
            continue
        v[p] = m.v[best[1]]
        moved.append(np.linalg.norm(v[p] - low.v[p]))
        low.w[p] = m.w[best[1]]
        for c in corner[p]:
            uv[c] = places[best[1]][best[2][np.linalg.norm(us - uv[c], axis=1).argmin()]]
    print("   back on the seams:", len(moved), "points, by", np.round(np.percentile(moved, [50, 95, 100]) * 1000, 1), "mm")
    return M(v, low.t, uv.reshape(-1, 3, 2), low.w, low.tag, low.extra)


def true_places(low, m):
    """Simplifying also lets the picture slide a little inside a panel, which kinks straight stitches: every inner point takes
    the texture position of the spot of the fine cloth it lies on."""
    here = corner_places(low)
    inner = np.array([len(x) == 1 for x in here])
    inner[boundary(low.t).ravel()] = False
    pts = np.where(inner)[0]
    uv0 = np.array([here[p][0] for p in pts])
    a, b, c = (m.v[m.t[:, k]] for k in range(3))
    near = cKDTree((a + b + c) / 3).query(low.v[pts], k=14)[1]
    best, place = np.full(len(pts), np.inf), uv0.copy()
    for k in range(near.shape[1]):
        f = near[:, k]
        e0, e1, d = b[f] - a[f], c[f] - a[f], low.v[pts] - a[f]
        d00, d01, d11 = (np.einsum("ij,ij->i", x, y) for x, y in ((e0, e0), (e0, e1), (e1, e1)))
        d20, d21 = np.einsum("ij,ij->i", d, e0), np.einsum("ij,ij->i", d, e1)
        q = np.maximum(d00 * d11 - d01 * d01, 1e-18)
        y, z = (d11 * d20 - d01 * d21) / q, (d00 * d21 - d01 * d20) / q
        w = np.clip(np.stack([1 - y - z, y, z], 1), 0, 1)
        w /= w.sum(1, keepdims=True)
        dist = np.linalg.norm(a[f] * w[:, :1] + b[f] * w[:, 1:2] + c[f] * w[:, 2:] - low.v[pts], axis=1)
        u = np.einsum("ij,ijk->ik", w, m.uv[f])
        jump = np.linalg.norm(u - uv0, axis=1)
        better = (dist < best) & (jump < 0.03)
        best[better], place[better] = dist[better], u[better]
    new = np.full((len(low.v), 2), np.nan)
    new[pts] = place
    uv = np.where(np.isnan(new[low.t]), low.uv, new[low.t])
    return M(low.v, low.t, uv, low.w, low.tag, low.extra)


def mend(low, m, thin=0.0016, folded=0.05):
    """Takes out slivers and little triangles folded the wrong way round, by pulling their shortest side together."""
    c = m.v[m.t]
    n0 = np.cross(c[:, 1] - c[:, 0], c[:, 2] - c[:, 0])
    n0 /= np.maximum(np.linalg.norm(n0, axis=1, keepdims=True), 1e-12)
    tree = cKDTree(c.mean(1))
    t, uv, tag, v = low.t.copy(), low.uv.copy(), low.tag.copy(), low.v
    total = 0
    for _ in range(12):
        fixed = np.zeros(len(v), int)
        rim = boundary(t)
        fixed[rim.ravel()] = 1
        count = np.array([len(x) for x in corner_places(M(v, t, uv))] + [0] * 0)
        fixed[:len(count)] = np.maximum(fixed[:len(count)], (count > 1) * 1)
        fixed[:len(count)] = np.maximum(fixed[:len(count)], (count > 2) * 2)
        e = v[t][:, [1, 2, 0]] - v[t]
        L = np.linalg.norm(e, axis=2)
        n = np.cross(e[:, 0], -e[:, 2])
        area = np.linalg.norm(n, axis=1)
        n = n / np.maximum(area, 1e-15)[:, None]
        want = n0[tree.query(v[t].mean(1), k=9)[1]].mean(1)
        want /= np.maximum(np.linalg.norm(want, axis=1, keepdims=True), 1e-9)
        u = uv[:, 1] - uv[:, 0], uv[:, 2] - uv[:, 0]
        turn = u[0][:, 0] * u[1][:, 1] - u[0][:, 1] * u[1][:, 0]
        bad = (area / np.maximum(L.max(1), 1e-9) < thin) | (np.einsum("ij,ij->i", n, want) < folded) | (turn * np.sign(np.median(turn)) <= 0)
        if not bad.any():
            break
        busy = np.zeros(len(v), bool)
        gone = np.arange(len(v))
        for i in np.where(bad)[0][np.argsort(L[bad].min(1))]:
            for k in np.argsort(L[i]):
                a, b = t[i, k], t[i, (k + 1) % 3]
                if a == b or busy[t[i]].any():
                    continue
                if fixed[a] > fixed[b]:
                    a, b = b, a                                 # b stays
                if fixed[a] and (fixed[a] == 2 or L[i, k] > 0.02):
                    continue
                ring = np.unique(t[(t == a).any(1) | (t == b).any(1)])
                if busy[ring].any():
                    continue
                busy[ring] = True
                gone[a] = b
                break
        if (gone == np.arange(len(v))).all():
            break
        total += int((gone != np.arange(len(v))).sum())
        old = t.copy()
        at = [[] for _ in range(len(v))]
        for f, tri in enumerate(old):
            for k in range(3):
                at[tri[k]].append(uv[f, k])
        t = gone[t]
        for f, k in zip(*np.where(t != old)):
            o = np.array(at[t[f, k]])
            uv[f, k] = o[np.linalg.norm(o - uv[f, k], axis=1).argmin()]
        ok = (t[:, 0] != t[:, 1]) & (t[:, 1] != t[:, 2]) & (t[:, 2] != t[:, 0])
        t, uv, tag = t[ok], uv[ok], tag[ok]
    print("   mended:", total, "places;", int(bad.sum()), "left")
    return M(v, t, uv, low.w, tag, low.extra).part(np.ones(len(t), bool))


def true_to(low, m, rim=None, places=None, **limits):
    """After simplifying m to low: points back on m's seams, the picture back in its place, slivers (thinner
    than 'thin' metres) and folded-over triangles out."""
    if rim is None:
        rim = np.zeros(len(m.v), bool)
        rim[boundary(m.t).ravel()] = True
    places = corner_places(m) if places is None else places
    return mend(true_places(on_the_seams(low, m, rim, places), m), m, **limits)
