"""Preview pictures in Blender, of exactly the meshes and textures the game gets (they are not the game's own lighting).
Run: python preview.py -- BODY.npz WORKDIR TEXDIR OUTDIR [light=studio|wood|neon] [samples=N] [scale=1.0] [level=0] [names...]"""
import math
import os
import pickle
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
import numpy as np  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402

import build  # noqa: E402,F401  (its Piece class is in the saved file)
import chains as C  # noqa: E402
import meshes as G  # noqa: E402
import poses as P  # noqa: E402
import shoes  # noqa: E402
import skeleton as S  # noqa: E402

UP = np.array([0, 0, shoes.SOLE])


class Nodes:
    """A small helper for building materials."""

    def __init__(self, name, tex):
        self.m = bpy.data.materials.new(name)
        self.m.use_nodes = True
        self.n, self.l, self.tex = self.m.node_tree.nodes, self.m.node_tree.links, tex

    def add(self, kind, **inputs):
        x = self.n.new("ShaderNode" + kind)
        for k, v in inputs.items():
            if isinstance(v, bpy.types.NodeSocket):
                self.l.new(v, x.inputs[k])
            elif hasattr(x, k):
                setattr(x, k, v)
            else:
                x.inputs[k].default_value = v
        return x

    def image(self, file, colour=False, uv=None):
        x = self.n.new("ShaderNodeTexImage")
        x.image = bpy.data.images.load(os.path.abspath(os.path.join(self.tex, file)), check_existing=True)
        x.image.colorspace_settings.name = "sRGB" if colour else "Non-Color"
        if uv is not None:
            self.l.new(uv, x.inputs["Vector"])
        return x

    def math(self, op, a, b=0.0, c=0.0):
        x = self.n.new("ShaderNodeMath")
        x.operation = op
        for i, v in enumerate((a, b, c)):
            if isinstance(v, bpy.types.NodeSocket):
                self.l.new(v, x.inputs[i])
            else:
                x.inputs[i].default_value = v
        return x.outputs[0]

    @property
    def main(self):
        return self.n["Principled BSDF"]


def skin(part, tex):
    k = Nodes("skin_" + part, tex)
    b = k.main
    k.l.new(k.image(f"{part}_color.png", True).outputs[0], b.inputs["Base Color"])
    nm = k.add("NormalMap")
    k.l.new(k.image(f"{part}_normal.png").outputs[0], nm.inputs["Color"])
    k.l.new(nm.outputs[0], b.inputs["Normal"])
    mask = k.image(f"{part}_mask.png")
    k.l.new(k.math("SUBTRACT", 1.0, mask.outputs[1]), b.inputs["Roughness"])
    b.inputs["Subsurface Weight"].default_value = 0.35
    b.inputs["Subsurface Radius"].default_value = (1, 0.35, 0.2)
    b.inputs["Subsurface Scale"].default_value = 0.004
    b.inputs["Specular IOR Level"].default_value = 0.4
    return k.m


def eyes(tex):
    k = Nodes("eyes", tex)
    k.l.new(k.image("eye_color.png", True).outputs[0], k.main.inputs["Base Color"])
    k.main.inputs["Roughness"].default_value = 0.30
    k.main.inputs["Coat Weight"].default_value = 1.0
    k.main.inputs["Coat Roughness"].default_value = 0.03
    return k.m


def cloth(name, tex, weave=0.0, rough=0.92, tile=60.0):
    k = Nodes(name, tex)
    k.l.new(k.image(f"{name}_color.png", True).outputs[0], k.main.inputs["Base Color"])
    base = k.image(f"{name}_normal.png")
    colour = base.outputs[0]
    if weave:
        uv = k.add("UVMap")
        mp = k.add("Mapping", Vector=uv.outputs[0], Scale=(tile, tile, tile))
        w = k.image("weave_normal.png", uv=mp.outputs[0])
        a, b = k.add("SeparateColor", Color=base.outputs[0]), k.add("SeparateColor", Color=w.outputs[0])
        red = k.math("ADD", a.outputs[0], k.math("MULTIPLY", k.math("SUBTRACT", b.outputs[0], 0.5), weave))
        green = k.math("ADD", a.outputs[1], k.math("MULTIPLY", k.math("SUBTRACT", b.outputs[1], 0.5), weave))
        colour = k.add("CombineColor", Red=red, Green=green, Blue=a.outputs[2]).outputs[0]
    nm = k.add("NormalMap", Color=colour)
    k.l.new(nm.outputs[0], k.main.inputs["Normal"])
    k.main.inputs["Roughness"].default_value = rough
    k.main.inputs["Specular IOR Level"].default_value = 0.15 if rough > 0.6 else 0.5
    return k.m


