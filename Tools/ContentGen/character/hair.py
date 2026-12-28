"""Stage 5: long loose hair as layered cards. Guide strands grow from the scalp, are combed back from a parting, tucked behind
the ears, and fall over the neck, collar and back under gravity, each lying on the layer below. Every guide becomes a strip.
Also draws the strand picture. Run: python hair.py -- BODY.npz WORKDIR TEXDIR"""
import os
import pickle
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402,F401
import numpy as np  # noqa: E402
from scipy.ndimage import gaussian_filter1d  # noqa: E402
from scipy.spatial import cKDTree  # noqa: E402

import bake as B  # noqa: E402
import clothes as C  # noqa: E402
import meshes as G  # noqa: E402
import scalp  # noqa: E402
import skeleton as S  # noqa: E402
from skin import occlusion  # noqa: E402

PART = 0.014            # the parting sits this far to her left
TIP = 1.150             # how low the longest hair reaches: below the shoulder blades
STEP = 0.006
step = B.step
# columns of the strand picture: (left, right) share of its width, how full
COLUMNS = {"base": [(0.000, 0.125), (0.125, 0.250)], "full": [(0.250, 0.375), (0.375, 0.500), (0.500, 0.625)],
           "loose": [(0.625, 0.7500), (0.750, 0.875)], "wisp": [(0.875, 0.9375)], "lash": [(0.9375, 1.0)]}


class Body:
    """What the hair lies on: the head without its ears, the neck, the collar and the shirt."""

    def __init__(self, work):
        d = pickle.load(open(os.path.join(work, "skinparts.pkl"), "rb"))
        h = d["head_mid"]
        c = h.v[h.t].mean(1)
        ear = (np.abs(c[:, 0]) > 0.0735) & (np.abs(c[:, 1] + 0.002) < 0.040) & (c[:, 2] > 1.575) & (c[:, 2] < 1.665)
        self.head = h
        self.ears = []
        for sx in (1, -1):
            e = h.v[np.unique(h.t[ear & (c[:, 0] * sx > 0)])]
            lo, hi = np.percentile(e, [4, 96], axis=0)
            self.ears.append(((lo + hi) / 2, (hi - lo) / 2 * [1.0, 1.05, 1.05]))
        sh, we = np.load(os.path.join(work, "worn.npz")), np.load(os.path.join(work, "wear.npz"))
        k = np.cumsum([0, len(h.v), len(sh["v"])])
        v = np.concatenate([h.v, sh["v"], we["collar_v"]])
        t = np.concatenate([h.t[~ear], sh["t"] + k[1], we["collar_t"][: len(we["collar_t"])] + k[2]])
        used = np.unique(t)
        r = -np.ones(len(v), int)
        r[used] = np.arange(len(used))
        self.f = C.Skin(v[used], r[t])

    def __call__(self, q):
        d, i = self.f.tree.query(q, k=10, workers=-1)
        n = self.f.n[i]
        w = 1 / np.maximum(d, 0.002)
        nn = (n * w[..., None]).sum(1)
        nn /= np.maximum(np.linalg.norm(nn, axis=1, keepdims=True), 1e-9)
        s = np.einsum("nkj,nkj->nk", q[:, None] - self.f.p[i], n)
        near = np.where((s * w).sum(1) >= 0, d[:, 0], -d[:, 0])
        for c, r in self.ears:
            k = (q - c) / r
            m = np.maximum(np.linalg.norm(k, axis=1), 1e-6)
            g = k / r
            g /= np.maximum(np.linalg.norm(g, axis=1, keepdims=True), 1e-9)
            e = (m - 1) * r.min()
            a = step(0.004, -0.004, e - near)[:, None]
            nn = nn * (1 - a) + g * a
            near = np.minimum(near, e)
        return near, nn / np.maximum(np.linalg.norm(nn, axis=1, keepdims=True), 1e-9)


