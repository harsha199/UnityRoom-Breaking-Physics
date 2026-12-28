import bpy, bmesh, math, sys, os, random, json
from mathutils import Vector
TEX, OUT, VAULT = sys.argv[sys.argv.index("--") + 1:]
random.seed(3)
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene

_m = {}
def mat(asset, scale=1.0, rot=0.0, rough=None):
    k = (asset, scale, rot)
    if k in _m: return _m[k]
    m = bpy.data.materials.new(asset); m.use_nodes = True
    nt = m.node_tree; b = nt.nodes["Principled BSDF"]
    uv = nt.nodes.new("ShaderNodeUVMap"); mp = nt.nodes.new("ShaderNodeMapping")
    mp.inputs["Scale"].default_value = (scale, scale, 1); mp.inputs["Rotation"].default_value = (0, 0, rot)
    nt.links.new(uv.outputs[0], mp.inputs[0])
    def img(tag, data):
        p = os.path.join(TEX, asset + "_" + tag + ".jpg")
        if not os.path.exists(p): return None
        n = nt.nodes.new("ShaderNodeTexImage"); n.image = bpy.data.images.load(p)
        if data: n.image.colorspace_settings.name = "Non-Color"
        nt.links.new(mp.outputs[0], n.inputs[0]); return n
    d = img("diff", False); r = img("rough", True); nm = img("nor", True)
    nt.links.new(d.outputs[0], b.inputs["Base Color"])
    if r: nt.links.new(r.outputs[0], b.inputs["Roughness"])
    if nm:
        n = nt.nodes.new("ShaderNodeNormalMap"); n.inputs[0].default_value = 0.8
        nt.links.new(nm.outputs[0], n.inputs[1]); nt.links.new(n.outputs[0], b.inputs["Normal"])
    _m[k] = m; return m

def plain(name, col, rough=0.5, metal=0.0):
    m = bpy.data.materials.new(name); m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*col, 1); b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    return m

def cube_uv(me):
    """UVs in metres, projected on each face's main axis, grain (v) along the longest side."""
    ext = [max(v.co[i] for v in me.vertices) - min(v.co[i] for v in me.vertices) for i in range(3)]
    lay = me.uv_layers.new(name="UVMap")
    off = (random.random(), random.random())
    for p in me.polygons:
        n = max(range(3), key=lambda i: abs(p.normal[i]))
        a, b = [i for i in range(3) if i != n]
        if ext[a] > ext[b]: a, b = b, a
        for li in p.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            lay.data[li].uv = (co[a] + off[0], co[b] + off[1])

def add(name, bm, m, loc, rz=0.0, bevel=0.006, smooth=False):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free(); me.update()
    cube_uv(me); me.materials.append(m)
    o = bpy.data.objects.new(name, me); sc.collection.objects.link(o)
    o.location = loc; o.rotation_euler.z = rz
    if bevel:
        md = o.modifiers.new("b", "BEVEL"); md.width = bevel; md.segments = 2; md.limit_method = "ANGLE"
    if smooth:
        for p in me.polygons: p.use_smooth = True
    return o

def box(size, loc, m, rz=0.0, bevel=0.006):
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1)
    for v in bm.verts:
        for i in range(3): v.co[i] *= size[i]
    return add("box", bm, m, loc, rz, bevel)

def lathe(profile, loc, m, seg=40):
    bm = bmesh.new(); rings = []
    for r, z in profile:
        rings.append([bm.verts.new((r * math.cos(t), r * math.sin(t), z)) for t in (i * math.tau / seg for i in range(seg))])
    for a, b in zip(rings, rings[1:]):
        for i in range(seg): bm.faces.new((a[i], a[(i + 1) % seg], b[(i + 1) % seg], b[i]))
    bm.normal_update()
    o = add("turned", bm, m, loc, 0, 0.0, True)
    md = o.modifiers.new("e", "EDGE_SPLIT"); md.split_angle = math.radians(40)
    return o

W, D, H = 7.0, 8.0, 3.3   # x: -3.5..3.5, y: -4..4
assets = json.load(open(VAULT))["wood"]["assets"] if isinstance(json.load(open(VAULT)), dict) else []

# floor boards
x = -3.5
while x < 3.5:
    y = -4.0 - random.random()
    while y < 4.0:
        L = random.uniform(1.2, 2.2)
        y0, y1 = max(y, -4.0), min(y + L, 4.0)
        if y1 > y0: box((0.177, y1 - y0 - 0.004, 0.04), (x + 0.09, (y0 + y1) / 2, -0.02), mat("oak_veneer_04", 0.8), bevel=0.002)
        y += L
    x += 0.18