def hair(tex):
    k = Nodes("hair", tex)
    k.n.remove(k.main)
    out = k.n["Material Output"]
    c, dt = k.image("hair_color.png", True), k.image("hair_data.png")
    sep = k.add("SeparateColor", Color=dt.outputs[0])
    tan = k.add("Tangent", direction_type="UV_MAP", uv_map="UVMap")
    geo = k.add("NewGeometry")
    cr = k.n.new("ShaderNodeVectorMath")
    cr.operation = "CROSS_PRODUCT"
    k.l.new(geo.outputs["Normal"], cr.inputs[0])
    k.l.new(tan.outputs[0], cr.inputs[1])
    at = k.add("Attribute", attribute_name="open")
    dim = k.add("CombineColor", Red=at.outputs["Fac"], Green=at.outputs["Fac"], Blue=at.outputs["Fac"])

    def times(a, b):
        x = k.n.new("ShaderNodeMix")
        x.data_type, x.blend_type = "RGBA", "MULTIPLY"
        x.inputs[0].default_value = 1
        for v, i in ((a, 6), (b, 7)):
            if isinstance(v, tuple):
                x.inputs[i].default_value = (*v, 1)
            else:
                k.l.new(v, x.inputs[i])
        return x.outputs[2]
    tr = k.add("BsdfTranslucent", Color=c.outputs[0])
    dif = k.add("BsdfDiffuse", Color=c.outputs[0])
    mix = k.n.new("ShaderNodeMixShader")
    mix.inputs[0].default_value = 0.25
    k.l.new(dif.outputs[0], mix.inputs[1])
    k.l.new(tr.outputs[0], mix.inputs[2])

    def lobe(offset, rough, colour, own):
        h = k.add("BsdfHair", component="Reflection", RoughnessU=rough, RoughnessV=1.0)
        k.l.new(k.math("MULTIPLY_ADD", sep.outputs[0], 0.22, offset - 0.11), h.inputs["Offset"])
        k.l.new(cr.outputs[0], h.inputs["Tangent"])
        k.l.new(times(times(c.outputs[0], colour) if own else colour, dim.outputs[0]), h.inputs["Color"])
        return h.outputs[0]

    def plus(a, b):
        x = k.n.new("ShaderNodeAddShader")
        k.l.new(a, x.inputs[0])
        k.l.new(b, x.inputs[1])
        return x.outputs[0]
    s = plus(plus(mix.outputs[0], lobe(-0.06, 0.16, (0.075, 0.070, 0.062), False)), lobe(0.14, 0.34, (1.9, 1.75, 1.6), True))
    clear = k.add("BsdfTransparent")
    edge = k.n.new("ShaderNodeMapRange")
    edge.inputs[1].default_value, edge.inputs[2].default_value = 0.25, 0.6
    k.l.new(c.outputs[1], edge.inputs[0])
    m2 = k.n.new("ShaderNodeMixShader")
    k.l.new(edge.outputs[0], m2.inputs[0])
    k.l.new(clear.outputs[0], m2.inputs[1])
    k.l.new(s, m2.inputs[2])
    k.l.new(m2.outputs[0], out.inputs[0])
    return k.m


def plain(name, colour, rough=0.7):
    k = Nodes(name, "")
    k.main.inputs["Base Color"].default_value = (*colour, 1)
    k.main.inputs["Roughness"].default_value = rough
    return k.m


def materials(tex):
    return {"skin_head": skin("head", tex), "skin_hands": skin("hand", tex), "eyes": eyes(tex), "hair": hair(tex), "shirt": cloth("shirt", tex, 0.55),
            "trousers": cloth("trousers", tex, 0.45, tile=80.0), "shoes": cloth("shoes", tex, 0.0, 0.42)}


def put(pieces, mats, name="p", move=None):
    """Adds pieces to the scene; 'move' (4x4) places them."""
    out = []
    for i, p in enumerate(pieces):
        v, n = p.m.v, p.normals
        t, uv = p.m.t, p.m.uv
        if move is not None:
            v = (np.c_[v, np.ones(len(v))] @ move.T)[:, :3]
            n = n @ np.linalg.inv(move[:3, :3])
            if np.linalg.det(move[:3, :3]) < 0:
                t, uv, n = t[:, ::-1], uv[:, ::-1], n[:, ::-1]
        o = G.make(f"{name}{i}", v, t, uv.reshape(-1, 2))
        n = n / np.maximum(np.linalg.norm(n, axis=2, keepdims=True), 1e-9)
        o.data.normals_split_custom_set([tuple(x) for x in n.reshape(-1, 3)])
        o.data.materials.append(mats[p.material])
        if p.material == "hair":
            o.data.attributes.new("open", "FLOAT", "POINT").data.foreach_set("value", p.colours[:, 0].astype(np.float32))
        out.append(o)
    return out


