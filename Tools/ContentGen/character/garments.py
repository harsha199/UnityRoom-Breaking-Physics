"""Stage 7: finishes the clothes. Lays the simulated panels out flat, paints seams, stitches, plackets and hems where the
pattern has them, bakes the fine folds into normal maps and makes the light game meshes.
Run: python garments.py -- BODY.npz WORKDIR TEXDIR [size]"""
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
import clothes as C  # noqa: E402
import meshes as G  # noqa: E402
import shoes  # noqa: E402
import skeleton as S  # noqa: E402
from skin import occlusion  # noqa: E402

step, bell = B.step, B.bell
GREY = np.array([0.190, 0.193, 0.200])          # the shirt, linear light
DARK = np.array([0.030, 0.033, 0.042])          # the trousers
LEATHER = np.array([0.050, 0.030, 0.021])
RUBBER = np.array([0.56, 0.53, 0.47])
# what a triangle belongs to (M.tag)
CLOTH, COLLAR, CUFF, BUTTON = 0, 1, 2, 3
UPPER, SOLE, LACE = 0, 1, 2


def borders(t, label):
    """Edges between triangles with different labels, and the open edges."""
    e = np.concatenate([t[:, [0, 1]], t[:, [1, 2]], t[:, [2, 0]]])
    l = np.tile(label, 3)
    k = np.sort(e, 1)
    o = np.lexsort((k[:, 1], k[:, 0]))
    k, l = k[o], l[o]
    same = (k[1:] == k[:-1]).all(1)
    return k[1:][same & (l[1:] != l[:-1])]


def flat(cut, t, label):
    """Unwraps the panels as they were cut. Returns texture positions per corner."""
    return G.unwrap(cut, t, [tuple(e) for e in borders(t, label)], method="ANGLE_BASED").reshape(-1, 3, 2)


