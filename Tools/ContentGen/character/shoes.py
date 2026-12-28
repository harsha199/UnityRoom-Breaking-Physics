"""A plain lace-up leather sneaker, drawn from its outline (no scan, no brand). One shoe, built for the left foot, mirrored for
the right. The shoe's own frame: x towards the inside of the foot, y from heel to toe, z up from the floor."""
import numpy as np
from scipy.interpolate import CubicSpline
from scipy.ndimage import gaussian_filter1d

import skeleton as S

SOLE = 0.024            # the bare foot stands this far above the floor in the shoes
# the outline of the sole from above, in thousandths of the shoe's length: starts at the back of the heel, inside first
OUTLINE = [(0, 0), (66, 14), (108, 72), (120, 160), (118, 300), (116, 420), (134, 540), (166, 655), (180, 745), (168, 840), (128, 922),
           (64, 978), (-6, 1000), (-76, 980), (-134, 918), (-172, 820), (-186, 700), (-176, 580), (-150, 450), (-134, 320), (-128, 180), (-112, 74), (-66, 14)]
# the top edge the foot goes into: (x, y, height in metres) on the same turn
TOPLINE = [(0, 30, .083), (50, 52, .080), (80, 110, .072), (88, 190, .063), (86, 270, .062), (80, 340, .068), (64, 392, .078), (34, 415, .0865), (0, 420, .0885),
           (-34, 415, .0865), (-66, 392, .077), (-86, 340, .065), (-94, 270, .057), (-96, 190, .058), (-88, 110, .068), (-54, 52, .078)]


