"""Fits the hand to every weapon (Task 6.2) and measures it. Run in Blender:
    blender -b --factory-startup --python Tools/ContentGen/blender/grip_fit.py -- [--only id,id] [--out DIR]

Everything is in Unity axes (the weapon's model space as the model.json manifests give it: long axis +Y, grip near y=0.09,
striking side +Z) except the mesh queries, which run on the imported Blender mesh through units.from_unity.

How a grip is found. The right hand's frame in the weapon is fixed by one convention (thumb up the handle, fingers forward,
back of the hand to the +X side): hand X = -weapon Y, hand Y = +weapon X, hand Z = +weapon Z. Then, for a few palm
distances / heights (a grid) the four fingers are closed one by one until the pad of the fingertip touches the surface (a scan
plus bisection on one curl value, tried with four ratios between the three joints), the thumb is placed by a small
grid search over its joint limits, and the candidate with the least total gap and poke wins. The off (left) hand is the same
fit against the weapon mirrored in X, then mirrored back (the left hand is the right hand model with scale.x = -1).
Output: Data/Hands/grips.json (what the game reads) and Data/Hands/grip_report.json (the measured gaps)."""
import glob
import json
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.dont_write_bytecode = True

import handspec as H  # noqa: E402

KIT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
DATA = os.path.join(KIT, "Assets", "_Project", "Data", "Hands")
MODELS = os.path.join(KIT, "Assets", "Models")

MM = 0.001
GAP_LIMIT = 4 * MM
POKE_LIMIT = 4 * MM
TOUCH = 0.0008          # a pad counts as touching when its surface point is within this of the mesh
PALM_Y = -0.011         # the palm's surface in the hand frame (the back of the hand is +Y)
PALM_POINTS = [(x, PALM_Y, z) for x in (-0.02, 0.0, 0.02) for z in (0.03, 0.05, 0.07)]
PROFILES = ((1.0, 1.0, 0.7), (0.7, 1.0, 0.85), (1.0, 0.75, 0.5), (0.5, 1.0, 1.0))
HAND_FINGERS = ["thumb"] + H.FINGERS

# kind, two-handed, how far above the main grip the off hand sits (metres)
PLAN = {
    "bowling_ball": ("ball_hold", True, 0.0),
    "football": ("ball_cradle", True, 0.0),
    "baseball_01": ("pickup", False, 0.0),
    "stone_a": ("pickup", False, 0.0),
    "stone_b": ("pickup", False, 0.0),
    "stone_c": ("pickup", False, 0.0),
    "chef_knife": ("knife_pinch", False, 0.0),
    "frying_pan": ("pan", False, 0.0),
    "iron_rod": ("bat", True, 0.115),
    "baseball_bat": ("bat", True, 0.115),
    "antique_katana_01": ("sword_two", True, 0.105),
    "wooden_handle_saber": ("power_wrap", False, 0.0),
    "machete": ("power_wrap", False, 0.0),
    "cross_pein_hammer": ("power_wrap", False, 0.0),
    "ornate_medieval_mace": ("power_wrap", False, 0.0),
    "ornate_war_hammer": ("hammer", True, 0.115),
    "sledgehammer_01": ("hammer", True, 0.115),
    "wooden_axe": ("hammer", True, 0.115),
    "crowbar_01": ("power_wrap", True, 0.115),
    "pipe_wrench": ("power_wrap", True, 0.105),
    "korean_fire_extinguisher_01": ("extinguisher", True, 0.0),
}
OFF_TARGET = {"korean_fire_extinguisher_01": (0.0, 0.2, 0.0)}   # the tank body, where the free hand steadies it


# ------------------------------------------------------------------------------------------------ small maths

def mat_cols(xh, yh, zh):
    return (xh, yh, zh)


def apply(cols, v):
    return (cols[0][0] * v[0] + cols[1][0] * v[1] + cols[2][0] * v[2],
            cols[0][1] * v[0] + cols[1][1] * v[1] + cols[2][1] * v[2],
            cols[0][2] * v[0] + cols[1][2] * v[1] + cols[2][2] * v[2])


def mirror_cols(cols):
    """M R M for M = diag(-1, 1, 1), as columns: column j is M(R(M e_j))."""
    sign = (-1.0, 1.0, 1.0)
    out = []
    for j in range(3):
        c = cols[j]
        out.append((-sign[j] * c[0], sign[j] * c[1], sign[j] * c[2]))
    return tuple(out)


