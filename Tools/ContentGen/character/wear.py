"""Stage 3: the sewn-on parts the simulation leaves out: the shirt's collar, rolled cuffs and buttons.
Run: python wear.py -- MPFB_DATA BODY.npz WORKDIR      (reads shirt.npz and trousers.npz; writes worn.npz and
worn_trousers.npz, the same after a tidy-up, and wear.npz)"""
import os
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np  # noqa: E402
from scipy.ndimage import gaussian_filter1d  # noqa: E402
from scipy.spatial import cKDTree  # noqa: E402

import clothes as C  # noqa: E402
import mhbase  # noqa: E402
import skeleton as S  # noqa: E402


def loops(t):
    """The open edges of a mesh, chained into closed loops of vertex numbers."""
    from collections import defaultdict
    nxt = defaultdict(list)
    for a, b in C.boundary(t):
        nxt[a].append(b)
        nxt[b].append(a)
    left, out = set(nxt), []
    while left:
        a = left.pop()
        chain, prev = [a], None
        while True:
            step = [b for b in nxt[chain[-1]] if b != prev and (b in left or b == a)]
            if not step or step[0] == a:
                break
            prev = chain[-1]
            chain.append(step[0])
            left.discard(step[0])
        out.append(np.array(chain))
    return sorted(out, key=len, reverse=True)


def resample(p, n, closed=True):
    q = np.concatenate([p, p[:1]]) if closed else p
    s = np.r_[0, np.cumsum(np.linalg.norm(np.diff(q, axis=0), axis=1))]
    u = np.linspace(0, s[-1], n, endpoint=not closed)
    return np.stack([np.interp(u, s, q[:, k]) for k in range(3)], 1)


def grid(rows, closed):
    """A sheet from rows of points [row][column]; returns vertices, triangles and (u, v) lengths in metres."""
    m, n = len(rows), len(rows[0])
    v = np.concatenate(rows)
    t = []
    for i in range(m - 1):
        for j in range(n if closed else n - 1):
            a, b, c, d = i * n + j, i * n + (j + 1) % n, (i + 1) * n + (j + 1) % n, (i + 1) * n + j
            t += [(a, b, c), (a, c, d)]
    return v, np.array(t)


def orient(v, t, outward):
    n = np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]])
    c = v[t].mean(1)
    return t if np.einsum("ij,ij->i", n, outward(c)).sum() > 0 else t[:, ::-1]


def tidy(shirt, rig, body_t):
    """What a person does after pulling a shirt on: rolled sleeves sit close to the arm, and crumpled spots are smoothed flat."""
    v, t = shirt["v"].copy(), shirt["t"]
    body = rig.v[:C.BODY]
    for side, s in (("L", 1.0), ("R", -1.0)):
        h, tail = rig.head[f"LowerArm_{side}"], rig.tail[f"LowerArm_{side}"]
        axis = S.unit(tail - h)

        def polar(p):
            q = (p - h) @ axis
            r = p - h - np.outer(q, axis)
            return q, r, np.linalg.norm(r, axis=1)
        qb, _, rb = polar(body)
        near = (body[:, 0] * s > 0.2) & (np.abs(qb) < 0.2)
        at = np.arange(-0.14, 0.121, 0.01)
        arm = np.array([np.median(rb[near & (np.abs(qb - a) < 0.008)]) if (near & (np.abs(qb - a) < 0.008)).any() else np.nan for a in at])
        arm = np.interp(at, at[~np.isnan(arm)], arm[~np.isnan(arm)])
        q, r, rr = polar(v)
        m = np.zeros(len(v), bool)
        m[t[shirt["panel"] == (3 if s > 0 else 4)]] = True      # the sleeve's own points
        m &= q > -0.15
        k = 1 - 0.62 * np.clip((q + 0.15) / 0.19, 0, 1) ** 1.3
        bare = np.interp(q, at, arm) + 0.004
        new = np.where(rr > bare, bare + (rr - bare) * k, rr)
        v[m] += r[m] / rr[m, None] * (new - rr)[m, None]
    v = smooth(v, t, "shirt")
    skin = C.Skin(body, body_t)
    d = skin(v)
    v += skin.n[skin.tree.query(v)[1]] * np.clip(0.003 - d, 0, 0.01)[:, None]
    return {**shirt, "v": v}


