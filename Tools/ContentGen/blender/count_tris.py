# Counts the triangles of every item's whole model (LOD0: what is on screen while it is intact), shells left out.
# Run: blender -b --factory-startup --python count_tris.py -- <kit>/Assets/Models <kit>/Tools/ContentGen/item_triangles.json
# W15 reads the result: the room's total must stay inside the High budget (spec section 6.12).
import bpy, json, os, sys

models, out = sys.argv[sys.argv.index("--") + 1:][:2]
result = {}
for root, _dirs, files in os.walk(models):
    for f in sorted(files):
        if not f.endswith(".fbx") or f.endswith("_Fractured.fbx"):
            continue
        item = f[:-4]
        bpy.ops.wm.read_factory_settings(use_empty=True)
        try:
            bpy.ops.import_scene.fbx(filepath=os.path.join(root, f))
        except Exception as e:  # noqa: BLE001
            print("FAILED", item, e)
            continue
        tris = 0
        for ob in bpy.data.objects:
            if ob.type != "MESH" or "_Shell" in ob.name:
                continue
            ob.data.calc_loop_triangles()
            tris += len(ob.data.loop_triangles)
        result[item] = tris
with open(out, "w") as fh:
    json.dump(dict(sorted(result.items())), fh, indent=1)
print("COUNTED", len(result), "items,", sum(result.values()), "triangles")
