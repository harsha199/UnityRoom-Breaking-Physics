"""Last stage: puts the parts together as the game wants them.
Run: python build.py -- BODY.npz WORKDIR TEXDIR OUTDIR
Writes player.fbx (one skeleton; head, hair and body meshes in three levels), player_arm_r.fbx (the first-person arm on the
bones of hand_spec.json, in two levels), player.json (counts, sizes, poses for the pictures) and copies the textures."""
import json
import os
import pickle
import shutil
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
import numpy as np  # noqa: E402
from mathutils import Vector  # noqa: E402
from scipy.spatial import cKDTree  # noqa: E402

import chains as C  # noqa: E402
import meshes as G  # noqa: E402
import poses as P  # noqa: E402
import shoes  # noqa: E402
import skeleton as S  # noqa: E402
import skinparts as K  # noqa: E402

LEVELS = ("High", "Medium", "Low")
# triangles per level
HEAD = (7100, 3900, 2100)
HAND = (1800, 1000, 560)        # one hand in third person
EYES = (1176, 560, 240)
LASHES = (448, 200, 0)
ARM = (4900, 2350)              # hand and forearm in first person
SLEEVE = (1050, 620)
MATERIALS = ("skin_head", "skin_hands", "eyes", "hair", "shirt", "trousers", "shoes")
SLEEVE_FROM_WRIST = 0.300
HIDDEN_FROM_WRIST = 0.200
SECOND = 0.5                    # skinparts.py has already made hands and faces finer where it matters: here only a nudge


def swap_sides(w, rig):
    out = w.copy()
    for n, i in rig.i.items():
        if n.endswith("_L"):
            j = rig.i[n[:-1] + "R"]
            out[:, i], out[:, j] = w[:, j], w[:, i]
    return out


def mirrored(m, rig):
    f = m.flipped()
    f.w = swap_sides(f.w, rig)
    return f


def corner_normals(m):
    return G.tangents(m)["normal"]


def take_normals(m, source, source_normals):
    """Normals of a lighter mesh, read off the mesh its normal map was made for, so the picture stays right."""
    p = source.v[source.t].reshape(-1, 3)
    c = source.v[source.t].mean(1)
    own = np.cross(m.v[m.t[:, 1]] - m.v[m.t[:, 0]], m.v[m.t[:, 2]] - m.v[m.t[:, 0]])
    own /= np.maximum(np.linalg.norm(own, axis=1, keepdims=True), 1e-12)
    # by place in the picture as well as in space: both sides of a cuff lie close together
    size = 0.35
    key = np.c_[p, source.uv.reshape(-1, 2) * size]
    q = np.c_[m.v[m.t].reshape(-1, 3), m.uv.reshape(-1, 2) * size]
    d, i = cKDTree(key).query(q, k=5)
    w = 1 / (d + 1e-5)
    n = (source_normals.reshape(-1, 3)[i] * w[..., None]).sum(1)
    n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)
    n = n.reshape(-1, 3, 3)
    bad = np.einsum("ijk,ik->ij", n, own) < 0.05
    n[bad] = np.repeat(own[:, None], 3, 1)[bad]
    del c
    return n


class Piece:
    """A mesh with a material and normals per corner."""

    def __init__(self, m, material, normals=None, colours=None):
        self.m, self.material = m, material
        self.normals = corner_normals(m) if normals is None else normals
        self.colours = np.ones((len(m.v), 2)) if colours is None else colours

    def flipped(self, rig):
        return Piece(mirrored(self.m, rig), self.material, self.normals[:, ::-1] * [-1, 1, 1], self.colours)

    def posed(self, mats):
        v = S.skin(self.m.v, self.m.w, mats)
        r = np.einsum("nb,bij->nij", self.m.w, mats[:, :3, :3])
        n = np.einsum("tcij,tcj->tci", r[self.m.t], self.normals)
        n /= np.maximum(np.linalg.norm(n, axis=2, keepdims=True), 1e-9)
        return Piece(G.M(v, self.m.t, self.m.uv, self.m.w, self.m.tag, self.m.extra), self.material, n, self.colours)


def lighter(m, n, normals, keep=None, factor=1.0):
    if n >= len(m.t):
        return m, normals
    r = G.reduce(m, n, keep=None if keep is None else np.minimum(keep, 0.9), factor=factor)
    if m.uv.shape[0] and keep is not None:
        r = G.true_to(r, m, thin=0.00012, folded=-0.35)
    return r, take_normals(r, m, normals)


