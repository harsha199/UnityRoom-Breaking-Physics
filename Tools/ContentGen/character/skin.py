"""Stage 4b: paints the skin. Everything is worked out in 3D on the skin itself (pores, creases, tendons, veins, nails, lips,
blood under the skin), so it has no seams and any size can be made. Writes colour, normal and mask pictures.
Run: python skin.py -- BODY.npz WORKDIR OUTDIR [head|hand] [size]"""
import os
import pickle
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402,F401
import numpy as np  # noqa: E402
from scipy.ndimage import gaussian_filter  # noqa: E402
from scipy.spatial import cKDTree  # noqa: E402

import bake as B  # noqa: E402
import meshes as G  # noqa: E402
import scalp  # noqa: E402
import skeleton as S  # noqa: E402

TONE = np.array([0.655, 0.420, 0.305])      # the skin's middle colour, linear light; the game tints it for the other skin tones
HAIR = np.array([0.030, 0.017, 0.011])
bell, step = B.bell, B.step


def occlusion(m, rays=48, reach=0.03, seed=1):
    """How open each point is, and how thin the body is behind it (metres)."""
    import trimesh
    mesh = trimesh.Trimesh(m.v, m.t, process=False)
    n = np.zeros_like(m.v)
    fn = np.cross(m.v[m.t[:, 1]] - m.v[m.t[:, 0]], m.v[m.t[:, 2]] - m.v[m.t[:, 0]])
    for k in range(3):
        np.add.at(n, m.t[:, k], fn)
    n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)
    rng = np.random.default_rng(seed)
    hit = np.zeros(len(m.v))
    for _ in range(rays):
        d = rng.normal(size=(len(m.v), 3))
        d = d / np.linalg.norm(d, axis=1, keepdims=True) + n * 1.02
        d /= np.linalg.norm(d, axis=1, keepdims=True)
        o = m.v + n * 0.0004
        i = mesh.ray.intersects_first(o, d)
        h = i >= 0
        c = m.v[m.t[i[h]]].mean(1)
        hit[np.where(h)[0]] += np.clip(1 - np.linalg.norm(c - o[h], axis=1) / reach, 0, 1)
    thick = np.full(len(m.v), 0.08)
    tot = np.zeros(len(m.v))
    cnt = np.zeros(len(m.v))
    for _ in range(8):
        d = rng.normal(size=(len(m.v), 3))
        d = -n + 0.5 * d / np.linalg.norm(d, axis=1, keepdims=True)
        d /= np.linalg.norm(d, axis=1, keepdims=True)
        loc, ray, _ = mesh.ray.intersects_location(m.v - n * 0.0004, d, multiple_hits=False)
        x = np.full(len(m.v), 0.08)
        x[ray] = np.linalg.norm(loc - m.v[ray], axis=1)
        tot += x
        cnt += 1
    thick = tot / cnt
    return 1 - hit / rays, thick


def lines(p2, path, width):
    """Closeness to a drawn curve in a plane: 1 on it, 0 away; and the position along it (0..1)."""
    from scipy.interpolate import CubicSpline
    path = np.array(path, float)
    s = np.r_[0, np.cumsum(np.linalg.norm(np.diff(path, axis=0), axis=1))]
    q = CubicSpline(s, path)(np.linspace(0, s[-1], 400))
    d, i = cKDTree(q).query(p2, workers=-1)
    return np.exp(-(d / width) ** 2), i / 399