def quat_from_cols(cols):
    """Unity quaternion (x, y, z, w) of the rotation whose columns are given."""
    m00, m10, m20 = cols[0]
    m01, m11, m21 = cols[1]
    m02, m12, m22 = cols[2]
    t = m00 + m11 + m22
    if t > 0:
        s = math.sqrt(t + 1.0) * 2
        w, x, y, z = 0.25 * s, (m21 - m12) / s, (m02 - m20) / s, (m10 - m01) / s
    elif m00 > m11 and m00 > m22:
        s = math.sqrt(1.0 + m00 - m11 - m22) * 2
        w, x, y, z = (m21 - m12) / s, 0.25 * s, (m01 + m10) / s, (m02 + m20) / s
    elif m11 > m22:
        s = math.sqrt(1.0 + m11 - m00 - m22) * 2
        w, x, y, z = (m02 - m20) / s, (m01 + m10) / s, 0.25 * s, (m12 + m21) / s
    else:
        s = math.sqrt(1.0 + m22 - m00 - m11) * 2
        w, x, y, z = (m10 - m01) / s, (m02 + m20) / s, (m12 + m21) / s, 0.25 * s
    return [x, y, z, w]


# right-hand frame in the weapon: hand X = -Y, hand Y = +X, hand Z = +Z
RIGHT = mat_cols((0.0, -1.0, 0.0), (1.0, 0.0, 0.0), (0.0, 0.0, 1.0))
# palm down on top of the object, fingers forward, thumb to the -X side: for stones and other things picked up from a surface
TOP = mat_cols((1.0, 0.0, 0.0), (0.0, 1.0, 0.0), (0.0, 0.0, 1.0))


# ------------------------------------------------------------------------------------------------ the target surface

from mathutils import Vector as _V  # noqa: E402
_RAY = _V((0.5774, 0.5774, 0.5774)).normalized()


class Surface:
    """Signed distance to a weapon's mesh (positive outside)."""

    def __init__(self, bvh):
        self.bvh = bvh

    def sd(self, p_unity):
        from mathutils import Vector
        import units
        p = Vector(units.from_unity(p_unity))
        loc, _nor, _i, dist = self.bvh.find_nearest(p)
        if loc is None:
            return 1.0
        return -dist if self.inside(p) else dist

    def inside(self, p):
        """Ray parity (some downloaded meshes have inconsistent normals, so the normal's sign cannot be trusted)."""
        o = p
        n = 0
        for _ in range(16):
            hit = self.bvh.ray_cast(o, _RAY)
            if hit[0] is None:
                break
            n += 1
            o = hit[0] + _RAY * 1e-5
        return n % 2 == 1


def load_surface(wid):
    import bpy
    from mathutils.bvhtree import BVHTree
    if wid == "pickup":
        bm_verts, polys = _uv_sphere(0.045, (0.0, 0.0, 0.0))
        return Surface(BVHTree.FromPolygons(bm_verts, polys)), (0.0, 0.0, 0.0), 0.045
    path = glob.glob(os.path.join(MODELS, "*", wid, wid + ".fbx"))[0]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=path)
    ob = next(o for o in bpy.data.objects if o.type == "MESH" and o.name == wid)
    me = ob.data
    me.calc_loop_triangles()
    mw = ob.matrix_world
    verts = [tuple(mw @ v.co) for v in me.vertices]
    tris = [tuple(t.vertices) for t in me.loop_triangles]
    if mw.determinant() < 0:
        tris = [(a, c, b) for a, b, c in tris]
    return Surface(BVHTree.FromPolygons(verts, tris)), None, None


def _uv_sphere(r, c, n=24):
    verts, polys = [], []
    import units
    for i in range(n + 1):
        th = math.pi * i / n
        for j in range(n):
            ph = 2 * math.pi * j / n
            u = (c[0] + r * math.sin(th) * math.cos(ph), c[1] + r * math.cos(th), c[2] + r * math.sin(th) * math.sin(ph))
            verts.append(tuple(units.from_unity(u)))
    for i in range(n):
        for j in range(n):
            a, b = i * n + j, i * n + (j + 1) % n
            polys.append((a, b, b + n))
            polys.append((a, b + n, a + n))
    return verts, polys


# ------------------------------------------------------------------------------------------------ the hand

BONES = H.build()
CHAINS = {"thumb": [b for b in BONES if b["name"].startswith("thumb")]}
for _f in H.FINGERS:
    CHAINS[_f] = [b for b in BONES if b["name"].startswith(_f + "_")]
