"""Stage 4a: the bare skin that can be seen: head with neck, and the two hands with forearms. Cuts them from the base mesh, gives
them their own texture layout, a smooth fine version for the normal maps and the game versions.
Run: python skinparts.py -- MPFB_DATA BODY.npz WORKDIR"""
import os
import pickle
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402,F401  (before scipy: they share a library)
import numpy as np  # noqa: E402
from scipy.spatial import cKDTree  # noqa: E402

import clothes as C  # noqa: E402
import meshes as G  # noqa: E402
import mhbase  # noqa: E402
import scalp  # noqa: E402
import skeleton as S  # noqa: E402

FOREARM = 0.045         # how far the forearm goes on inside the rolled sleeve


def pieces(base):
    """The base mesh's own texture islands as lists of faces."""
    up = {}

    def find(x):
        while up.setdefault(x, x) != x:
            up[x] = up[up[x]]
            x = up[x]
        return x
    faces = [(tuple(f), tuple(u)) for f, u, g in zip(base.faces, base.fuv, base.fgroup) if g == "body"]
    for _, u in faces:
        for a in u[1:]:
            up[find(a)] = find(u[0])
    out = {}
    for f, u in faces:
        out.setdefault(find(u[0]), []).append((f, u))
    return list(out.values())


def seam_edges(faces):
    """Edges where the original texture is cut."""
    seen = {}
    for f, u in faces:
        for k in range(len(f)):
            a, b = (f[k], u[k]), (f[(k + 1) % len(f)], u[(k + 1) % len(f)])
            key = tuple(sorted((a[0], b[0])))
            seen.setdefault(key, []).append(tuple(sorted((a, b))))
    return [k for k, x in seen.items() if len(x) == 2 and x[0] != x[1]]


def compact(faces, v):
    used = np.unique(np.concatenate([np.array(f) for f in faces]))
    k = {int(i): j for j, i in enumerate(used)}
    return used, [[k[int(i)] for i in f] for f in faces], k


def pack(uv, box, margin=0.012, turn=0):
    """Fits a chart into box = (x0, y0, x1, y1), keeping its proportions; turned to its best straight angle first."""
    c = uv.mean(0)
    best = None
    w0, h0 = box[2] - box[0] - 2 * margin, box[3] - box[1] - 2 * margin
    for a in np.radians(np.arange(0, 180, 2)) if turn is None else [np.radians(turn)]:
        r = np.array([[np.cos(a), -np.sin(a)], [np.sin(a), np.cos(a)]])
        q = (uv - c) @ r.T
        s = min(w0 / np.ptp(q[:, 0]), h0 / np.ptp(q[:, 1]))
        if best is None or s > best[0]:
            best = (s, q)
    s, q = best
    q = q * s
    mid = (q.min(0) + q.max(0)) / 2
    return q - mid + [(box[0] + box[2]) / 2, (box[1] + box[3]) / 2]


def cut_to_shirt(faces, v, shirt, rig):
    """Drops faces well under the shirt or beyond the sleeve's end."""
    import trimesh
    mesh = trimesh.Trimesh(shirt["v"], shirt["t"], process=False)
    c = np.array([v[list(f)].mean(0) for f in faces])
    n = np.array([np.cross(v[f[2]] - v[f[0]], v[f[3 if len(f) > 3 else 2]] - v[f[1]]) for f in faces])
    n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)
    covered = mesh.ray.intersects_any(c - n * 0.004, n)
    rim = np.unique(C.boundary(shirt["t"]))
    d = cKDTree(shirt["v"][rim]).query(c)[0]
    return ~(covered & (d > 0.030))


def head(base, rig, shirt):
    v = rig.v[:C.BODY]
    isl = pieces(base)
    skull = max((i for i in isl if v[[f[0] for f, _ in i]][:, 2].min() > 1.5), key=len)
    body = max(isl, key=len)
    z = rig.head["Neck"][2]
    neck = [(f, u) for f, u in body if v[list(f)][:, 2].min() > 1.34 and abs(v[list(f)][:, 0]).max() < 0.12]
    lids = lid_loops([f for f, _ in skull], v)
    faces = [f for f, _ in skull + neck]
    faces = [f for f, k in zip(faces, cut_to_shirt(faces, v, shirt, rig)) if k or v[list(f)][:, 2].min() > z + 0.03]
    used, fs, _ = compact(faces, v)
    p = v[used]
    # cut along the middle at the back, from the crown down
    edges = {tuple(sorted((f[k], f[(k + 1) % len(f)]))) for f in fs for k in range(len(f))}
    mid = [e for e in edges if abs(p[list(e)][:, 0]).max() < 1e-4 and (p[list(e)][:, 1].min() > 0.0 or (p[list(e)][:, 2].min() > 1.735))]
    imp = 0.25 + 0.75 * np.clip((0.0 - p[:, 1]) / 0.05, 0, 1) * np.clip((p[:, 2] - 1.50) / 0.03, 0, 1)
    uv = G.unwrap(p, fs, mid, weight=imp, iterations=120)
    uv = pack(uv, (0, 0, 1, 1), turn=None)
    LIDS.update({s: v[l] for s, l in lids.items()})
    return used, fs, uv