class Paint:
    def __init__(self, fine, mid, size):
        self.c = B.Canvas(fine.v, fine.t, fine.uv, size)
        self.fine, self.mid = fine, mid
        n = len(self.c.p)
        self.p, self.n = self.c.p, self.c.n
        self.h = np.zeros(n)
        self.col = np.tile(TONE, (n, 1))
        self.smooth = np.full(n, 0.42)
        ao, thick = occlusion(mid)
        i = cKDTree(mid.v).query(self.p, k=3, workers=-1)
        w = 1 / np.maximum(i[0], 1e-6)
        w /= w.sum(1, keepdims=True)
        self.ao = (ao[i[1]] * w).sum(1)
        self.thick = (thick[i[1]] * w).sum(1)

    def tint(self, amount, factor):
        a = np.asarray(amount)[:, None]
        self.col *= 1 - a + a * np.array(factor)

    def blend(self, amount, colour):
        a = np.clip(np.asarray(amount), 0, 1)[:, None]
        self.col = self.col * (1 - a) + a * np.array(colour)

    def common(self):
        """What all skin has: uneven colour, spots, fine lines and pores."""
        p = self.p
        self.tint(0.5 + 0.5 * np.clip(B.fractal(p, 0.030, 4, 3), -1, 1), (1.035, 0.985, 0.965))
        self.tint(0.5 + 0.5 * np.clip(B.fractal(p, 0.009, 4, 21), -1, 1), (0.94, 0.955, 0.965))
        self.tint(np.clip(B.fractal(p, 0.0022, 3, 41), -1, 1) * 0.5 + 0.5, (0.955, 0.94, 0.94))
        d, _, who = B.cells(p, 0.0085, 5)               # small brown spots, only in a few of the cells
        self.tint((who > 0.80) * step(0.105, 0.045, d) * 0.45, (0.80, 0.68, 0.60))
        d, _, who = B.cells(p + 0.0006 * np.stack([B.noise(p, 0.002, 60 + k) for k in range(3)], 1), 0.0045, 8)
        self.tint((who > 0.86) * step(0.14, 0.05, d) * 0.30, (0.84, 0.74, 0.68))

    def fine_lines(self, cell, depth, amount, seed=11):
        """The little diamond pattern of real skin."""
        d1, d2, _ = B.cells(self.p, cell, seed)
        g = step(0.22, 0.0, d2 - d1)
        self.h -= depth * g * amount
        return g

    def finish(self, low, out, name, tone_by_thickness=True):
        c = self.c
        n = c.bumped(self.h)
        ts = c.tangent_normals(n, low)
        # crevices hold less light
        im = c.image(self.h)
        cav = (gaussian_filter(im, c.size / 700) - im)[c.on]
        cav = np.clip(1 - np.clip(cav / 0.00016, 0, 1) * 0.22, 0, 1)
        self.tint((1 - cav) * 1.0, (0.80, 0.62, 0.58))
        B.save(os.path.join(out, f"{name}_color.png"), B.srgb(c.image(self.col)))
        B.save(os.path.join(out, f"{name}_normal.png"), ts * 0.5 + 0.5)
        thin = np.exp(-self.thick / 0.0085)
        small = lambda x: gaussian_filter(c.image(x), 1.0)[::2, ::2]  # noqa: E731
        rgb = np.stack([small(np.clip(thin * 1.5, 0, 1)), small(np.clip(self.ao * cav, 0, 1)), np.zeros((c.size // 2,) * 2)], -1)
        B.save(os.path.join(out, f"{name}_mask.png"), rgb, small(self.smooth))


# ---- the hand ----

FINGERS = ("index", "middle", "ring", "pinky")


def paint_hand(paint, rig):
    P = paint
    p, n = P.p, P.n
    H = np.linalg.inv(rig.hand["L"])
    q = (np.c_[p, np.ones(len(p))] @ H.T)[:, :3]                # the hand's own axes: x towards the little finger, y out of its back, z to the fingertips
    nn = n @ np.linalg.inv(H[:3, :3])
    nn /= np.linalg.norm(nn, axis=1, keepdims=True)
    to = lambda a: (H @ np.append(a, 1))[:3]  # noqa: E731
    w = P.c.at(P.fine.w)
    names = rig.names
    of = lambda key: w[:, [i for i, b in enumerate(names) if b.startswith(key) and (b.endswith("L") or b.endswith("_L"))]].sum(1)  # noqa: E731
    head = lambda b: to(rig.head[next(x for x in names if x.startswith(b) and x.endswith("L"))])  # noqa: E731
    tail = lambda b: to(rig.tail[next(x for x in names if x.startswith(b) and x.endswith("L"))])  # noqa: E731
    fingers = {f: of(f + "_") for f in FINGERS + ("thumb",)}
    total = sum(fingers.values())
    back = step(-0.10, 0.45, nn[:, 1])
    palm = step(0.05, -0.45, nn[:, 1])
    on_hand = step(0.006, 0.020, q[:, 2])
    P.common()
    # pores and fine lines: diamonds on the back, tighter ones on the palm and the finger pads
    warp = p + 0.0004 * np.stack([B.noise(p, 0.0035, 70 + k) for k in range(3)], 1)
    keep_p, P.p = P.p, warp
    P.fine_lines(0.00125, 0.000040, 0.4 + 0.6 * back)
    P.fine_lines(0.0026, 0.000045, 0.25 + 0.75 * back, 31)
    P.p = keep_p
    P.h += 0.000022 * B.fractal(p, 0.0010, 2, 77)
    # tendons and knuckles
    blood = np.zeros(len(p))
    mcp = {f: head(f + "_1") for f in FINGERS}
    for k, f in enumerate(FINGERS):
        a = np.array([-0.006 + 0.005 * k, 0.012])
        b = mcp[f][[0, 2]]
        c, s = lines(q[:, [0, 2]], [a, (a * 0.5 + b * 0.5) + [(-0.0012, -0.0006, 0.0006, 0.0014)[k], 0], b], 0.0021)
        strength = (0.9, 1.0, 0.9, 0.7)[k]
        P.h += 0.00050 * strength * c * step(0.05, 0.45, s) * back * (1 - 0.35 * step(0.85, 1.0, s))
        r = np.linalg.norm((q[:, [0, 2]] - b) / [0.0085, 0.0100], axis=1)
        P.h += 0.00065 * np.exp(-r ** 2) * back
        blood += 0.55 * np.exp(-(r / 1.05) ** 2) * back
        # loose skin over the knuckle
        P.h -= 0.00010 * back * np.exp(-r ** 2) * step(0.25, 0.75, np.abs(B.fractal(q * [0.55, 1, 1.9], 0.0040, 2, 90 + k)) * 1.6) * 0.8
        if k < 3:
            m = (b + mcp[FINGERS[k + 1]][[0, 2]]) / 2 + [0, 0.002]
            r = np.linalg.norm((q[:, [0, 2]] - m) / [0.0040, 0.0100], axis=1)
            P.h -= 0.00050 * np.exp(-r ** 2) * back
    # veins on the back of the hand, a little blue
    veins = [[(0.021, 0.018), (0.024, 0.036), (0.020, 0.052), (0.0235, 0.070)], [(0.0205, 0.050), (0.012, 0.062), (0.0115, 0.076)],
             [(0.0225, 0.031), (0.010, 0.038), (0.001, 0.050), (0.0008, 0.074)], [(-0.012, 0.012), (-0.013, 0.030), (-0.0195, 0.046), (-0.0145, 0.066)],
             [(-0.0135, 0.032), (-0.004, 0.042), (0.0015, 0.052)], [(0.021, 0.018), (0.016, 0.004), (0.018, -0.020), (0.012, -0.050), (0.015, -0.090)],
             [(-0.012, 0.012), (-0.017, -0.006), (-0.013, -0.036), (-0.017, -0.075), (-0.010, -0.110)]]
    v = np.zeros(len(p))
    wob = q[:, [0, 2]] + 0.0011 * np.stack([B.noise(q, 0.010, 101), B.noise(q, 0.010, 102)], 1)
    for k, path in enumerate(veins):
        c, s = lines(wob, path, 0.00145 if k in (0, 3) else 0.00115)
        v = np.maximum(v, c * step(0.0, 0.12, s) * step(1.0, 0.85, s) * (0.85 if k in (0, 3) else 0.65))
    v *= step(0.10, 0.65, nn[:, 1])
    P.h += 0.00034 * v
    P.tint(v * 0.55, (0.80, 0.93, 1.02))
    inner = [[(0.004, -0.004), (0.003, -0.030), (0.007, -0.070)], [(-0.007, -0.002), (-0.010, -0.034), (-0.004, -0.080)], [(0.012, -0.010), (0.013, -0.050), (0.009, -0.100)]]
    for path in inner:
        c, s = lines(wob, path, 0.0016)
        P.tint(c * palm * 0.38 * step(0, 0.15, s) * step(1, 0.8, s), (0.76, 0.94, 1.03))
    # the palm: pinker, paler, with its own lines
    inside = palm * step(-0.004, 0.010, q[:, 2])
    P.tint(inside * 0.8, (1.10, 1.04, 1.06))
    blood += 0.40 * inside * (0.5 + 0.5 * np.clip(B.fractal(q, 0.013, 3, 9), -1, 1))
    pq = q[:, [0, 2]] + 0.0010 * np.stack([B.noise(q, 0.008, 111), B.noise(q, 0.008, 112)], 1)
    flat = palm * step(0.35, 0.05, total)
    for path, depth, wd in (([(-0.037, 0.075), (-0.020, 0.069), (-0.005, 0.052), (0.000, 0.032), (-0.006, 0.010)], 0.00075, 0.00085),
                            ([(-0.037, 0.076), (-0.016, 0.066), (0.010, 0.055), (0.030, 0.043)], 0.00060, 0.00075),
                            ([(0.040, 0.066), (0.022, 0.0685), (0.003, 0.076), (-0.013, 0.088)], 0.00070, 0.00080),
                            ([(0.005, 0.014), (0.001, 0.036), (0.004, 0.062)], 0.00025, 0.0006), ([(0.028, 0.024), (0.022, 0.040), (0.023, 0.058)], 0.00018, 0.0005)):
        c, s = lines(pq, path, wd)
        c = c * flat * step(0, 0.08, s) * step(1, 0.8, s)
        P.h -= depth * c
        blood += 0.55 * c * (depth / 0.0007)
    rng = np.random.default_rng(12)                             # and a handful of short faint ones
    for _ in range(26):
        o = np.array([rng.uniform(-0.030, 0.034), rng.uniform(0.012, 0.082)])
        a = rng.choice([0.35, 1.25, -0.5]) + rng.normal(0, 0.25)
        d_ = np.array([np.cos(a), np.sin(a)]) * rng.uniform(0.006, 0.014)
        bend = np.array([-d_[1], d_[0]]) * rng.uniform(-0.15, 0.15)
        c, s = lines(pq, [o - d_, o + bend, o + d_], 0.00045)
        P.h -= rng.uniform(0.00008, 0.00018) * c * flat * step(0, 0.3, s) * step(1, 0.7, s)
    for z0, d in ((-0.0015, 0.00050), (-0.0085, 0.00042)):
        c = bell(q[:, 2] - z0 - 0.0012 * B.noise(q, 0.012, 140) + 9.0 * q[:, 0] ** 2, 0.0007)
        P.h -= d * c * palm
        blood += 0.25 * c * palm
    # each finger: creases where it bends, wrinkles over the joints, the nail
    nail_all = np.zeros(len(p))
    for f in FINGERS + ("thumb",):
        me = step(0.35, 0.70, fingers[f])
        joints = [head(f"{f}_{k}") for k in ((1, 2, 3) if f != "thumb" else (1, 2))]
        ends = [tail(f"{f}_{k}") for k in ((1, 2, 3) if f != "thumb" else (1, 2))]
        axis = S.unit(ends[-1] - joints[-1])
        up, s_mid, hw, length = nail_place(q, nn, me, axis, ends[-1], np.array([0, 1.0, 0]) if f != "thumb" else np.array([-0.62, 0.62, -0.25]))
        print(f"  {f}: nail {hw * 2000:.1f} x {length * 1000:.1f} mm, facing {up.round(2)}")
        for j, (a, b) in enumerate(zip(joints, ends)):
            ax = S.unit(b - a)
            upj = S.unit(up - ax * (up @ ax))
            la = np.cross(upj, ax)
            r = q - a
            t, s, u = r @ ax, r @ la, nn @ upj
            size = np.percentile(np.abs(s[(me > 0.5) & (np.abs(t) < 0.006)]), 92) if ((me > 0.5) & (np.abs(t) < 0.006)).any() else 0.009
            near = me * step(0.020, 0.012, np.abs(t))
            wv = 0.0009 * B.noise(q, 0.007, 150 + j)
            top, under = step(0.0, 0.55, u), step(-0.05, -0.55, u)
            if j == 0:                                          # where the finger meets the palm
                L = np.linalg.norm(b - a)
                if f != "thumb":
                    for o, d in ((0.50, 0.00050), (0.57, 0.00034)):
                        c = bell(t - L * o - wv, 0.00065) * me * under
                        P.h -= d * c
                        blood += 0.45 * c
                else:
                    c = bell(t - 0.004 - wv, 0.0008) * near * under
                    P.h -= 0.0004 * c
                    blood += 0.3 * c
                continue
            pip = j == 1 and f != "thumb"
            for o, d in (((-0.0013, 0.00055), (0.0012, 0.00050)) if pip else ((-0.0010, 0.00045), (0.0011, 0.00025))):
                c = bell(t - o - wv - 0.6 * o * (s / size) ** 2, 0.00060) * near * under
                P.h -= d * c
                blood += 0.55 * c
            count, gap, deep, area = (9, 0.00190, 0.00034, 0.0090) if pip or f == "thumb" else (6, 0.00150, 0.00022, 0.0055)
            wr = np.zeros(len(p))
            for k in range(count):
                o = (k - (count - 1) / 2) * gap
                bow = o * 0.8 * np.clip(s / size, -1.1, 1.1) ** 2                 # the wrinkles close around the joint like brackets
                c = bell(t - o - bow - 0.00035 * B.noise(q, 0.0042, 170 + k + 10 * j), 0.00034 + 0.00006 * (k % 2))
                wr = np.maximum(wr, c * (0.65 + 0.35 * np.sin(k * 2.3) ** 2))
            wr *= near * top * np.exp(-(t / area) ** 4) * step(1.05, 0.55, np.abs(s) / size)
            P.h -= deep * wr
            P.h += 0.00028 * near * top * np.exp(-(t / area) ** 2) * (1 - (s / size).clip(-1, 1) ** 2)
            blood += 0.50 * near * top * np.exp(-(t / (area * 1.1)) ** 2) + 0.35 * wr
        # the pad and the tip have more blood
        a, b = joints[-1], ends[-1]
        upj = S.unit(up - axis * (up @ axis))
        la = np.cross(upj, axis)
        r = q - b
        reach = (q[me > 0.6] - b) @ axis
        end = np.percentile(reach, 99.9)
        t = end - r @ axis                                      # metres back from the very tip
        s = r @ la - s_mid
        u = nn @ upj
        blood += 0.55 * me * step(0.018, 0.004, t) * (0.6 + 0.4 * step(0.2, -0.3, u))
        cut = length - 0.0022 * (np.abs(s) / hw).clip(0, 1.2) ** 2.4
        edge = np.minimum(np.minimum((hw - np.abs(s)), cut - t), t - NAIL_FREE - 0.0016 * (np.abs(s) / hw).clip(0, 1.2) ** 2.2)
        plate = me * step(0.05, 0.35, u)
        nail = step(-0.00012, 0.00018, edge) * plate
        nail_all = np.maximum(nail_all, nail)
        fold = bell(edge + 0.00035, 0.00045) * plate * step(0.0012, 0.0030, t)
        P.h -= 0.00030 * fold
        P.h += 0.00022 * bell(edge + 0.0014, 0.0007) * plate * step(0.0020, 0.0050, t)
        P.h += nail * (0.00030 + 0.000010 * np.sin(s / 0.00042) * step(0, 0.3, np.abs(B.noise(q, 0.004, 201))))
        blood += 0.35 * bell(edge + 0.0010, 0.0010) * plate
        moon = nail * step(0.0005, -0.0003, np.hypot(s / 1.25, t - length + 0.0004) - 0.0026) * (0.75 if f == "thumb" else 0.45)
        free = nail * step(NAIL_FREE + 0.0013, NAIL_FREE + 0.0008, t - 0.0010 * (s / hw) ** 2)
        P.blend(nail, TONE * [1.10, 1.02, 1.08] * (1 - 0.10 * step(0.3, 1.0, np.abs(s) / hw))[:, None])
        P.blend(moon * 0.55, (0.78, 0.63, 0.56))
        P.blend(free * 0.80, (0.80, 0.72, 0.62))
        P.smooth = P.smooth * (1 - nail) + nail * 0.66
    blood = np.clip(blood, 0, 1.2) * (1 - nail_all)
    P.tint(blood * 0.62, (1.02, 0.79, 0.77))
    P.smooth += 0.05 * inside - 0.05 * back * (1 - nail_all)
    P.smooth += 0.03 * B.fractal(p, 0.004, 2, 210)


NAIL_FREE = 0.0007


def nail_place(q, nn, me, axis, tip, up):
    """Finds the base mesh's nail on a finger: which way it faces, its middle line, half width and length."""
    m = me > 0.6
    r = (q - tip) @ axis
    t = np.percentile(r[m], 99.9) - r
    for _ in range(4):                                          # the plate is the largest nearly flat part on top
        u = S.unit(up - axis * (up @ axis))
        k = m & (t > 0.003) & (t < 0.010) & (nn @ u > 0.90)
        up = nn[k].mean(0)
    u = S.unit(up - axis * (up @ axis))
    la = np.cross(u, axis)
    s = (q - tip) @ la
    mid = np.median(s[k])
    # the widest part of the finger there sets the nail's size
    w = m & (t > 0.005) & (t < 0.009)
    half = (np.percentile(s[w], 99) - np.percentile(s[w], 1)) / 2
    return u, mid, half * 0.66, half * 1.62 + 0.0006


# ---- the head ----

def paint_head(paint, base_lip, lids):
    P = paint
    p, n = P.p, P.n
    P.common()
    x, y, z = p.T
    ax = np.abs(x)
    front = step(0.2, 0.7, -n[:, 1])
    eye = (lids["L"].min(0) + lids["L"].max(0)) / 2 + [0, 0.008, 0]
    m = P.fine
    tip = m.v[(abs(m.v[:, 0]) < 0.002) & (m.v[:, 2] > 1.585) & (m.v[:, 2] < 1.63)]
    tip = tip[np.argmin(tip[:, 1])]
    print("  nose tip", tip.round(4))
    # pores: larger on the nose and the cheeks beside it
    nose = np.exp(-(np.linalg.norm((p - tip - [0, 0.006, 0.004]) / [0.017, 0.022, 0.020], axis=1)) ** 2)
    cheek = np.exp(-(np.linalg.norm((np.c_[ax, y, z] - [0.032, -0.118, 1.600]) / [0.020, 0.030, 0.021], axis=1)) ** 2)
    chin = np.exp(-(np.linalg.norm((p - [0, -0.135, 1.548]) / [0.022, 0.03, 0.014], axis=1)) ** 2)
    brow = np.exp(-(np.linalg.norm((p - [0, -0.135, 1.690]) / [0.045, 0.05, 0.026], axis=1)) ** 2)
    pore = np.clip(0.30 + 0.85 * nose + 0.75 * cheek + 0.35 * chin + 0.30 * brow, 0, 1.2) * step(1.50, 1.54, z)
    d, _, who = B.cells(p, 0.00115, 5)
    hole = step(0.34, 0.10, d) * (0.35 + 0.65 * who)
    P.h -= 0.000100 * hole * pore
    P.tint(hole * pore * 0.18, (0.86, 0.74, 0.70))
    P.fine_lines(0.0016, 0.000034, np.full(len(p), 1.0))
    P.h += 0.000028 * B.fractal(p, 0.0030, 3, 77)
    P.h += 0.00010 * B.fractal(p, 0.011, 2, 78) * (1 - nose)
    # blood under the skin
    apple = np.exp(-(np.linalg.norm((np.c_[ax, y, z] - [0.041, -0.112, 1.603]) / [0.021, 0.035, 0.017], axis=1)) ** 2)
    ear = step(0.071, 0.077, ax) * step(0.050, 0.036, np.abs(y + 0.004)) * step(1.575, 1.585, z)
    wing = np.exp(-(np.linalg.norm((np.c_[ax, y, z] - [0.016, tip[1] + 0.017, tip[2] - 0.003]) / [0.008, 0.012, 0.009], axis=1)) ** 2)
    blood = 0.55 * apple + 0.38 * nose + 0.45 * wing + 0.55 * ear + 0.18 * chin + 0.14 * np.clip(B.fractal(p, 0.018, 3, 9), 0, 1)
    P.tint(np.clip(blood, 0, 1) * 0.60, (1.03, 0.78, 0.76))
    P.tint(brow * 0.35, (1.03, 1.02, 0.97))
    # around the eyes: thinner, a little darker and cooler
    e = np.linalg.norm((np.c_[ax, z] - eye[[0, 2]] - [0.001, -0.002]) / [0.024, 0.0165], axis=1)
    P.tint(np.exp(-e ** 4) * front * 0.42, (0.89, 0.80, 0.83))
    under = np.exp(-(np.linalg.norm((np.c_[ax, z] - [0.028, 1.6235]) / [0.016, 0.0055], axis=1)) ** 2) * front
    P.tint(under * 0.22, (0.88, 0.82, 0.90))
    for k, (dz, dp) in enumerate(((-0.0128, 0.00006), (-0.0152, 0.00005))):
        c = bell(z - eye[2] - dz - 7.0 * (ax - 0.028) ** 2 - 0.0006 * B.noise(p, 0.006, 300 + k), 0.0005) * step(0.024, 0.012, np.abs(ax - 0.030)) * front
        P.h -= dp * c
    P.tint(step(0.62, 0.25, P.ao) * step(0.014, 0.010, ax) * step(0.014, 0.008, np.abs(z - tip[2] + 0.008)) * 0.85, (0.35, 0.20, 0.18))
    rim = np.concatenate(list(lids.values()))
    dr = cKDTree(rim).query(p, workers=-1)[0]
    P.tint(step(0.0042, 0.0012, dr) * 0.55, (0.72, 0.52, 0.52))
    P.smooth += step(0.0016, 0.0004, dr) * 0.30
    # lips: up to the sixth ring of the base mesh around the mouth
    lip = P.c.at(base_lip)
    w = 0.12 * B.fractal(p, 0.0030, 2, 310)
    lips = step(6.35, 5.35, lip + w) * step(-0.09, -0.10, y)
    rim_l = bell(lip - 6.5, 0.55)
    P.h += 0.00012 * rim_l * front
    ang = x / 0.00118 + 1.3 * B.noise(p, 0.004, 320) + (z - 1.572) * 60 * np.sign(x) * ax / 0.02
    crease = np.abs(np.sin(ang * np.pi / 2)) ** 5
    P.h -= 0.00013 * lips * crease * (0.5 + 0.5 * B.noise(p, 0.0025, 330)) * step(6.2, 4.5, lip)
    P.h += 0.00004 * lips * B.fractal(p, 0.0011, 2, 331)
    P.tint(lips * 0.92, (0.845, 0.545, 0.565))
    P.tint(lips * step(3.0, 0.5, lip) * 0.6, (0.72, 0.55, 0.55))
    P.smooth = P.smooth * (1 - lips) + lips * (0.53 + 0.06 * B.noise(p, 0.003, 340))
    P.smooth += 0.07 * nose + 0.05 * brow - 0.05 * cheek
    # neck lines
    for z0, dp in ((1.500, 0.00007), (1.472, 0.00009)):
        c = bell(z - z0 - 5.0 * x ** 2 - 0.002 * B.noise(p, 0.02, 350), 0.0022) * step(0.0, 0.5, -n[:, 1])
        P.h -= dp * c
        P.tint(c * 0.10, (0.94, 0.82, 0.80))
    P.tint(step(1.54, 1.49, z) * 0.35, (0.96, 0.94, 0.93))
    # roots: the scalp takes the hair's colour, thinning out strand by strand towards the hairline
    g = scalp.inside(p)
    az, el, _ = scalp.angles(p)
    g = g + 2.6 * B.fractal(p, 0.013, 3, 360) + 1.4 * B.noise(p * [1, 1, 0.35], 0.0016, 361)
    root = step(-0.6, 5.5, g) * (1 - ear)
    P.blend(root * 0.94, HAIR * 1.25)
    P.smooth -= 0.32 * root
    return dict(eye=eye, tip=tip)


def draw_brows(P, name="head"):
    """Eyebrows as single strokes, each a tapered hair lying on the skin."""
    import cv2
    c = P.c
    size = c.size
    rng = np.random.default_rng(4)
    front = (P.n[:, 1] < -0.2) & (P.p[:, 2] > 1.64) & (P.p[:, 2] < 1.685)
    tree = cKDTree(P.p[front][:, [0, 2]])
    px = np.argwhere(c.on)[front]
    SS = 4
    k0 = px.min(0) - 20
    k1 = px.max(0) + 20
    im = np.zeros(((k1 - k0)[0] * SS, (k1 - k0)[1] * SS), np.uint8)
    path = np.array([(0.0110, 1.6545), (0.0200, 1.6582), (0.0310, 1.6612), (0.0420, 1.6600), (0.0525, 1.6545)])
    from scipy.interpolate import CubicSpline
    s = np.r_[0, np.cumsum(np.linalg.norm(np.diff(path, axis=0), axis=1))]
    f = CubicSpline(s / s[-1], path)
    for side in (1, -1):
        for _ in range(400):
            t = rng.beta(1.05, 1.15)
            half = np.interp(t, [0, 0.12, 0.5, 0.8, 1], [0.0026, 0.0036, 0.0031, 0.0020, 0.0008])
            o = rng.uniform(-1, 1)
            a = f(t)
            d = f(t, 1)
            d = d / np.linalg.norm(d)
            nr = np.array([-d[1], d[0]])
            start = a + nr * half * o
            # hairs rise at the inner end and lie along the brow further out; upper ones sweep down, lower ones up
            lean = np.interp(t, [0, 0.15, 0.4, 1], [1.15, 0.80, 0.35, 0.05]) - 0.30 * o * step(0.2, 0.5, t) + rng.normal(0, 0.12)
            v = d * np.cos(lean) + nr * np.sin(lean)
            L = rng.uniform(0.0045, 0.0085) * np.interp(t, [0, 0.2, 1], [0.7, 1, 0.75])
            u = np.linspace(0, 1, 7)[:, None]
            q = start + v * u * L + (d - v) * 0.35 * u ** 2 * L
            q = q * [side, 1]
            _, i = tree.query(q)
            pts = ((px[i] - k0)[:, ::-1] + 0.5) * SS
            pts = np.stack([np.convolve(np.r_[pts[0, j], pts[:, j], pts[-1, j]], [0.25, 0.5, 0.25], "valid") for j in (0, 1)], 1)
            dark = rng.uniform(110, 225)
            for a_, b_, u_ in zip(pts[:-1], pts[1:], u[1:, 0]):
                cv2.line(im, tuple(int(e) for e in a_), tuple(int(e) for e in b_), int(dark * (1 - 0.75 * u_ ** 2)), max(1, int(round(2.3 * (1 - 0.6 * u_)))), cv2.LINE_AA)
    a = cv2.resize(im, None, fx=1 / SS, fy=1 / SS, interpolation=cv2.INTER_AREA).astype(float) / 255
    full = np.zeros((size, size))
    full[k0[0]:k1[0], k0[1]:k1[1]] = a
    val = full[c.on]
    soft = gaussian_filter(full, 3.0)[c.on]
    P.blend(np.clip(soft * 1.15, 0, 0.60), HAIR * 3.4)
    P.blend(np.clip(val * 1.7, 0, 0.85), HAIR * 1.7)
    P.h += 0.00012 * val
    P.smooth -= 0.10 * soft


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    rig, work, out = S.Rig(args[0]), args[1], args[2]
    which = args[3] if len(args) > 3 else "both"
    size = int(args[4]) if len(args) > 4 else 2048
    d = pickle.load(open(os.path.join(work, "skinparts.pkl"), "rb"))
    low = pickle.load(open(os.path.join(work, "skinlow.pkl"), "rb"))
    G.reset()
    for name in ("hand", "head"):
        if which not in (name, "both"):
            continue
        P = Paint(d[f"{name}_fine"], d[f"{name}_mid"], size)
        if name == "hand":
            paint_hand(P, rig)
        else:
            paint_head(P, d["head_fine"].extra["lip"], d["lids"])
            draw_brows(P)
        P.finish(G.tangents(low[name]), out, name)
        print(name, "painted at", size)


if __name__ == "__main__":
    main()
