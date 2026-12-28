# remat_pieces.py - 4.3: gives an item's existing broken pieces the materials of its rebuilt whole model.
#
#   blender -b --factory-startup --python remat_pieces.py -- <whole.fbx> <old _Fractured.fbx> <out _Fractured.fbx>
#
# The pieces, their names, their order and the glue graph stay exactly as calibrated against Bullet in 4.0/4.1; only
# each material slot is swapped for the whole model's material of the same name, so a broken plate shows the same
# glaze as the whole one. Prints "REMAT <pieces> pieces, <swapped> slots, max shift <m>" and checks nothing moved.
import os, sys
import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import breaklib as bl  # noqa: E402

whole, old, out = sys.argv[sys.argv.index("--") + 1:][:3]
base = lambda n: n.split(".")[0]

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=whole)
new = {}
for o in bpy.data.objects:
    if o.type == "MESH":
        for m in o.data.materials:
            if m: new.setdefault(base(m.name), m)
for o in list(bpy.data.objects):
    bpy.data.objects.remove(o)
for m in new.values():
    m.use_fake_user = True

bpy.ops.import_scene.fbx(filepath=old)
pieces = sorted((o for o in bpy.data.objects if o.type == "MESH"), key=lambda o: o.name)
before = {o.name: [tuple(o.matrix_world @ v.co) for v in o.data.vertices[:8]] for o in pieces}
swapped = 0
for o in pieces:
    for slot in o.material_slots:
        if slot.material and base(slot.material.name) in new and slot.material is not new[base(slot.material.name)]:
            slot.material = new[base(slot.material.name)]; swapped += 1
for o in pieces:
    o.name = base(o.name); o.data.name = o.name
bl.export_fbx(pieces, out)

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=out)
again = {o.name: o for o in bpy.data.objects if o.type == "MESH"}
shift = max((max(abs(a - b) for p, q in zip(before[n], [tuple(again[n].matrix_world @ v.co) for v in again[n].data.vertices[:8]]) for a, b in zip(p, q))
             for n in before), default=0.0)
assert set(again) == set(before), "piece names changed"
assert shift < 1e-4, f"pieces moved by {shift}"
print(f"REMAT {len(pieces)} pieces, {swapped} slots, max shift {shift:.2e}")
