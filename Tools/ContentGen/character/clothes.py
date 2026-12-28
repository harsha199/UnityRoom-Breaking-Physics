"""Stage 2: the shirt and the trousers as real cloth. Each garment is cut as a solid around the body (with ease, like a pattern),
cleaned into an even triangle mesh whose edges follow the seams, then hung on the moving body in Blender's cloth simulation so
the folds are real. Run: python clothes.py -- MPFB_DATA BODY.npz OUTDIR [shirt|trousers] [edge_mm]"""
import os
import sys
import tempfile

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np  # noqa: E402
from scipy.ndimage import gaussian_filter1d  # noqa: E402
from scipy.spatial import cKDTree, ConvexHull  # noqa: E402

import mhbase  # noqa: E402
import shoes  # noqa: E402
import skeleton as S  # noqa: E402

BODY = 13380
ARMS = ("UpperArm", "UpperArmTwist", "LowerArm", "LowerArmTwist", "wrist", "palm", "thumb", "index", "middle", "ring", "pinky")
CUT_LIFT = 24.0         # the shirt is cut with the arms this much higher than the bind pose, so cloth gathers under the arms


RELAX = dict(lift=-17.0, forward=16.0, elbow=30.0)     # the folds are made for the arms hanging a little forward, as in play


def smin(a, b, k):
    h = np.clip(0.5 + 0.5 * (b - a) / k, 0, 1)
    return b * (1 - h) + a * h - k * h * (1 - h)


def step(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def triangles(faces):
    out = []
    for f in faces:
        for k in range(1, len(f) - 1):
            out.append((f[0], f[k], f[k + 1]))
    return np.array(out)


class Skin:
    """Signed distance to a closed skin, from a dense cloud of its points."""

    def __init__(self, v, tri):
        a, b, c = v[tri[:, 0]], v[tri[:, 1]], v[tri[:, 2]]
        n = np.cross(b - a, c - a)
        n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)
        pts, nor = [v], [np.zeros_like(v)]
        for i in range(3):
            np.add.at(nor[0], tri[:, i], n)
        nor[0] /= np.maximum(np.linalg.norm(nor[0], axis=1, keepdims=True), 1e-12)
        for wa, wb in ((1 / 3, 1 / 3), (0.6, 0.2), (0.2, 0.6), (0.2, 0.2), (0.5, 0.5), (0.0, 0.5), (0.5, 0.0)):
            pts.append(a * wa + b * wb + c * (1 - wa - wb))
            nor.append(n)
        self.p, self.n = np.concatenate(pts), np.concatenate(nor)
        self.tree = cKDTree(self.p)

    def __call__(self, q):
        d, i = self.tree.query(q, k=4, workers=-1)
        s = np.einsum("nkj,nkj->nk", q[:, None] - self.p[i], self.n[i])
        return np.where(s.mean(1) >= 0, d[:, 0], -d[:, 0])


class Hull:
    """The outline of a body part from above at every height, as if wrapped in paper: distance outside it."""

    def __init__(self, pts, z0, z1, ease, hang=0.0, hang_length=0.3, dz=0.01, angles=72):
        self.z0, self.dz = z0, dz
        zs = np.arange(z0, z1 + dz, dz)
        t = np.linspace(0, 2 * np.pi, angles, endpoint=False)
        self.dir = np.stack([np.cos(t), np.sin(t)], 1)
        h = np.full((len(zs), angles), np.nan)
        for i, z in enumerate(zs):
            m = np.abs(pts[:, 2] - z) < 0.013
            if m.sum() > 6:
                h[i] = (pts[m][:, :2] @ self.dir.T).max(0)
        good = np.where(~np.isnan(h[:, 0]))[0]
        for i in range(len(zs)):
            if np.isnan(h[i, 0]):
                h[i] = h[good[np.argmin(abs(good - i))]]
        if hang:                                    # cloth falls straight from what sticks out above
            n = int(hang_length / dz)
            above = np.stack([h[i:i + n].max(0) for i in range(len(zs))])
            h = h * (1 - hang) + above * hang
        self.h = gaussian_filter1d(gaussian_filter1d(h, 2.5, axis=0), 1.0, axis=1, mode="wrap")
        self.ease = np.array([ease(z) if callable(ease) else ease for z in zs])[:, None]
        self.h += self.ease

    def __call__(self, q):
        f = np.clip((q[:, 2] - self.z0) / self.dz, 0, len(self.h) - 1.001)
        i = f.astype(int)
        u = (f - i)[:, None]
        h = self.h[i] * (1 - u) + self.h[i + 1] * u
        return ((q[:, :2] @ self.dir.T) - h).max(1)


