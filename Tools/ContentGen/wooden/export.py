import bpy, sys, os, json, math, shutil, subprocess
TEX, MODELS, OUT, THINGS_DIR = sys.argv[sys.argv.index("--") + 1:]
os.makedirs(OUT, exist_ok=True); os.makedirs(THINGS_DIR, exist_ok=True)
here = os.path.dirname(os.path.abspath(__file__))
src = open(os.path.join(here, "study.py")).read()
src = src[:src.index("# ---- light ---")] + "# ---- light ---".replace("os.path.abspath(__file__)", repr(os.path.join(here, "study.py")))
JOIN = """
data, lo, hi = proto("book_encyclopedia_set_01")
tmp = []
for d, mw in data:
    o = bpy.data.objects.new("bk", d.copy()); sc.collection.objects.link(o); o.matrix_world = mw; tmp.append(o)
for o in bpy.context.view_layer.objects: o.select_set(False)
for o in tmp: o.select_set(True)
bpy.context.view_layer.objects.active = tmp[0]
bpy.ops.object.join()
j = bpy.context.view_layer.objects.active
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
tris = sum(len(p.vertices) - 2 for p in j.data.polygons)
md = j.modifiers.new("d", "DECIMATE"); md.ratio = 1200.0 / tris
mesh = bpy.data.meshes.new_from_object(j.evaluated_get(bpy.context.evaluated_depsgraph_get()))
mesh.name = "book_row"; bpy.data.objects.remove(j)
print("BOOKROW", tris, "->", sum(len(p.vertices) - 2 for p in mesh.polygons))
_proto[("book_encyclopedia_set_01", None)] = ([(mesh, Matrix.Identity(4))], lo, hi)
"""
assert "# rows of encyclopedias" in src
src = src.replace("TEX, MODELS, OUT = sys.argv[sys.argv.index(\"--\") + 1:]", "TEX, MODELS, OUT = sys.argv[sys.argv.index(\"--\") + 1:][:3]")
HOOK = '\n# ---- things that break: split out of the room, one mesh per kind, each place it stands recorded ----\nTHINGS, POSES, _open = {}, [], []\nKIND = {"fancy_picture_frame_02": "wd_painting", "concrete_cat_statue": "wd_cat", "dining_chair_02": "wd_chair",\n        "ArmChair_01": "wd_armchair", "side_table_tall_01": "wd_side_table", "Chandelier_01": "wd_chandelier",\n        "Television_01": "wd_tv", "television_02": "wd_tv_small", "vintage_radio_transceiver": "wd_radio",\n        "mantel_clock_01": "wd_clock", "Camera_01": "wd_camera", "vintage_video_camera": "wd_video_camera",\n        "antique_ceramic_vase_01": "wd_vase", "brass_candleholders": "wd_candelabra", "kite_shield": "wd_shield",\n        "industrial_wall_sconce": "wd_sconce", "book_encyclopedia_set_01": "wd_books"}\ndef _take(kind, before, rz, scale):\n    new = [o for o in sc.collection.objects if o not in before and o.type == "MESH"]\n    if not new: return\n    bpy.context.view_layer.update()\n    pts = [o.matrix_world @ Vector(c) for o in new for c in o.bound_box]\n    lo = [min(p[i] for p in pts) for i in range(3)]; hi = [max(p[i] for p in pts) for i in range(3)]\n    if kind == "wd_books" and lo[2] > 2.3: return        # out of reach: stays part of the shelves\n    first = kind not in THINGS\n    if first: THINGS[kind] = (new, rz, scale)\n    POSES.append(dict(id=kind, x=(lo[0] + hi[0]) / 2, y=(lo[1] + hi[1]) / 2, z=lo[2],\n                      yaw=math.degrees(rz - THINGS[kind][1]), scale=scale / THINGS[kind][2]))\n    if not first:\n        for o in new: bpy.data.objects.remove(o)\ndef _begin(kind): _open.append((kind, set(sc.collection.objects)))\ndef _end(): kind, before = _open.pop(); _take(kind, before, 0.0, 1.0)\n_place = place\ndef place(name, x, y, z, rz=0.0, s=1.0, pick=None, tilt=(0, 0), anchor="bottom"):\n    before = set(sc.collection.objects)\n    _place(name, x, y, z, rz, s, pick, tilt, anchor)\n    if not _open and name in KIND: _take(KIND[name], before, rz, s)\n'
MARKS = [('wd_desk', 'desk(0.12, 7.6, 2.55, 0.9)', 'place("concrete_cat_statue"'), ('wd_ladder', 'for yy in (3.55, 4.15):', '# ---- desk, seats'), ('wd_bench', 'B(-3.75, -2.95, 3.9, 4.55', 'place("brass_candleholders"'), ('wd_plant', 'place("potted_plant_02"', '# the vase mid-air'), ('wd_flying_vase', 'place("antique_ceramic_vase_01", 0.42', '# desk litter'), ('wd_basket', 'basket(-1.75, 5.7)', '# ---- light ---')]
for _k, _a, _b in MARKS:
    assert _a in src and _b in src, _k
    src = src.replace(_a, "_begin(%r)\n" % _k + _a, 1); src = src.replace(_b, "_end()\n" + _b, 1)