def lamp(at, energy, size, to, colour=(1, 1, 1)):
    d = bpy.data.lights.new("lamp", "AREA")
    d.energy, d.size, d.color = energy, size, colour
    o = bpy.data.objects.new("lamp", d)
    o.location = at
    o.rotation_euler = (Vector(to) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.collection.objects.link(o)


def stage(light, samples):
    G.reset()
    sc = bpy.context.scene
    sc.world = bpy.data.worlds.new("w")
    sc.world.use_nodes = True
    bg = {"studio": (0.17, 0.18, 0.19), "wood": (0.075, 0.058, 0.040), "neon": (0.018, 0.016, 0.034)}[light]
    sc.world.node_tree.nodes["Background"].inputs[0].default_value = (*bg, 1)
    c = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    sc.collection.objects.link(c)
    sc.camera = c
    c.data.clip_start = 0.01
    sc.render.engine = "CYCLES"
    sc.cycles.samples = samples
    sc.cycles.use_denoising = True
    sc.cycles.transparent_max_bounces = 96
    sc.cycles.max_bounces = 6
    sc.view_settings.view_transform = "AgX"
    floor, wall = {"studio": ((0.30, 0.30, 0.30), (0.36, 0.37, 0.38)), "wood": ((0.20, 0.105, 0.050), (0.26, 0.145, 0.070)), "neon": ((0.055, 0.055, 0.065), (0.075, 0.075, 0.090))}[light]
    f = G.make("floor", [(-5, -5, 0), (5, -5, 0), (5, 5, 0), (-5, 5, 0)], [(0, 1, 2, 3)])
    f.data.materials.append(plain("floor", floor, 0.55))
    for i, (a, b) in enumerate((((-5, 5), (5, 5)), ((5, 5), (5, -5)), ((5, -5), (-5, -5)), ((-5, -5), (-5, 5)))):
        w = G.make(f"wall{i}", [(*a, 0), (*b, 0), (*b, 3.4), (*a, 3.4)], [(0, 1, 2, 3)])
        w.data.materials.append(plain(f"wall{i}", wall, 0.8))
    if light == "studio":
        lamp((1.8, -2.4, 2.9), 95, 0.9, (0, 0, 1.2))
        lamp((-2.0, -1.8, 2.2), 32, 1.4, (0, 0, 1.2))
        lamp((-1.7, 2.3, 2.8), 95, 0.8, (0, 0, 1.2))
        lamp((2.1, 2.0, 2.0), 38, 1.2, (0, 0, 1.2))
    elif light == "wood":
        for at in ((1.6, 1.5, 2.9), (-1.6, 1.5, 2.9), (1.6, -1.8, 2.9), (-1.6, -1.8, 2.9)):
            lamp(at, 62, 0.45, (at[0] * 0.6, at[1] * 0.6, 0), (1.0, 0.72, 0.42))
        lamp((-3.3, 0.2, 1.7), 45, 1.2, (0, 0, 1.2), (0.75, 0.86, 1.0))
    else:
        lamp((-3.2, 1.2, 2.3), 105, 1.6, (0, 0, 1.2), (1.0, 0.10, 0.62))
        lamp((3.2, 0.8, 2.3), 105, 1.6, (0, 0, 1.2), (0.10, 0.62, 1.0))
        lamp((0.4, -3.0, 2.8), 55, 1.2, (0, 0, 1.2), (0.62, 0.45, 1.0))
        lamp((0.2, 1.8, 3.1), 42, 0.7, (0, 0, 1.0), (1.0, 0.93, 0.86))
    return sc


def shot(path, at, to, fov, size, up=(0, 0, 1)):
    sc = bpy.context.scene
    at, to = Vector(at), Vector(to)
    f = (to - at).normalized()
    r = f.cross(Vector(up)).normalized()
    u = r.cross(f)
    sc.camera.matrix_world = Matrix(((r.x, u.x, -f.x, at.x), (r.y, u.y, -f.y, at.y), (r.z, u.z, -f.z, at.z), (0, 0, 0, 1)))
    # 'fov' is the angle up and down, as in Unity
    sc.camera.data.sensor_fit = "VERTICAL"
    sc.camera.data.angle = math.radians(fov)
    sc.render.resolution_x, sc.render.resolution_y = size
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)