def roots(body, count, rng):
    m = body.head
    c = m.v[m.t].mean(1)
    g = scalp.inside(c)
    az, el, _ = scalp.angles(c)
    ear = (np.abs(c[:, 0]) > 0.0735) & (np.abs(c[:, 1] + 0.002) < 0.040) & (c[:, 2] < 1.665)
    n = np.cross(m.v[m.t[:, 1]] - m.v[m.t[:, 0]], m.v[m.t[:, 2]] - m.v[m.t[:, 0]])
    a = np.linalg.norm(n, axis=1)
    dens = a * (g > -0.8) * ~ear
    dens *= 1 + 1.6 * step(120, 128, az) * step(158, 142, az) * (el < 5)
    dens *= 1 + 1.3 * step(9, 1, g) * (c[:, 1] < 0.0) + 3.0 * step(0.012, 0.005, np.abs(c[:, 0] - PART)) * (c[:, 1] < 0.075) * (c[:, 2] > 1.68)
    dens *= 1 + 1.2 * step(0.045, 0.020, np.abs(c[:, 0] - PART)) * step(0.03, 0.05, c[:, 1]) * step(1.66, 1.69, c[:, 2])
    pick = rng.choice(len(a), count * 14, p=dens / dens.sum())
    u = rng.random((len(pick), 2))
    u = np.where(u.sum(1, keepdims=True) > 1, 1 - u, u)
    t = m.t[pick]
    p = m.v[t[:, 0]] * (1 - u.sum(1, keepdims=True)) + m.v[t[:, 1]] * u[:, :1] + m.v[t[:, 2]] * u[:, 1:]
    nn = n[pick] / a[pick][:, None]
    # spread them evenly: keep points that are not too near one already kept
    r = 0.0125
    while True:
        tree = cKDTree(p)
        kept, dead = [], np.zeros(len(p), bool)
        loc = r / np.sqrt(1 + 1.3 * step(9, 1, scalp.inside(p)) * (p[:, 1] < 0) + 1.8 * step(0.013, 0.006, np.abs(p[:, 0] - PART)) * (p[:, 1] < 0.075) * (p[:, 2] > 1.68) + 0.9 * step(0.045, 0.020, np.abs(p[:, 0] - PART)) * step(0.03, 0.05, p[:, 1]) * step(1.66, 1.69, p[:, 2]))
        for i in range(len(p)):
            if not dead[i]:
                kept.append(i)
                dead[tree.query_ball_point(p[i], loc[i])] = True
        if len(kept) >= count or r < 0.003:
            break
        r *= 0.94
    kept = np.array(kept[:count] if len(kept) < count * 1.05 else rng.permutation(kept)[:count])
    return p[kept], nn[kept]


# beside the face: how far forward hair may hang at each height, so it frames the face, covers most of the ear and ends behind the shoulder
CURTAIN = ([1.40, 1.46, 1.51, 1.56, 1.62, 1.68, 1.73], [0.085, 0.062, 0.036, 0.010, -0.020, -0.048, -0.066])


def field(q, side, loose, rank):
    """Which way hair is combed at a point."""
    x, y, z = q.T
    ax = np.abs(x)
    top = step(1.672, 1.722, z) * step(0.078, 0.036, ax)
    behind = step(-0.025, 0.040, y)                  # towards the crown the parting ends and all goes back
    f_top = np.stack([side * (0.95 - 0.88 * behind), 0.42 + 0.60 * behind, -0.34 - 0.36 * behind], 1)
    curtain = np.interp(z, *CURTAIN)
    back = np.clip((curtain - y) / 0.022, 0, 1.25)
    f_side = np.stack([0 * x, back, -np.ones(len(x))], 1)
    f = f_top * top[:, None] + f_side * (1 - top)[:, None]
    low = step(1.585, 1.535, z)
    want = loose * (0.060 + 0.058 * step(1.56, 1.34, z)) + 0.010 * rank
    f[:, 0] += low * -np.sign(x) * np.clip((ax - want) / 0.040, 0, 0.9)
    f[:, 1] += low * np.clip((0.034 + 0.046 * step(1.53, 1.44, z) - y) / 0.030, 0, 1.4) * step(1.52, 1.46, z)
    return f / np.maximum(np.linalg.norm(f, axis=1, keepdims=True), 1e-9), low


