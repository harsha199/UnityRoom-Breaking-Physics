# export_meshes.py - writes the real meshes of the calibration items as OBJ files in Unity axes, for X01 and Bullet.
#
#   blender -b --factory-startup --python export_meshes.py -- --models <Assets/Models> --out <data/meshes>
#
# For each id in calibration.json: <id>.obj holds every object of <id>.fbx (the visual model, its collision shells and
# its weapon mass parts) and <id>_Fractured.obj every piece of <id>_Fractured.fbx, each as its own "o" with its
# material slots as "usemtl s<k>" (a piece's skin and its interior faces). Points are in Unity axes, with the winding
# Unity's importer gives them, so the C# side sees what Unity would.
import argparse
import json
import os
import sys

import bpy

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "ContentGen", "blender"))
import units  # noqa: E402


def _args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument("--models", required=True)
    p.add_argument("--out", required=True)
    p.add_argument("--items", default=os.path.join(HERE, "calibration.json"))
    return p.parse_args(argv)


def _find(models, name):
    for root, _, files in os.walk(models):
        if name in files:
            return os.path.join(root, name)
    return None


def _import(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=path, axis_forward="-Z", axis_up="Y")
    bpy.context.view_layer.update()
    return sorted((o for o in bpy.context.scene.objects if o.type == "MESH"), key=lambda o: o.name)


def write_obj(objects, path):
    """Each object as "o name"; triangles grouped by material slot; Unity axes and winding."""
    lines = ["# Unity axes (metres). Written by export_meshes.py."]
    base = 1
    for ob in objects:
        me = ob.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh()
        me.calc_loop_triangles()
        m = ob.matrix_world
        lines.append(f"o {ob.name}")
        for v in me.vertices:
            x, y, z = units.to_unity(m @ v.co)
            lines.append(f"v {x:.6f} {y:.6f} {z:.6f}")
        by_slot = {}
        for t in me.loop_triangles:
            by_slot.setdefault(t.material_index, []).append(t.vertices[:])
        for slot in sorted(by_slot):
            lines.append(f"usemtl s{slot}")
            for a, b, c in by_slot[slot]:
                # to_unity is a reflection, and Unity's importer reverses the winding to keep faces outward: so do we.
                lines.append(f"f {a + base} {c + base} {b + base}")
        base += len(me.vertices)
        ob.to_mesh_clear()
    with open(path, "w", encoding="utf-8") as f:
        f.write("\n".join(lines) + "\n")


def main():
    a = _args()
    os.makedirs(a.out, exist_ok=True)
    with open(a.items, encoding="utf-8") as f:
        ids = json.load(f)["items"]
    for item in ids:
        for name in (f"{item}.fbx", f"{item}_Fractured.fbx"):
            src = _find(a.models, name)
            if src is None:
                if name.endswith("_Fractured.fbx"):
                    continue
                raise SystemExit(f"{name} is not under {a.models}")
            objs = _import(src)
            write_obj(objs, os.path.join(a.out, name[:-4] + ".obj"))
            print(f"wrote {name[:-4]}.obj ({len(objs)} objects)")


main()