def bat_object(bat):
    """The game's own bat, placed by a 4x4 in the bat's Unity axes."""
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=os.path.join(P.ROOT, "Assets", "Models", "PolyHaven", "baseball_bat", "baseball_bat.fbx"))
    new = [o for o in bpy.data.objects if o not in before]
    from_blender = np.eye(4)
    from_blender[:3, :3] = [[-1, 0, 0], [0, 0, 1], [0, -1, 0]]
    m = Matrix((bat @ from_blender).tolist())
    keep = [o for o in new if o.type == "MESH" and o.name.split(".")[0] == "baseball_bat"] or [o for o in new if o.type == "MESH"][:1]
    for o in new:
        if o in keep:
            w = o.matrix_world.copy()
            o.parent = None
            o.matrix_world = m @ w
        else:
            o.hide_render = True
    return keep


def first_person(arms, level, mats):
    """The bat at its resting place in front of the camera as SwingController holds it, with both arms on it."""
    g = P.grips()
    ex, ey = math.radians(-55), math.radians(25)
    rx = np.array([[1, 0, 0], [0, math.cos(ex), -math.sin(ex)], [0, math.sin(ex), math.cos(ex)]])
    ry = np.array([[math.cos(ey), 0, math.sin(ey)], [0, 1, 0], [-math.sin(ey), 0, math.cos(ey)]])
    hold = np.eye(4)                                            # Unity: the holder below the weapon
    # LookRotation(up, Cross(up, -lead)) with lead = +X of the model, turned back
    up, lead = np.array([0, 1.0, 0]), np.array([1.0, 0, 0])
    z = up
    y = np.cross(up, -lead)
    x = np.cross(y, z)
    look = np.stack([x, y, z], 1)
    hold[:3, :3] = look.T
    hold[:3, 3] = -(look.T @ np.array([0.000786, 0.09, 0.000169]))
    weapon = np.eye(4)
    weapon[:3, :3] = ry @ rx
    weapon[:3, 3] = (0.22, -0.32, 0.22)
    back = np.eye(4)
    back[:3, :3] = np.linalg.inv(P.TO_UNITY)
    eye = np.array([0, 0, 1.62])
    back[:3, 3] = eye
    bat = back @ weapon @ hold
    rig_names = [b["name"] for b in S.spec_bones()]
    fake = HandOnly(rig_names)
    for rec in (g["main"], g["off"]):
        h = np.eye(4)
        h[:3, :3] = P.quat(rec["rotation"]) @ np.diag([-1.0 if rec["mirrored"] else 1.0, 1, 1])
        h[:3, 3] = rec["position"]
        # the arm's file is in Blender axes: back to the hand's frame first
        to_hand = np.eye(4)
        to_hand[:3, :3] = [[-1, 0, 0], [0, 0, 1], [0, -1, 0]]
        put([p.posed(fake.mats(rec["curl"], rec["spread"])) for p in arms[level]], mats, "arm", bat @ h @ to_hand)
    bat_object(bat)
    return eye


class HandOnly:
    """The bones of hand_spec.json posed by the game's angles, in the arm file's axes (Blender, right hand)."""

    def __init__(self, names):
        self.names = names
        self.spec = {b["name"]: b for b in S.spec_bones()}
        self.h = np.array([[-1.0, 0, 0], [0, 0, -1], [0, 1, 0]])

    def mats(self, curl, spread):
        turns = {}
        for f, name in enumerate(P.FINGERS):
            for k in range(2 if name == "thumb" else 3):
                b = self.spec[f"{name}_{k + 1}"]
                lo, hi, slo, shi = b["limits"]
                r = S.rot(b["flexAxis"], np.clip(curl[f * 3 + k], lo, hi))
                if k == 0 and spread[f]:
                    r = r @ S.rot(b["spreadAxis"], np.clip(spread[f], slo, shi))
                turns[b["name"]] = self.h @ r @ self.h.T
        return S.pose_matrices(self.names, {n: self.h @ b["head"] for n, b in self.spec.items()}, {n: b["parent"] for n, b in self.spec.items()}, turns)