exec(src.replace("# rows of encyclopedias", JOIN + HOOK + "\n# rows of encyclopedias", 1))
def is_prop(o): return o.name.split(".")[0] in {k[0] for k in _proto}
taken = {o for objs, _, _ in THINGS.values() for o in objs}
bpy.data.libraries  # things go to their own file
for kind, (objs, _, _) in THINGS.items():
    for o in objs: o["thing"] = kind
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(THINGS_DIR, "things.blend"), copy=True)
json.dump(POSES, open(os.path.join(OUT, "layout.json"), "w"), indent=1)
for o in list(taken): bpy.data.objects.remove(o)
print("THINGS", {k: sum(1 for p in POSES if p["id"] == k) for k in THINGS})
scene = list(sc.collection.objects)
props = [o for o in scene if o.type == "MESH" and is_prop(o)]
arch = [o for o in scene if o.type == "MESH" and not is_prop(o)]

# architecture: bevels applied, one object per material
for o in bpy.context.view_layer.objects: o.select_set(False)
groups = {}
for o in arch:
    groups.setdefault(o.data.materials[0].name if o.data.materials else "none", []).append(o)
joined = []
for name, objs in groups.items():
    for o in objs:
        for md in o.modifiers:
            if md.type == "BEVEL": md.segments = 1
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.convert(target="MESH")
    if len(objs) > 1: bpy.ops.object.join()
    j = bpy.context.view_layer.objects.active; j.name = "arch_" + name; joined.append(j)
    for o in bpy.context.view_layer.objects: o.select_set(False)

for name, loc in (("marker_origin", (0, 0, 0)), ("marker_x", (1, 0, 0)), ("marker_y", (0, 1, 0))):
    e = bpy.data.objects.new(name, None); sc.collection.objects.link(e); e.location = loc; joined.append(e)

# ---- materials to a manifest, textures into the project ----
tex_out = os.path.join(OUT, "Textures"); os.makedirs(tex_out, exist_ok=True)
def upstream(sock):
    seen = []
    def walk(s):
        for l in s.links:
            n = l.from_node
            if n.type == "TEX_IMAGE": seen.append(n)
            else:
                for i in n.inputs: walk(i)
    walk(sock); return seen[0].image if seen else None
def keep(img, tag):
    p = bpy.path.abspath(img.filepath)
    base = os.path.splitext(os.path.basename(p))[0]
    name = base + os.path.splitext(p)[1].lower()
    dst = os.path.join(tex_out, name)
    if not os.path.exists(dst): shutil.copy(p, dst)
    return name
