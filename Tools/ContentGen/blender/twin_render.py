"""Look-dev twin: renders the room the way the bake will light it, from a room dump.

    blender -b -P twin_render.py -- <room.json> <kit root> <out dir> [samples] [width] [view names comma-separated]

The dump comes from `dotnet run --project Tools/Verification/Tests -- --dump-room room.json`. Unity is left-handed and
Y-up, Blender right-handed and Z-up: a Unity point (x, y, z) is (x, z, y) here, and a transform W becomes M W M with M
swapping y and z. FBX meshes are found by name under Assets/Models. Cycles, so the light bounces as the lightmap's will.
"""
import json, math, os, sys
import bpy, mathutils

argv = sys.argv[sys.argv.index("--") + 1:]
DUMP, KIT, OUT = argv[0], argv[1], argv[2]
SAMPLES = int(argv[3]) if len(argv) > 3 else 64
WIDTH = int(argv[4]) if len(argv) > 4 else 960
ONLY = set(argv[5].split(",")) if len(argv) > 5 and argv[5] else None
FBX_FIX = mathutils.Matrix.Rotation(math.pi, 4, "Z")  # Unity flips FBX x on import; Blender flips y: 180 about Z between them
M = mathutils.Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))
d = json.load(open(DUMP))

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.engine = "CYCLES"
scene.cycles.samples = SAMPLES
scene.cycles.use_denoising = False  # this Blender build has no OpenImageDenoiser
scene.render.resolution_x, scene.render.resolution_y = WIDTH, WIDTH * 9 // 16
scene.view_settings.view_transform = "AgX" if "AgX" in [i.identifier for i in scene.view_settings.bl_rna.properties["view_transform"].enum_items] else "Filmic"
scene.view_settings.exposure = float(os.environ.get("TWIN_EXPOSURE", d.get("exposure") or 0.9))  # the grade's post exposure, in stops
world = bpy.data.worlds.new("ambient"); scene.world = world; world.use_nodes = True
a = d["ambient"]; world.node_tree.nodes["Background"].inputs[0].default_value = (a[0], a[1], a[2], 1)

def unity_matrix(pos, rot, scale):
    q = mathutils.Quaternion((rot[3], rot[0], rot[1], rot[2]))
    w = mathutils.Matrix.Translation(pos) @ q.to_matrix().to_4x4() @ mathutils.Matrix.Diagonal((scale[0], scale[1], scale[2], 1))
    return M @ w @ M

# ---- meshes ----
fbx_index = {}
for root, _, files in os.walk(os.path.join(KIT, "Assets", "Models")):
    for f in files:
        if f.lower().endswith(".fbx") and "_Fractured" not in f:
            fbx_index.setdefault(f[:-4], os.path.join(root, f))
mesh_cache, missing = {}, set()

def primitive(name):
    before = set(bpy.data.objects)
    if name == "Cube": bpy.ops.mesh.primitive_cube_add(size=1)
    elif name == "Cylinder": bpy.ops.mesh.primitive_cylinder_add(radius=0.5, depth=2, vertices=24)
    elif name == "Sphere": bpy.ops.mesh.primitive_uv_sphere_add(radius=0.5)
    elif name == "Capsule": bpy.ops.mesh.primitive_cylinder_add(radius=0.5, depth=2)
    elif name in ("Quad", "Plane"):
        bpy.ops.mesh.primitive_plane_add(size=1 if name == "Quad" else 10)
        o = bpy.context.object
        if name == "Quad": o.rotation_euler = (math.pi / 2, 0, 0)  # Unity's quad faces -z: here -y
    else: return None
    o = bpy.context.object
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    data = o.data; bpy.data.objects.remove(o)
    return data

def from_fbx(name):
    path = fbx_index.get(name)
    if path is None:
        stem = name
        while stem and stem not in fbx_index and "_" in stem: stem = stem.rsplit("_", 1)[0]
        path = fbx_index.get(stem)
    if path is None: return None
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    new = [o for o in bpy.data.objects if o not in before]
    found = None
    for o in new:
        if o.type == "MESH":
            bpy.context.view_layer.objects.active = o
            o.select_set(True)
            m = o.matrix_world.copy()
            o.data.transform(FBX_FIX @ m)
            if found is None and (o.name.split(".")[0] == name or o.data.name.split(".")[0] == name): found = o.data
            mesh_cache.setdefault(o.name.split(".")[0], o.data)
    for o in new: bpy.data.objects.remove(o)
    return found

def mesh_for(name):
    if name not in mesh_cache:
        mesh_cache[name] = primitive(name) or from_fbx(name)
        if mesh_cache[name] is None: missing.add(name)
    return mesh_cache[name]