def surface(field, lo, hi, cell):
    from skimage.measure import marching_cubes
    axes = [np.arange(a, b + cell, cell) for a, b in zip(lo, hi)]
    g = np.stack(np.meshgrid(*axes, indexing="ij"), -1).reshape(-1, 3)
    f = field(g).reshape([len(a) for a in axes])
    v, t, _, _ = marching_cubes(f, 0.0, spacing=(cell,) * 3)
    v = v + lo
    a, b, c = (v[t[:, k]] - v.mean(0) for k in range(3))
    outward = np.einsum("ij,ij->i", a, np.cross(b, c)).sum() > 0      # Blender's collisions push along the normal
    return v, t if outward else t[:, ::-1]


def even(v, t, edge, rounds=8):
    """The same surface with triangles of one size. In its own process: MeshLab and Blender can't share one."""
    import subprocess
    with tempfile.TemporaryDirectory() as d:
        a, b = os.path.join(d, "in.npz"), os.path.join(d, "out.npz")
        np.savez(a, v=v, t=t)
        subprocess.run([sys.executable, os.path.abspath(__file__), "--even", a, b, str(edge), str(rounds)], check=True)
        r = np.load(b)
        return r["v"], r["t"]


def even_here(v, t, edge, rounds):
    import pymeshlab
    ms = pymeshlab.MeshSet()
    ms.add_mesh(pymeshlab.Mesh(v, t))
    ms.apply_filter("apply_coord_taubin_smoothing", stepsmoothnum=12)
    ms.meshing_isotropic_explicit_remeshing(iterations=rounds, targetlen=pymeshlab.PureValue(edge), featuredeg=60, checksurfdist=False)
    m = ms.current_mesh()
    return m.vertex_matrix().copy(), m.face_matrix().copy()


def snap(v, t, f, where=None):
    """Moves vertices onto the line f = 0 so no edge crosses it. f takes points; 'where' limits it."""
    for _ in range(3):
        d = f(v)
        e = np.unique(np.sort(np.concatenate([t[:, [0, 1]], t[:, [1, 2]], t[:, [2, 0]]]), 1), axis=0)
        x = d[e[:, 0]] * d[e[:, 1]] < -1e-14
        if where is not None:
            x &= where(v[e].mean(1))
        e = e[x]
        if not len(e):
            break
        near = np.where(abs(d[e[:, 0]]) < abs(d[e[:, 1]]), 0, 1)
        i, j = e[np.arange(len(e)), near], e[np.arange(len(e)), 1 - near]
        s = d[i] / (d[i] - d[j])
        target = v[i] + (v[j] - v[i]) * s[:, None]
        new, count = np.zeros_like(v), np.zeros(len(v))
        np.add.at(new, i, target)
        np.add.at(count, i, 1)
        m = count > 0
        v = v.copy()
        v[m] = new[m] / count[m][:, None]
    return v


def keep(v, t, mask):
    t = t[mask]
    used = np.unique(t)
    k = -np.ones(len(v), int)
    k[used] = np.arange(len(used))
    return v[used], k[t]


def largest(v, t):
    from scipy.sparse import coo_matrix
    from scipy.sparse.csgraph import connected_components
    n = len(v)
    g = coo_matrix((np.ones(len(t) * 2), (np.r_[t[:, 0], t[:, 1]], np.r_[t[:, 1], t[:, 2]])), shape=(n, n))
    _, c = connected_components(g, directed=False)
    return keep(v, t, c[t[:, 0]] == np.bincount(c[t[:, 0]]).argmax())


# ---- the shirt's pattern: every seam is a line f = 0 on the cut (arms-up) shape ----