def grow(body, p, n, rank, tip, rng, lift=1.0):
    """Marches every strand from its root to its tip. Returns [strands, steps, 3] and how many steps are real."""
    N = len(p)
    side = np.where(p[:, 0] > PART, 1.0, -1.0)
    loose = rng.uniform(0.35, 1.18, N)          # how far each strand stays out to the side
    d, _ = field(p, side, loose, rank)
    d = d - n * np.einsum("ij,ij->i", d, n)[:, None]
    d = d / np.maximum(np.linalg.norm(d, axis=1, keepdims=True), 1e-9) + 0.45 * n
    d /= np.linalg.norm(d, axis=1, keepdims=True)
    seam = step(0.020, 0.004, np.abs(p[:, 0] - PART)) * step(0.10, 0.06, p[:, 1]) * step(1.68, 1.70, p[:, 2])
    q = p + n * (0.0005 + 0.0010 * seam)[:, None]
    q[:, 0] -= side * 0.0110 * seam                 # the strip starts past the parting line: its first hairs begin unevenly
    path = [q.copy()]
    alive = np.ones(N, bool)
    length = np.zeros(N, int)
    front = step(0.02, -0.06, p[:, 1]) * (1 - seam)
    for k in range(150):
        f, low = field(q, side, loose, rank)
        keep = np.interp(k, [0, 3, 9], [0.80, 0.74, 0.68])
        d = d * keep + f * (1 - keep)
        s, nn = body(q)
        crown = step(1.655, 1.715, q[:, 2])          # flatter over the top of the head, so the parting is a line and not a ditch
        off = (0.0022 + 0.0165 * rank * lift * (1 - 0.52 * crown)) * (1 - low) + (0.0060 + 0.0270 * rank) * low
        off = off * np.interp(k, [0, 5], [0.15, 1.0]) + (0.0060 * front * np.interp(k, [1, 4, 9, 16], [0, 1, 0.6, 0]) * lift)
        out = np.einsum("ij,ij->i", d, nn)
        close = s < off + 0.004
        d = np.where((close & (out < 0))[:, None], d - nn * out[:, None], d)
        d = d - nn * (np.clip((s - off) / 0.010, 0, 0.9) * step(1.650, 1.705, q[:, 2]))[:, None]       # on top of the head it lies down again
        d /= np.maximum(np.linalg.norm(d, axis=1, keepdims=True), 1e-9)
        new = q + d * STEP
        s, nn = body(new)
        push = np.clip(off - s, 0, 0.0035)
        new = new + nn * push[:, None]
        q = np.where(alive[:, None], new, q)
        path.append(q.copy())
        length += alive
        alive &= q[:, 2] > tip
        if not alive.any():
            break
    return np.stack(path, 1), length


def resample(path, length, m, bunch=0.75):
    """m points per strand, a little closer together near the root."""
    out = np.zeros((len(path), m, 3))
    for i, (p, n) in enumerate(zip(path, length)):
        p = p[:n + 1]
        for k in range(3):
            p[:, k] = gaussian_filter1d(p[:, k], 2.0, mode="nearest")
        s = np.r_[0, np.cumsum(np.linalg.norm(np.diff(p, axis=0), axis=1))]
        u = np.linspace(0, 1, m) ** (1 / bunch) * s[-1]
        out[i] = np.stack([np.interp(u, s, p[:, k]) for k in range(3)], 1)
    return out


def where_it_bends(g, m):
    """m points per strand, closer together where it turns. Returns the points and how far along each one is (0..1)."""
    out, us = np.zeros((len(g), m, 3)), np.zeros((len(g), m))
    for i, p in enumerate(g):
        d = np.diff(p, axis=0)
        l = np.linalg.norm(d, axis=1)
        s = np.r_[0, np.cumsum(l)]
        t = d / np.maximum(l, 1e-9)[:, None]
        turn = np.r_[0, np.arccos(np.clip(np.einsum("ij,ij->i", t[1:], t[:-1]), -1, 1)), 0]
        turn = gaussian_filter1d(turn, 1.2, mode="nearest")
        rate = l / max(s[-1], 1e-9) + 1.35 * (turn[1:] + turn[:-1]) / 2
        c = np.r_[0, np.cumsum(rate)]
        x = np.interp(np.linspace(0, c[-1], m), c, s)
        out[i] = np.stack([np.interp(x, s, p[:, k]) for k in range(3)], 1)
        us[i] = x / max(s[-1], 1e-9)
    return out, us


