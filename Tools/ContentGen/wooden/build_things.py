# build_things.py - cuts the Wooden Room's objects into breakables with the kit's own item pipeline (build_all).
#   blender -b --factory-startup --python build_things.py -- <things dir> <download dir> [--only id,id] [--workers n]
# <things dir> holds things.blend (written by export.py). Items go to Assets/Models/Modelled/wd_*/, like any other.
import json, math, os, subprocess, sys
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "blender"))
import bmesh, bpy
import numpy as np
from mathutils import Matrix
import build_all, catalogue, model_items, shellgen, breaklib as bl

KIT = build_all.KIT
args = sys.argv[sys.argv.index("--") + 1:]
THINGS = os.path.abspath(args[0]); DL = os.path.abspath(args[1])
opt = lambda name, default="": args[args.index(name) + 1] if name in args else default

# display, preset, real material, kg, pieces, cut face, anchor, anchor_at
W, O, P, E, M, C, G = ("Wood_Heavy", "Oak", "Wood"), ("Wood_Light", "Pine", "Wood"), ("Ceramic", "Porcelain", "Porcelain"), ("Electronics", "Electronics", "Electronics"), ("Metal", "Steel", "Metal"), ("Ceramic", "Porcelain", "Porcelain"), None
ITEMS = {
    "wd_desk": ("Writing Desk", W, 60.0, (30, 44), None, None),
    "wd_bench": ("Candle Table", W, 14.0, (16, 24), None, None),
    "wd_ladder": ("Library Ladder", W, 18.0, (24, 34), None, None),
    "wd_chair": ("Desk Chair", W, 8.0, (14, 22), None, None),
    "wd_armchair": ("Armchair", W, 22.0, (14, 22), None, None),
    "wd_side_table": ("Side Table", O, 4.0, (12, 18), None, None),
    "wd_books": ("Encyclopedia Set", O, 9.0, (20, 26), None, None),
    "wd_painting": ("Oil Painting", O, 5.0, (12, 20), "wall", (0.5, 1.0, 0.85)),
    "wd_cat": ("Cat Statue", C, 7.0, (20, 30), None, None),
    "wd_vase": ("Ceramic Vase", P, 1.6, (30, 44), None, None),
    "wd_flying_vase": ("Flower Vase", P, 1.8, (30, 44), None, None),
    "wd_tv": ("Old Television", E, 14.0, (18, 26), None, None),
    "wd_tv_small": ("Portable Television", E, 8.0, (16, 24), None, None),
    "wd_radio": ("Valve Radio", E, 7.0, (16, 24), None, None),
    "wd_clock": ("Mantel Clock", O, 2.5, (14, 22), None, None),
    "wd_camera": ("Camera", E, 0.8, (10, 16), None, None),
    "wd_video_camera": ("Cine Camera", E, 2.0, (12, 18), None, None),
    "wd_candelabra": ("Candelabra", M, 2.5, (8, 14), None, None),
    "wd_shield": ("Kite Shield", W, 6.0, (8, 14), "wall", (0.0, 0.5, 0.85)),
    "wd_sconce": ("Wall Lamp", M, 1.5, (8, 12), "wall", (0.0, 0.5, 0.5)),
    "wd_plant": ("Potted Plant", C, 9.0, (20, 30), None, None),
    "wd_chandelier": ("Chandelier", M, 9.0, (20, 30), "ceiling", (0.5, 0.5, 1.0)),
    "wd_basket": ("Wire Basket", M, 1.2, (8, 14), None, None),
}

# triangles before cutting (cut faces add to it), and the wall of hollow things
TRIS = {"wd_chandelier": 5000, "wd_flying_vase": 2500, "wd_camera": 2000, "wd_clock": 2000, "wd_cat": 1500, "wd_sconce": 2000, "wd_radio": 2500, "wd_video_camera": 2500}
REBAKE = {"wd_chair", "wd_armchair", "wd_side_table", "wd_radio", "wd_video_camera", "wd_books", "wd_sconce",
          "wd_chandelier", "wd_clock", "wd_camera"}
HOLLOW = {"wd_painting": 0.006, "wd_vase": 0.006, "wd_flying_vase": 0.004, "wd_plant": 0.004}