LIDS = {}


def lid_loops(faces, v):
    """The edge of each eye's opening as an ordered loop of points."""
    import wear
    tri = np.array([(f[0], f[k], f[k + 1]) for f in faces for k in range(1, len(f) - 1)])
    out = {}
    for r in wear.loops(tri):
        c = v[r].mean(0)
        if c[1] < -0.08 and c[2] > 1.60 and 0.01 < abs(c[0]) < 0.06:
            out["L" if c[0] > 0 else "R"] = outer(faces, r, 2)
    return out


def outer(faces, loop, steps):
    """The base mesh's ring of points 'steps' edges outside a loop, in the same order: the lid's visible edge, where lashes grow."""
    near = {}
    for f in faces:
        for k in range(len(f)):
            a, b = f[k], f[(k + 1) % len(f)]
            near.setdefault(a, set()).add(b)
            near.setdefault(b, set()).add(a)
    seen, now = set(int(i) for i in loop), [int(i) for i in loop]
    for _ in range(steps):
        now = [next(j for j in near[i] if j not in seen) for i in now]
        seen |= set(now)
    return np.array(now)


def upright(p, fs, uv, axis):
    """Turns a chart so that 'axis' (a direction on the body) points up."""
    k = 0
    a = np.zeros(2)
    for f in fs:
        q = p[f]
        d = uv[k:k + len(f)]
        for i in range(1, len(f)):
            a += (d[i] - d[0]) * float((q[i] - q[0]) @ axis)
        k += len(f)
    t = np.pi / 2 - np.arctan2(a[1], a[0])
    r = np.array([[np.cos(t), -np.sin(t)], [np.sin(t), np.cos(t)]])
    return uv @ r.T


def hand(base, rig, shirt):
    """The left hand and forearm; the right one is its mirror image."""
    v = rig.v[:C.BODY]
    isl = pieces(base)
    h = next(i for i in isl if v[[f[0] for f, _ in i]][:, 0].min() > 0.40)
    body = max(isl, key=len)
    ax = S.unit(rig.tail["LowerArm_L"] - rig.head["LowerArm_L"])
    end = next(r for r in __import__("wear").loops(shirt["t"]) if shirt["v"][r][:, 0].mean() > 0.25)
    cut = ((shirt["v"][end] - rig.head["LowerArm_L"]) @ ax).mean() - FOREARM
    arm = [(f, u) for f, u in body if v[list(f)][:, 0].min() > 0.25 and ((v[list(f)] - rig.head["LowerArm_L"]) @ ax).min() > cut]
    used_h, fs_h, _ = compact([f for f, _ in h], v)
    back = {int(i): j for j, i in enumerate(used_h)}
    cuts = [(back[a], back[b]) for a, b in seam_edges(h)]
    # the original map has the palm and the back of the hand in one piece, joined at one side
    uv_h = G.unwrap(v[used_h], fs_h, cuts, iterations=120)
    used_a, fs_a, _ = compact([f for f, _ in arm], v)
    p = v[used_a]
    # the forearm is cut along its underside
    n = rig.hand["L"][:3, 1]                                    # out of the back of the hand
    mid = rig.head["LowerArm_L"] + np.outer((p - rig.head["LowerArm_L"]) @ ax, ax)
    ang = np.arctan2((p - mid) @ np.cross(ax, n), (p - mid) @ n)
    edges = {tuple(sorted((f[k], f[(k + 1) % len(f)]))) for f in fs_a for k in range(len(f))}
    from collections import defaultdict
    import heapq
    nb = defaultdict(list)
    for a, b in edges:
        nb[a].append(b)
        nb[b].append(a)
    s = (p - rig.head["LowerArm_L"]) @ ax
    under = np.abs(np.abs(ang) - np.pi)
    a, b = np.argmin(under + (s - s.min()) * 100), np.argmin(under + (s.max() - s) * 100)
    q, came, cost = [(0, a)], {a: None}, {a: 0}
    while q:
        c, x = heapq.heappop(q)
        if x == b:
            break
        for y in nb[x]:
            k = c + np.linalg.norm(p[x] - p[y]) * (0.2 + under[y])
            if k < cost.get(y, 1e9):
                cost[y], came[y] = k, x
                heapq.heappush(q, (k, y))
    path = [b]
    while came[path[-1]] is not None:
        path.append(came[path[-1]])
    uv_a = G.unwrap(p, fs_a, list(zip(path[:-1], path[1:])), iterations=60)
    uv_h = upright(v[used_h], fs_h, uv_h, S.unit(rig.hand["L"][:3, 2]))
    uv_h = pack(uv_h, (0, 0.30, 1, 1), turn=None)
    uv_a = pack(uv_a, (0, 0, 1, 0.30), margin=0.008, turn=None)
    # one mesh again: points on the wrist are shared
    faces = [f for f, _ in h] + [f for f, _ in arm]
    used, fs, _ = compact(faces, v)
    return used, fs, np.concatenate([uv_h, uv_a])