def dress(g, rng, locks, body, amount=0.42, wave=0.0045):
    """Strands gather into locks towards their ends and wave a little together."""
    from scipy.cluster.vq import kmeans2
    n, m, _ = g.shape
    key = np.concatenate([g[:, int(m * 0.55)], g[:, int(m * 0.8)]], 1)
    _, lab = kmeans2(key, locks, seed=3, minit="++")
    u = np.linspace(0, 1, m)
    out = g.copy()
    for l in range(locks):
        i = np.where(lab == l)[0]
        if len(i) == 0:
            continue
        mid = g[i].mean(0)
        pull = (amount * rng.uniform(0.6, 1.25)) * step(0.25, 1.0, u)[None, :, None]
        out[i] = g[i] * (1 - pull) + mid[None] * pull * [1, 1, 0] + g[i] * pull * [0, 0, 1]
        ph, fr, a = rng.uniform(0, 6.28, 2), rng.uniform(1.6, 2.6), wave * rng.uniform(0.5, 1.5)
        w = a * step(0.18, 0.55, u)
        out[i, :, 0] += w * np.sin(fr * 2 * np.pi * u + ph[0])
        out[i, :, 1] += 0.45 * w * np.sin(fr * 2 * np.pi * u + ph[1])
    ph = rng.uniform(0, 6.28, (n, 1))
    out[..., 0] += 0.0016 * step(0.15, 0.6, u) * np.sin(2 * np.pi * rng.uniform(1.5, 3.5, (n, 1)) * u + ph)
    q = out.reshape(-1, 3)
    s, nn = body(q)
    q = q + nn * np.clip(0.0035 - s, 0, 0.01)[:, None] * (np.tile(u, n) > 0.06)[:, None]
    return q.reshape(n, m, 3), lab


def outward(body, q):
    """The smooth direction out of the whole head of hair."""
    c = np.stack([np.zeros(len(q)), np.interp(q[:, 2], [1.1, 1.45, 1.55, 1.66, 1.75], [-0.10, -0.05, -0.03, -0.022, -0.022]), np.minimum(q[:, 2], 1.655)], 1)
    r = q - c
    r[:, 2] *= step(1.60, 1.70, q[:, 2])
    r[:, 1] *= np.interp(q[:, 2], [1.35, 1.6], [2.1, 1.0])
    r /= np.maximum(np.linalg.norm(r, axis=1, keepdims=True), 1e-9)
    return r


