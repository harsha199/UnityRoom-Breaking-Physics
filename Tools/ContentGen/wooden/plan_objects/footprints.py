# footprints.py - the outline on the floor of everything below head height, from the real models, as footprints.json.
#   blender -b --factory-startup --python footprints.py -- <out.json>
import json, math, os, sys
import bpy
from mathutils import Matrix, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
import scene_file as sf


def hull(pts):
    pts = sorted(set((round(x, 3), round(y, 3)) for x, y in pts))
    def half(ps):
        h = []
        for p in ps:
            while len(h) > 1 and (h[-1][0] - h[-2][0]) * (p[1] - h[-2][1]) - (h[-1][1] - h[-2][1]) * (p[0] - h[-2][0]) <= 0: h.pop()
            h.append(p)
        return h[:-1]
    return half(pts) + half(pts[::-1])


D = sf.docs(); out = []
for e in sf.items(D):
    if e["z"] > 1.0: continue
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=os.path.join(sf.ITEMS, e["id"], e["id"] + ".fbx")); bpy.context.view_layer.update()
    T = Matrix.Translation((e["x"], e["y"], e["z"])) @ Matrix.Rotation(math.radians(e["yaw"]), 4, "Z") @ Matrix.Scale(e["scale"], 4)
    v = [T @ o.matrix_world @ w.co for o in bpy.data.objects if o.type == "MESH" and "Shell" not in o.name for w in o.data.vertices]
    out.append(dict(id=e["id"], z=e["z"], floor=e["z"] < 0.1, hull=hull([(p.x, p.y) for p in v if p.z < 1.9])))
for name, l in sf.meshes(D).items():
    if "Log" in name:
        for v, _, _ in l: out.append(dict(id=name.replace(" (stand-in)", ""), z=0, floor=True, hull=hull([(p[0], p[1]) for p in v if p[2] < 1.9])))
json.dump(out, open(sys.argv[sys.argv.index("--") + 1], "w"))
for o in out: print("FOOT", o["id"], o["floor"], [min(p[0] for p in o["hull"]), max(p[0] for p in o["hull"]), min(p[1] for p in o["hull"]), max(p[1] for p in o["hull"])])