BODY_VIEWS = {
    "front": ((0, -4.2, 1.25), (0, 0, 0.90), 26, (900, 1300)), "back": ((0, 4.2, 1.35), (0, 0, 0.90), 26, (900, 1300)),
    "left": ((4.2, 0, 1.25), (0, 0, 0.90), 26, (900, 1300)), "right": ((-4.2, 0, 1.25), (0, 0, 0.90), 26, (900, 1300)),
    "back_three_quarter": ((-2.6, 3.0, 1.75), (0, 0, 0.92), 28, (900, 1300)),
    "back_waist_up": ((0.55, 2.3, 1.55), (0, 0, 1.27), 27, (1000, 1200)),
    "face": ((0.22, -1.05, 1.655), (0.0, -0.05, 1.635), 17.5, (1000, 1200)),
    "hair_behind": ((-0.35, 1.35, 1.70), (0, 0.02, 1.48), 26, (1000, 1200)),
    "head_side": ((1.5, -0.25, 1.68), (0, 0.0, 1.58), 24, (1000, 1200)),
    "shoulder": ((-0.75, 0.75, 1.62), (-0.12, 0.04, 1.33), 24, (1000, 1000)),
    "hem": ((-0.55, 1.1, 1.05), (-0.03, 0.04, 0.95), 24, (1000, 1000)),
    "leg": ((-0.9, 1.0, 0.62), (-0.10, 0, 0.42), 26, (1000, 1200)),
    "chest": ((0.35, -1.0, 1.42), (0.02, -0.06, 1.30), 24, (1000, 1000)),
    "ear": ((0.45, -0.42, 1.66), (0.06, 0.0, 1.64), 16, (900, 900)),
    "head_top": ((-0.25, 0.75, 2.45), (0, 0, 1.70), 20, (1000, 1000)),
    "heels": ((-0.75, 1.3, 0.42), (0, 0, 0.14), 24, (1000, 800)),
}


def main():
    a = sys.argv[sys.argv.index("--") + 1:]
    rig, work, tex, out = S.Rig(a[0]), a[1], a[2], a[3]
    opt = dict(x.split("=", 1) for x in a[4:] if "=" in x)
    names = [x for x in a[4:] if "=" not in x]
    light, samples, scale, level = opt.get("light", "studio"), int(opt.get("samples", 40)), float(opt.get("scale", 1)), int(opt.get("level", 0))
    tag = opt.get("tag", "")
    os.makedirs(out, exist_ok=True)
    sys.modules["__main__"].Piece = build.Piece
    levels, arms, _ = pickle.load(open(os.path.join(work, "built.pkl"), "rb"))
    C.add_bones(rig, pickle.load(open(os.path.join(work, "hair.pkl"), "rb"))[0])
    every = [p for g in levels[level].values() for p in g]

    def size(s):
        return tuple(int(x * scale) for x in s)

    def file(n):
        return os.path.abspath(os.path.join(out, f"{tag}{n}.png"))
    todo = [n for n in names if n in BODY_VIEWS]
    if todo:
        stage(light, samples)
        mats = materials(tex)
        m = rig.mats(P.relaxed(rig), UP)
        put([p.posed(m) for p in every], mats)
        for n in todo:
            shot(file(n), *BODY_VIEWS[n][:3], size(BODY_VIEWS[n][3]))
    if "third_person" in names or "bat_front" in names or "hands_bat" in names:
        stage(light, samples)
        mats = materials(tex)
        turns, bat, notes = P.with_bat(rig)
        put([p.posed(rig.mats(turns, UP)) for p in every], mats)
        bat = bat.copy()
        bat[:3, 3] += UP
        bat_object(bat)
        if "third_person" in names:                             # over the right shoulder, 2 m behind
            shot(file("third_person"), (-0.55, 1.95, 1.72), (-0.48, -3.0, 1.30), 55, size((1600, 900)))
        if "bat_front" in names:
            shot(file("bat_front"), (-1.2, -2.9, 1.5), (0, 0, 1.12), 34, size((1000, 1200)))
        if "hands_bat" in names:
            g = bat[:3, 3] + bat[:3, 1] * 0.15
            shot(file("hands_bat"), tuple(g + [-0.50, -0.42, 0.22]), tuple(g), 30, size((1200, 1000)))
    if "hands_open" in names:
        stage(light, samples)
        mats = materials(tex)
        put([p.posed(rig.mats(P.shown_open(rig), UP)) for p in every], mats)
        shot(file("hands_open"), (0, -1.12, 1.47), (0, -0.30, 1.47), 27, size((1500, 900)))
    if "first_person" in names or "first_person_hands" in names:
        stage(light, samples)
        mats = materials(tex)
        eye = first_person(arms, min(level, 1), mats)
        if "first_person" in names:
            shot(file("first_person"), tuple(eye), tuple(eye + [0, -1, 0]), 70, size((1600, 900)))
        if "first_person_hands" in names:
            shot(file("first_person_hands"), tuple(eye), (-0.20, -0.27, 1.62 - 0.30), 34, size((1200, 900)))


if __name__ == "__main__":
    main()