def strips(g, along, width, column, rng, body, roll=16.0, shape=(0.60, 1.0, 1.0, 0.62)):
    """Strands to ribbons facing outwards."""
    n, m, _ = g.shape
    t = np.gradient(g, axis=1)
    t /= np.maximum(np.linalg.norm(t, axis=2, keepdims=True), 1e-9)
    o = outward(body, g.reshape(-1, 3)).reshape(n, m, 3)
    side = np.cross(t, o)
    side[:, 0] = side[:, 1]
    side /= np.maximum(np.linalg.norm(side, axis=2, keepdims=True), 1e-9)
    for k in range(1, m):                                           # no sudden flips along a strip
        side[:, k] *= np.where(np.einsum("ij,ij->i", side[:, k], side[:, k - 1]) < 0, -1, 1)[:, None]
    side = gaussian_filter1d(side, 0.8, axis=1, mode="nearest")
    side -= t * np.einsum("nmk,nmk->nm", side, t)[..., None]
    side /= np.maximum(np.linalg.norm(side, axis=2, keepdims=True), 1e-9)
    nr = np.cross(side, t)
    turn = 0.12 + 0.88 * step(0.18, 0.60, along)                      # flat on the head, freer further down
    a = np.radians(rng.normal(0, roll, (n, 1, 1)) * turn[..., None])
    side = side * np.cos(a) + nr * np.sin(a)
    w = np.interp(along, [0, 0.22, 0.7, 1], shape)[..., None] * width[:, None, None] / 2
    left, right = g - side * w, g + side * w
    v = np.stack([left, right], 2).reshape(-1, 3)
    t_, uv = [], []
    for i in range(n):
        x0, x1 = column[i]
        if rng.random() < 0.5:
            x0, x1 = x1, x0
        b = i * m * 2
        for k in range(m - 1):
            q = (b + 2 * k, b + 2 * k + 1, b + 2 * k + 3, b + 2 * k + 2)
            y0, y1 = 1 - along[i, k], 1 - along[i, k + 1]
            t_ += [(q[0], q[2], q[1]), (q[0], q[3], q[2])]
            uv += [[(x0, y0), (x1, y1), (x1, y0)], [(x0, y0), (x0, y1), (x1, y1)]]
    m_ = G.M(v, np.array(t_), np.array(uv))
    fn = np.cross(m_.v[m_.t[:, 1]] - m_.v[m_.t[:, 0]], m_.v[m_.t[:, 2]] - m_.v[m_.t[:, 0]])
    if np.einsum("ij,ij->i", fn, outward(body, m_.v[m_.t].mean(1))).sum() < 0:
        m_ = G.M(m_.v, m_.t[:, ::-1], m_.uv[:, ::-1])
    hull = outward(body, v)
    card = np.repeat(np.cross(side, t).reshape(-1, 3), 2, 0)
    card *= np.sign(np.einsum("ij,ij->i", card, hull))[:, None]
    far = step(0.12, 0.50, np.repeat(along.reshape(-1), 2))[:, None]
    nrm = (0.92 - 0.12 * far) * hull + (0.08 + 0.12 * far) * card
    # the two edges of a strip lean apart, so each lock reads as round
    lean = np.stack([-side, side], 2).reshape(-1, 3) * 0.28
    nrm = nrm + lean * (0.35 + 0.65 * far)
    m_.extra["nx"], m_.extra["ny"], m_.extra["nz"] = (nrm / np.linalg.norm(nrm, axis=1, keepdims=True)).T
    m_.extra["along"] = np.repeat(along.reshape(-1), 2)
    m_.extra["card"] = np.repeat(np.arange(n), m * 2).astype(float)
    return m_


def weigh(m, rig):
    """Phase 1: the hair hangs from the head and rests on the back. (Its own bones come with the movement.)"""
    w = np.zeros((len(m.v), len(rig.names)))
    h = step(1.44, 1.53, m.v[:, 2])
    w[:, rig.i["Head"]] = h
    w[:, rig.i["UpperChest"]] = 1 - h
    m.w = w
    return m