def load(work):
    return {k: pickle.load(open(os.path.join(work, f"{k}.pkl"), "rb")) for k in ("skinlow", "garments", "hair", "eyes")}


def give_bones(rig, parts):
    """Adds the bones that move by themselves and makes every part's weights as wide as the new rig. Returns the chains."""
    gar, hair, eyes = parts["garments"], parts["hair"], parts["eyes"]
    made = C.add_bones(rig, hair[0])
    for lv in range(3):
        C.weigh_hair(hair[lv], rig, lv == 2)
        C.weigh_hem(gar["shirt"][lv], rig, gar["trousers"][0])
        for k in ("trousers", "shoes"):
            gar[k][lv].w = C.widen(gar[k][lv].w, rig)
    for m in (parts["skinlow"]["hand"], parts["skinlow"]["head"], eyes["eyes"], eyes["lashes"]):
        m.w = C.widen(m.w, rig)
    return made


ARM_BONES = ("UpperArm", "UpperArmTwist", "LowerArm", "LowerArmTwist")


def without_arms(p, rig):
    """The shirt in two: the body of it, and both sleeves (what hangs on the arm bones more than on the rest)."""
    on = p.m.w[:, [rig.i[f"{b}_{s}"] for b in ARM_BONES for s in "LR"]].sum(1)
    arm = on[p.m.t].mean(1) > 0.55

    def part(keep):
        m = p.m.part(keep)
        used, at = np.unique(p.m.t[keep], return_inverse=True)
        return Piece(m, p.material, p.normals[keep], p.colours[used] if len(m.v) == len(used) else None)
    whole, sleeves = part(~arm), part(arm)
    # her own eyes see the shirt without its arms: the armholes are closed, inside the sleeves where nobody else can see it
    own = {tuple(np.round(q, 7)) for q in p.m.v[np.unique(G.boundary(p.m.t))]}
    edges = G.boundary(whole.m.t)
    cut = edges[[not (tuple(np.round(whole.m.v[a], 7)) in own and tuple(np.round(whole.m.v[b], 7)) in own) for a, b in edges]]
    for side in (1, -1):
        whole = plugged(whole, cut[whole.m.v[cut[:, 0], 0] * side > 0], np.array([side * 0.9, 0.0, -0.44]), 0.012)
    return whole, sleeves


def plugged(p, edges, out, bulge):
    """The piece with one open ring closed by a fan, a little domed towards 'out'. It takes one plain spot of the cloth's picture."""
    m, ring = p.m, np.unique(edges)
    middle = m.v[ring].mean(0) + out * bulge
    t = np.c_[edges, np.full(len(edges), len(m.v))]
    way = np.cross(m.v[t[:, 1]] - m.v[t[:, 0]], middle - m.v[t[:, 0]]) @ out
    t[way < 0] = t[way < 0][:, [1, 0, 2]]
    at = m.uv[np.isin(m.t, ring).any(1)].reshape(-1, 2)
    at = at if len(at) else m.uv[:1].reshape(-1, 2)
    spot = at[np.argmin(np.linalg.norm(at - np.median(at, axis=0), axis=1))]
    new = G.M(np.r_[m.v, middle[None]], np.r_[m.t, t], np.r_[m.uv, np.tile(spot, (len(t), 3, 1))], np.r_[m.w, m.w[ring].mean(0)[None]],
              np.r_[m.tag, np.full(len(t), m.tag[0])], {k: np.r_[a, a[ring].mean(0)[None]] for k, a in m.extra.items()})
    return Piece(new, p.material, np.r_[p.normals, np.tile(out, (len(t), 3, 1))], np.r_[p.colours, p.colours[ring].mean(0)[None]])