def step(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def closed(points, n):
    p = np.array(points, float)
    q = np.concatenate([p, p[:1]])
    s = np.r_[0, np.cumsum(np.linalg.norm(np.diff(q[:, :2], axis=0), axis=1))]
    c = CubicSpline(s, q, bc_type="periodic")
    fine = c(np.linspace(0, s[-1], 2000))
    t = np.r_[0, np.cumsum(np.linalg.norm(np.diff(fine[:, :2], axis=0), axis=1))]
    u = np.linspace(0, t[-1], n, endpoint=False)
    return np.stack([np.interp(u, t, fine[:, k]) for k in range(p.shape[1])], 1)


def bezier(p, t):
    a, b, c, d = p
    t = t[:, None, None]
    return a * (1 - t) ** 3 + 3 * b * t * (1 - t) ** 2 + 3 * c * t ** 2 * (1 - t) + d * t ** 3


def frame(rig, side):
    """Where the shoe sits: its frame as a 4x4 matrix on the body, and its length."""
    i = [rig.i[f"{n}_{side}"] for n in ("Foot", "Toes", "LowerLeg")]
    v, w = rig.v[:13380], rig.w[:13380]
    pts = v[(w[:, i].sum(1) > 0.5) & (v[:, 2] < 0.10)]
    a, b = rig.head[f"Foot_{side}"], rig.tail[f"Toes_{side}"]
    fwd = S.unit(np.array([b[0] - a[0], b[1] - a[1], 0]))
    inside = np.array([fwd[1], -fwd[0], 0]) * (1.0 if side == "L" else -1.0)
    y = pts @ fwd
    lo, hi = y.min() - 0.007, y.max() + 0.011
    ball = pts[(y > lo + 0.6 * (hi - lo)) & (y < lo + 0.8 * (hi - lo)) & (pts[:, 2] < 0.05)] @ inside
    x = (ball.min() + ball.max()) / 2 + 0.006
    m = np.eye(4)
    m[:3, 0], m[:3, 1], m[:3, 2], m[:3, 3] = inside, fwd, [0, 0, 1], inside * x + fwd * lo
    m[2, 3] = -SOLE
    return m, hi - lo


def spring(y, length):
    return 0.011 * step(0.70, 1.02, y / length) ** 1.4 + 0.002 * step(0.12, 0.0, y / length)


def rings(length, n=48, rows=12):
    """(upper rows, sole rows): each a list of closed rings [n, 3] in the shoe's frame."""
    out = closed(OUTLINE, n) * length / 1000
    # the opening's points sit opposite the outline's, matched by the direction seen from the middle of the opening
    top = closed([(x, y, z * 1000 / length) for x, y, z in TOPLINE], 800) * [length / 1000, length / 1000, length / 1000]
    c = np.array([0, 0.235 * length])
    share = np.r_[0, np.cumsum(np.linalg.norm(np.diff(np.r_[top, top[:1]][:, :2], axis=0), axis=1))]
    share = share[:-1] / share[-1]
    ang_t = np.unwrap(np.arctan2(top[:, 0], c[1] - top[:, 1]))
    ang_o = np.unwrap(np.arctan2(out[:, 0], c[1] - out[:, 1]))
    even = np.arange(n) / n
    by_angle = np.interp(ang_o, np.r_[ang_t, ang_t[0] + 2 * np.pi], np.r_[share, 1.0])
    s = 0.62 * by_angle + 0.38 * even
    s = np.maximum.accumulate(s)
    end = np.stack([np.interp(s, np.r_[share, 1.0], np.r_[top[:, k], top[0, k]]) for k in range(3)], 1)
    mid = np.array([0.0, 0.5 * length])
    t = np.roll(out, -1, 0) - np.roll(out, 1, 0)
    nrm = np.stack([t[:, 1], -t[:, 0]], 1)
    nrm /= np.linalg.norm(nrm, axis=1, keepdims=True)
    nrm *= np.sign(((out - mid) * nrm).sum(1).mean())
    y = out[:, 1] / length
    seat = 0.0255 - 0.003 * step(0.35, 0.6, y) + spring(out[:, 1], length)
    p0 = np.c_[out - nrm * 0.0055, seat - 0.004]
    front = step(0.50, 0.92, y)
    side = step(0.30, 0.62, y) * (1 - step(0.80, 0.98, y))
    rise = 0.034 + 0.002 * front + 0.006 * side
    p1 = p0 + np.c_[nrm * (0.0045 + 0.004 * front + 0.003 * side)[:, None], rise]
    # near the opening the leather comes down from the instep: along y in front, steeply at the sides and the heel
    toward = p0[:, :2] - end[:, :2]
    d = np.linalg.norm(toward, axis=1, keepdims=True)
    toward /= np.maximum(d, 1e-6)
    reach = np.clip(d[:, 0] * 0.42, 0.004, 0.060)
    drop = 0.022 * (1 - front) + 0.020 * front
    p2 = end + np.c_[toward * reach[:, None], -drop]
    p2[:, 2] = np.maximum(p2[:, 2], p1[:, 2] - 0.006)
    upper = list(bezier((p0, p1, p2, end), np.linspace(0, 1, rows)))
    # a padded edge, turned in, and the dark inside of the shoe
    ce = np.r_[end[:, :2].mean(0), 0]
    inw = ce - end
    inw[:, 2] = 0
    inw /= np.linalg.norm(inw, axis=1, keepdims=True)
    upper += [end + inw * 0.0022 + [0, 0, 0.0012], end + inw * 0.0050 - [0, 0, 0.0012], end + inw * 0.0062 - [0, 0, 0.016], end + (ce - end) * [0.55, 0.55, 0] - [0, 0, 0.020]]
    o3 = np.c_[out, np.zeros(n)]
    n3 = np.c_[nrm, np.zeros(n)]
    sp = np.c_[np.zeros((n, 2)), spring(out[:, 1], length)]
    top_z = np.c_[np.zeros((n, 2)), seat]
    sole = [o3 * [0.5, 0.96, 1] + [0, 0.02 * length, 0] + sp, o3 - n3 * 0.0040 + sp, o3 - n3 * 0.0012 + sp + [0, 0, 0.0006], o3 + sp + [0, 0, 0.0030], o3 + n3 * 0.0002 + top_z * 0.55 + sp * 0.45,
            o3 - n3 * 0.0002 + top_z - [0, 0, 0.0012], o3 - n3 * 0.0012 + top_z, o3 - n3 * 0.0038 + top_z + [0, 0, 0.0002], o3 - n3 * 0.0065 + top_z - [0, 0, 0.0035]]
    return upper, sole


def sheet(rows, flip):
    """Rings to a mesh cut open at the heel, with (around, along) lengths as the texture position."""
    n, m = len(rows[0]), len(rows)
    ring = np.stack([np.r_[r, r[:1]] for r in rows])
    t = []
    for i in range(m - 1):
        for j in range(n):
            a, b, c, d = i * (n + 1) + j, i * (n + 1) + j + 1, (i + 1) * (n + 1) + j + 1, (i + 1) * (n + 1) + j
            t += [(a, b, c), (a, c, d)] if not flip else [(a, c, b), (a, d, c)]
    along = np.concatenate([np.zeros((1, n + 1)), np.cumsum(np.linalg.norm(np.diff(ring, axis=0), axis=2), axis=0)])
    around = np.linspace(0, np.linalg.norm(np.diff(ring[0], axis=0), axis=1).sum(), n + 1)
    uv = np.stack([np.tile(around, m), along.ravel()], 1)
    return ring.reshape(-1, 3), np.array(t), uv


def fan(ring_start, n, centre, flip):
    return np.array([(ring_start + j, ring_start + j + 1, centre) if not flip else (ring_start + j + 1, ring_start + j, centre) for j in range(n)])


def outward(v, t):
    a, b, c = (v[t[:, k]] - v.mean(0) for k in range(3))
    return np.einsum("ij,ij->i", a, np.cross(b, c)).sum() > 0


def build(length, n=48, rows=12):
    """The shoe's parts in its own frame: {part: (points, triangles, texture lengths)}."""
    up, so = rings(length, n, rows)
    parts = {}
    for name, r in (("upper", up), ("sole", so)):
        v, t, uv = sheet(r, False)
        end = len(v) - (n + 1) if name == "upper" else 0
        centre = r[-1].mean(0) if name == "upper" else r[0].mean(0)
        v = np.r_[v, [centre]]
        uv = np.r_[uv, [[uv[:, 0].max() / 2, uv[end:end + n + 1, 1].mean() + (0.02 if name == "upper" else -0.02)]]]
        f = fan(end, n, len(v) - 1, name == "sole")
        t = np.r_[t, f]
        if not outward(v, t):
            t = t[:, ::-1]
        parts[name] = (v, t, uv)
    parts["lace"] = laces(up, length, n, rows)
    return parts


def laces(upper, length, n, rows):
    """Flat laces between two rows of eyelets, on the instep in front of the opening."""
    pts = np.concatenate(upper[:rows])
    from scipy.interpolate import LinearNDInterpolator
    top = pts[pts[:, 2] > 0.030]
    high = LinearNDInterpolator(top[:, :2], top[:, 2])
    vs, ts, uvs, k = [], [], [], 0
    m = 9
    for row in range(5):
        y0 = length * (0.452 + 0.047 * row)
        half = 0.0165 + 0.0012 * row
        for way in ((1,) if row in (0, 4) else (1,)):
            xs = np.linspace(-half, half, m)
            ys = y0 + 0.0022 * way * xs / half * (1 if row % 2 else -1)
            z = high(xs, ys)
            z = np.where(np.isnan(z), np.nanmean(z), z)
            chord = np.interp(xs, [xs[0], 0, xs[-1]], [z[0], z.max(), z[-1]])
            z = gaussian_filter1d(np.maximum(z, chord), 0.8)
            lift = 0.0022 * np.sin(np.linspace(0, np.pi, m)) ** 0.35 + 0.0003
            r = []
            for dy, f in ((-0.0034, 0.0), (-0.0030, 1.0), (0.0, 1.15), (0.0030, 1.0), (0.0034, 0.0)):
                r.append(np.c_[xs, ys + dy, z + lift * f - 0.0010 * (f == 0) - dy * 0.35])
            v = np.concatenate(r)
            for i in range(4):
                for j in range(m - 1):
                    a, b, c, d = i * m + j, i * m + j + 1, (i + 1) * m + j + 1, (i + 1) * m + j
                    ts += [(k + a, k + b, k + c), (k + a, k + c, k + d)]
            vs.append(v)
            uvs.append(np.stack([np.tile(xs - xs[0], 5), np.repeat([0, .002, .005, .008, .010], m) + row * 0.012], 1))
            k += len(v)
    v, t = np.concatenate(vs), np.array(ts)
    if np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]])[:, 2].sum() < 0:
        t = t[:, ::-1]
    return v, t, np.concatenate(uvs)


def solid(length):
    """A coarse closed shape for the trousers to fall on."""
    p = build(length, 40, 8)
    v, t = p["upper"][0], p["upper"][1]
    return v, t


def place(v, m, side):
    """Shoe frame to body frame (the bare foot's floor is z = 0, so the shoe reaches below it)."""
    return v @ m[:3, :3].T + m[:3, 3]