class ShirtPattern:
    def __init__(self, rig, cut):
        self.up = {}
        for side, s in (("L", 1.0), ("R", -1.0)):
            m = cut[rig.i[f"UpperArm_{side}"]]
            sh = (m @ np.append(rig.head[f"UpperArm_{side}"], 1))[:3]
            el = (m @ np.append(rig.tail[f"UpperArm_{side}"], 1))[:3]
            wr = (cut[rig.i[f"LowerArm_{side}"]] @ np.append(rig.tail[f"LowerArm_{side}"], 1))[:3]
            self.up[side] = (sh, el, wr)
        c7 = rig.head["Neck"]
        self.neck_back = np.array([0, 0.060, c7[2] + 0.012])
        self.neck_front = np.array([0, -0.075, rig.head["Shoulder_L"][2] + 0.013])
        d = S.unit(self.neck_back - self.neck_front)
        self.neck_n = np.array([0, -d[2], d[1]])
        self.yoke_z = 1.378
        self.armpit = np.array([0.180, 0, 1.288])      # just below the crease of the arm

    def neck(self, p):                              # > 0 inside the opening
        q = np.abs(p[:, 0]) / 0.075
        return (p - self.neck_front) @ self.neck_n - 0.030 * q ** 2 - 0.004

    def sleeve(self, p, side):                      # > 0 on the sleeve
        sh, el, _ = self.up[side]
        s = 1.0 if side == "L" else -1.0
        a = S.unit(el - sh)
        n_up = S.unit(np.array([0, 0, 1.0]) - a * a[2])
        # nearly upright, a little hollow where the shoulder blade moves, and round under the arm
        line = 0.177 - 0.016 * np.exp(-((p[:, 2] - 1.362) / 0.040) ** 2)
        return smin(p[:, 0] * s - line, (p - self.armpit * [s, 1, 1]) @ n_up, 0.040)

    def cuff(self, p, side):                        # > 0 beyond the sleeve's end
        _, el, wr = self.up[side]
        return (p - el) @ S.unit(wr - el) - 0.062

    def hem(self, p):                               # > 0 above the hem: a shirt tail, longer at the back
        q = np.clip(np.abs(p[:, 0]) / 0.19, 0, 1)
        back = step(-0.05, 0.05, p[:, 1])
        return p[:, 2] - (0.868 - 0.010 * back + (0.044 + 0.008 * back) * q ** 2.6)

    def side(self, p):                              # > 0 on the back
        ridge = step(1.30, 1.42, p[:, 2])
        return p[:, 1] - (0.002 * (1 - ridge) - 0.030 * ridge)

    def yoke(self, p):                              # > 0 above the yoke seam
        return p[:, 2] - self.yoke_z + 0.10 * p[:, 0] ** 2

    def under(self, p, side):                       # the sleeve's own seam: > 0 on its back half
        sh, el, wr = self.up[side]
        t = np.clip((p - sh) @ (el - sh) / ((el - sh) @ (el - sh)), 0, 1)[:, None]
        c = sh + (el - sh) * t
        u = np.clip((p - el) @ (wr - el) / ((wr - el) @ (wr - el)), 0, 1)[:, None]
        c = np.where(t >= 1, el + (wr - el) * u, c)
        return p[:, 1] - c[:, 1]


