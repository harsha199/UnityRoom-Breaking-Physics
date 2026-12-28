"""Stage 6: the eyeballs with their picture, and the eyelashes. Run: python eyes.py -- MPFB_DATA BODY.npz WORKDIR TEXDIR"""
import os
import pickle
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402,F401
import numpy as np  # noqa: E402

import bake as B  # noqa: E402
import hair  # noqa: E402
import meshes as G  # noqa: E402
import mhbase  # noqa: E402
import skeleton as S  # noqa: E402

IRIS = 0.00595          # radius, metres
PUPIL = 0.0021
SPAN = 1.04             # the picture shows this many radii from the middle of the eye
step, bell = B.step, B.bell


def ball(centre, radius, segments=28):
    """The front of an eyeball with the clear dome over the iris."""
    ir = np.arcsin(IRIS / radius)
    rings = np.r_[0.42, 0.72, 0.92, 1.06, 1.25] * ir
    rings = np.r_[rings, np.linspace(rings[-1], np.radians(96), 7)[1:]]
    th = np.linspace(0, 2 * np.pi, segments, endpoint=False)
    dome = lambda a: 0.00085 * np.clip(1 - (a / (ir * 1.10)) ** 2, 0, 1)  # noqa: E731
    v = [[0, -(radius + dome(0.0)), 0]]
    for a in rings:
        r = radius + dome(a)
        v += [[r * np.sin(a) * np.cos(t), -r * np.cos(a), r * np.sin(a) * np.sin(t)] for t in th]
    v = np.array(v)
    t = [(0, 1 + (k + 1) % segments, 1 + k) for k in range(segments)]
    for i in range(len(rings) - 1):
        for k in range(segments):
            a, b = 1 + i * segments + k, 1 + i * segments + (k + 1) % segments
            c, d = a + segments, b + segments
            t += [(a, b, d), (a, d, c)]
    t = np.array(t)
    n = np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]])
    if np.einsum("ij,ij->i", n, v[t].mean(1)).sum() < 0:
        t = t[:, ::-1]
    # laid out by the angle from the middle, so the white is not squeezed at the sides
    a = np.arccos(np.clip(-v[:, 1] / np.linalg.norm(v, axis=1), -1, 1))
    w = np.maximum(np.hypot(v[:, 0], v[:, 2]), 1e-9)
    uv = np.stack([0.5 + 0.5 * a / np.radians(98) * v[:, 0] / w, 0.5 + 0.5 * a / np.radians(98) * v[:, 2] / w], 1)
    return G.M(v + centre, t, uv[t])


def picture(out, radius, size=512, seed=3):
    y, x = np.mgrid[0:size, 0:size]
    x = (x + 0.5) / size * 2 - 1
    y = 1 - (y + 0.5) / size * 2
    a = np.hypot(x, y) * np.radians(98)
    r = np.sin(np.minimum(a, np.pi / 2)) * radius               # metres from the middle, seen from the front
    th = np.arctan2(y, x)
    p = np.stack([np.cos(th), np.sin(th), np.zeros_like(th)], -1).reshape(-1, 3)
    # the white: not white. Warmer and redder to the corners, with fine vessels
    white = np.array([0.66, 0.60, 0.555]) * np.ones((size, size, 3))
    q = np.stack([x, y, np.zeros_like(x)], -1).reshape(-1, 3)
    red = step(0.0065, 0.0145, r) * (0.35 + 0.65 * np.abs(np.cos(th)) ** 2)
    white *= 1 - red[..., None] * np.array([0.10, 0.30, 0.33])
    ves = np.abs(B.fractal(q * [1, 2.6, 1] + 0.05 * np.stack([B.noise(q, 0.1, 5 + k) for k in range(3)], 1), 0.16, 4, 9)).reshape(size, size)
    ves = step(0.055, 0.0, ves) * step(0.0070, 0.0125, r) * np.abs(np.cos(th)) ** 1.5
    white *= 1 - ves[..., None] * np.array([0.06, 0.36, 0.38])
    white *= (1 + 0.05 * B.fractal(q, 0.12, 3, 20).reshape(size, size))[..., None]
    # the iris: brown-hazel, streaks running in to the pupil, a darker rim
    f = (r - PUPIL) / (IRIS - PUPIL)
    streak = B.fractal(np.c_[p[:, :2] * 9.0, (r.ravel() * 160)], 0.55, 4, 31).reshape(size, size)
    fine = B.noise(np.c_[p[:, :2] * 34.0, (r.ravel() * 220)], 0.9, 40).reshape(size, size)
    base = np.array([0.105, 0.052, 0.022])
    ring = np.array([0.215, 0.118, 0.045])                       # lighter around the pupil
    iris = base + (ring - base) * (bell(f - 0.24, 0.26))[..., None]
    iris = iris * (1 + 0.55 * streak + 0.28 * fine)[..., None].clip(0.25, 2.2)
    iris *= (1 - 0.78 * step(0.74, 1.02, f))[..., None]
    iris *= (0.45 + 0.55 * step(0.0, 0.10, f))[..., None]
    k = step(IRIS + 0.00035, IRIS - 0.00045, r)[..., None]
    col = white * (1 - k) + iris * k
    col = col * (1 - step(PUPIL + 0.00012, PUPIL - 0.00012, r)[..., None] * 0.985)
    # the upper lid and its lashes always shade the top of the eye
    lid = step(0.0010, 0.0085, np.sin(np.minimum(a, np.pi / 2)) * radius * np.sin(th))
    low = step(0.0040, 0.0095, -np.sin(np.minimum(a, np.pi / 2)) * radius * np.sin(th))
    side = step(0.0095, 0.0145, r)
    col *= ((1 - 0.62 * lid) * (1 - 0.30 * low) * (1 - 0.42 * side))[..., None]
    B.save(os.path.join(out, "eye_color.png"), B.srgb(col))


