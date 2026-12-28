# Re-renders the weapon-menu thumbnails from the weapons already in the kit (Part 2 Task 0.1), without rebuilding them.
# Run: blender -b --factory-startup --python Tools/ContentGen/blender/make_thumbnails.py -- <kit root> [ids,comma,separated]
import glob, json, os, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.dont_write_bytecode = True

import bpy  # noqa: E402
import weaponize  # noqa: E402


def main(argv):
    kit = argv[0]
    only = set(argv[1].split(",")) if len(argv) > 1 and argv[1] else None
    done = 0
    for mj in sorted(glob.glob(os.path.join(kit, "Assets", "Models", "**", "*.model.json"), recursive=True)):
        m = json.load(open(mj))
        thumb = (m.get("weapon") or {}).get("thumbnail")
        if not thumb or (only and m["id"] not in only):
            continue
        folder = os.path.dirname(mj)
        fbx = os.path.join(folder, m["id"] + ".fbx")
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.fbx(filepath=fbx)
        hidden = set(m.get("shell") or []) | {p["name"] for p in m.get("massParts") or []}
        meshes = [o for o in bpy.context.scene.objects if o.type == "MESH" and o.name.split(".")[0] not in hidden]
        weaponize.thumbnail(meshes, os.path.join(folder, thumb))
        print("thumbnail", m["id"], len(meshes), "meshes")
        done += 1
    print("made", done, "thumbnails")


if __name__ == "__main__":
    main(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