MAXFLEX = {f: [b["limits"][1] for b in CHAINS[f]] for f in CHAINS}
SPREAD = {f: (CHAINS[f][0]["limits"][2], CHAINS[f][0]["limits"][3]) for f in CHAINS}


class Placement:
    def __init__(self, cols, origin, mirrored):
        self.cols, self.origin, self.mirrored = cols, origin, mirrored

    def to_weapon(self, p):
        """A point in the hand frame to the (real, unmirrored) weapon's Unity axes."""
        q = apply(self.cols, p)
        q = (q[0] + self.origin[0], q[1] + self.origin[1], q[2] + self.origin[2])
        return (-q[0], q[1], q[2]) if self.mirrored else q


def finger_pads(name, flex, spread):
    return H.pads(CHAINS[name], flex, spread)


def pad_sd(surface, place, name, flex, spread):
    """[(signed distance of each pad's surface point)], distal pads last two entries of H.pads' order."""
    out = []
    for point, _r in finger_pads(name, flex, spread):
        out.append(surface.sd(place.to_weapon(point)))
    return out


def curl_angles(name, s, profile):
    mx = MAXFLEX[name]
    return [min(mx[i], s * mx[i] * profile[i]) for i in range(len(mx))]


def fit_finger(surface, place, name, spread=0.0):
    """Closes one finger until its distal pad touches. Returns dict(flex, gap, poke, score)."""
    best = None
    for prof in PROFILES:
        def g(s):
            ds = pad_sd(surface, place, name, curl_angles(name, s, prof), spread)
            return min(ds[:2] if name != "thumb" else ds[:2]), ds
        # scan for the first touch, then bisect
        s_prev, s_hit = 0.0, None
        steps = 28
        for k in range(steps + 1):
            s = k / steps
            gap, _ds = g(s)
            if gap <= TOUCH:
                s_hit = s
                break
            s_prev = s
        if s_hit is None:
            s_star = 1.0
        elif s_hit == 0.0:
            s_star = 0.0
        else:
            lo, hi = s_prev, s_hit
            for _ in range(9):
                mid = 0.5 * (lo + hi)
                if g(mid)[0] <= TOUCH:
                    hi = mid
                else:
                    lo = mid
            s_star = hi
        flex = curl_angles(name, s_star, prof)
        ds = pad_sd(surface, place, name, flex, spread)
        gap = max(0.0, min(ds[:2]))
        poke = max(0.0, -min(ds))
        score = gap + 2.0 * poke
        if best is None or score < best["score"]:
            best = dict(flex=flex, gap=gap, poke=poke, score=score)
    return best


def fit_thumb(surface, place):
    best = None
    for f1 in range(0, 61, 10):
        for sp in (-20, -10, 0, 10, 20):
            for f2 in range(0, 81, 10):
                flex = [float(f1), float(f2)]
                ds = pad_sd(surface, place, "thumb", flex, float(sp))
                gap = max(0.0, min(ds[:2]))
                poke = max(0.0, -min(ds))
                score = gap + 2.0 * poke
                if best is None or score < best["score"]:
                    best = dict(flex=flex, spread=float(sp), gap=gap, poke=poke, score=score)
    return best


def palm_poke(surface, place):
    return max(0.0, -min(surface.sd(place.to_weapon(p)) for p in PALM_POINTS))


def estimate_radius(surface, target):
    """Mean distance from the target point to the surface in the plane of the handle (rays out in 16 directions)."""
    from mathutils import Vector
    import units
    c = Vector(units.from_unity(target))
    rs = []
    for k in range(16):
        a = 2 * math.pi * k / 16
        d_u = (math.cos(a), 0.0, math.sin(a))
        d = Vector(units.from_unity(d_u))
        hit = surface.bvh.ray_cast(c, d, 0.5)
        if hit[0] is not None:
            rs.append((hit[0] - c).length)
    return (sum(rs) / len(rs)) if rs else 0.02