box((W, D, 0.02), (0, 0, -0.06), plain("gap", (0.02, 0.012, 0.008), 0.9))

# back wall: panelling behind, then all 55 vault textures as sample boards
for i in range(20):
    box((0.348, 0.05, H), (-3.325 + i * 0.35, 4.03, H / 2), mat("smoked_walnut_veneer", 0.7))
cols, rows = 11, 5
for i, a in enumerate(assets):
    cx = -2.6 + (i % cols) * 0.52; cz = 2.68 - (i // cols) * 0.44
    box((0.46, 0.03, 0.38), (cx, 3.99, cz), mat(a, 1.0), bevel=0.008)
    box((0.30, 0.008, 0.025), (cx, 3.968, cz - 0.215), plain("tag", (0.45, 0.30, 0.10), 0.3, 1.0))
box((5.9, 0.16, 0.06), (0, 3.93, 0.62), mat("oak_veneer_02"))
box((5.9, 0.42, 0.55), (0, 3.78, 0.30), mat("white_oak_veneer", 0.8))
for i in range(6):
    box((0.93, 0.02, 0.45), (-2.45 + i * 0.98, 3.56, 0.30), mat("american_walnut_veneer"))
    lathe([(0.012, 0), (0.022, 0.012), (0.012, 0.024), (0.001, 0.026)], (-2.45 + i * 0.98, 3.54, 0.42), plain("brass", (0.5, 0.33, 0.1), 0.25, 1.0), 16).rotation_euler.x = math.pi / 2

# left wall with two tall windows, right wall solid
for y0, y1 in ((-4, -1.9), (-0.7, 1.0), (2.2, 4)):
    n = int((y1 - y0) / 0.19) + 1; step = (y1 - y0) / n
    for i in range(n):
        box((0.06, step - 0.004, H), (-3.53, y0 + step * (i + 0.5), H / 2), mat("japanese_cedar_planks", 0.55))
for yc in (-1.3, 1.6):
    box((0.06, 1.2, 0.75), (-3.53, yc, 0.375), mat("japanese_cedar_planks", 0.55))
    box((0.06, 1.2, 0.45), (-3.53, yc, H - 0.225), mat("japanese_cedar_planks", 0.55))
    for dy in (-0.6, 0, 0.6): box((0.09, 0.06, 2.1), (-3.5, yc + dy, 1.8), mat("black_walnut_veneer_01"))
    for z in (0.76, 1.8, 2.84): box((0.09, 1.26, 0.06), (-3.5, yc, z), mat("black_walnut_veneer_01"))
for i in range(36):
    box((0.06, 0.218, H), (3.53, -3.89 + i * 0.222, H / 2), mat("walnut_veneer", 0.6))

# ceiling and beams
for i in range(28):
    box((0.247, D, 0.04), (-3.375 + i * 0.25, 0, H + 0.02), mat("white_planks_clean", 0.5))
for y in (-2.6, -0.4, 1.8, 3.6):
    box((W, 0.18, 0.2), (0, y, H - 0.1), mat("roof_planks", 0.8), bevel=0.012)
for x in (-3.4, 3.4):
    for y in (-0.4, 3.6): box((0.18, 0.18, H), (x, y, H / 2), mat("roof_planks", 0.8), bevel=0.012)

def table(cx, cy, w, d, h, top, leg, rz=0.0):
    c, s = math.cos(rz), math.sin(rz)
    P = lambda x, y, z: (cx + x * c - y * s, cy + x * s + y * c, z)
    n = 5
    for i in range(n): box((w, d / n - 0.003, 0.05), P(0, -d / 2 + d / n * (i + 0.5), h), top, rz)
    for sx in (-1, 1):
        for sy in (-1, 1): box((0.08, 0.08, h - 0.025), P(sx * (w / 2 - 0.09), sy * (d / 2 - 0.09), (h - 0.025) / 2), leg, rz)
    for sy in (-1, 1): box((w - 0.26, 0.025, 0.09), P(0, sy * (d / 2 - 0.09), h - 0.07), leg, rz)
    for sx in (-1, 1): box((0.025, d - 0.26, 0.09), P(sx * (w / 2 - 0.09), 0, h - 0.07), leg, rz)

def chair(cx, cy, rz, wood):
    c, s = math.cos(rz), math.sin(rz)
    P = lambda x, y, z: (cx + x * c - y * s, cy + x * s + y * c, z)
    box((0.46, 0.44, 0.045), P(0, 0, 0.46), wood, rz)
    for sx in (-1, 1):
        box((0.045, 0.045, 0.44), P(sx * 0.19, 0.18, 0.22), wood, rz)
        box((0.045, 0.045, 0.98), P(sx * 0.19, -0.19, 0.49), wood, rz)
        box((0.025, 0.34, 0.03), P(sx * 0.19, 0, 0.18), wood, rz)
    for z in (0.66, 0.78, 0.92): box((0.34, 0.022, 0.07), P(0, -0.19, z), wood, rz)

table(0.1, 0.9, 2.1, 1.0, 0.76, mat("wood_table_large", 0.7), mat("walnut_veneer_02"), 0.08)
chair(-0.55, 0.15, 0.1, mat("cherry_veneer")); chair(0.6, 0.2, -0.12, mat("cherry_veneer"))
chair(-0.5, 1.7, math.pi + 0.15, mat("cherry_veneer")); chair(0.75, 1.75, math.pi - 0.2, mat("cherry_veneer"))
chair(-1.55, 0.95, -math.pi / 2 + 0.2, mat("cherry_veneer"))

def bowl(loc, m, r=0.14):
    lathe([(0.001, 0), (r * .5, 0), (r * .9, r * .3), (r, r * .62), (r * .93, r * .62), (r * .8, r * .34), (r * .42, r * .12), (0.001, r * .11)], loc, m)
def vase(loc, m, k=1.0):
    lathe([(0.001, 0), (.07 * k, 0), (.12 * k, .1 * k), (.11 * k, .2 * k), (.045 * k, .3 * k), (.06 * k, .37 * k), (.045 * k, .37 * k), (.03 * k, .3 * k)], loc, m)
bowl((0.1, 0.9, 0.787), mat("olive_veneer", 2.0), 0.22)
vase((-0.6, 0.95, 0.787), mat("rosewood_veneer_02", 2.0), 1.0); vase((0.75, 0.85, 0.787), mat("ash_veneer", 2.0), 0.7)
bowl((-0.25, 0.65, 0.787), mat("teak_veneer", 2.0), 0.1); bowl((0.5, 1.1, 0.787), mat("white_maple_veneer", 2.0), 0.12)

def crate(cx, cy, z, s, wood, rz):
    c, sn = math.cos(rz), math.sin(rz)
    P = lambda x, y, zz: (cx + x * c - y * sn, cy + x * sn + y * c, z + zz)
    for k in range(3):
        zz = s * (0.17 + 0.33 * k)
        for sy in (-1, 1): box((s, 0.022, s * 0.29), P(0, sy * (s / 2 - 0.011), zz), wood, rz)
        for sx in (-1, 1): box((0.022, s - 0.05, s * 0.29), P(sx * (s / 2 - 0.011), 0, zz), wood, rz)
    for sx in (-1, 1):
        for sy in (-1, 1): box((0.04, 0.04, s), P(sx * (s / 2 - 0.035), sy * (s / 2 - 0.035), s / 2), wood, rz)
    for k in range(4): box((s / 4 - 0.01, s, 0.022), P(-s / 2 + s / 4 * (k + 0.5), 0, s + 0.011), wood, rz)
crate(-2.65, 2.7, 0, 0.62, mat("coated_pine"), 0.2); crate(-2.6, 2.72, 0.645, 0.48, mat("coated_pine_02"), -0.15)
crate(-1.95, 2.9, 0, 0.5, mat("oak_veneer_05"), -0.3); crate(-2.85, -0.1, 0, 0.55, mat("okoume_veneer"), 0.4)

def barrel(cx, cy):
    prof = [(0.001, 0), (0.25, 0), (0.29, 0.15), (0.315, 0.42), (0.29, 0.69), (0.25, 0.84), (0.001, 0.84)]
    lathe(prof, (cx, cy, 0), mat("angli_veneer", 1.3), 56)
    iron = plain("iron", (0.05, 0.045, 0.04), 0.45, 1.0)
    for z, r in ((0.08, 0.275), (0.27, 0.308), (0.57, 0.308), (0.76, 0.275)):
        lathe([(r, z - 0.025), (r + 0.008, z - 0.025), (r + 0.008, z + 0.025), (r, z + 0.025)], (cx, cy, 0), iron, 56)
barrel(2.75, 2.75); barrel(-2.9, -2.0)

# right wall shelving full of breakables
woods = ["sapele_veneer", "red_oak_veneer", "black_walnut_veneer_02", "bamboo_veneer", "mocha_oak_veneer", "teak_veneer", "olive_veneer", "lacquered_cherry_wood"]
for y in (-1.7, -0.5, 0.7, 1.9):
    box((0.34, 0.045, 2.2), (3.31, y, 1.1), mat("grey_oak_veneer_01"))
for z in (0.12, 0.66, 1.2, 1.74, 2.2):
    box((0.36, 3.66, 0.04), (3.30, 0.1, z), mat("oak_veneer_03"))
for z in (0.14, 0.68, 1.22, 1.76):
    y = -1.55
    while y < 1.8:
        m = mat(random.choice(woods), 2.0); k = random.random()
        if k < 0.35: vase((3.28, y, z), m, random.uniform(0.75, 1.15))
        elif k < 0.65: bowl((3.28, y, z), m, random.uniform(0.09, 0.14))
        else: box((0.22, 0.2, random.uniform(0.14, 0.34)), (3.28, y, z + 0.1), m, random.uniform(-0.3, 0.3), 0.01)
        y += random.uniform(0.3, 0.42)

table(2.0, -0.1, 0.75, 0.75, 0.55, mat("flamed_black_veneer"), mat("black_oak_veneer"), 0.35)
vase((2.0, -0.1, 0.577), mat("silver_oak_veneer_01", 2.0), 1.2)
table(-2.2, 0.9, 1.1, 0.5, 0.45, mat("washed_grey_oak_veneer"), mat("grey_oak_veneer_02"), 1.45)
bowl((-2.2, 0.9, 0.48), mat("romantic_veneer", 2.0), 0.18)
for k in range(9):
    box((1.5, 0.14, 0.03), (2.5 + random.uniform(-.05, .05), 3.0 - k * 0.012, 0.02 + k * 0.032), mat("oak_wood_planks"), 1.35 + random.uniform(-.08, .08), 0.003)

wld = bpy.data.worlds.new("w"); sc.world = wld; wld.use_nodes = True
bg = wld.node_tree.nodes["Background"]; bg.inputs[0].default_value = (0.75, 0.83, 1.0, 1); bg.inputs[1].default_value = 1.2
def light(kind, loc, energy, col, rot=(0, 0, 0), size=None):
    L = bpy.data.lights.new("l", kind); L.energy = energy; L.color = col
    if size is not None:
        if kind == "AREA": L.size = size
        elif kind == "POINT": L.shadow_soft_size = size
    o = bpy.data.objects.new("l", L); sc.collection.objects.link(o); o.location = loc; o.rotation_euler = rot
    return o
sun = light("SUN", (-8, 0, 6), 5.0, (1.0, 0.78, 0.52), (0, math.radians(-58), math.radians(-18)))
sun.data.angle = math.radians(1.5)
for yc in (-1.3, 1.6): light("AREA", (-3.75, yc, 1.8), 90, (1.0, 0.86, 0.66), (0, math.radians(-90), 0), 1.4)
for x, y in ((-1.4, 0.6), (1.4, 0.6), (-1.4, 2.8), (1.4, 2.8)):
    light("POINT", (x, y, 2.72), 45, (1.0, 0.72, 0.45), size=0.12)
    lathe([(0.02, 0.2), (0.07, 0.17), (0.17, 0.02), (0.155, 0.02), (0.06, 0.15), (0.02, 0.17)], (x, y, 2.72), mat("smoke_speckled_veneer", 2.0))
    box((0.012, 0.012, 0.4), (x, y, 3.1), plain("cord", (0.01, 0.01, 0.01)), bevel=0)
light("AREA", (0, -3.6, 2.6), 60, (1.0, 0.9, 0.8), (math.radians(70), 0, 0), 2.5)

cam = bpy.data.cameras.new("c"); cam.lens = 21; cam.shift_y = -0.04
c = bpy.data.objects.new("c", cam); sc.collection.objects.link(c); sc.camera = c
c.location = (-0.35, -3.75, 1.68); c.rotation_euler = (math.radians(89), 0, math.radians(-3.5))
sc.render.engine = "CYCLES"; sc.cycles.samples = int(os.environ.get("SPP", "96"))
sc.cycles.use_adaptive_sampling = True
sc.cycles.use_denoising = False
sc.render.resolution_x = 1600; sc.render.resolution_y = 900
sc.render.resolution_percentage = int(os.environ.get("PCT", "100"))
sc.view_settings.view_transform = "AgX"; sc.view_settings.look = "AgX - Medium High Contrast"
sc.render.filepath = OUT
print("boards", len(assets))
bpy.ops.render.render(write_still=True)
