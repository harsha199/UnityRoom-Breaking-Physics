# show_object.py - a built object as the game gets it (from its .fbx files): whole on the left, its pieces apart on the right.
#   python show_object.py <out.png> <id> [percent] [samples] [degrees its first wheel is turned] [side: seen from its right, whole only]     (needs bpy: pip install bpy, or Blender)
import json, math, os, sys
import bpy
from mathutils import Matrix, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, os.path.join(HERE, "plan_objects"))
sys.dont_write_bytecode = True
import looks
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
side = args[-1] == "side" and args.pop()
out, iid = args[:2]; pct, spp, turn = (args[2:] + ["100", "160", "0"][len(args) - 2:])[:3]
D = os.path.join(looks.KIT, "Assets", "Models", "Modelled", iid)
looks.clear()


def load(file):
    before = set(bpy.data.objects); bpy.ops.import_scene.fbx(filepath=os.path.join(D, file)); bpy.context.view_layer.update()
    return [o for o in bpy.data.objects if o not in before and o.type == "MESH"]


def dress(objs):
    """The FBX carries material names only: put the pictures on by name, as Unity does, and the shine on metal."""
    tex = os.path.join(D, "textures"); files = sorted(os.listdir(tex)) if os.path.isdir(tex) else []
    pick = lambda name, normal: next((f for f in files if ("_nor" in f.lower()) == normal and f.lower().startswith(name)), None)
    for m in {s.material for o in objs for s in o.material_slots if s.material}:
        name = m.name.split(".")[0].lower(); b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED"); nt = m.node_tree
        if name.startswith("interior_wood"): name = "oak_veneer_01"
        metal = name.startswith(("brass", "steel"))
        b.inputs["Metallic"].default_value = 1.0 if metal else 0.0; b.inputs["Roughness"].default_value = .26 if metal else .5
        c, n = pick(name, False) or (pick(iid, False) if "drawing" in name else None), pick(name.replace("gold", ""), True)
        if metal: continue
        if c: t = nt.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(os.path.join(tex, c)); nt.links.new(t.outputs[0], b.inputs["Base Color"])
        if n:
            t = nt.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(os.path.join(tex, n)); t.image.colorspace_settings.name = "Non-Color"
            k = nt.nodes.new("ShaderNodeNormalMap"); nt.links.new(t.outputs[0], k.inputs[1]); nt.links.new(k.outputs[0], b.inputs["Normal"])


def box(objs):
    p = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
    return Vector([min(v[i] for v in p) for i in range(3)]), Vector([max(v[i] for v in p) for i in range(3)])


whole = [o for o in load(iid + ".fbx") if "_Shell" not in o.name or bpy.data.objects.remove(o)]
machine = json.load(open(os.path.join(D, iid + ".model.json"))).get("machine")
if machine:                                                      # the same sums as GearTrain, in Blender's axes
    ratio, poses = [], []
    U = lambda v: Vector((-v["x"], -v["z"], v["y"]))
    about = lambda c, axis, deg: Matrix.Translation(c) @ Matrix.Rotation(math.radians(deg), 4, -axis) @ Matrix.Translation(-c)  # Unity turns the other way
    for w in machine["wheels"]:
        d = w["drivenBy"]; r = 1.0 if d < 0 else ratio[d] * (1 if w["sameShaft"] else -machine["wheels"][d]["teeth"] / w["teeth"]); ratio.append(r)
        o = bpy.data.objects[w["part"]]
        o.matrix_world = about(U(w["centre"]), U(w["axis"]), float(turn) * r) @ o.matrix_world
    for s in machine.get("swings", ()):
        a = s["angles"]; at = float(turn) * ratio[s["drivenBy"]] / 360 % 1 * len(a); k = int(at) % len(a); bend = a[k] + (a[(k + 1) % len(a)] - a[k]) * (at - int(at))
        poses.append((poses[s["carriedBy"]] if s["carriedBy"] >= 0 else Matrix.Identity(4)) @ about(U(s["centre"]), U(s["axis"]), bend))
        o = bpy.data.objects[s["part"]]; o.matrix_world = poses[-1] @ o.matrix_world
bpy.context.view_layer.update()
lo, hi = box(whole); size = hi - lo; mid = (lo + hi) / 2
if side:
    dress(whole); looks.backdrop(0.0); looks.camera(tuple(mid + Vector((-2.6, -.75, .35))), tuple(mid), 50); looks.studio_light(); looks.render(out, 1600, 1200, int(pct), int(spp)); sys.exit()
pieces = load(iid + "_Fractured.fbx"); aside = Vector((size.x * 1.75, 0, 0))
for p in pieces:
    a, b = box([p]); away = (a + b) / 2 - mid
    p.matrix_world = Matrix.Translation(aside + Vector((away.x * .75, away.y * 2.6, away.z * .75 + 0))) @ p.matrix_world
bpy.context.view_layer.update(); low = min(box([p])[0].z for p in pieces)
for p in pieces: p.matrix_world = Matrix.Translation((0, 0, .02 - low)) @ p.matrix_world
bpy.context.view_layer.update(); dress(whole + pieces)
a, b = box(whole + pieces); looks.backdrop(0.0); at = (a + b) / 2; far = max(b.x - a.x, (b.z - a.z) * 1.7)
looks.camera(tuple(at + Vector((.45, -1.62, .50)) * far), tuple(at - Vector((0, 0, .05 * far))), 52); looks.studio_light(); looks.render(out, 1600, 900, int(pct), int(spp))