def fit_hand(surface, target, mirrored, radius, frames=(RIGHT,), distances=None):
    """Best placement of one hand around the point `target` (Unity axes of the real weapon; mirrored hands are fitted
    in the mirror image of the weapon)."""
    tgt = (-target[0], target[1], target[2]) if mirrored else target
    best = None
    ds = distances or (radius + 0.004, radius + 0.008, radius + 0.012, radius + 0.016, radius + 0.020)
    for frame in frames:
        for D in ds:
            for zc in (0.025, 0.035, 0.045, 0.055, 0.065):
                for xc in (-0.008, 0.0, 0.008):
                    local = (xc, -D, zc)
                    off = apply(frame, local)
                    origin = (tgt[0] - off[0], tgt[1] - off[1], tgt[2] - off[2])
                    place = Placement(frame, origin, mirrored)
                    fingers = {n: fit_finger(surface, place, n) for n in H.FINGERS}
                    thumb = fit_thumb(surface, place)
                    pp = palm_poke(surface, place)
                    score = sum(f["score"] for f in fingers.values()) + thumb["score"] + 2.0 * pp
                    if best is None or score < best["score"]:
                        best = dict(score=score, place=place, fingers=fingers, thumb=thumb, palm_poke=pp, params=(D, zc, xc))
    return best


def hand_record(best):
    place = best["place"]
    cols = mirror_cols(place.cols) if place.mirrored else place.cols
    origin = (-place.origin[0], place.origin[1], place.origin[2]) if place.mirrored else place.origin
    curl = [best["thumb"]["flex"] + [0.0]] + [best["fingers"][f]["flex"] for f in H.FINGERS]
    spread = [best["thumb"]["spread"]] + [0.0] * 4
    gaps = [best["thumb"]["gap"]] + [best["fingers"][f]["gap"] for f in H.FINGERS]
    pokes = [best["thumb"]["poke"]] + [best["fingers"][f]["poke"] for f in H.FINGERS]
    rec = {"position": [round(v, 5) for v in origin], "rotation": [round(v, 5) for v in quat_from_cols(cols)],
           "mirrored": place.mirrored, "curl": [[round(v, 2) for v in row] for row in curl],
           "spread": [round(v, 2) for v in spread]}
    rep = {"maxGapMm": round(max(gaps) / MM, 2), "maxPokeMm": round(max(pokes + [best["palm_poke"]]) / MM, 2),
           "palmPokeMm": round(best["palm_poke"] / MM, 2), "gapsMm": [round(g / MM, 2) for g in gaps],
           "pokesMm": [round(p / MM, 2) for p in pokes], "jointsOutsideLimits": outside_limits(curl, spread)}
    return rec, rep


def measure_record(surface, rec):
    """Re-measures a saved hand record (as grips.json stores it) against the surface, independent of the fit that made it.
    Returns dict(maxGapMm, maxPokeMm, outside)."""
    from mathutils import Quaternion
    q = rec["rotation"]
    m = Quaternion((q[3], q[0], q[1], q[2])).to_matrix()
    cols = tuple(tuple(m[r][c] for r in range(3)) for c in range(3))
    if rec["mirrored"]:   # stored in real weapon axes: undo the mirror to evaluate in the fitting frame
        cols = mirror_cols(cols)
        origin = (-rec["position"][0], rec["position"][1], rec["position"][2])
    else:
        origin = tuple(rec["position"])
    place = Placement(cols, origin, rec["mirrored"])
    gaps, pokes = [], []
    for i, name in enumerate(HAND_FINGERS):
        n = len(CHAINS[name])
        ds = pad_sd(surface, place, name, rec["curl"][i][:n], rec["spread"][i])
        gaps.append(max(0.0, min(ds[:2])))
        pokes.append(max(0.0, -min(ds)))
    pokes.append(palm_poke(surface, place))
    return {"maxGapMm": max(gaps) / MM, "maxPokeMm": max(pokes) / MM, "outside": outside_limits(rec["curl"], rec["spread"])}


def flatten_record(rec):
    """JSON form of a hand record: curl as 15 numbers (thumb, index, middle, ring, pinky; three each), mirrored as a bool."""
    out = dict(rec)
    out["curl"] = [v for row in rec["curl"] for v in row]
    return out


def dump_grips(grips, path):
    """Writes grips.json as the game reads it: a list (Unity's JsonUtility has no dictionaries or nested arrays)."""
    items = []
    for wid in sorted(grips):
        g = grips[wid]
        item = {"id": wid, "kind": g["kind"], "twoHanded": g["twoHanded"], "main": flatten_record(g["main"])}
        item["off"] = flatten_record(g["off"]) if g["off"] else flatten_record(g["main"])   # unused when twoHanded is false
        items.append(item)
    with open(path, "w") as f:
        json.dump({"version": 1, "units": "metres, degrees, Unity axes; position and rotation place the wrist in the "
                   "weapon's model space; a mirrored hand is the right-hand model with scale.x = -1; curl is 15 numbers "
                   "in the order thumb, index, middle, ring, pinky, three joints each (the thumb's third is 0)",
                   "grips": items}, f, indent=1)