used = {m.name: m for o in joined + props if getattr(o, "data", None) for m in o.data.materials if m}
mats = []
for name, m in sorted(used.items()):
    if not m.use_nodes or "Principled BSDF" not in m.node_tree.nodes: continue
    b = m.node_tree.nodes["Principled BSDF"]; I = b.inputs
    e = {"name": name, "color": [1, 1, 1], "metallic": 0.0, "roughness": 0.6, "albedo": "", "normal": "", "mask": "", "tiling": 1.0, "cutout": False}
    a = upstream(I["Base Color"])
    if a:
        e["albedo"] = keep(a, "a"); e["cutout"] = bool(I["Alpha"].links)
        for n in m.node_tree.nodes:
            if n.type == "MIX" and n.blend_type == "MULTIPLY": e["color"] = [round(v, 3) for v in n.inputs[7].default_value[:3]]
            if n.type == "MAPPING": e["tiling"] = round(n.inputs["Scale"].default_value[0], 3)
    else:
        e["color"] = [round(v, 3) for v in I["Base Color"].default_value[:3]]
        e["metallic"] = round(I["Metallic"].default_value, 2); e["roughness"] = round(I["Roughness"].default_value, 2)
    nm = upstream(I["Normal"])
    if nm: e["normal"] = keep(nm, "n")
    r = upstream(I["Roughness"])
    if r: e["mask"] = keep(r, "r")
    e["packed"] = bool(r and upstream(I["Metallic"]) is r)
    mats.append(e)
# Blender's rough (or ORM) maps -> URP's metallic-smoothness: R = metallic, A = smoothness.
import numpy as np
for m in mats:
    if not m["mask"]: continue
    img = bpy.data.images.load(os.path.join(tex_out, m["mask"]))
    img.colorspace_settings.name = "Non-Color"
    w, h = img.size
    px = np.empty(w * h * 4, dtype=np.float32); img.pixels.foreach_get(px); px = px.reshape(-1, 4)
    out = np.zeros_like(px)
    if m.pop("packed", False): out[:, 0] = out[:, 1] = out[:, 2] = px[:, 2]
    out[:, 3] = 1.0 - px[:, 1]
    new = bpy.data.images.new("ms", w, h, alpha=True); new.colorspace_settings.name = "Non-Color"
    new.pixels.foreach_set(out.ravel())
    name = os.path.splitext(m["mask"])[0] + "_ms.png"
    new.filepath_raw = os.path.join(tex_out, name); new.file_format = "PNG"; new.save()
    m["mask"] = name
used_files = {m[k] for m in mats for k in ("albedo", "normal", "mask")}
for f in os.listdir(tex_out):
    if f not in used_files and not f.endswith(".meta"): os.remove(os.path.join(tex_out, f))
json.dump({"materials": mats}, open(os.path.join(OUT, "materials.json"), "w"), indent=1)

os.makedirs(os.path.join(OUT, "Models"), exist_ok=True)
def export(objs, path, modifiers):
    for o in bpy.context.view_layer.objects: o.select_set(False)
    for o in objs: o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, use_mesh_modifiers=modifiers, add_leaf_bones=False,
                             apply_scale_options="FBX_SCALE_ALL", object_types={"MESH", "EMPTY"}, path_mode="STRIP", use_tspace=False)
for o in props:
    for md in list(o.modifiers): o.modifiers.remove(md)
export(joined, os.path.join(OUT, "Models", "wooden_arch.fbx"), True)
export(props, os.path.join(OUT, "Models", "wooden_props.fbx"), False)
tri = lambda objs: sum(len(p.vertices) - 2 for o in objs if o.type == "MESH" for p in o.data.polygons)
print("TRIS arch", tri(joined), "props", tri(props), "materials", len(mats), "objects", len(props))

# rest every object on what is under it (the study hangs a few in the air)
subprocess.run([bpy.app.binary_path, "-b", "--factory-startup", "--python", os.path.join(here, "check_layout.py"), "--", THINGS_DIR, "--fix"], check=True)