def build(body, rig, seed=7):
    rng = np.random.default_rng(seed)
    sets = {}
    p, n = roots(body, 424, rng)
    _, el, _ = scalp.angles(p)
    part = np.abs(p[:, 0] - PART) / 0.08
    rank = np.clip(step(-48, 78, el) * 0.9 - 0.10 * np.clip(part, 0, 1) + 0.03 + rng.normal(0, 1, len(p)) * np.where(p[:, 1] > -0.02, 0.018, 0.05), 0.0, 1.0)
    tip = TIP + 0.020 + rng.gamma(1.5, 0.020, len(p)) + 0.034 * step(0.030, 0.100, np.abs(p[:, 0])) + 0.040 * rank * rng.random(len(p))
    path, L = grow(body, p, n, rank, tip, rng)
    g0 = resample(path, L, 40, 1.0)
    g, lab = dress(g0, rng, 46, body)
    # which picture: full ones underneath and at the roots, looser ones on top
    kind = np.where(rank < 0.35, "base", np.where(rng.random(len(p)) < 0.68, "full", "loose"))
    col = [COLUMNS[k][rng.integers(len(COLUMNS[k]))] for k in kind]
    width = np.where(kind == "base", 0.034, np.where(kind == "full", 0.028, 0.025)) * rng.uniform(0.85, 1.2, len(p))
    width *= 1 - 0.35 * step(6, 0, scalp.inside(p)) * (p[:, 1] < 0)
    sets["main"] = (g, width, col, rank)
    # single fine wisps standing off the outline and at the hairline
    k = 60
    pw, nw = roots(body, k, rng)
    rk = np.clip(step(-48, 78, scalp.angles(pw)[1]) + rng.uniform(0.0, 0.18, k), 0, 1.15)
    pathw, Lw = grow(body, pw, nw, rk, TIP + rng.uniform(0.0, 0.30, k), rng, lift=1.12)
    gw = gaussian_filter1d(resample(pathw, Lw, 40, 1.0), 1.6, axis=1, mode="nearest")
    gw[..., :2] += (rng.normal(0, 0.006, (k, 1, 2)) * np.linspace(0, 1, 40)[None, :, None] ** 1.5)
    sets["wisp"] = (gw, np.full(k, 0.0125), [COLUMNS["wisp"][0]] * k, rk)
    # short new hairs along the edge of the forehead and temples: they make the hairline uneven and soft
    a = rng.uniform(-66, 66, 84)
    a = np.where(np.abs(a - 6) < 20, a + np.where(a > 6, 20, -20), a)            # none across the parting
    e = np.array(scalp.EDGE, float)
    el = np.interp(np.abs(a), e[:, 0], e[:, 1]) + rng.uniform(-1.6, 4.0, len(a))
    dirn = np.stack([np.sin(np.radians(a)) * np.cos(np.radians(el)), -np.cos(np.radians(a)) * np.cos(np.radians(el)), np.sin(np.radians(el))], 1)
    q = scalp.CENTRE + dirn * 0.10
    s, nn = body(q)
    for _ in range(6):
        q = q - nn * s[:, None]
        s, nn = body(q)
    ln = rng.uniform(0.022, 0.060, len(a))
    d = np.stack([np.sign(a - 6) * (0.75 + 0.25 * np.abs(a) / 60), np.full(len(a), 0.75), np.where(np.abs(a) > 45, -0.05, 0.42)], 1) + rng.normal(0, 0.16, (len(a), 3))
    d -= nn * np.einsum("ij,ij->i", d, nn)[:, None]
    d /= np.linalg.norm(d, axis=1, keepdims=True)
    u = np.linspace(0, 1, 5)
    gb = q[:, None] + d[:, None] * (ln[:, None] * u)[..., None]
    f = gb.reshape(-1, 3)
    s, nn = body(f)
    f = f + nn * (0.0006 + 0.0032 * np.tile(np.sin(u * np.pi * 0.8), len(a)) - s)[:, None]
    gb = f.reshape(gb.shape)
    sets["baby"] = (gb, rng.uniform(0.006, 0.010, len(a)), [COLUMNS["wisp"][0]] * len(a), np.full(len(a), 0.3))
    return sets


def openness(m):
    """How much light reaches each strip past the ones lying over it: 1 on the outside, evened out along the strip."""
    ao, _ = occlusion(m, rays=40, reach=0.030)
    out = np.zeros(len(ao))
    for c in np.unique(m.extra["card"]):
        i = np.where(m.extra["card"] == c)[0]                       # left and right points take turns
        a = ao[i].reshape(-1, 2).mean(1)
        out[i] = np.repeat(gaussian_filter1d(a, 1.0, mode="nearest"), 2)
    # neighbouring strips at the same height over the head get much the same light, or the crown looks tiled
    near = np.minimum(cKDTree(m.v).query(m.v, k=48, distance_upper_bound=0.016)[1], len(out))
    al = np.r_[out, 0.0][near]
    like = np.exp(-((al - out[:, None]) / 0.30) ** 2) * (near < len(out))
    even = (al * like).sum(1) / like.sum(1)
    crown = step(1.60, 1.68, m.v[:, 2])
    out = out * (1 - 0.85 * crown) + even * 0.85 * crown
    lo, hi = np.percentile(out[m.extra["lock"] == 0], [4, 88])
    root = 0.10 + 0.90 * step(0.02, 0.20, m.extra["along"])          # dark roots: at the parting they face the lamps
    return (0.12 + 0.88 * np.clip((out - lo) / (hi - lo), 0, 1)) * root