def finer(m):
    """Twice as fine and smooth, for the normal map."""
    names = list(m.extra)
    a, t, u, ex, src = G.subdivide(m.v, m.t, m.uv.reshape(-1, 2), 1, {**m.extra, "tag_": np.zeros(len(m.v))})
    tag = np.repeat(m.tag, len(t) // len(m.t)) if len(t) % len(m.t) == 0 else m.tag[np.minimum(src // 3, len(m.t) - 1)]
    return G.M(a, t, u, None, tag, {k: ex[k] for k in names})


class Sewing:
    """Heights and shades of seams on a canvas."""

    def __init__(self, canvas, tags):
        self.c = canvas
        self.tag = tags[canvas.tri]
        n = len(canvas.p)
        self.h, self.dark, self.light = np.zeros(n), np.zeros(n), np.zeros(n)

    def distance(self, f):
        """Metres from the line f = 0 along the cloth (minus on the f < 0 side)."""
        on = self.c.image(np.ones(len(f)))
        wide = self.c.size / 340
        s = gaussian_filter(self.c.image(np.clip(self.c.slope(f), 0, 3)), wide) / np.maximum(gaussian_filter(on, wide), 1e-3)
        return f / np.maximum(s[self.c.on], 0.35)

    def seam(self, d, along, where, rows=(0.0016, 0.0062), side=1, allowance=0.0068):
        """Two pieces joined: a groove, the folded cloth under one side, and rows of stitches."""
        w = where * 1.0
        self.h -= 0.00055 * bell(d, 0.0010) * w
        self.dark += 0.55 * bell(d, 0.0009) * w
        s = d * side
        self.h += 0.00034 * step(-0.0002, 0.0010, s) * step(allowance + 0.0012, allowance - 0.0002, s) * w
        # sewing always puckers a little
        self.h += 0.00020 * np.sin(along / 0.0085 * 2 * np.pi + 2.0 * np.sin(along / 0.031)) * bell(d, 0.010) * w
        for r in rows:
            self.stitch(s - r, along, w)

    def stitch(self, d, along, where, length=0.0032):
        on = step(-0.45, 0.10, np.sin(along / length * 2 * np.pi))
        self.h -= 0.00016 * bell(d, 0.0009) * where
        self.h += 0.00034 * bell(d, 0.00048) * on * where
        self.light += 0.55 * bell(d, 0.00052) * on * where
        self.dark += 0.35 * bell(d, 0.0009) * (1 - on) * where

    def edge(self, d, along, where, width=0.0075):
        """A turned hem: double thick up to its stitches. d: metres in from the edge."""
        self.h += 0.00045 * step(width + 0.0014, width, d) * where
        self.dark += 0.25 * bell(d - width - 0.0008, 0.0009) * where + 0.20 * bell(d, 0.0012) * where
        self.stitch(d - width + 0.0012, along, where)


def finish(canvas, sew, colour, low, out, name, ao, colour_size=None, relief=1.0):
    c = canvas
    n = c.bumped(sew.h * relief)
    ts = c.tangent_normals(n, G.tangents(low))
    col = colour * (1 - 0.55 * np.clip(sew.dark, 0, 1))[:, None] * (1 + 0.35 * np.clip(sew.light, 0, 1))[:, None]
    col *= (0.42 + 0.58 * np.clip(ao, 0, 1) ** 1.1)[:, None]
    im = B.srgb(c.image(col))
    if colour_size and colour_size < c.size:
        import cv2
        im = cv2.resize(im.astype(np.float32), (colour_size, colour_size), interpolation=cv2.INTER_AREA)
    B.save(os.path.join(out, f"{name}_color.png"), im)
    B.save(os.path.join(out, f"{name}_normal.png"), ts * 0.5 + 0.5)


def ao_on(canvas, m, others=(), reach=0.05):
    """Openness on the canvas, seen with everything else that is worn."""
    ms = [G.M(m.v, m.t)] + [G.M(o.v, o.t) for o in others]
    ao, _ = occlusion(G.join(ms), rays=56, reach=reach)
    return canvas.at(gao(m, ao[:len(m.v)]))


def gao(m, ao):
    """Occlusion measured at points, evened out a little."""
    k = cKDTree(m.v).query(m.v, k=6)[1]
    return ao[k].mean(1)


# ---- the shirt ----

def shirt(rig, work, tex, size):
    d = np.load(os.path.join(work, "worn.npz"))
    we = np.load(os.path.join(work, "wear.npz"))
    pat = C.ShirtPattern(rig, rig.mats(rig.arm_turns(C.CUT_LIFT)))
    cut, v, t, w = d["cut"], d["v"], d["t"], d["w"].copy()
    c = cut[t].mean(1)
    # the sleeves are opened along their under seam
    label = d["panel"].astype(int).copy()
    for side, k in (("L", 3), ("R", 4)):
        m = label == k
        below = c[:, 2] < C.sleeve_axis(pat, c, side)[:, 2]
        behind = pat.under(c, side) > 0
        label[m & below & behind] = 10 + k
    uv = flat(cut, t, label)
    # sleeves: only the lower line is a real cut; join the two halves again over the top by unwrapping them as one
    for k in (3, 4):
        m = (label == k) | (label == 10 + k)
        g = G.M(cut, t[m], None)
        used, inv = np.unique(t[m], return_inverse=True)
        lt = inv.reshape(-1, 3)
        e = borders(lt, label[m])
        mid = cut[used][e].mean(1)
        side = "L" if k == 3 else "R"
        e = e[mid[:, 2] < C.sleeve_axis(pat, mid, side)[:, 2]]
        uv[m] = G.unwrap(cut[used], lt, [tuple(x) for x in e], method="ANGLE_BASED").reshape(-1, 3, 2)
        del g
    body = G.M(v, t, uv, w, np.full(len(t), CLOTH), {"cx": cut[:, 0], "cy": cut[:, 1], "cz": cut[:, 2]})
    parts = [body]
    near = cKDTree(v)
    cv = we["collar_v"]
    cw = w[near.query(cv, k=24)[1]].mean(1)
    # the collar moves as one piece with the top of the back
    cw = cw * 0.35 + cw.mean(0) * 0.65
    parts.append(G.M(cv, we["collar_t"], we["collar_uv"][we["collar_t"]], cw, np.full(len(we["collar_t"]), COLLAR), {"cx": we["collar_uv"][:, 0], "cy": we["collar_uv"][:, 1], "cz": np.zeros(len(cv))}))
    for side, s in (("L", 1), ("R", -1)):
        q, qt, qu = we[f"cuff_{side}_v"], we[f"cuff_{side}_t"], we[f"cuff_{side}_uv"]
        end = (v[:, 0] * s > 0.25) & (pat.cuff(cut, side) > -0.030)
        one = w[end].mean(0)
        near_end = (v[:, 0] * s > 0.25) * step(-0.085, -0.030, pat.cuff(cut, side))
        w[:] = w * (1 - near_end[:, None]) + one * near_end[:, None]
        parts.append(G.M(q, qt, qu[qt], np.tile(one, (len(q), 1)), np.full(len(qt), CUFF), {"cx": qu[:, 0], "cy": qu[:, 1], "cz": np.full(len(q), s * 1.0)}))
    body.w = w
    bv, bt, bu = we["button_v"], we["button_t"], we["button_uv"]
    bw = np.zeros((len(bv), w.shape[1]))
    each = len(bv) // 6 if len(bv) % 6 == 0 else 57
    for i in range(0, len(bv), each):
        bw[i:i + each] = w[near.query(bv[i:i + each].mean(0), k=12)[1]].mean(0)
    parts.append(G.M(bv, bt, bu[bt] * 1.0, bw, np.full(len(bt), BUTTON), {"cx": bu[:, 0], "cy": bu[:, 1], "cz": np.zeros(len(bv))}))
    whole = G.join(parts)
    whole = G.pack(whole)
    fine = G.join([finer(whole.part(whole.tag == CLOTH)), finer(whole.part(whole.tag == COLLAR)), finer(whole.part(whole.tag == CUFF)), whole.part(whole.tag == BUTTON)][:4])
    low = {}
    for lv, (a, b, e) in {0: (5300, 850, 850), 1: (2900, 460, 420), 2: (1500, 260, 220)}.items():
        ps = [reduce_cloth(whole.part(whole.tag == CLOTH), a, pat), G.reduce(whole.part(whole.tag == COLLAR), b), G.reduce(whole.part(whole.tag == CUFF), e)]
        if lv < 2:
            ps.append(G.reduce(whole.part(whole.tag == BUTTON), 300 if lv == 0 else 120))
        low[lv] = G.join(ps)
        print("shirt level", lv, len(low[lv].t))
    paint_shirt(fine, whole, low[0], pat, rig, tex, size)
    return low, whole


def reduce_cloth(m, triangles, pat=None):
    """Keeps the open edges and the seams finer than the flat parts, and puts their points back on the true line."""
    rim = np.zeros(len(m.v), bool)
    rim[C.boundary(m.t).ravel()] = True
    places = G.corner_places(m)
    line = rim | np.array([len(x) > 1 for x in places])
    d = cKDTree(m.v[line]).query(m.v)[0]
    low = G.reduce(m, triangles, keep=np.clip(0.35 + 0.65 * step(0.022, 0.003, d), 0, 0.95), factor=0.8)
    return G.true_to(low, m, rim, places)


def paint_shirt(fine, whole, low, pat, rig, tex, size):
    c = B.Canvas(fine.v, fine.t, fine.uv, size)
    sew = Sewing(c, fine.tag)
    q = np.stack([c.at(fine.extra[k]) for k in ("cx", "cy", "cz")], 1)     # where it was on the pattern
    cloth, col, cuf, but = (sew.tag == k for k in (CLOTH, COLLAR, CUFF, BUTTON))
    x, y, z = q.T
    F = np.where(cloth[:, None], q, 0.0)
    # which side of the armhole
    L, R = pat.sleeve(F, "L"), pat.sleeve(F, "R")
    arm = np.where(F[:, 0] > 0, L, R)
    arm = np.where(cloth, arm, -1)
    torso = cloth & (arm < 0)
    ring = np.arctan2(z - 1.36, y) * 0.115
    far = np.abs(F[:, 0]) > 0.09
    sew.seam(sew.distance(arm), ring, cloth & far, side=-1)
    sd = sew.distance(np.where(cloth, pat.side(F), -1))
    sew.seam(sd, z, torso, side=1)
    yk = sew.distance(np.where(cloth, pat.yoke(F), -1))
    back = np.where(cloth, pat.side(F), -1) > 0
    sew.seam(yk, x, torso & back, side=1)
    for s, name in ((1, "L"), (-1, "R")):
        low_half = F[:, 2] < C.sleeve_axis(pat, F, name)[:, 2]
        sew.seam(sew.distance(np.where(cloth, pat.under(F, name), -1)), F[:, 0], cloth & (arm > 0) & (F[:, 0] * s > 0) & low_half, side=1)
    hem = sew.distance(np.where(cloth, pat.hem(F), 1))
    sew.edge(hem, x + 0.35 * np.abs(y), torso & (z < 0.99), 0.0085)
    # the button strip in front, lying over the other side
    fr = torso & ~back & (z < 1.41)
    ax = np.abs(x)
    sew.h += 0.00065 * step(0.0166, 0.0156, ax) * fr
    sew.dark += (0.75 * bell(x + 0.0164, 0.0010) + 0.25 * bell(x - 0.0164, 0.0009)) * fr
    sew.h -= 0.0009 * bell(x + 0.0170, 0.0011) * fr
    for o in (-0.0106, 0.0106):
        sew.stitch(x - o, z, fr)
    # buttonholes behind the buttons
    for zb in 1.372 - np.arange(6) * 0.088:
        k = step(0.0080, 0.0072, np.abs(z - zb + 0.001)) * fr
        sew.h += 0.00030 * bell(ax - 0.0012, 0.0008) * k
        sew.dark += 0.5 * bell(x, 0.0005) * k
        # cloth pulls a little towards each button
        r = np.hypot(x, (z - zb) * 1.4)
        sew.h -= 0.00055 * np.exp(-(r / 0.010) ** 2) * fr
        a = np.arctan2(z - zb, x)
        sew.h += 0.00022 * np.cos(a * 2) * np.exp(-((r - 0.018) / 0.012) ** 2) * fr
    # a box pleat below the yoke
    bk = torso & back & (yk < 0)
    fade = step(-0.30, -0.02, yk)
    for s in (1, -1):
        sew.h -= 0.0011 * bell(x - s * 0.0165, 0.0013) * fade * bk
        sew.dark += 0.6 * bell(x - s * 0.0165, 0.0010) * fade * bk
    sew.h += 0.0008 * step(0.0165, 0.0150, ax) * fade * bk
    # the collar: x along it, y across it; stitched close to its edge
    cu, cv = q[:, 0], q[:, 1]
    end = q[col, 0].max() if col.any() else 1
    leaf_end = 0.031 + 0.0035 + 0.055
    edge_d = np.minimum(np.minimum(cu, end - cu), np.abs(leaf_end - cv) + 0.0)
    sew.stitch(edge_d - 0.0058, cu + cv, col & (cv > 0.036) & (cv < leaf_end))
    sew.h -= 0.0004 * bell(edge_d - 0.0040, 0.0020) * (col & (cv > 0.036))
    # rolled cuffs: a fold in the middle, slightly creased cloth
    sew.h += 0.00050 * B.fractal(np.c_[cu * 0.6, cv * 1.6, q[:, 2]], 0.022, 3, 5) * cuf
    p = c.p
    # small creases the simulation is too coarse for, along the way cloth is pulled
    lazy = B.fractal(q * [1.0, 1.0, 0.45], 0.026, 4, 8)
    sew.h += 0.00042 * lazy * cloth
    ridge = 1 - np.abs(B.fractal(np.c_[x + 0.5 * z, y, z * 0.5 - 0.3 * x], 0.050, 3, 28))
    sew.h += 0.00050 * step(0.72, 1.0, ridge) * cloth
    colour = np.tile(GREY, (len(p), 1))
    colour *= (1 + 0.045 * B.fractal(p, 0.080, 3, 3) + 0.05 * B.fractal(q * [1, 1, 0.16], 0.0022, 2, 4) + 0.04 * B.fractal(q * [0.16, 1, 1], 0.0022, 2, 5))[:, None]
    colour[but] = np.array([0.36, 0.35, 0.33])
    # four holes and a rim on each button
    r = np.hypot(q[:, 0], q[:, 1])
    hole = np.min([np.hypot(q[:, 0] - a * 0.00095, q[:, 1] - b * 0.00095) for a in (-1, 1) for b in (-1, 1)], axis=0)
    colour[but] *= (1 - 0.75 * step(0.0006, 0.0003, hole[but]))[:, None]
    sew.h += (0.0002 * bell(r - 0.0042, 0.0006) - 0.0003 * step(0.0006, 0.0003, hole)) * but
    cloth_only = G.M(whole.v, whole.t)
    ao, _ = occlusion(cloth_only, rays=56, reach=0.055)
    i = cKDTree(whole.v).query(c.p, k=4, workers=-1)
    wt = 1 / np.maximum(i[0], 1e-5)
    shade = (ao[i[1]] * wt).sum(1) / wt.sum(1)
    finish(c, sew, colour, low, tex, "shirt", shade)


# ---- the trousers ----

def trousers(rig, work, tex, size):
    d = np.load(os.path.join(work, "worn_trousers.npz"))
    pat = C.TrouserPattern(rig)
    cut, v, t = d["cut"], d["v"], d["t"]
    uv = flat(cut, t, d["panel"].astype(int))
    whole = G.M(v, t, uv, d["w"], None, {"cx": cut[:, 0], "cy": cut[:, 1], "cz": cut[:, 2]})
    # what the shirt always covers is not needed
    c = v[t].mean(1)
    whole = whole.part(c[:, 2] < 0.955)
    whole = G.pack(whole)
    low = {}
    for lv, n in {0: 3700, 1: 2100, 2: 1150}.items():
        low[lv] = reduce_cloth(whole, n)
        print("trousers level", lv, len(low[lv].t))
    fine = finer(whole)
    c = B.Canvas(fine.v, fine.t, fine.uv, size)
    sew = Sewing(c, fine.tag)
    q = np.stack([c.at(fine.extra[k]) for k in ("cx", "cy", "cz")], 1)
    x, y, z = q.T
    all_ = np.ones(len(q), bool)
    leg = np.array([np.mean([pat.leg[s][0][0] * (1 if s == "L" else -1) for s in "LR"])] * 1)[0]
    axis = np.interp(z, [0.07, 0.49, 0.92], [abs(pat.leg["L"][k][0]) for k in (2, 1, 0)])
    out = np.abs(x) > axis
    sew.seam(sew.distance(pat.out(q)), z, out & (z < 1.0), side=1, rows=(0.0018,))
    sew.seam(sew.distance(pat.out(q)), z, ~out & (z < 0.85), side=1, rows=())
    top = z > 0.80
    sew.seam(sew.distance(x), z + np.abs(y), top, side=1, rows=(0.0020, 0.0075))
    a = -pat.ankle(q)
    sew.edge(a, np.arctan2(y, np.abs(x) - axis) * 0.07, all_ & (z < 0.2), 0.024)
    sew.h += 0.00055 * B.fractal(q * [1, 1, 0.55], 0.030, 4, 8)
    ridge = 1 - np.abs(B.fractal(np.c_[x, y, z * 0.8 + 0.6 * np.abs(x)], 0.055, 3, 28))
    sew.h += 0.00040 * step(0.72, 1.0, ridge) * (0.4 + 0.6 * step(0.62, 0.45, z) + 0.6 * step(0.78, 0.88, z))
    # back pockets, half under the shirt
    for s in (1, -1):
        u, w_ = x * s - 0.088, z - 0.868
        inside = np.maximum(np.abs(u) - 0.062 - 0.05 * (w_ + 0.02), -(w_ + 0.075) + 0.22 * np.abs(u) * 0.6)
        k = (y > 0.03) & (z > 0.75)
        sew.h += 0.0007 * step(0.0004, -0.0006, inside) * k
        sew.dark += 0.55 * bell(inside, 0.0010) * k
        for r in (0.0022, 0.0080):
            sew.stitch(inside + r, u + w_, k)
    p = c.p
    colour = np.tile(DARK, (len(p), 1)) * (1 + 0.10 * B.fractal(p, 0.090, 3, 3) + 0.10 * B.fractal(q * [1, 1, 0.10], 0.0030, 2, 4))[:, None]
    # worn paler where cloth rubs: knees, seat, seams
    knee = np.exp(-(np.linalg.norm((np.c_[np.abs(x) - 0.14, z - 0.50]) / [0.055, 0.075], axis=1)) ** 2) * (y < 0)
    colour *= (1 + 0.28 * knee + 0.12 * step(0.10, 0.0, a))[:, None]
    ao, _ = occlusion(G.M(whole.v, whole.t), rays=56, reach=0.07)
    i = cKDTree(whole.v).query(p, k=4, workers=-1)
    wt = 1 / np.maximum(i[0], 1e-5)
    finish(c, sew, colour, low[0], tex, "trousers", (ao[i[1]] * wt).sum(1) / wt.sum(1), colour_size=size // 2)
    del leg
    return low


# ---- the shoes ----

def shoe_mesh(length, n, rows, lace=True):
    parts = shoes.build(length, n, rows)
    out = []
    for k, name in ((UPPER, "upper"), (SOLE, "sole"), (LACE, "lace")):
        if name == "lace" and not lace:
            continue
        v, t, uv = parts[name]
        out.append(G.M(v, t, uv[t], None, np.full(len(t), k), {"px": v[:, 0], "py": v[:, 1], "pz": v[:, 2], "along": uv[:, 1]}))
    return G.join(out)


def shoe_uv(m, length):
    """The same layout for every level of detail: around the shoe and up it."""
    boxes = {UPPER: (0.01, 0.34, 0.99, 0.99), SOLE: (0.01, 0.06, 0.99, 0.31), LACE: (0.01, 0.005, 0.40, 0.050)}
    size = {UPPER: (0.655 * length / 0.249, 0.235), SOLE: (0.68 * length / 0.249, 0.085), LACE: (0.046, 0.062)}
    for k, b in boxes.items():
        s = m.tag == k
        u = m.uv[s] / size[k]
        if k == SOLE:
            u[..., 1] = (m.uv[s][..., 1] + 0.022) / 0.115
        m.uv[s] = np.clip(u, 0, 1) * [b[2] - b[0], b[3] - b[1]] + [b[0], b[1]]
    return m


def footwear(rig, tex, size):
    m0, length = shoes.frame(rig, "L")
    fine = shoe_uv(shoe_mesh(length, 144, 40), length)
    low = {}
    for lv, (n, rows) in {0: (34, 8), 1: (24, 6), 2: (18, 5)}.items():
        low[lv] = shoe_uv(shoe_mesh(length, n, rows, lv < 2), length)
        print("one shoe, level", lv, len(low[lv].t))
    c = B.Canvas(fine.v, fine.t, fine.uv, size)
    sew = Sewing(c, fine.tag)
    p = c.p
    x, y, z = p.T
    f = y / length
    up, so, la = (sew.tag == k for k in (UPPER, SOLE, LACE))
    along = c.at(fine.extra["along"])
    colour = np.where(up[:, None], LEATHER, np.where(so[:, None], RUBBER, np.array([0.022, 0.020, 0.019])))
    # leather: a fine grain, soft creases where the foot bends, seams of the heel piece, the lacing piece and the toe
    d1, d2, _ = B.cells(p, 0.0016, 4)
    sew.h -= 0.00006 * step(0.22, 0.0, d2 - d1) * up
    bend = sum(bell(f - o - 0.010 * B.noise(p, 0.03, 60 + k) - 0.6 * (x / length) ** 2, 0.0040) for k, o in enumerate((0.655, 0.685, 0.712, 0.742)))
    sew.h -= 0.00065 * bend * up * step(0.030, 0.042, z)
    heel = sew.distance(np.where(up, 0.235 * length - y - 0.30 * (z - 0.030), 1.0))
    sew.seam(heel, z, up, rows=(0.0018, 0.0052), side=1)
    eye = sew.distance(np.where(up, 0.027 + 0.004 * step(0.45, 0.70, f) - np.abs(x), 1.0))
    stay = up & (f > 0.40) & (z > 0.030)
    stay_end = sew.distance(np.where(up, 0.665 * length - y, 1.0))
    sew.seam(np.where(stay, np.minimum(eye, stay_end), -1.0), y + np.abs(x), stay, rows=(0.0018, 0.0052), side=1)
    toe = sew.distance(np.where(up, y - 0.795 * length + 0.9 * x ** 2 / length, -1.0))
    sew.seam(toe, x, up & (z > 0.02), rows=(0.0018, 0.0045), side=1)
    # eyelets
    for k in range(5):
        for s in (1, -1):
            r = np.hypot(np.abs(x) * 1.0 - 0.0165 - 0.0012 * k, y - length * (0.452 + 0.047 * k)) if s > 0 else np.full(len(p), 1.0)
            sew.h += 0.0004 * bell(r - 0.0030, 0.0008) * up
            sew.dark += step(0.0024, 0.0018, r) * up
    # inside the shoe
    inner = up & (along > np.percentile(along[up], 99) * 0.80)
    colour[inner] *= 0.45
    colour *= (1 + 0.16 * B.fractal(p, 0.020, 4, 3) * up)[:, None]
    colour *= (1 + 0.55 * step(0.93, 1.0, f) * up * (0.5 + 0.5 * B.noise(p, 0.006, 9)) + 0.25 * bend * up)[:, None]
    # rubber: a line around the top edge, ribs at the toe, a little dirt low down
    sew.h -= 0.0006 * bell(z - 0.0205 - shoes.spring(y, length), 0.0007) * so
    sew.dark += 0.35 * bell(z - 0.0205 - shoes.spring(y, length), 0.0008) * so
    ribs = so & (f > 0.90) & (z < 0.0195)
    sew.h += 0.00035 * np.sin(z / 0.0021 * 2 * np.pi) * ribs
    dirt = step(0.012, 0.0, z) * (0.5 + 0.5 * np.clip(B.fractal(p, 0.012, 4, 12), -1, 1)) * so
    colour *= (1 - 0.45 * dirt)[:, None]
    colour *= (1 - 0.10 * np.clip(B.fractal(p, 0.03, 4, 14), 0, 1) * so)[:, None]
    # laces: a flat weave
    sew.h += 0.00018 * np.sin((x + y * 0.7) / 0.0016 * 2 * np.pi) * np.sin((x - y * 0.7) / 0.0016 * 2 * np.pi) * la
    light = shoe_uv(shoe_mesh(length, 72, 20), length)
    ao, _ = occlusion(light, rays=48, reach=0.03)
    i = cKDTree(light.v).query(p, k=3, workers=-1)
    finish(c, sew, colour, low[0], tex, "shoes", ao[i[1]].mean(1))
    # both feet
    out = {}
    for lv, m in low.items():
        both = []
        for side in "LR":
            fr, _ = shoes.frame(rig, side)
            v = shoes.place(m.v, fr, side)
            t, uv = (m.t, m.uv) if side == "L" else (m.t[:, ::-1], m.uv[:, ::-1])
            w = np.zeros((len(v), len(rig.names)))
            b = step(0.62, 0.78, m.v[:, 1] / length) * step(0.075, 0.045, m.v[:, 2])
            w[:, rig.i[f"Toes_{side}"]] = b
            w[:, rig.i[f"Foot_{side}"]] = 1 - b
            both.append(G.M(v, t, uv, w, m.tag))
        out[lv] = G.join(both)
    return out


def weave(tex, size=512):
    """A tile of cloth seen close: a plain weave with uneven threads. Normal map with the shade in blue's place kept as usual."""
    n = 32                                  # threads across the tile
    rng = np.random.default_rng(6)
    y, x = np.mgrid[0:size, 0:size] / size
    wx, wy = rng.normal(0, 1, (2, n))
    jx = np.interp((y * n) % n, np.arange(n + 1), np.r_[wx, wx[0]]) * 0.05
    jy = np.interp((x * n) % n, np.arange(n + 1), np.r_[wy, wy[0]]) * 0.05
    a, b = x * n + jx, y * n + jy
    ia, ib = np.floor(a).astype(int) % n, np.floor(b).astype(int) % n
    fa, fb = a % 1 - 0.5, b % 1 - 0.5
    over = (ia + ib) % 2 == 0
    warp = np.sqrt(np.clip(1 - (fa / 0.52) ** 2, 0, 1)) * (0.55 + 0.45 * np.cos(fb * np.pi))
    weft = np.sqrt(np.clip(1 - (fb / 0.52) ** 2, 0, 1)) * (0.55 + 0.45 * np.cos(fa * np.pi))
    h = np.where(over, warp, weft) * (1 + 0.12 * np.where(over, wx[ia], wy[ib]))
    twist = np.where(over, np.sin((fb * 3 + fa * 1.2) * 2 * np.pi), np.sin((fa * 3 + fb * 1.2) * 2 * np.pi))
    h = gaussian_filter(h + 0.07 * twist, 0.9, mode="wrap")
    gx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 1.9
    gy = -(np.roll(h, -1, 0) - np.roll(h, 1, 0)) * 1.9
    nn = np.stack([-gx, -gy, np.ones_like(h)], -1)
    nn /= np.linalg.norm(nn, axis=-1, keepdims=True)
    B.save(os.path.join(tex, "weave_normal.png"), nn * 0.5 + 0.5)


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    rig, work, tex = S.Rig(args[0]), args[1], args[2]
    size = int(args[3]) if len(args) > 3 else 2048
    G.reset()
    out = {}
    weave(tex)
    out["shoes"] = footwear(rig, tex, size // 2)
    out["trousers"] = trousers(rig, work, tex, size)
    out["shirt"], _ = shirt(rig, work, tex, size)
    pickle.dump(out, open(os.path.join(work, "garments.pkl"), "wb"))


if __name__ == "__main__":
    main()