def load_grips(path):
    """grips.json (either form) as {id: {kind, twoHanded, main, off|None}} with curl as 5 rows of 3."""
    doc = json.load(open(path))
    raw = doc["grips"]
    items = raw if isinstance(raw, list) else [dict(v, id=k) for k, v in raw.items()]
    out = {}
    for it in items:
        def rec(r):
            if r is None:
                return None
            r = dict(r)
            if r["curl"] and not isinstance(r["curl"][0], list):
                r["curl"] = [r["curl"][i * 3:i * 3 + 3] for i in range(5)]
            return r
        two = bool(it["twoHanded"])
        out[it["id"]] = {"kind": it["kind"], "twoHanded": two, "main": rec(it["main"]), "off": rec(it["off"]) if two else None}
    return out


def outside_limits(curl, spread):
    bad = []
    for i, name in enumerate(HAND_FINGERS):
        chain = CHAINS[name]
        for k, b in enumerate(chain):
            lo, hi = b["limits"][0], b["limits"][1]
            if not (lo - 1e-6 <= curl[i][k] <= hi + 1e-6):
                bad.append("%s_%d" % (name, k + 1))
        lo, hi = chain[0]["limits"][2], chain[0]["limits"][3]
        if not (lo - 1e-6 <= spread[i] <= hi + 1e-6):
            bad.append("%s_1 spread" % name)
    return bad


# ------------------------------------------------------------------------------------------------ driver

def manifest_grip(wid):
    p = glob.glob(os.path.join(MODELS, "*", wid, wid + ".model.json"))[0]
    g = json.load(open(p))["weapon"]["grip"]
    return (g["x"], g["y"], g["z"])


def fit_weapon(wid):
    kind, two, rise = PLAN.get(wid, ("pickup", False, 0.0))
    surface, centre, rad = load_surface(wid)
    if wid == "pickup":
        main_t, radius = centre, rad
    else:
        main_t = manifest_grip(wid)
        radius = estimate_radius(surface, main_t)
    frames, dists = (RIGHT,), None
    if kind == "pickup":
        frames, dists = (RIGHT, TOP), tuple(0.012 + 0.008 * k for k in range(8))
    main = fit_hand(surface, main_t, False, radius, frames, dists)
    rec_main, rep_main = hand_record(main)
    entry = {"kind": kind, "twoHanded": bool(two), "main": rec_main, "off": None}
    report = {"main": rep_main, "off": None, "radiusMm": round(radius / MM, 1)}
    if two:
        off_t = OFF_TARGET.get(wid) or (main_t[0], main_t[1] + rise, main_t[2])
        radius_off = estimate_radius(surface, off_t) if wid in OFF_TARGET else radius
        off = fit_hand(surface, off_t, True, radius_off)
        rec_off, rep_off = hand_record(off)
        entry["off"], report["off"] = rec_off, rep_off
    return entry, report


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    only = None
    out = DATA
    if "--only" in args:
        only = args[args.index("--only") + 1].split(",")
    if "--out" in args:
        out = args[args.index("--out") + 1]
    os.makedirs(out, exist_ok=True)
    ids = list(PLAN) + ["pickup"]
    if only:
        ids = [i for i in ids if i in only]
    grips, reports = {}, {}
    for wid in ids:
        entry, rep = fit_weapon(wid)
        grips[wid], reports[wid] = entry, rep
        m = rep["main"]
        print("GRIP %-28s %-12s main gap %5.2f poke %5.2f mm%s" % (
            wid, entry["kind"], m["maxGapMm"], m["maxPokeMm"],
            "" if not rep["off"] else "  off gap %5.2f poke %5.2f" % (rep["off"]["maxGapMm"], rep["off"]["maxPokeMm"])))
        sys.stdout.flush()
    gp, rp = os.path.join(out, "grips.json"), os.path.join(out, "grip_report.json")
    if only and os.path.exists(gp):
        existing = load_grips(gp)
        old_rep = json.load(open(rp))["weapons"]
        existing.update(grips)
        grips = existing
        old_rep.update(reports)
        reports = old_rep
    dump_grips(grips, gp)
    with open(rp, "w") as f:
        json.dump({"version": 1, "limitsMm": {"gap": 4, "poke": 4}, "weapons": reports}, f, indent=1)


if __name__ == "__main__":
    main()