geo_cache = {}
def from_geometry(i):
    """A mesh the kit generates (room tiles, the mat, the ring): Unity-local vertices, y and z swapped, winding flipped."""
    if i in geo_cache: return geo_cache[i]
    g = d["geometry"][i]; v = g["v"]; uv = g["uv"]
    verts = [(v[k], v[k + 2], v[k + 1]) for k in range(0, len(v), 3)]
    faces, mats = [], []
    for si, tri in enumerate(g["sub"]):
        for k in range(0, len(tri), 3):
            faces.append((tri[k], tri[k + 2], tri[k + 1])); mats.append(si)
    me = bpy.data.meshes.new(f"geo{i}"); me.from_pydata(verts, [], faces); me.update()
    if uv and len(uv) // 2 == len(verts):
        layer = me.uv_layers.new()
        for poly in me.polygons:
            for li in poly.loop_indices:
                vi = me.loops[li].vertex_index; layer.data[li].uv = (uv[vi * 2], uv[vi * 2 + 1])
    for poly, m in zip(me.polygons, mats): poly.material_index = m; poly.use_smooth = True
    geo_cache[i] = me; return me

def mesh_entry(e):
    """The FBX when one carries this name (the harness holds placeholder boxes for imported models), else the dumped geometry."""
    if e["geo"] < 0: return mesh_for(e["mesh"])
    n = len(d["geometry"][e["geo"]]["v"]) // 3
    if n <= 8 or e["mesh"] in fbx_index:
        m = from_fbx(e["mesh"]) if e["mesh"] not in mesh_cache else mesh_cache[e["mesh"]]
        if m is not None: mesh_cache[e["mesh"]] = m; return m
    return from_geometry(e["geo"])

# ---- materials ----
mat_cache = {}
def image(path, data):
    if not path: return None
    full = os.path.join(KIT, path)
    if not os.path.exists(full): return None
    img = bpy.data.images.load(full, check_existing=True)
    if data: img.colorspace_settings.name = "Non-Color"
    return img

def material(spec):
    key = json.dumps(spec, sort_keys=True)
    if key in mat_cache: return mat_cache[key]
    m = bpy.data.materials.new(spec["name"]); m.use_nodes = True
    nt = m.node_tree; nodes, links = nt.nodes, nt.links
    bsdf = nodes["Principled BSDF"]; out = nodes["Material Output"]
    col = spec["color"]
    uv = nodes.new("ShaderNodeTexCoord"); mp = nodes.new("ShaderNodeMapping")
    mp.inputs["Scale"].default_value = (spec["tiling"][0], spec["tiling"][1], 1)
    links.new(uv.outputs["UV"], mp.inputs["Vector"])
    def tex(img):
        t = nodes.new("ShaderNodeTexImage"); t.image = img; links.new(mp.outputs["Vector"], t.inputs["Vector"]); return t
    base = image(spec["base"], False)
    em = spec["emission"]; glow = max(em[0], em[1], em[2])
    unlit = spec["shader"].endswith("Unlit")
    if unlit:  # the haze and glow cards: light added on top
        for n in list(nodes):
            if n not in (out,) and n.type != "TEX_COORD" and n.type != "MAPPING": nodes.remove(n)
        e = nodes.new("ShaderNodeEmission"); tr = nodes.new("ShaderNodeBsdfTransparent"); add = nodes.new("ShaderNodeAddShader")
        e.inputs["Color"].default_value = (col[0], col[1], col[2], 1); e.inputs["Strength"].default_value = col[3]
        if base:
            t = tex(base); mul = nodes.new("ShaderNodeMath"); mul.operation = "MULTIPLY"
            links.new(t.outputs["Alpha"], mul.inputs[0]); mul.inputs[1].default_value = col[3]; links.new(mul.outputs[0], e.inputs["Strength"])
        links.new(e.outputs[0], add.inputs[0]); links.new(tr.outputs[0], add.inputs[1]); links.new(add.outputs[0], out.inputs["Surface"])
        mat_cache[key] = m; return m
    bsdf.inputs["Base Color"].default_value = (col[0], col[1], col[2], 1)
    if base:
        t = tex(base); mix = nodes.new("ShaderNodeMix"); mix.data_type = "RGBA"; mix.blend_type = "MULTIPLY"; mix.inputs[0].default_value = 1
        links.new(t.outputs["Color"], mix.inputs[6]); mix.inputs[7].default_value = (col[0], col[1], col[2], 1)
        links.new(mix.outputs[2], bsdf.inputs["Base Color"])
        if "Room_" in spec["name"] and not spec["mask"] and "Room43" not in (spec["base"] or ""):  # 4.2 style: albedo alpha is gloss
            inv = nodes.new("ShaderNodeMath"); inv.operation = "SUBTRACT"; inv.inputs[0].default_value = 1
            links.new(t.outputs["Alpha"], inv.inputs[1]); links.new(inv.outputs[0], bsdf.inputs["Roughness"])
    if not base or spec["mask"] is None:
        bsdf.inputs["Roughness"].default_value = 1 - spec["smoothness"]
    bsdf.inputs["Metallic"].default_value = spec["metallic"]
    mask = image(spec["mask"], True)
    if mask:
        t = tex(mask); sep = nodes.new("ShaderNodeSeparateColor"); links.new(t.outputs["Color"], sep.inputs[0])
        links.new(sep.outputs[0], bsdf.inputs["Metallic"])
        inv = nodes.new("ShaderNodeMath"); inv.operation = "SUBTRACT"; inv.inputs[0].default_value = 1
        sm = nodes.new("ShaderNodeMath"); sm.operation = "MULTIPLY"; sm.inputs[1].default_value = spec["smoothness"]
        links.new(t.outputs["Alpha"], sm.inputs[0]); links.new(sm.outputs[0], inv.inputs[1]); links.new(inv.outputs[0], bsdf.inputs["Roughness"])
    nimg = image(spec["normal"], True)
    if nimg:
        t = tex(nimg); nm = nodes.new("ShaderNodeNormalMap"); links.new(t.outputs["Color"], nm.inputs["Color"]); links.new(nm.outputs[0], bsdf.inputs["Normal"])
    if glow > 0:
        bsdf.inputs["Emission Color"].default_value = (em[0] / glow, em[1] / glow, em[2] / glow, 1)
        bsdf.inputs["Emission Strength"].default_value = glow
    if spec["surface"] > 0.5:  # transparent in Unity: glass, water, paint
        if "Glass" in spec["name"] or "Water" in spec["name"] or "glass" in spec["name"]:
            bsdf.inputs["Transmission Weight"].default_value = 1.0
            bsdf.inputs["Roughness"].default_value = 0.02
        else:
            bsdf.inputs["Alpha"].default_value = col[3]
        m.blend_method = "BLEND"
    mat_cache[key] = m; return m