def neck_plug(shirt, head):
    """Closes the collar below where the neck ends, inside the neck's own skin: seen only when the head is not drawn."""
    edges = G.boundary(head.t)
    at, todo, rings = {}, [tuple(e) for e in edges], []
    for a, b in todo:
        at.setdefault(a, []).append(b)
        at.setdefault(b, []).append(a)
    left = set(at)
    while left:
        ring, stack = set(), [next(iter(left))]
        while stack:
            k = stack.pop()
            if k in ring:
                continue
            ring.add(k)
            stack += at[k]
        left -= ring
        rings.append(np.array(sorted(ring)))
    low = min(rings, key=lambda q: head.v[q, 2].mean())
    v = head.v[low]
    middle = v.mean(0)
    order = np.argsort(np.arctan2(v[:, 1] - middle[1], v[:, 0] - middle[0]))[::max(1, len(low) // 20)]
    # it lies on the shoulders: as high as the cloth lets it, never above the skin around it
    ring = np.r_[v[order]]
    ring = middle + (ring - middle) * [0.97, 0.97, 1.0]
    n = len(shirt.m.v)
    edges = np.stack([np.arange(len(ring)), np.roll(np.arange(len(ring)), -1)], 1) + n
    m = shirt.m
    grown = G.M(np.r_[m.v, ring], m.t, m.uv, np.r_[m.w, head.w[low[order]]], m.tag, {k: np.r_[a, np.zeros((len(ring),) + a.shape[1:])] for k, a in m.extra.items()})
    p = Piece(grown, shirt.material, shirt.normals, np.r_[shirt.colours, np.ones((len(ring), shirt.colours.shape[1]))])
    chest = m.uv[(m.v[m.t].mean(1)[:, 2] > 1.20) & (m.v[m.t].mean(1)[:, 2] < 1.30) & (m.v[m.t].mean(1)[:, 1] > 0.05)].reshape(-1, 2)
    out = plugged_at(p, edges, np.array([0.0, 0.0, 1.0]), 0.0, chest[len(chest) // 2])
    return out


def plugged_at(p, edges, out, bulge, spot):
    q = plugged(p, edges, out, bulge) if len(edges) else p
    new = len(q.m.t) - len(p.m.t)
    q.m.uv[-new:] = spot
    return q


def body(rig, parts):
    """[{group: [Piece]}] for the three levels; groups: head, hair, arms (sleeves and hands), body (the rest)."""
    low, gar, hair, eyes = (parts[k] for k in ("skinlow", "garments", "hair", "eyes"))
    hand, wrist = low["hand"], np.linalg.inv(rig.hand["L"])
    seen = ((np.c_[hand.v, np.ones(len(hand.v))] @ wrist.T)[:, 2] > -HIDDEN_FROM_WRIST)[hand.t].any(1)      # the elbow never shows
    hn, dn = corner_normals(low["head"]), corner_normals(hand)[seen]
    hand = hand.part(seen)
    for a, b in (("UpperArm_L", "LowerArm_L"), ("UpperArmTwist_L", "LowerArm_L")):      # what shows below the cuff is all forearm
        hand.w[:, rig.i[b]] += hand.w[:, rig.i[a]]
        hand.w[:, rig.i[a]] = 0
    out = []
    for lv in range(3):
        g = {}
        m, n = lighter(low["head"], HEAD[lv], hn, K.head_keep(low["head"].v), SECOND)
        g["head"] = [Piece(m, "skin_head", n)]
        e, en = lighter(eyes["eyes"], EYES[lv], corner_normals(eyes["eyes"]))
        g["head"].append(Piece(e, "eyes", en))
        h = hair[lv]
        nn = np.stack([h.extra["nx"], h.extra["ny"], h.extra["nz"]], 1)
        nn /= np.linalg.norm(nn, axis=1, keepdims=True)
        rnd = np.random.default_rng(4).random(int(h.extra["card"].max()) + 1)
        g["hair"] = [Piece(h, "hair", nn[h.t], np.stack([np.clip(h.extra["open"], 0, 1), rnd[h.extra["card"].astype(int)]], 1))]
        if LASHES[lv]:
            la = eyes["lashes"]
            ln = np.stack([la.extra["nx"], la.extra["ny"], la.extra["nz"]], 1)
            ln /= np.maximum(np.linalg.norm(ln, axis=1, keepdims=True), 1e-9)
            if LASHES[lv] < len(la.t):
                la2 = G.reduce(la, LASHES[lv])
                ln = np.stack([la2.extra["nx"], la2.extra["ny"], la2.extra["nz"]], 1)
                ln /= np.maximum(np.linalg.norm(ln, axis=1, keepdims=True), 1e-9)
                la = la2
            g["hair"].append(Piece(la, "hair", ln[la.t], np.tile([0.0, 0.5], (len(la.v), 1))))
        m, n = lighter(hand, HAND[lv], dn, K.hand_keep(hand.v, rig), SECOND)
        left = Piece(m, "skin_hands", n)
        g["arms"] = [left, left.flipped(rig)]
        g["body"] = []
        for k in ("shirt", "trousers", "shoes"):
            base = gar[k][0]
            m = gar[k][lv]
            n = corner_normals(m) if lv == 0 or k == "shoes" else take_normals(m, base, corner_normals(base))
            p = Piece(m, k, n)
            if k == "shirt":
                p, sleeves = without_arms(p, rig)
                g["arms"].append(sleeves)
                p = neck_plug(p, g["head"][0].m)
            g["body"].append(p)
        out.append(g)
    return out


def arm(rig, parts):
    """The first-person arm (right), in the hand's own frame, weighted to the bones of hand_spec.json. Two levels."""
    low, shirt = parts["skinlow"]["hand"], parts["garments"]["shirt"][0]
    inv = np.linalg.inv(rig.hand["L"])
    names = [b["name"] for b in S.spec_bones()]
    dn, sn = corner_normals(low), corner_normals(shirt)
    q = (np.c_[shirt.v, np.ones(len(shirt.v))] @ inv.T)[:, :3]
    arm_w = shirt.w[:, [rig.i[n] for n in ("UpperArm_L", "UpperArmTwist_L", "LowerArm_L", "LowerArmTwist_L")]].sum(1)
    mine = (shirt.v[:, 0] > 0.2) & (arm_w > 0.6)
    keep = mine[shirt.t].all(1) & (q[:, 2] > -SLEEVE_FROM_WRIST)[shirt.t].any(1)
    sl, sln = shirt.part(keep), sn[keep]

    def straight(m, reach):
        """Moves the open end of the sleeve onto one plane across the arm, so it doesn't end in teeth."""
        z = (np.c_[m.v, np.ones(len(m.v))] @ inv.T)[:, 2]
        rim = np.zeros(len(z), bool)
        rim[G.boundary(m.t).ravel()] = True
        go = (z < -SLEEVE_FROM_WRIST) | (rim & (z < -SLEEVE_FROM_WRIST + reach))
        m.v[go] += ((-SLEEVE_FROM_WRIST - z)[:, None] * rig.hand["L"][:3, 2])[go]
        return m
    straight(sl, 0.0)
    out = []
    for lv in range(2):
        ps = []
        m, n = lighter(low, ARM[lv], dn, K.hand_keep(low.v, rig), SECOND)
        ps.append(Piece(m, "skin_hands", n))
        m, n = lighter(sl, SLEEVE[lv], sln)
        ps.append(Piece(straight(m, 0.020), "shirt", n))
        done = []
        for p in ps:
            w = np.zeros((len(p.m.v), len(names)))
            for j, b in enumerate(names):
                if b != "forearm":
                    w[:, j] = p.m.w[:, rig.i[f"{b}_L"]]
            w[:, 0] = np.clip(1 - w[:, 1:].sum(1), 0, 1)
            v = (np.c_[p.m.v, np.ones(len(p.m.v))] @ inv.T)[:, :3]
            nn = p.normals @ np.linalg.inv(rig.hand["L"][:3, :3]).T
            # hand frame (Unity axes, right hand) to Blender, a mirror
            v = np.stack([-v[:, 0], -v[:, 2], v[:, 1]], 1)
            nn = np.stack([-nn[..., 0], -nn[..., 2], nn[..., 1]], -1)
            t, uv = p.m.t, p.m.uv
            face = np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]])
            if np.einsum("ij,ij->i", face, nn.mean(1)).sum() < 0:
                t, uv, nn = t[:, ::-1], uv[:, ::-1], nn[:, ::-1]
            done.append(Piece(G.M(v, t, uv, w), p.material, nn))
        out.append(done)
    return out, names


# ---- FBX ----

def four(w):
    """At most four bones per point, as the game's skinning uses."""
    w = w.copy()
    cut = np.sort(w, 1)[:, -4][:, None]
    w[w < np.maximum(cut, 0.004)] = 0
    return w / np.maximum(w.sum(1, keepdims=True), 1e-9)


def blender_object(name, pieces, names, arm_object, lift=0.0):
    m = G.join([G.M(p.m.v + [0, 0, lift], p.m.t, p.m.uv, p.m.w, None) for p in pieces])
    o = G.make(name, m.v, m.t, m.uv.reshape(-1, 2))
    me = o.data
    mats = []
    for p in pieces:
        if p.material not in mats:
            mats.append(p.material)
            me.materials.append(bpy.data.materials.get(p.material) or bpy.data.materials.new(p.material))
    me.polygons.foreach_set("material_index", np.concatenate([np.full(len(p.m.t), mats.index(p.material)) for p in pieces]).astype(np.int32))
    if any(p.colours.min() < 1 for p in pieces):
        c = np.concatenate([np.c_[p.colours, np.zeros(len(p.colours)), np.ones(len(p.colours))] for p in pieces])
        a = me.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
        # stored without a colour curve: these are numbers, not colours
        flat = c[m.t.reshape(-1)].astype(np.float32)
        a.data.foreach_set("color_srgb", flat.ravel())
    w = four(m.w)
    for j, b in enumerate(names):
        idx = np.where(w[:, j] > 0)[0]
        if len(idx):
            g = o.vertex_groups.new(name=b)
            for i in idx:
                g.add([int(i)], float(w[i, j]), "REPLACE")
    me.normals_split_custom_set([tuple(n) for n in np.concatenate([p.normals for p in pieces]).reshape(-1, 3)])
    mod = o.modifiers.new("Armature", "ARMATURE")
    mod.object = arm_object
    o.parent = arm_object
    return o


def armature(name, bones):
    """bones: [(name, parent, head, tail, roll axis)]"""
    data = bpy.data.armatures.new(name)
    o = bpy.data.objects.new(name, data)
    bpy.context.scene.collection.objects.link(o)
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.mode_set(mode="EDIT")
    made = {}
    for n, parent, head, tail, z in bones:
        b = data.edit_bones.new(n)
        b.head, b.tail = Vector(head), Vector(tail)
        if z is not None:
            b.align_roll(Vector(z))
        if parent:
            b.parent = made[parent]
        made[n] = b
    bpy.ops.object.mode_set(mode="OBJECT")
    return o


def save_fbx(path, objects):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objects:
        o.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH", "ARMATURE"}, apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
        bake_space_transform=True, axis_forward="-Z", axis_up="Y", use_mesh_modifiers=False, mesh_smooth_type="OFF", colors_type="LINEAR",
        add_leaf_bones=False, bake_anim=False, path_mode="RELATIVE", embed_textures=False)