def assemble(sets, body, rig, share=1.0, points=15, widen=1.0, seed=11):
    """One level of detail: a share of the strips (always the same first ones), with 'points' along each."""
    rng = np.random.default_rng(seed)
    out = []
    for name, (g, w, col, rank) in sets.items():
        n = len(g)
        order = np.random.default_rng(5).permutation(n)
        k = max(4, int(round(n * (share if name == "main" else share ** 1.6))))
        i = np.sort(order[:k])
        m = points if name == "main" else {"wisp": max(5, points - 5), "baby": 4 if points > 10 else 3}[name]
        gg, u1 = where_it_bends(g[i], m)
        s = strips(gg, u1, w[i] * (widen if name == "main" else 1.0), [col[a] for a in i], rng, body, roll={"main": 15, "wisp": 50, "baby": 25}[name],
                   shape={"main": (0.66, 1.0, 1.0, 0.60), "wisp": (0.5, 1, 1, 0.5), "baby": (0.15, 0.7, 1, 0.5)}[name])
        s.extra["rank"] = np.repeat(rank[i], m * 2)
        s.extra["lock"] = s.extra["card"] * 0 + {"main": 0, "wisp": 1, "baby": 2}[name]
        out.append(s)
    k = 0
    for s in out:
        s.extra["card"] += k
        k = s.extra["card"].max() + 1
    m = G.join(out)
    m.extra["open"] = openness(m)
    # outermost strips first: the ones behind them are then skipped by the depth test
    key = -(m.extra["rank"] + 2.0 * (m.extra["lock"] > 0))[m.t[:, 0]]
    o = np.argsort(key, kind="stable")
    m = G.M(m.v, m.t[o], m.uv[o], extra=m.extra)
    return weigh(m, rig)


# ---- the strand picture ----