def cut_shirt(base, rig, edge, under):
    cut = rig.mats(rig.arm_turns(CUT_LIFT))
    v = S.skin(rig.v[:BODY], rig.w[:BODY], cut)
    tri = triangles([f for f, g in zip(base.faces, base.fgroup) if g == "body"])
    arm = sum(rig.w[:BODY, i] for n, i in rig.i.items() if n.startswith(ARMS))
    pat = ShirtPattern(rig, cut)
    body = Skin(v, tri)
    torso = v[(arm < 0.35) & (v[:, 2] < 1.45) & (v[:, 2] > 0.60)]
    # below the waist it hangs over the trousers
    torso = np.concatenate([torso, under[under[:, 2] > 0.70]])
    loose = Hull(torso, 0.62, 1.44, lambda z: 0.010 + 0.007 * step(1.36, 1.15, z) + 0.004 * step(0.98, 0.86, z), hang=0.08, hang_length=0.25)

    def field(p):
        body_ease = 0.0065 + 0.012 * step(1.46, 1.33, p[:, 2])
        d = body(p)
        out = np.full(len(p), 1e3)
        for side in "LR":
            sh, el, wr = pat.up[side]
            along = (p - sh) @ S.unit(el - sh) / np.linalg.norm(el - sh)
            ease = 0.007 + 0.011 * step(0.05, 0.55, along)
            out = np.where((np.sign(p[:, 0]) == (1 if side == "L" else -1)), d - ease, out)
        on_arm = step(0.13, 0.20, np.abs(p[:, 0])) * step(1.0, 1.02, p[:, 2])
        d = np.where(on_arm > 0, out * on_arm + (d - body_ease) * (1 - on_arm), d - body_ease)
        t = loose(p)
        t = np.where(p[:, 2] > 1.43, 1e3, t)
        t = np.maximum(t, (p[:, 2] - 1.36) * 1.0)    # the hull must not bridge neck and shoulders
        return smin(d, t, 0.035)

    lo, hi = np.array([-0.60, -0.26, 0.74]), np.array([0.60, 0.24, 1.56])
    sv, st = surface(field, lo, hi, 0.0075)
    # an even mesh, then the outline and seams
    sv, st = even(sv, st, edge)
    fs = [lambda p: pat.neck(p), lambda p: pat.hem(p), lambda p: pat.cuff(p, "L"), lambda p: pat.cuff(p, "R")]
    lim = [lambda p: p[:, 2] > 1.38, lambda p: np.abs(p[:, 0]) < 0.3, lambda p: p[:, 0] > 0.25, lambda p: p[:, 0] < -0.25]
    for f, wh in zip(fs, lim):
        sv = snap(sv, st, f, wh)
    c = sv[st].mean(1)
    inside = ~((pat.neck(c) > 0) & (c[:, 2] > 1.38)) & ~((pat.hem(c) < 0) & (np.abs(c[:, 0]) < 0.3))
    for side, s in (("L", 1), ("R", -1)):
        inside &= ~((pat.cuff(c, side) > 0) & (c[:, 0] * s > 0.25))
    sv, st = largest(*keep(sv, st, inside))
    on_sleeve = lambda p, side, s: (p[:, 0] * s > 0.08)  # noqa: E731
    for side, s in (("L", 1), ("R", -1)):
        sv = snap(sv, st, lambda p, side=side: pat.sleeve(p, side), lambda p, side=side, s=s: on_sleeve(p, side, s))
    sleeve = lambda p: np.maximum(np.where(p[:, 0] > 0, pat.sleeve(p, "L"), -1), np.where(p[:, 0] < 0, pat.sleeve(p, "R"), -1))  # noqa: E731
    sv = snap(sv, st, pat.side, lambda p: sleeve(p) < -1e-4)
    sv = snap(sv, st, pat.yoke, lambda p: (sleeve(p) < -1e-4) & (pat.side(p) > 1e-4))
    for side, s in (("L", 1), ("R", -1)):
        lower = lambda p, side=side, s=s: (pat.sleeve(p, side) > 1e-4) & (p[:, 0] * s > 0) & (p[:, 2] < sleeve_axis(pat, p, side)[:, 2])  # noqa: E731
        sv = snap(sv, st, lambda p, side=side: pat.under(p, side), lower)
    c = sv[st].mean(1)
    panel = np.where(pat.side(c) > 0, np.where(pat.yoke(c) > 0, 2, 1), 0)
    panel = np.where(sleeve(c) > 0, np.where(c[:, 0] > 0, 3, 4), panel)
    return dict(v=sv, t=st, panel=panel, cut=cut, pattern=pat)


def sleeve_axis(pat, p, side):
    sh, el, wr = pat.up[side]
    t = np.clip((p - sh) @ (el - sh) / ((el - sh) @ (el - sh)), 0, 1)[:, None]
    u = np.clip((p - el) @ (wr - el) / ((wr - el) @ (wr - el)), 0, 1)[:, None]
    return np.where(t >= 1, el + (wr - el) * u, sh + (el - sh) * t)


# ---- the trousers ----

class TrouserPattern:
    def __init__(self, rig):
        self.leg = {s: (rig.head[f"UpperLeg_{s}"], rig.head[f"LowerLeg_{s}"], rig.head[f"Foot_{s}"]) for s in "LR"}

    def waist(self, p):                             # > 0 above the waistband's top
        return p[:, 2] - (1.035 + 0.25 * np.clip(p[:, 1], -0.1, 0.1) * 0.4)

    def ankle(self, p):                             # > 0 below the leg's end
        return 0.034 - 0.16 * np.clip(p[:, 1], -0.09, 0.06) - p[:, 2]

    def centre(self, p):                            # > 0 on the left leg
        return p[:, 0]

    def out(self, p):                               # > 0 behind the side seams
        q = np.clip((p[:, 2] - 0.07) / 0.85, 0, 1)
        return p[:, 1] - (0.004 * q - 0.018 * (1 - q) - 0.020 * np.sin(np.pi * q))

    def yoke(self, p):
        return p[:, 2] - (0.955 - 0.28 * np.abs(p[:, 0]) + 0.02)