def skeleton(rig, chains, parts, k):
    """What the game's movement code needs to know, in its own axes: rest places of the bones, the chains, the solid shapes,
    the soles and the eyes. 'k' lifts everything by the sole."""
    def u(p):
        return [round(float(x), 5) for x in P.TO_UNITY @ (np.asarray(p, float) + k)]
    shoe = parts["garments"]["shoes"][0].v
    left = shoe[shoe[:, 0] > 0]
    sole = left[left[:, 2] < left[:, 2].min() + 0.006]
    middle = float(sole[:, 0].mean())
    eyes = parts["eyes"]["eyes"].v
    return {
        "bones": [{"name": n, "parent": rig.parent[n] or "", "head": u(rig.head[n]), "tail": u(rig.tail[n])} for n in rig.names],
        "chains": [{"name": c["name"], "kind": c["kind"], "bones": c["bones"], "end": u(c["end"]), "low": bool(c["low"])} for c in chains],
        "solids": [{"bone": b, "a": u(p), "b": u(q), "radius": r, "kind": kind} for kind, group in (("hair", C.SOLID), ("hem", C.THIGH)) for b, p, q, r in group],
        "heelLeft": u([middle, sole[:, 1].max(), left[:, 2].min()]), "toeLeft": u([middle, sole[:, 1].min(), left[:, 2].min()]),
        "eyesMiddle": u([0, eyes[:, 1].mean() - 0.012, eyes[:, 2].mean()]),
        "hands": [hand_frame(rig, side, u) for side in "LR"],
    }