def mouth_rings(fs, v, count=12):
    """Steps from the mouth's opening; the lips end at the sixth ring."""
    from collections import Counter
    e = Counter(tuple(sorted((f[k], f[(k + 1) % len(f)]))) for f in fs for k in range(len(f)))
    rim = {i for k, c in e.items() if c == 1 for i in k}
    now = {i for i in rim if abs(v[i, 0]) < 0.04 and 1.55 < v[i, 2] < 1.60 and v[i, 1] < -0.1}
    out = np.full(len(v), float(count))
    out[list(now)] = 0
    for k in range(1, count):
        now = {j for f in fs if now & set(f) for j in f if out[j] == count}
        out[list(now)] = k
    return out


def density(v, t, uv, size=2048):
    a = np.linalg.norm(np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]]), axis=1) / 2
    d1, d2 = uv[:, 1] - uv[:, 0], uv[:, 2] - uv[:, 0]
    b = np.abs(d1[:, 0] * d2[:, 1] - d1[:, 1] * d2[:, 0]) / 2
    return np.sqrt(b / np.maximum(a, 1e-12)) * size / 1000        # texels per millimetre


def head_keep(v):
    """How fine the light mesh stays: most at eyes, mouth and ears, least under the hair."""
    front = np.clip((-v[:, 1] - 0.045) / 0.03, 0, 1) * np.clip((v[:, 2] - 1.525) / 0.02, 0, 1)
    near = np.min([np.linalg.norm(v - c, axis=1) for c in ([0.03, -0.12, 1.637], [-0.03, -0.12, 1.637], [0, -0.14, 1.572], [0.021, -0.135, 1.571], [-0.021, -0.135, 1.571],
                                                     [0, -0.155, 1.603])], axis=0)
    ear = (abs(v[:, 0]) > 0.0700) * (abs(v[:, 1] + 0.043) < 0.024) * (v[:, 2] > 1.580) * (v[:, 2] < 1.642)
    k = np.maximum(np.maximum(0.20 + 0.18 * front, (0.60 + 0.28 * (v[:, 2] < 1.600)) * ear), np.clip(1.75 - near / 0.022, 0, 0.95))
    return np.where((scalp.inside(v) > 8) & ~ear.astype(bool), 0.09, k)


def hand_keep(v, rig):
    h = np.linalg.inv(rig.hand["L"])
    q = (np.c_[v, np.ones(len(v))] @ h.T)[:, :3]
    tips = np.min([np.linalg.norm(q - (h @ np.append(rig.tail[b], 1))[:3], axis=1)
                   for b in rig.names if b.startswith(("index_3", "middle_3", "ring_3", "pinky_3", "thumb_2")) and b.endswith("L")], axis=0)
    thumb = np.linalg.norm(q - [-0.055, -0.012, 0.070], axis=1) < 0.035
    k = np.interp(q[:, 2], [-0.10, -0.01, 0.03, 0.075, 0.09], [0.16, 0.24, 0.36, 0.42, 0.62])
    return np.maximum(np.maximum(k, 0.6 * thumb), np.clip(1.7 - tips / 0.015, 0, 1))


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    base, rig, work = mhbase.Base(args[0]), S.Rig(args[1]), args[2]
    shirt = dict(np.load(os.path.join(work, "shirt.npz")))
    G.reset()
    out, low = {}, {}
    for name, f in (("head", head), ("hand", hand)):
        used, fs, uv = f(base, rig, shirt)
        v, w = rig.v[used], rig.w[used]
        keep = np.where(w.max(0) > 1e-3)[0]
        layers = {f"w{i}": w[:, i] for i in keep}
        if name == "head":
            layers["lip"] = mouth_rings(fs, v)
        for lv, key in ((1, "mid"), (2 if name == "head" else 3, "fine")):
            a, t, u, ex, _ = G.subdivide(v, fs, uv, lv, layers)
            ww = np.zeros((len(a), w.shape[1]))
            for i in keep:
                ww[:, i] = ex[f"w{i}"]
            ww = ww.clip(0)
            ww /= ww.sum(1, keepdims=True)
            out[f"{name}_{key}"] = G.M(a, t, u, ww, extra={"lip": ex["lip"]} if name == "head" else {})
            if key == "fine":
                d = density(a, t, u)
                print(name, key, len(t), "triangles; texels per mm at 2048:", np.percentile(d, [5, 50, 95]).round(2))
        m = out[f"{name}_mid"]
        if name == "head":
            low[name] = G.true_to(G.reduce(m, 9400, keep=head_keep(m.v), factor=4.0), m, thin=0.00012, folded=-0.35)
        else:
            low[name] = G.true_to(G.reduce(m, 5600, keep=hand_keep(m.v, rig), factor=4.0), m, thin=0.00012, folded=-0.35)
        print(name, "game version:", len(low[name].t), "triangles")
    out["lids"] = LIDS
    pickle.dump(out, open(os.path.join(work, "skinparts.pkl"), "wb"))
    pickle.dump(low, open(os.path.join(work, "skinlow.pkl"), "wb"))


if __name__ == "__main__":
    main()