def golden():
    """The same golden tint the room's own wood gets in Unity, baked into the items' wood textures."""
    man = json.load(open(os.path.join(KIT, "Assets", "_Project", "Rooms", "Wooden", "materials.json")))
    colour = {m["name"]: m["color"] for m in man["materials"] if "veneer" in m["name"]}
    for mat in bpy.data.materials:
        if not mat.use_nodes or "veneer" not in mat.name: continue
        c = colour.get(mat.name) or colour.get(mat.name.split(".")[0] + ".001") or [0.55, 0.512, 0.462]
        tint = np.array([v ** (1 / 2.2) * g for v, g in zip(c, (1.35, 1.18, 0.86))], dtype=np.float32)
        tint /= max(1.0, float(tint.max()))           # clipping each channel alone turns pale wood olive
        for node in mat.node_tree.nodes:
            if node.type != "TEX_IMAGE" or not node.image or "_diff" not in node.image.filepath: continue
            src = node.image; w, h = src.size
            px = np.empty(w * h * 4, dtype=np.float32); src.pixels.foreach_get(px); px = px.reshape(-1, 4)
            px[:, :3] *= tint
            out = os.path.join(THINGS, mat.name.split(".")[0] + "gold_diff_1k.jpg")
            img = bpy.data.images.new("g", w, h); img.pixels.foreach_set(px.ravel())
            img.filepath_raw = out; img.file_format = "JPEG"; img.save()
            node.image = bpy.data.images.load(out)