def smooth(v, t, name):
    """Smooths crumpled spots, where cloth was pushed together, and leaves folds alone."""
    v = v.copy()
    e = np.concatenate([t[:, [0, 1]], t[:, [1, 2]], t[:, [2, 0]]])
    f = np.tile(np.arange(len(t)), 3)
    ek = np.sort(e, 1)
    o = np.lexsort((ek[:, 1], ek[:, 0]))
    ek, f = ek[o], f[o]
    pair = np.where((ek[1:] == ek[:-1]).all(1))[0]
    ue = np.unique(ek, axis=0)
    rim = np.zeros(len(v), bool)
    be = C.boundary(t)
    rim[be.ravel()] = True
    link = np.concatenate([ue[~(rim[ue].any(1))], ue[rim[ue].sum(1) == 1], be])   # the rim is only pulled by the rim
    i = np.r_[link[:, 0], link[:, 1]]
    j = np.r_[link[:, 1], link[:, 0]]
    ok = ~rim[i] | rim[j]
    i, j = i[ok], j[ok]
    deg = np.maximum(np.bincount(i, minlength=len(v)), 1)[:, None]

    def mean(a):
        return np.stack([np.bincount(i, a[:, c][j], len(v)) for c in range(a.shape[1])], 1) / deg
    for rounds in range(5):
        n = np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]])
        n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)
        bend = np.degrees(np.arccos(np.clip(np.einsum("ij,ij->i", n[f[pair]], n[f[pair + 1]]), -1, 1)))
        rough = np.zeros(len(v))
        for c in range(2):
            np.maximum.at(rough, ek[pair][:, c], bend)
        w = np.clip((rough - 48) / 30, 0, 1)[:, None]           # a fold bends less than this from one triangle to the next
        for _ in range(2):
            w = np.maximum(w, mean(w) * 0.9)
        back = np.where(rim[:, None], 0.52, 0.36)               # an edge must not shrink
        for _ in range(5):
            v += w * 0.50 * (mean(v) - v)
            v -= w * back * (mean(v) - v)
        if rounds == 0:
            print(f"{name}: crumpled points", int((rough > 60).sum()))
    print(f"{name}: crumpled points left", int((rough > 60).sum()))
    for _ in range(2):                                          # and the unevenness of the simulation's own triangles
        v += 0.45 * (mean(v) - v)
        v -= 0.47 * (mean(v) - v)
    return v