def hand_frame(rig, side, u):
    """Where the hand of hand_spec.json sits on the resting body, as the game places a hand: a turn, and a mirror for the left one."""
    m = P.TO_UNITY @ rig.hand[side][:3, :3]
    if side == "L":
        m = m @ np.diag([-1.0, 1, 1])
    return {"side": side, "position": u(rig.hand[side][:3, 3]), "rotation": [round(float(x), 6) for x in P.to_quat(m)]}


def count(pieces):
    return sum(len(p.m.t) for p in pieces)


def main():
    a = sys.argv[sys.argv.index("--") + 1:]
    rig, work, tex, out = S.Rig(a[0]), a[1], a[2], a[3]
    os.makedirs(os.path.join(out, "textures"), exist_ok=True)
    G.reset()
    parts = load(work)
    chains = give_bones(rig, parts)
    levels = body(rig, parts)
    arms, names = arm(rig, parts)
    facts = {"version": 1, "heightMetres": 1.75, "soleMetres": shoes.SOLE, "levels": [], "arms": [], "materials": list(MATERIALS)}
    for lv, g in zip(LEVELS, levels):
        by = {}
        for ps in g.values():
            for p in ps:
                by[p.material] = by.get(p.material, 0) + len(p.m.t)
        facts["levels"].append({"level": lv, "triangles": sum(by.values()), "parts": [{"material": k, "triangles": by[k]} for k in MATERIALS if k in by]})
        print(lv, sum(by.values()), by)
    for lv, ps in zip(("High", "Low"), arms):
        facts["arms"].append({"level": lv, "trianglesBothArms": 2 * count(ps)})
        print("arms", lv, 2 * count(ps))
    # the character
    k = np.array([0, 0, shoes.SOLE])
    bones = [(n, rig.parent[n], rig.head[n] + k, rig.tail[n] + k, None) for n in rig.names]
    order, seen = [], set()
    while len(order) < len(bones):
        for b in bones:
            if b[0] not in seen and (b[1] is None or b[1] in seen):
                order.append(b)
                seen.add(b[0])
    ao = armature("Player", order)
    objs = [ao]
    for lv, g in zip(LEVELS, levels):
        for name in ("body", "arms", "head", "hair"):
            objs.append(blender_object(f"{name.capitalize()}_{lv}", g[name], rig.names, ao, shoes.SOLE))
    save_fbx(os.path.join(out, "player.fbx"), objs)
    # the arm
    for o in objs:
        bpy.data.objects.remove(o)
    sb = [(b["name"], b["parent"], S.spec_to_blender(b["head"], "R"), S.spec_to_blender(b["tail"], "R"), None) for b in S.spec_bones()]
    ao = armature("PlayerArm", sb)
    objs = [ao] + [blender_object(f"Arm_{lv}", ps, names, ao) for lv, ps in zip(("High", "Low"), arms)]
    save_fbx(os.path.join(out, "player_arm_r.fbx"), objs)
    facts.update(skeleton(rig, chains, parts, k))
    # poses for the pictures
    bat_turns, bat, notes = P.with_bat(rig)
    print("bat pose", notes)
    bu = P.TO_UNITY @ (bat[:3, 3] + k)
    br = P.TO_UNITY @ bat[:3, :3]
    facts["poses"] = [{"name": "relaxed", "bones": P.export(rig, P.relaxed(rig))}, {"name": "open", "bones": P.export(rig, P.shown_open(rig))},
                      {"name": "bat", "bones": P.export(rig, bat_turns)}]
    facts["bat"] = {"position": [round(float(x), 6) for x in bu], "rotation": [round(float(x), 6) for x in P.to_quat(br)]}
    import cv2
    ts = []
    for f in sorted(os.listdir(tex)):
        if not f.endswith(".png"):
            continue
        shutil.copyfile(os.path.join(tex, f), os.path.join(out, "textures", f))
        h, w = cv2.imread(os.path.join(tex, f), cv2.IMREAD_UNCHANGED).shape[:2]
        # ASTC 6x6 (iPhone): 16 bytes per 36 pixels; hair is finer, 4x4: 16 bytes per 16. Smaller copies for distance add a third.
        block = 16 if f.startswith("hair_color") else 36
        ts.append({"name": f, "width": w, "height": h, "megabytesIPhone": round(w * h * 16 / block * 4 / 3 / 1048576, 2)})
    facts["textures"] = ts
    facts["textureMegabytesIPhone"] = round(sum(t["megabytesIPhone"] for t in ts), 1)
    print("texture memory on iPhone", facts["textureMegabytesIPhone"], "MB")
    json.dump(facts, open(os.path.join(out, "player.json"), "w"), indent=1)
    pickle.dump((levels, arms, names), open(os.path.join(work, "built.pkl"), "wb"))


if __name__ == "__main__":
    main()