def both_shoes(rig):
    vs, ts, k = [], [], 0
    for side in "LR":
        m, length = shoes.frame(rig, side)
        v, t = shoes.solid(length)
        vs.append(shoes.place(v, m, side))
        ts.append((t if side == "L" else t[:, ::-1]) + k)
        k += len(v)
    return np.concatenate(vs), np.concatenate(ts)


def cut_trousers(base, rig, edge, shod):
    v = rig.v[:BODY]
    tri = triangles([f for f, g in zip(base.faces, base.fgroup) if g == "body"])
    body, shoe = Skin(v, tri), Skin(*shod)
    leg = sum(rig.w[:BODY, rig.i[f"{n}_{s}"]] for n in ("UpperLeg", "UpperLegTwist", "LowerLeg") for s in "LR")
    arm = sum(rig.w[:BODY, i] for n, i in rig.i.items() if n.startswith(ARMS))
    pat = TrouserPattern(rig)
    hulls = {}
    for s, sx in (("L", 1), ("R", -1)):
        pts = v[(leg > 0.5) & (v[:, 0] * sx > 0) & (v[:, 2] > 0.06)]
        pts = np.concatenate([pts, shod[0][(shod[0][:, 0] * sx > 0) & (shod[0][:, 2] > 0.054)]])
        hulls[s] = Hull(pts, 0.02, 0.86, lambda z: 0.009 + 0.006 * step(0.50, 0.12, z), hang=0.30, hang_length=0.34)
    hips = Hull(v[(arm < 0.3) & (v[:, 2] > 0.80) & (v[:, 2] < 1.10)], 0.82, 1.08, lambda z: 0.007 + 0.006 * step(1.0, 0.9, z), hang=0.25, hang_length=0.1)

    def field(p):
        d = np.where((p[:, 2] < 0.12) | (p[:, 2] > 1.07), 1e3, body(p) - (0.006 + 0.005 * step(0.95, 0.6, p[:, 2])))
        d = np.where((p[:, 2] < 0.10) & (p[:, 2] > 0.036), np.minimum(d, shoe(p) - 0.006), d)
        for s, sx in (("L", 1), ("R", -1)):
            h = hulls[s](p)
            h = np.maximum(h, p[:, 2] - 0.80)
            h = np.maximum(h, -(p[:, 0] * sx) + 0.004)
            d = smin(d, h, 0.02)
        t = np.maximum(hips(p), np.maximum(p[:, 2] - 1.06, 0.868 - p[:, 2]))
        return smin(d, t, 0.025)

    sv, st = surface(field, np.array([-0.34, -0.24, 0.0]), np.array([0.34, 0.24, 1.08]), 0.0075)
    sv, st = even(sv, st, edge)
    sv = snap(sv, st, pat.waist)
    sv = snap(sv, st, pat.ankle)
    c = sv[st].mean(1)
    sv, st = largest(*keep(sv, st, (pat.waist(c) < 0) & (pat.ankle(c) < 0)))
    sv = snap(sv, st, pat.centre, lambda p: p[:, 2] > 0.80)
    sv = snap(sv, st, pat.out, lambda p: np.abs(p[:, 0]) > 0.004)
    c = sv[st].mean(1)
    panel = (c[:, 0] > 0) * 1 + (pat.out(c) > 0) * 2
    return dict(v=sv, t=st, panel=panel, cut=None, pattern=pat)


# ---- hanging it ----

def nearest_weights(rig, src, pts, k=6, t=None, soft=0):
    d, i = cKDTree(src).query(pts, k=k)
    x = 1.0 / np.maximum(d, 1e-4) ** 2
    x /= x.sum(1, keepdims=True)
    w = np.einsum("nk,nkb->nb", x, rig.w[:BODY][i])
    if t is not None:                               # cloth bends more softly than skin
        from scipy.sparse import coo_matrix, diags
        e = np.concatenate([t[:, [0, 1]], t[:, [1, 2]], t[:, [2, 0]]])
        a = coo_matrix((np.ones(len(e) * 2), (np.r_[e[:, 0], e[:, 1]], np.r_[e[:, 1], e[:, 0]])), shape=(len(pts),) * 2).tocsr()
        a = diags(1 / np.asarray(a.sum(1)).ravel()) @ a
        for _ in range(soft):
            w = 0.5 * w + 0.5 * (a @ w)
    return w / w.sum(1, keepdims=True)