def collar(shirt, body, rig):
    v, t = shirt["v"], shirt["t"]
    ring = next(r for r in loops(t) if v[r][:, 2].mean() > 1.40)
    p = v[ring]
    centre = np.array([0, p[:, 1].mean() + 0.004, 0])
    ang = np.arctan2(p[:, 0], (p[:, 1] - centre[1]))            # 0 at the back, +-pi at the front opening
    p = p[np.argsort(ang)]
    n = 61
    base = resample(p, n, closed=False)
    for k in range(3):
        base[:, k] = gaussian_filter1d(base[:, k], 1.6, mode="nearest")
    front = np.abs(np.linspace(-1, 1, n))                       # 1 at the two ends in front
    out = base - centre
    out[:, 2] = 0
    out /= np.linalg.norm(out, axis=1, keepdims=True)
    skin = cKDTree(body)
    shirt_field = C.Skin(v, t)
    # the stand: up the neck, leaning with it, opening a little at the front
    stand_h = 0.031 - 0.007 * front ** 3
    lean = -0.20 + 0.50 * front ** 2.5
    up = np.array([0, 0, 1.0]) + out * lean[:, None] + np.array([0, -0.10, 0])
    up /= np.linalg.norm(up, axis=1, keepdims=True)
    off = base + out * 0.0035
    rows = []
    for f in (-0.15, 0.35, 0.75, 1.0):
        q = off + up * (stand_h * f)[:, None]
        d, i = skin.query(q)                                    # never inside the neck
        push = np.clip(0.006 - d, 0, None)
        rows.append(q + out * push[:, None])
    inner = [r - out * 0.0016 for r in rows]
    top = rows[-1]
    fold = top + up * 0.0022 + out * 0.0016
    # the leaf: over the fold and down onto the shirt, longer towards the points
    leaf_h = 0.044 + 0.030 * front ** 3
    d0 = out * 0.75 + np.array([0, 0, -0.62])
    q, path = fold + out * 0.0030, [fold]
    m = 7
    along = np.gradient(base, axis=0)
    along /= np.linalg.norm(along, axis=1, keepdims=True)
    for k in range(m):
        w = k / (m - 1)
        dirn = d0 * (1 - w) ** 2 + (out * 0.42 + np.array([0, 0, -1.0])) * (1 - (1 - w) ** 2)
        # the points lean back outwards along the neckline
        dirn = dirn + along * (np.sign(np.linspace(-1, 1, n)) * -0.55 * front ** 6)[:, None]
        dirn /= np.linalg.norm(dirn, axis=1, keepdims=True)
        q = q + dirn * (leaf_h / m)[:, None]
        gap = 0.0042
        for _ in range(3):
            d = shirt_field(q)
            i = shirt_field.tree.query(q)[1]
            q = q + shirt_field.n[i] * np.clip(gap - d, 0, 0.02)[:, None]
        for c in range(3):
            q[:, c] = gaussian_filter1d(q[:, c], 1.2, mode="nearest")
        path.append(q)
    under = path[-1] - out * 0.0022 + np.array([0, 0, 0.0012])
    under2 = path[-2] - out * 0.0030
    rows_all = [inner[0], inner[1], inner[2], inner[3], fold - out * 0.0012 + up * 0.0008] + path + [under, under2]
    gv, gt = grid(rows_all, False)
    # rows: 0-4 the inside of the stand, 5.. the leaf
    outward = lambda c: c - (centre + np.array([0, 0, 1.0]) * c[:, 2:3])  # noqa: E731
    k = len(rows_all[0])
    leaf = (gt[:, 0] // k >= 6) & (gt[:, 0] // k <= 10)
    nrm = np.cross(gv[gt[:, 1]] - gv[gt[:, 0]], gv[gt[:, 2]] - gv[gt[:, 0]])
    if np.einsum("ij,ij->i", nrm[leaf], outward(gv[gt[leaf]].mean(1))).sum() < 0:
        gt = gt[:, ::-1]
    lengths = np.r_[0, np.cumsum([np.linalg.norm(b - a, axis=1).mean() for a, b in zip(rows_all[:-1], rows_all[1:])])]
    u = np.r_[0, np.cumsum(np.linalg.norm(np.diff(base, axis=0), axis=1))]
    uv = np.stack([np.tile(u, len(rows_all)), np.repeat(lengths, n)], 1)
    return gv, gt, uv


def cuff(shirt, rig, side):
    """A sleeve rolled up twice: a soft band outside the sleeve's end."""
    import trimesh
    v, t = shirt["v"], shirt["t"]
    s = 1.0 if side == "L" else -1.0
    ring = next(r for r in loops(t) if v[r][:, 0].mean() * s > 0.25)
    end = v[ring].mean(0)
    axis = S.unit(rig.tail[f"LowerArm_{side}"] - rig.head[f"LowerArm_{side}"])
    a0 = S.unit(np.cross(axis, [0, 0, 1.0]))
    a1 = np.cross(axis, a0)
    mesh = trimesh.Trimesh(v, t, process=False)
    n = 40
    th = np.linspace(0, 2 * np.pi, n, endpoint=False)
    d = np.cos(th)[:, None] * a0 + np.sin(th)[:, None] * a1

    def radius(depth):                              # how far the sleeve is from its axis, 'depth' above its end
        o = end - axis * depth
        r = np.full(n, np.nan)
        hit, ray, _ = mesh.ray.intersects_location(np.tile(o, (n, 1)), d, multiple_hits=True)
        for h, i in zip(hit, ray):
            x = (h - o) @ d[i]
            if x < 0.11 and (np.isnan(r[i]) or x > r[i]):
                r[i] = x
        good = ~np.isnan(r)
        r = np.interp(th, th[good], r[good], period=2 * np.pi)
        return gaussian_filter1d(np.minimum(r, np.median(r) * 1.25), 1.5, mode="wrap")

    rng = np.random.default_rng(5 if side == "L" else 9)

    def wave(k, amp):
        return sum(amp / j * np.cos(j * th + rng.uniform(0, 6.28)) for j in range(1, k))

    height = 0.056 + wave(4, 0.0022)
    r_end = np.minimum(radius(0.006), radius(0.02))
    mid = 0.52 + wave(4, 0.03)
    rows, prof = [], []
    # (share of the height, distance outside the sleeve in mm); below 0 is beyond the sleeve's end
    for f, o in ((0.30, -1.5), (-0.02, -1.2), (-0.10, 0.6), (-0.09, 3.2), (0.0, 5.2), (0.16, 6.2), (None, 6.4), (None, 4.4), (0.72, 5.2), (0.90, 5.0), (0.985, 3.6), (1.0, 1.4), (0.96, -1.0)):
        if f is None:
            f = mid - 0.02 if o > 5 else mid + 0.035
        depth = height * f
        r = np.array([radius(max(x, 0.004)) for x in np.unique(np.round(np.atleast_1d(depth).mean(), 4))][:1])[0]
        r = r_end * 0.4 + r * 0.6
        soft = 1 + (wave(6, 0.10) if o > 2 else 0)
        p = end - axis * np.broadcast_to(depth, (n,))[:, None] + d * (r + o / 1000 * soft)[:, None]
        rows.append(p)
        prof.append(p.mean(0))
    gv, gt = grid(rows, True)
    c0 = end
    outward = lambda c: (c - c0) - np.outer((c - c0) @ axis, axis)  # noqa: E731
    k = (gt.min(1) // n >= 4) & (gt.min(1) // n <= 8)
    nrm = np.cross(gv[gt[:, 1]] - gv[gt[:, 0]], gv[gt[:, 2]] - gv[gt[:, 0]])
    if np.einsum("ij,ij->i", nrm[k], outward(gv[gt[k]].mean(1))).sum() < 0:
        gt = gt[:, ::-1]
    # open the ring for the texture: a doubled column at the seam
    m = len(rows)
    gv2 = np.concatenate([np.concatenate([r, r[:1]]) for r in rows])
    tt = []
    for tri in gt:
        i, j = tri // n, tri % n
        if j.max() - j.min() > 1:
            j = np.where(j == 0, n, j)
        tt.append(i * (n + 1) + j)
    length = np.r_[0, np.cumsum([np.linalg.norm(b - a, axis=1).mean() for a, b in zip(rows[:-1], rows[1:])])]
    around = np.linalg.norm(np.diff(np.concatenate([rows[5], rows[5][:1]]), axis=0), axis=1).sum()
    uv = np.stack([np.tile(np.linspace(0, around, n + 1), m), np.repeat(length, n + 1)], 1)
    return gv2, np.array(tt), uv


def buttons(shirt):
    v, t = shirt["v"], shirt["t"]
    import trimesh
    mesh = trimesh.Trimesh(v, t, process=False)
    out = []
    zs = 1.372 - np.arange(6) * 0.088
    for z in zs:
        hit, _, tri = mesh.ray.intersects_location([[0.0, -0.6, z]], [[0, 1.0, 0]], multiple_hits=False)
        if len(hit) == 0:
            continue
        n = mesh.face_normals[tri[0]]
        n = n if n[1] < 0 else -n
        n = S.unit(n * 0.5 + np.array([0, -1, 0]))
        a = S.unit(np.cross([0, 0, 1.0], n))
        b = np.cross(n, a)
        th = np.linspace(0, 2 * np.pi, 14, endpoint=False)
        ring = lambda r, h: hit[0] + n * h + r * (np.cos(th)[:, None] * a + np.sin(th)[:, None] * b)  # noqa: E731
        rows = [ring(0.0052, 0.0008), ring(0.0054, 0.0028), ring(0.0046, 0.0034), ring(0.0036, 0.0028)]
        gv, gt = grid(rows, True)
        k = len(gv)
        gv = np.r_[gv, [hit[0] + n * 0.0027]]
        gt = np.r_[gt, [(3 * 14 + (i + 1) % 14, k, 3 * 14 + i) for i in range(14)]]
        c = hit[0]
        nrm = np.cross(gv[gt[:, 1]] - gv[gt[:, 0]], gv[gt[:, 2]] - gv[gt[:, 0]])
        cc = gv[gt].mean(1) - (c - n * 0.004)
        gt = np.where((np.einsum("ij,ij->i", nrm, cc) < 0)[:, None], gt[:, ::-1], gt)
        q = gv - c
        out.append((gv, gt, np.stack([q @ a, q @ b], 1)))
    return out


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    base, rig, work = mhbase.Base(args[0]), S.Rig(args[1]), args[2]
    shirt = {k: a for k, a in np.load(os.path.join(work, "shirt.npz")).items()}
    shirt = tidy(shirt, rig, C.triangles([f for f, g in zip(base.faces, base.fgroup) if g == "body"]))
    np.savez_compressed(os.path.join(work, "worn.npz"), **shirt)
    trousers = {k: a for k, a in np.load(os.path.join(work, "trousers.npz")).items()}
    trousers["v"] = smooth(trousers["v"], trousers["t"], "trousers")
    np.savez_compressed(os.path.join(work, "worn_trousers.npz"), **trousers)
    out = {}
    v, t, uv = collar(shirt, rig.v[:C.BODY], rig)
    out.update(collar_v=v, collar_t=t, collar_uv=uv)
    for side in "LR":
        v, t, uv = cuff(shirt, rig, side)
        out.update({f"cuff_{side}_v": v, f"cuff_{side}_t": t, f"cuff_{side}_uv": uv})
    b = buttons(shirt)
    n = np.cumsum([0] + [len(x[0]) for x in b])
    out.update(button_v=np.concatenate([x[0] for x in b]), button_t=np.concatenate([x[1] + k for x, k in zip(b, n)]), button_uv=np.concatenate([x[2] for x in b]))
    np.savez_compressed(os.path.join(work, "wear.npz"), **out)
    print("collar", len(out["collar_t"]), "cuff", len(out["cuff_L_t"]), "buttons", len(out["button_t"]))


if __name__ == "__main__":
    main()
