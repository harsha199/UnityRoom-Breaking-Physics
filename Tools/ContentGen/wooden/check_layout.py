# check_layout.py - every object that rests must have something under it, or it drops (and breaks) as the game starts.
#   blender -b --factory-startup --python check_layout.py -- <things dir>
import json, os, sys
import bpy
from mathutils import Vector
here = os.path.dirname(os.path.abspath(__file__))
bpy.ops.wm.open_mainfile(filepath=os.path.join(sys.argv[sys.argv.index("--") + 1], "things.blend"))
poses = json.load(open(os.path.join(here, "../../../Assets/_Project/Rooms/Wooden/layout.json")))
HUNG = {"wd_painting", "wd_shield", "wd_sconce", "wd_chandelier"}
bad = []
dg = bpy.context.evaluated_depsgraph_get()
fix = "--fix" in sys.argv
for i, p in enumerate(poses):
    if p["id"] in HUNG: continue
    if fix and p["id"] == "wd_flying_vase": p.update(x=0.75, y=7.9, z=0.87)   # the study hangs it mid-air: it stands on the desk
    z = p["z"]
    best = None
    for dx, dy in ((0, 0), (0.05, 0), (-0.05, 0), (0, 0.05), (0, -0.05)):
        origin = Vector((p["x"] + dx, p["y"] + dy, z + 0.03))
        for _ in range(20):                       # pass through the object itself
            hit, loc, _n, _f, ob, _m = bpy.context.scene.ray_cast(dg, origin, Vector((0, 0, -1)))
            if not hit or ob.get("thing") != p["id"]: break
            origin = loc - Vector((0, 0, 0.001))
        if hit:
            gap = z - loc.z
            best = gap if best is None else min(best, gap)
    if fix and best is not None and best > 0.005: p["z"] = z - best + 0.002; continue
    if best is None or best > 0.04: bad.append("%s #%d floats %s m" % (p["id"], i, "?" if best is None else round(best, 3)))
print("LAYOUT", "OK" if not bad else "FAIL: " + "; ".join(bad))
if fix: json.dump(poses, open(os.path.join(here, "../../../Assets/_Project/Rooms/Wooden/layout.json"), "w"), indent=1)