def rebake(name, made):
    """A scan too messy to cut: one closed skin around it, with its looks baked onto one texture (one draw call)."""
    src = bl.join(made, name + "_src") if len(made) > 1 else made[0]
    low = src.copy(); low.data = src.data.copy(); bpy.context.scene.collection.objects.link(low)
    size = max(src.dimensions)
    voxel = max(0.003, min(0.012, size / 140))
    if name == "wd_books": voxel = 0.012       # one block of volumes, not a hundred loose ones
    if name == "wd_chandelier": voxel = 0.01
    def apply(kind, **kw):
        mod = low.modifiers.new("m", kind)
        for k, v in kw.items(): setattr(mod, k, v)
        bl.apply_modifiers(low)
    if bl.open_edges(low): apply("SOLIDIFY", thickness=voxel * 1.5, offset=0.0, use_even_offset=False)
    apply("REMESH", mode="VOXEL", voxel_size=voxel)
    parts = bl.islands(low)          # crumbs the skin leaves behind would each become a loose chip
    total = sum(f.area for p in parts for f in p.data.polygons)
    keep = [p for p in parts if sum(f.area for f in p.data.polygons) >= 0.03 * total]
    for p in [p for p in parts if p not in keep]: bl.remove(p)
    low = bl.join(keep, name + "_low") if len(keep) > 1 else keep[0]
    target = TRIS.get(name, 4500)
    if bl.tris(low) > target: apply("DECIMATE", ratio=target / bl.tris(low))
    low.data.materials.clear()
    view = bpy.context.view_layer
    bpy.ops.object.select_all(action="DESELECT"); low.select_set(True); view.objects.active = low
    bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=1.15, island_margin=0.004)
    bpy.ops.object.mode_set(mode="OBJECT")
    img = bpy.data.images.new(name + "_diff_1k", 1024, 1024)
    mat = bpy.data.materials.new(name + "_baked"); mat.use_nodes = True; low.data.materials.append(mat)
    nt = mat.node_tree; tex = nt.nodes.new("ShaderNodeTexImage"); tex.image = img; nt.nodes.active = tex
    for m in src.data.materials:          # colour only: each source shows its base colour as light, so metal and glass keep theirs
        if not (m and m.use_nodes): continue
        t = m.node_tree
        bsdf = next((n for n in t.nodes if n.type == "BSDF_PRINCIPLED"), None)
        out = next((n for n in t.nodes if n.type == "OUTPUT_MATERIAL" and n.is_active_output), None)
        if not (bsdf and out): continue
        emit = t.nodes.new("ShaderNodeEmission")
        base = bsdf.inputs["Base Color"]
        if base.links: t.links.new(base.links[0].from_socket, emit.inputs["Color"])
        else: emit.inputs["Color"].default_value = base.default_value
        t.links.new(emit.outputs["Emission"], out.inputs["Surface"])
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"; sc.cycles.samples = 4
    sc.cycles.use_denoising = False       # the denoiser wipes a baked image to black
    src.select_set(True); view.objects.active = low
    bpy.ops.object.bake(type="EMIT", use_selected_to_active=True,
                        cage_extrusion=voxel * 3, max_ray_distance=voxel * 8, margin=4)
    px = np.empty(1024 * 1024 * 4, dtype=np.float32); img.pixels.foreach_get(px)
    if float(px[0::4].max()) <= 0.0: raise RuntimeError(name + ": the baked texture is black")
    img.filepath_raw = os.path.join(THINGS, name + "_diff_1k.jpg"); img.file_format = "JPEG"; img.save()
    tex.image = bpy.data.images.load(img.filepath_raw)
    nt.links.new(tex.outputs["Color"], next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"])
    bpy.data.objects.remove(src)
    low.name = name
    return low

def thing(name):
    def fn(M):
        with bpy.data.libraries.load(os.path.join(THINGS, "things.blend")) as (src, dst):
            dst.objects = list(src.objects)
        objs = [o for o in dst.objects if o and o.get("thing") == name]
        for o in [o for o in dst.objects if o and o not in objs]: bpy.data.objects.remove(o)
        for o in objs: bpy.context.scene.collection.objects.link(o)
        bpy.context.view_layer.update()
        golden()
        dg = bpy.context.evaluated_depsgraph_get()
        parts, made = [], []
        for o in objs:
            me = bpy.data.meshes.new_from_object(o.evaluated_get(dg)); me.transform(o.matrix_world)
            if o.matrix_world.determinant() < 0: me.flip_normals()
            n = bpy.data.objects.new("m", me); bpy.context.scene.collection.objects.link(n); made.append(n)
        for o in objs: bpy.data.objects.remove(o)
        for o in made:                   # scans are split along texture seams: unwelded they neither thin nor close
            bm = bmesh.new(); bm.from_mesh(o.data)
            bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
            bm.to_mesh(o.data); bm.free()
        target = TRIS.get(name, 4500)
        total = sum(bl.tris(o) for o in made)
        if total > target:               # far too fine for a phone as bought
            for o in made:
                if bl.tris(o) > 40:
                    mod = o.modifiers.new("dec", "DECIMATE"); mod.ratio = max(target / total, 40 / bl.tris(o))
                    bl.apply_modifiers(o)
        if name in HOLLOW:               # an open surface would be thrown away by the cutter; a pot has a wall
            for o in made:
                if bl.open_edges(o):
                    mod = o.modifiers.new("solid", "SOLIDIFY"); mod.thickness = HOLLOW[name]; mod.offset = -1.0
                    mod.use_even_offset = False      # even offset throws the tips of thin leaves metres away
                    bl.apply_modifiers(o)
        if name in REBAKE:
            made, parts = [rebake(name, made)], []
        for i, o in enumerate(made if name not in REBAKE else []):     # each board, rod or object is a natural part: it comes off along its joints
            o.vertex_groups.new(name="part_p%03d" % i).add(range(len(o.data.vertices)), 1.0, "REPLACE")
            parts.append({"name": "p%03d" % i})
        ob = bl.join(made, name) if len(made) > 1 else made[0]
        shells = shellgen.decompose(ob, name + "_Shell", seed=1)
        return {"ob": ob, "parts": parts if len(parts) > 1 else [], "shells": shells}
    return fn

entries = {}
for key, (display, (preset, real, face), kg, pieces, anchor, at) in ITEMS.items():
    model_items.ITEMS[key] = model_items._item(thing(key), display, "breakable", preset, real, kg, pieces, (None, None, None), face)
    e = catalogue.modelled(key)
    if anchor: e.update(anchor=anchor, anchor_at=at)
    e["phone_tex"] = 512
    entries[key] = e

out = os.path.join(KIT, "Assets", "Models", "Modelled")
reports = os.path.join(THINGS, "reports"); os.makedirs(reports, exist_ok=True)
one = opt("--one")
if one:
    rep = build_all.build_item(entries[one], DL, os.path.dirname(out))
    json.dump(rep, open(os.path.join(reports, one + ".json"), "w"), indent=1)
else:
    todo = [k for k in ITEMS if not opt("--only") or k in opt("--only").split(",")]
    workers = int(opt("--workers", "3")); running = []
    while todo or running:
        while todo and len(running) < workers:
            k = todo.pop(0); log = open(os.path.join(reports, k + ".log"), "w")
            running.append((k, subprocess.Popen([bpy.app.binary_path, "-b", "--factory-startup", "--python", __file__, "--",
                                                 THINGS, DL, "--one", k], stdout=log, stderr=subprocess.STDOUT)))
        for k, p in list(running):
            if p.poll() is None: continue
            running.remove((k, p))
            path = os.path.join(reports, k + ".json")
            r = json.load(open(path)) if os.path.exists(path) else {"status": "crashed", "problems": []}
            print("%-8s %-18s pieces=%s %s" % (r["status"], k, r.get("pieces"), "; ".join(r.get("problems", []))[:150]), flush=True)
        import time; time.sleep(1)