def lashes(loop, eye, s):
    """Two strips of lashes on the edge of the lids, using a column of the hair picture."""
    p = loop - eye
    inner, outer = loop[np.argmin(loop[:, 0] * s)], loop[np.argmax(loop[:, 0] * s)]
    i0, i1 = [int(np.where((loop == q).all(1))[0][0]) for q in (inner, outer)]
    n = len(loop)
    a = [loop[(i0 + k) % n] for k in range((i1 - i0) % n + 1)]
    b = [loop[(i1 + k) % n] for k in range((i0 - i1) % n + 1)][::-1]
    a, b = np.array(a), np.array(b)
    upper, lower = (a, b) if a[:, 2].mean() > b[:, 2].mean() else (b, a)
    out = []
    x0, x1 = hair.COLUMNS["lash"][0]
    for line, up, longest, start in ((upper, 1, 0.0098, 0.10), (lower, -1, 0.0050, 0.24)):
        d = np.r_[0, np.cumsum(np.linalg.norm(np.diff(line, axis=0), axis=1))]
        u = np.linspace(start * d[-1], d[-1] * 1.0, 15)
        q = np.stack([np.interp(u, d, line[:, k]) for k in range(3)], 1)
        f = np.linspace(0, 1, 15)
        ln = longest * np.interp(f, [0, 0.25, 0.7, 1], [0.45, 0.80, 1.0, 0.72])
        outw = q - eye
        outw /= np.linalg.norm(outw, axis=1, keepdims=True)
        fan = np.stack([s * np.interp(f, [0, 0.35, 1], [-0.30, 0.05, 0.75]), np.zeros(15), np.zeros(15)], 1)
        d0 = outw * 1.0 + fan + np.array([0, 0, -0.10 if up > 0 else -0.35])
        d0 /= np.linalg.norm(d0, axis=1, keepdims=True)
        rows = [q + outw * 0.0002]
        c = 4
        for k in range(1, c + 1):
            w = k / c
            dirn = d0 + np.array([0, 0, 1.0]) * (up * (0.95 if up > 0 else 0.55) * w ** 1.3)
            dirn /= np.linalg.norm(dirn, axis=1, keepdims=True)
            rows.append(rows[-1] + dirn * (ln / c)[:, None])
        v = np.concatenate(rows)
        t, uv = [], []
        ys = (0.01 + 0.98 * f) if up > 0 else (0.02 + 0.55 * f)
        for i in range(c):
            for j in range(14):
                k = i * 15 + j
                xa, xb = x0 + (x1 - x0) * i / c, x0 + (x1 - x0) * (i + 1) / c
                t += [(k, k + 1, k + 16), (k, k + 16, k + 15)]
                uv += [[(xa, ys[j]), (xa, ys[j + 1]), (xb, ys[j + 1])], [(xa, ys[j]), (xb, ys[j + 1]), (xb, ys[j])]]
        m = G.M(v, np.array(t), np.array(uv))
        nn = np.repeat((outw * 0.8 + [0, 0, 0.5 * up]), 1, 0)
        nn = np.tile(nn, (c + 1, 1))
        nn /= np.linalg.norm(nn, axis=1, keepdims=True)
        m.extra = {"nx": nn[:, 0], "ny": nn[:, 1], "nz": nn[:, 2], "along": np.repeat(np.linspace(0, 1, c + 1), 15), "card": np.zeros(len(v)), "rank": np.ones(len(v)), "lock": np.full(len(v), 3.0)}
        out.append(m)
    del p
    return G.join(out)


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    base, rig, work, tex = mhbase.Base(args[0]), S.Rig(args[1]), args[2], args[3]
    lids = pickle.load(open(os.path.join(work, "skinparts.pkl"), "rb"))["lids"]
    balls, lash = [], []
    for side, s in (("L", 1.0), ("R", -1.0)):
        ids = np.unique(np.concatenate([f for f, g in zip(base.faces, base.fgroup) if g == f"helper-{side.lower()}-eye"]))
        q = rig.v[ids]
        c, r = (q.min(0) + q.max(0)) / 2, np.ptp(q[:, 0]) / 2
        d = np.linalg.norm(lids[side] - c, axis=1)
        r = min(r * 1.015, d.min() - 0.0011)                    # touching the inside edge of the lids
        print(side, "eye", c.round(4), "radius", round(r, 5), "lid distance", d.min().round(5), d.max().round(5))
        balls.append(ball(c, r))
        lash.append(lashes(lids[side], c, s))
    head = np.zeros(len(rig.names))
    head[rig.i["Head"]] = 1
    out = {}
    for k, m in (("eyes", G.join(balls)), ("lashes", G.join(lash))):
        m.w = np.tile(head, (len(m.v), 1))
        out[k] = m
        print(k, len(m.t), "triangles")
    picture(tex, r)
    pickle.dump(out, open(os.path.join(work, "eyes.pkl"), "wb"))


if __name__ == "__main__":
    main()