placed = 0
for e in d["meshes"]:
    data = mesh_entry(e)
    if data is None: continue
    o = bpy.data.objects.new(e["name"], data)
    scene.collection.objects.link(o)
    o.matrix_world = unity_matrix(e["pos"], e["rot"], e["scale"])
    mats = [material(s) for s in e["materials"]]
    if mats:
        o.material_slots and None
        for i, mt in enumerate(mats):
            while i >= len(o.material_slots): o.data.materials.append(None)
            o.material_slots[i].link = "OBJECT"; o.material_slots[i].material = mt
    placed += 1

# ---- lights ----
K = float(os.environ.get("TWIN_LIGHT_K", "40"))  # Unity intensity -> Blender watts (4 pi^2 ~ 40)
for l in d["lights"]:
    kind = "SPOT" if l["type"] == "Spot" else "POINT"
    ld = bpy.data.lights.new(l["name"], kind)
    ld.color = l["color"][:3]; ld.energy = l["intensity"] * K; ld.shadow_soft_size = 0.05
    ld.use_custom_distance = True; ld.cutoff_distance = l["range"]
    if kind == "SPOT": ld.spot_size = math.radians(l["spot"]); ld.spot_blend = 0.4
    o = bpy.data.objects.new(l["name"], ld); scene.collection.objects.link(o)
    o.matrix_world = unity_matrix(l["pos"], l["rot"], [1, 1, 1]) @ mathutils.Matrix.Rotation(-math.pi / 2, 4, "X")  # Blender lights shine down -z; Unity's +z

# ---- views ----
cam = bpy.data.cameras.new("cam"); cam.sensor_fit = "VERTICAL"; cam.angle = math.radians(d.get("fov", 60))
co = bpy.data.objects.new("cam", cam); scene.collection.objects.link(co); scene.camera = co
os.makedirs(OUT, exist_ok=True)
for v in d["views"]:
    if ONLY and v["name"] not in ONLY: continue
    p = mathutils.Vector((v["pos"][0], v["pos"][2], v["pos"][1])); t = mathutils.Vector((v["look"][0], v["look"][2], v["look"][1]))
    co.location = p; co.rotation_euler = (t - p).to_track_quat("-Z", "Y").to_euler()
    scene.render.filepath = os.path.join(OUT, v["name"] + ".png")
    bpy.ops.render.render(write_still=True)
print(f"TWIN placed {placed} meshes, {len(mat_cache)} materials, {len(geo_cache)} generated, missing: {sorted(missing)[:20]}")
