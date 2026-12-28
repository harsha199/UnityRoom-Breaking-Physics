# check_items.py - each built object is as big as the one in the room: a part the cutter threw away shows here.
#   blender -b --factory-startup --python check_items.py -- <things dir> [id ...]
import os, sys
import bpy
from mathutils import Vector
here = os.path.dirname(os.path.abspath(__file__))
root = os.path.join(here, "../../../Assets/Models/Modelled")
args = sys.argv[sys.argv.index("--") + 1:]
things, ids = args[0], args[1:] or sorted(d for d in os.listdir(root) if d.startswith("wd_"))
def size(objs):
    pts = [o.matrix_world @ v.co for o in objs for v in o.data.vertices]
    return sorted(max(p[i] for p in pts) - min(p[i] for p in pts) for i in range(3))
def area(objs):                                   # in world units, whatever the object's scale
    total = 0.0
    for o in objs:
        for p in o.data.polygons:
            v = [o.matrix_world @ o.data.vertices[i].co for i in p.vertices]
            total += sum((v[k] - v[0]).cross(v[k + 1] - v[0]).length / 2 for k in range(1, len(v) - 1))
    return total
bad = []
# rebaked as one outer skin: inner and overlapping faces are gone on purpose
REBAKED = {"wd_chair", "wd_armchair", "wd_side_table", "wd_radio", "wd_video_camera", "wd_books", "wd_sconce",
           "wd_chandelier", "wd_clock", "wd_camera"}
for iid in ids:
    fbx = os.path.join(root, iid, iid + ".fbx")
    if not os.path.exists(fbx): bad.append(iid + " not built"); continue
    bpy.ops.wm.open_mainfile(filepath=os.path.join(things, "things.blend"))
    src = [o for o in bpy.data.objects if o.get("thing") == iid]
    bpy.context.view_layer.update()
    want, wa = size(src), area(src)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=fbx); bpy.context.view_layer.update()
    got_o = [bpy.data.objects[iid]]
    got, ga = size(got_o), area(got_o)
    if any(g < w * 0.9 or g > w * 1.12 + 0.03 for g, w in zip(got, want)) or (ga < wa * 0.6 and iid not in REBAKED):
        bad.append("%s size %s of %s, surface %d%%" % (iid, [round(x, 2) for x in got], [round(x, 2) for x in want], 100 * ga / wa))
    # golden wood stays golden: a clipped tint turns it olive
    tex = os.path.join(root, iid, "textures")
    for f in os.listdir(tex):
        if f.endswith((".jpg", ".png")):     # a failed bake leaves a black picture that breaks and tests like a good one
            img = bpy.data.images.load(os.path.join(tex, f)); px = list(img.pixels[0:])
            if max(max(px[0::4]), max(px[1::4]), max(px[2::4])) < 0.08: bad.append("%s %s is black" % (iid, f))
        if "veneergold" in f:
            img = bpy.data.images.load(os.path.join(tex, f)); px = list(img.pixels[:])
            r, g = sum(px[0::4]), sum(px[1::4])
            if r < g * 1.12: bad.append("%s %s is olive (red/green %.2f)" % (iid, f, r / g))
print("ITEMS", "OK" if not bad else "FAIL: " + "; ".join(bad))