def add_mesh(bpy, name, v, faces):
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(p) for p in v], [], [tuple(int(i) for i in f) for f in faces])
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    return o


def keys(o, shapes, frames):
    """Plays the shapes one after another as shape keys, straight lines between them."""
    o.shape_key_add(name="Basis", from_mix=False)
    for n, s in enumerate(shapes):
        k = o.shape_key_add(name=f"k{n}", from_mix=False)
        k.data.foreach_set("co", np.asarray(s, np.float32).ravel())
    for n in range(len(shapes)):
        k = o.data.shape_keys.key_blocks[f"k{n}"]
        for m, fr in enumerate(frames):
            k.value = 1.0 if m == n else 0.0
            k.keyframe_insert("value", frame=fr)
    from bpy_extras import anim_utils
    act = o.data.shape_keys.animation_data.action
    for c in anim_utils.action_get_channelbag_for_slot(act, o.data.shape_keys.animation_data.action_slot).fcurves:
        for p in c.keyframe_points:
            p.interpolation = "LINEAR"


def hang(base, rig, g, extra=None, settle=36, move=44, steps=6, start=None, end=None, pin=None, settings=None, stretch=(1, 1, 1), twist=0.0):
    import bpy
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.frame_start, sc.frame_end = 1, settle + move + settle
    faces = [f for f, gr in zip(base.faces, base.fgroup) if gr == "body"]
    zero = dict(lift=0.0, forward=0.0, elbow=0.0)
    start, end = {**zero, **(start or {})}, {**zero, **(end or {})}
    poses = []
    for f in np.linspace(0, 1, steps):
        g_ = min(1.0, f * 1.6)
        turns = rig.arm_turns(**{k: start[k] * (1 - g_) + end[k] * g_ for k in zero})
        if twist:                                   # a turn of the chest and back leaves folds a still body never gets
            turns["Chest"] = S.rot([0, 0, 1], twist * np.sin(2 * np.pi * f))
        poses.append(rig.mats(turns))
    frames = [settle // 3 + int(round(i * move / (steps - 1))) for i in range(steps)]
    w = nearest_weights(rig, S.skin(rig.v[:BODY], rig.w[:BODY], poses[0]), g["v"], t=g["t"], soft=14)
    shapes_b, shapes_g = [], []
    bind = np.linalg.inv(np.einsum("nb,bij->nij", w, poses[0]))
    flat = np.einsum("nij,nj->ni", bind, np.c_[g["v"], np.ones(len(g["v"]))])[:, :3]     # back to the bind pose
    for m in poses:
        shapes_b.append(S.skin(rig.v[:BODY], rig.w[:BODY], m))
        shapes_g.append(S.skin(flat, w, m))
    body = add_mesh(bpy, "body", rig.v[:BODY], faces)
    keys(body, shapes_b, frames)
    body.modifiers.new("c", "COLLISION")
    body.collision.thickness_outer = 0.004
    body.collision.cloth_friction = 25
    if extra is not None:
        e = add_mesh(bpy, "extra", extra[0], extra[1])
        e.modifiers.new("c", "COLLISION")
        e.collision.thickness_outer = 0.003
    o = add_mesh(bpy, "cloth", g["v"], g["t"])
    keys(o, shapes_g, frames)
    vg = o.vertex_groups.new(name="pin")
    for i in np.where(pin > 0)[0]:
        vg.add([int(i)], float(pin[i]), "REPLACE")
    # the size it is cut to: a little larger than the solid, so there is cloth to fold
    rest = o.shape_key_add(name="rest", from_mix=False)
    c = g["v"].mean(0)
    rest.data.foreach_set("co", ((g["v"] - c) * np.array(stretch) + c).astype(np.float32).ravel())
    cl = o.modifiers.new("cloth", "CLOTH")
    s = cl.settings
    s.quality = 8
    s.mass = 0.25
    s.tension_stiffness = s.compression_stiffness = 18
    s.shear_stiffness = 6
    s.bending_stiffness = 0.35
    s.tension_damping = s.compression_damping = 8
    s.shear_damping = 6
    s.bending_damping = 0.5
    s.air_damping = 1.5
    s.vertex_group_mass = "pin"
    s.pin_stiffness = 1
    s.rest_shape_key = rest
    for k, x in (settings or {}).items():
        setattr(s, k, x)
    cl.collision_settings.collision_quality = 4
    cl.collision_settings.distance_min = 0.003
    cl.collision_settings.use_self_collision = True
    cl.collision_settings.self_distance_min = 0.0025
    cl.point_cache.frame_end = sc.frame_end
    dg = bpy.context.evaluated_depsgraph_get()
    for f in range(1, sc.frame_end + 1):
        sc.frame_set(f)
        if f % 20 == 0:
            print("  frame", f, "of", sc.frame_end, flush=True)
    me = o.evaluated_get(bpy.context.evaluated_depsgraph_get()).data
    out = np.zeros(len(me.vertices) * 3, np.float32)
    me.vertices.foreach_get("co", out)
    del dg
    posed = out.reshape(-1, 3).astype(float)
    back = np.linalg.inv(np.einsum("nb,bij->nij", w, poses[-1]))
    return np.einsum("nij,nj->ni", back, np.c_[posed, np.ones(len(posed))])[:, :3], w, posed


def boundary(t):
    e = np.sort(np.concatenate([t[:, [0, 1]], t[:, [1, 2]], t[:, [2, 0]]]), 1)
    u, n = np.unique(e, axis=0, return_counts=True)
    return u[n == 1]


def main():
    if "--even" in sys.argv:
        a, b, edge, rounds = sys.argv[sys.argv.index("--even") + 1:]
        r = np.load(a)
        v, t = even_here(r["v"], r["t"], float(edge), int(rounds))
        np.savez(b, v=v, t=t)
        return
    args = sys.argv[sys.argv.index("--") + 1:]
    base, rig, out = mhbase.Base(args[0]), S.Rig(args[1]), args[2]
    which = args[3] if len(args) > 3 else "both"
    edge = float(args[4]) / 1000 if len(args) > 4 else 0.008
    if which in ("both", "trousers"):
        shod = both_shoes(rig)
        g = cut_trousers(base, rig, edge, shod)
        pat = g["pattern"]
        pin = np.clip(1 - (-pat.waist(g["v"])) / 0.05, 0, 1) ** 0.5
        print("trousers", len(g["v"]), "points", flush=True)
        v, w, _ = hang(base, rig, g, extra=shod, settle=45, move=2, steps=2, pin=pin, stretch=(1.0, 1.0, 1.030),
                    settings=dict(bending_stiffness=0.7, tension_stiffness=25, compression_stiffness=25))
        np.savez_compressed(os.path.join(out, "trousers.npz"), v=v, cut=g["v"], t=g["t"], panel=g["panel"], w=w)
    if which in ("both", "shirt"):
        tr = np.load(os.path.join(out, "trousers.npz"))
        g = cut_shirt(base, rig, edge, tr["v"])
        pat = g["pattern"]
        p = g["v"]
        rim = np.unique(boundary(g["t"]))
        pin = np.zeros(len(p))
        neck = np.clip(1 + pat.neck(p) / 0.022, 0, 1) * (p[:, 2] > 1.38)
        pin = np.maximum(pin, neck)
        for side, s in (("L", 1), ("R", -1)):
            pin = np.maximum(pin, np.clip(1 + pat.cuff(p, side) / 0.018, 0, 1) * (p[:, 0] * s > 0.25))
        print("shirt", len(p), "points", len(rim), "on the rim", flush=True)
        v, w, posed = hang(base, rig, g, extra=(tr["v"], tr["t"]), start=dict(lift=CUT_LIFT), end=RELAX, pin=pin, stretch=(1.075, 1.05, 1.06), twist=13.0, steps=13, move=66, settle=32,
                           settings=dict(bending_stiffness=0.12, tension_stiffness=14, compression_stiffness=14, shear_stiffness=4))
        np.savez_compressed(os.path.join(out, "shirt.npz"), v=v, cut=p, t=g["t"], panel=g["panel"], w=w, posed=posed)


if __name__ == "__main__":
    main()