def draw(out, w=1024, h=2048, seed=2):
    import cv2
    rng = np.random.default_rng(seed)
    SS = 3
    W, H = w * SS, h * SS
    depth = np.zeros((H, W), np.float32)
    ident = np.zeros((H, W), np.float32)
    alpha = np.zeros((H, W), np.float32)

    def strand(x0, x1, path_x, y, thick, z, idv):
        """One hair: thin, tapering, drawn over the ones behind it."""
        nonlocal depth
        pts = np.stack([path_x, y], 1)
        lay = np.zeros((H, x1 - x0), np.uint8)
        n = len(pts)
        for k in range(0, n - 1):
            t = thick * (1 - 0.78 * (k / (n - 1)) ** 2.2)
            cv2.line(lay, (int(pts[k, 0] * 16), int(pts[k, 1] * 16)), (int(pts[k + 1, 0] * 16), int(pts[k + 1, 1] * 16)), 255, max(1, int(round(t))), cv2.LINE_AA, 4)
        m = lay > 100
        depth[:, x0:x1][m] = z
        ident[:, x0:x1][m] = idv
        alpha[:, x0:x1] = np.maximum(alpha[:, x0:x1], lay / 255.0)

    plan = [("base", 230, 0.96, 0.30), ("full", 170, 0.88, 0.45), ("loose", 88, 0.80, 0.65), ("wisp", 9, 0.7, 0.8)]
    for kind, count, fill, wander in plan:
        for c0, c1 in COLUMNS[kind]:
            x0, x1 = int(c0 * W), int(c1 * W)
            wd = x1 - x0
            # strands gather in a few smaller bundles, so the end of a strip breaks up into points
            bundles = {"base": 7, "full": 6, "loose": 5, "wisp": 3}[kind]
            bx = (np.arange(bundles) + 0.5 + rng.uniform(-0.25, 0.25, bundles)) / bundles
            bend = rng.uniform(0.80, 1.0, bundles)
            zs = np.linspace(0.15, 1.0, count)
            for k in range(count):
                b = rng.integers(bundles)
                e = 0.055 if kind != "wisp" else 0.12
                r = rng.uniform(e, 1 - e)
                y = np.linspace(0, 1, 40)
                end = bend[b] * rng.uniform(0.86, 1.0) if rng.random() < 0.85 else rng.uniform(0.45, 0.9)
                start = rng.uniform(0, 0.030) if kind != "loose" or rng.random() < 0.6 else rng.uniform(0, 0.25)   # uneven roots
                y = start + (end - start) * y
                pull = {"base": 0.35, "full": 0.60, "loose": 0.62, "wisp": 0.35}[kind] * step(0.30, 1.0, y)
                x = r * (1 - pull) + bx[b] * pull
                x = x + wander * 0.030 * np.sin(2 * np.pi * (rng.uniform(0.5, 1.6) * y + rng.random())) + wander * 0.012 * np.sin(2 * np.pi * (rng.uniform(2, 5) * y + rng.random()))
                x = np.clip(x, 0.02, 0.98)
                strand(x0, x1, x * wd, y * H * 0.995, SS * rng.uniform(0.95, 1.65), zs[k], rng.random())
    # eyelashes: single dark curved hairs, thick at the lid
    c0, c1 = COLUMNS["lash"][0]
    x0, x1 = int(c0 * W), int(c1 * W)
    for k in range(150):
        yy = (k + rng.uniform(-0.4, 0.4)) / 150 * H * 0.98 + H * 0.01
        ln = (x1 - x0) * rng.uniform(0.62, 0.93)
        u = np.linspace(0, 1, 9)
        sw = rng.normal(0, 14) * SS
        px, py = 2 + ln * u, yy + sw * u ** 1.7
        lay = np.zeros((H, x1 - x0), np.uint8)
        for j in range(8):
            cv2.line(lay, (int(px[j] * 16), int(py[j] * 16)), (int(px[j + 1] * 16), int(py[j + 1] * 16)), 255, max(1, int(round(SS * 3.4 * (1 - 0.85 * u[j])))), cv2.LINE_AA, 4)
        alpha[:, x0:x1] = np.maximum(alpha[:, x0:x1], lay / 255.0)
        ident[:, x0:x1][lay > 100] = 0.5
        depth[:, x0:x1][lay > 100] = 0.5
    small = lambda a: cv2.resize(a, (w, h), interpolation=cv2.INTER_AREA)  # noqa: E731
    a = small(alpha)
    dsum, isum = small(depth * (alpha > 0.4)), small(ident * (alpha > 0.4))
    cov = np.maximum(small((alpha > 0.4).astype(np.float32)), 1e-3)
    d, i = dsum / cov, isum / cov
    # empty texels take the nearest strand's values, so edges don't darken
    from scipy.ndimage import distance_transform_edt
    ix = distance_transform_edt(a < 0.25, return_distances=False, return_indices=True)
    d, i = d[ix[0], ix[1]], i[ix[0], ix[1]]
    y = np.linspace(0, 1, h)[:, None]
    base = np.array([0.060, 0.031, 0.0175])                 # dark brown, linear
    tip = np.array([0.110, 0.058, 0.031])
    col = base + (tip - base) * step(0.25, 1.0, y)[..., None]
    shade = (0.34 + 0.66 * d ** 0.9) * (0.62 + 0.80 * i ** 1.3)
    warm = np.stack([1 + 0.16 * (i - 0.5), np.ones_like(i), 1 - 0.18 * (i - 0.5)], -1)
    col = col * shade[..., None] * warm * 1.12
    lash = np.zeros((h, w), bool)
    lash[:, int(c0 * w):] = True
    col[lash] = [0.010, 0.007, 0.006]
    B.save(os.path.join(out, "hair_color.png"), B.srgb(col), a)
    B.save(os.path.join(out, "hair_data.png"), np.stack([i, d, np.zeros_like(i)], -1)[::2, ::2])
    for kind, cs in COLUMNS.items():
        print(" ", kind, "covers", [round(float((a[:, int(p * w):int(q * w)] > 0.4).mean()), 2) for p, q in cs])


LEVELS = {0: dict(share=1.0, points=15, widen=1.06), 1: dict(share=0.62, points=10, widen=1.28), 2: dict(share=0.36, points=8, widen=1.62)}


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    rig, work, tex = S.Rig(args[0]), args[1], args[2]
    draw(tex)
    body = Body(work)
    sets = build(body, rig)
    out = {}
    for k, o in LEVELS.items():
        out[k] = assemble(sets, body, rig, **o)
        print("hair level", k, len(out[k].t), "triangles", int(out[k].extra["card"].max() + 1), "strips")
    pickle.dump(out, open(os.path.join(work, "hair.pkl"), "wb"))


if __name__ == "__main__":
    main()
