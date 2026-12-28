# render_breakables.py - each object whole (left) and apart into its real pieces (right), as a picture.
#   blender -b --factory-startup --python render_breakables.py -- <out dir> id [id ...]
import os, sys, math
import bpy
from mathutils import Vector
here = os.path.dirname(os.path.abspath(__file__))
args = sys.argv[sys.argv.index("--") + 1:]
out, ids = args[0], args[1:]
root = os.path.join(here, "../../../Assets/Models/Modelled")
def bounds(objs):
    pts = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
    return Vector([min(p[i] for p in pts) for i in range(3)]), Vector([max(p[i] for p in pts) for i in range(3)])
def load(path):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    new = [o for o in bpy.data.objects if o not in before]
    bpy.context.view_layer.update()
    return new
for iid in ids:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    whole = load(os.path.join(root, iid, iid + ".fbx"))
    for o in [o for o in whole if o.name != iid]: bpy.data.objects.remove(o)
    whole = [o for o in sc.collection.all_objects if o.type == "MESH"]
    lo, hi = bounds(whole); size = hi - lo; wide = max(size.x, size.y, size.z)
    pieces = [o for o in load(os.path.join(root, iid, iid + "_Fractured.fbx")) if o.type == "MESH"]
    mid = (lo + hi) / 2
    for p in pieces:
        a, b = bounds([p]); c = (a + b) / 2
        p.matrix_world.translation += (c - mid) * 0.7 + Vector((size.x * 1.2 + wide * 0.8, 0, 0))
    bpy.context.view_layer.update()
    # the FBX carries material names only (Unity assigns the textures), so put each colour map on by name
    tex = os.path.join(root, iid, "textures"); files = os.listdir(tex) if os.path.isdir(tex) else []
    colour = {f: f.lower().replace("gold", "") for f in files if "_diff" in f.lower() or "albedo" in f.lower() or (f.startswith("interior") and "_normal" not in f)}
    for m in bpy.data.materials:
        name = m.name.split(".")[0].lower()
        print("MAT", iid, m.name)
        keys = [f for f, l in colour.items() if l.startswith(name.replace("gold", ""))]
        if not keys and "interior" in name: keys = [f for f in colour if f.startswith("interior")]
        if not keys and len(colour) == 1: keys = list(colour)
        if not keys: continue
        m.use_nodes = True; nt = m.node_tree
        shader = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
        n = nt.nodes.new("ShaderNodeTexImage"); n.image = bpy.data.images.load(os.path.join(tex, keys[0]))
        nt.links.new(n.outputs["Color"], shader.inputs["Base Color"])
    a, b = bounds(whole + pieces); centre = (a + b) / 2; span = max(b.x - a.x, (b.z - a.z) * 1.78)
    cam = bpy.data.cameras.new("c"); cam.lens = 60
    c = bpy.data.objects.new("c", cam); sc.collection.objects.link(c); sc.camera = c
    d = Vector((0.18, -1.0, 0.38)).normalized()
    c.location = centre + d * span * 1.85
    c.rotation_euler = (-d).to_track_quat("-Z", "Y").to_euler()
    w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = (0.35, 0.33, 0.31, 1)
    for rot, e in (((0.8, 0.3, 0.3), 3.5), ((1.0, -0.6, -0.8), 1.2)):
        l = bpy.data.lights.new("s", "SUN"); l.energy = e; o = bpy.data.objects.new("s", l); sc.collection.objects.link(o); o.rotation_euler = rot
    sc.render.engine = "CYCLES"; sc.cycles.samples = 16; sc.cycles.use_denoising = False
    sc.render.resolution_x, sc.render.resolution_y = 960, 540
    sc.view_settings.view_transform = "Standard"
    sc.render.filepath = os.path.join(out, iid + ".png")
    bpy.ops.render.render(write_still=True)
    print("SHOT", iid, len(pieces))
