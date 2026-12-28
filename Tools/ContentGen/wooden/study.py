import bpy, bmesh, math, sys, os, random
from mathutils import Vector, Matrix
TEX, MODELS, OUT = sys.argv[sys.argv.index("--") + 1:]
exec(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "room.py")).read().split("W, D, H =")[0].split("TEX, OUT, VAULT =")[0])
random.seed(7)
bpy.ops.wm.read_factory_settings(use_empty=True); sc = bpy.context.scene
src = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "room.py")).read()
exec(src[src.index("_m = {}"):src.index("W, D, H =")])
_t = {}
def wood(asset, k=1.0, scale=0.7):
    key = (asset, k, scale)
    if key in _t: return _t[key]
    m = mat(asset, scale).copy(); nt = m.node_tree; b = nt.nodes["Principled BSDF"]
    link = b.inputs["Base Color"].links[0]; src_out = link.from_socket; nt.links.remove(link)
    mx = nt.nodes.new("ShaderNodeMix"); mx.data_type = "RGBA"; mx.blend_type = "MULTIPLY"; mx.inputs[0].default_value = 1.0
    nt.links.new(src_out, mx.inputs[6]); mx.inputs[7].default_value = (k, k * 0.93, k * 0.84, 1)
    nt.links.new(mx.outputs[2], b.inputs["Base Color"]); _t[key] = m; return m

PANEL = wood("american_walnut_veneer", 0.75); DARK = wood("smoked_walnut_veneer", 0.6)
TRIM = wood("walnut_veneer", 0.55); LIGHT = wood("oak_veneer_02", 0.55)
BRASS = plain("brass", (0.45, 0.3, 0.1), 0.3, 1.0); IRON = plain("iron", (0.03, 0.028, 0.026), 0.45, 1.0)
PAPER = plain("paper", (0.62, 0.56, 0.44), 0.8)

def B(x0, x1, y0, y1, z0, z1, m, bevel=0.008):
    return box((x1 - x0, y1 - y0, z1 - z0), ((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), m, 0, bevel)

# ---- imported models -------------------------------------------------------
_proto = {}
def proto(name, pick=None):
    key = (name, pick)
    if key in _proto: return _proto[key]
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=os.path.join(MODELS, name, name + ".gltf"))
    new = [o for o in bpy.data.objects if o not in before]
    bpy.context.view_layer.update()
    mesh = [o for o in new if o.type == "MESH"]
    if pick == "tallest":
        mesh = [max(mesh, key=lambda o: max((o.matrix_world @ Vector(c)).z for c in o.bound_box))]
    data = [(o.data, o.matrix_world.copy()) for o in mesh]
    for o in new: bpy.data.objects.remove(o)
    pts = [mw @ v.co for d, mw in data for v in d.vertices]
    lo = Vector([min(p[i] for p in pts) for i in range(3)]); hi = Vector([max(p[i] for p in pts) for i in range(3)])
    _proto[key] = (data, lo, hi); return _proto[key]

def place(name, x, y, z, rz=0.0, s=1.0, pick=None, tilt=(0, 0), anchor="bottom"):
    data, lo, hi = proto(name, pick)
    az = {"bottom": lo.z, "top": hi.z, "mid": (lo.z + hi.z) / 2}[anchor]
    off = Vector(((lo.x + hi.x) / 2, (lo.y + hi.y) / 2, az))
    T = Matrix.Translation((x, y, z)) @ Matrix.Rotation(rz, 4, "Z") @ Matrix.Rotation(tilt[0], 4, "X") @ Matrix.Rotation(tilt[1], 4, "Y") @ Matrix.Scale(s, 4) @ Matrix.Translation(-off)
    for d, mw in data:
        o = bpy.data.objects.new(name, d); sc.collection.objects.link(o); o.matrix_world = T @ mw

def size(name, pick=None):
    d, lo, hi = proto(name, pick); return hi - lo

# rows of encyclopedias, turned into the wall
def books(x, y0, y1, z, along="y", h=0.26, face=0.0):
    w = size("book_encyclopedia_set_01"); s = h / w.z
    a = y0
    while a < y1 - 0.08:
        L = w.x * s
        if along == "y":
            place("book_encyclopedia_set_01", x, a + L / 2, z, face, s * random.uniform(0.93, 1.02))
        else:
            place("book_encyclopedia_set_01", a + L / 2, x, z, face, s * random.uniform(0.93, 1.02))
        a += L + random.choice((0.01, 0.01, 0.07, 0.16))

# ---- floor, ceiling ----------------------------------------------------------
XL, XR, YB, H = -4.25, 4.25, 10.0, 4.1
x = XL
while x < XR:
    y = -1.5 - random.random()
    while y < YB:
        L = random.uniform(1.3, 2.4); a, b = max(y, -1.5), min(y + L, YB)
        if b > a: B(x + .002, x + .178, a + .002, b, -0.05, 0, wood("old_wooden_floor_02", 0.42, 0.55), 0.002)
        y += L
    x += 0.18
B(XL - .2, XR + .2, -1.5, YB, -0.09, -0.06, plain("gap", (0.01, 0.006, 0.004), .9))
x = XL
while x < XR:
    B(x + .006, x + .114, -1.5, YB, H, H + .04, wood("oak_veneer_04", 0.4), 0.003); x += 0.12
B(XL, XR, -1.5, YB, H + .045, H + .09, plain("gap2", (0.008, 0.005, 0.003), .9))
for yy in (1.2, 4.2, 7.2, 9.85):
    B(XL, XR, yy - .17, yy + .17, H - .24, H + .02, DARK, .02)
    for d in (-.2, .2): B(XL, XR, yy + d - .035, yy + d + .035, H - .07, H, TRIM, .015)
for xx in (XL + .12, -1.55, 1.55, XR - .12):
    B(xx - .15, xx + .15, -1.5, YB, H - .2, H + .02, DARK, .02)

# ---- back wall ----------------------------------------------------------------
B(XL, XR, YB, YB + .1, 0, H, DARK)
def raised(x0, x1, z0, z1, y, m):
    """A framed panel on a wall that faces -y."""
    t = 0.05
    for a in ((x0, x1, z0, z0 + t), (x0, x1, z1 - t, z1), (x0, x0 + t, z0 + t, z1 - t), (x1 - t, x1, z0 + t, z1 - t)):
        B(a[0], a[1], y - .035, y, a[2], a[3], TRIM, .012)
    B(x0 + .1, x1 - .1, y - .022, y, z0 + .1, z1 - .1, m, .018)
def column(x, y, r=0.085):
    B(x - .16, x + .16, y - .14, y, 0, H - .2, PANEL)
    B(x - .2, x + .2, y - .22, y, 0, .22, TRIM); B(x - .2, x + .2, y - .22, y, .95, 1.07, TRIM)
    lathe([(r, 1.07), (r * .82, 3.35), (r * 1.3, 3.42), (r * 1.3, 3.5), (0.001, 3.5)], (x, y - .17, 0), LIGHT, 20)
    B(x - .2, x + .2, y - .2, y, 3.5, 3.62, TRIM)
for z0, z1, d in ((0, .2, .2), (3.62, 3.74, .14), (3.74, 3.9, .24)):
    B(XL, XR, YB - d, YB, z0, z1, TRIM, .02)
for cx in (-3.95, -1.62, 1.62, 3.95): column(cx, YB)

def bookcase(x0, x1):
    y = YB
    B(x0, x1, y - .46, y, 0, .93, PANEL); B(x0 - .03, x1 + .03, y - .5, y, .93, 1.0, TRIM, .02)
    w = (x1 - x0) / 4
    for i in range(4):
        raised(x0 + i * w + .02, x0 + (i + 1) * w - .02, .14, .86, y - .46, PANEL)
        lathe([(.001, 0), (.018, .006), (.012, .022), (.001, .024)], (x0 + i * w + (w - .09 if i % 2 == 0 else .09), y - .5, .55), BRASS, 10).rotation_euler.x = math.pi / 2
    for zz in (1.02, 1.5, 1.98, 2.46, 2.78, 3.12, 3.55):
        B(x0, x1, y - .34, y, zz - .02, zz + .02, TRIM, .004)
    for xx in (x0, x0 + .08 + (x1 - x0 - .16) / 2 - .08, (x0 + x1) / 2 + .08, x1):
        B(xx - .04, xx + .04, y - .36, y, 1.0, 3.62, PANEL)
    mid = (x0 + x1) / 2
    for a, b in ((x0 + .06, mid - .1), (mid + .1, x1 - .06)):
        for zz in (2.8, 3.14): books(y - .2, a, b, zz, "x", 0.29, 0.0)
        for zz in (1.04, 1.52, 2.0):
            books(y - .2, a, a + (b - a) * random.uniform(.55, .95), zz, "x", random.uniform(.27, .34))
        fw = b - a
        for k in range(4): B(a + fw * k / 3 - .012, a + fw * k / 3 + .012, y - .4, y - .37, 1.04, 2.62, TRIM, .004)
        for k in range(5): B(a, b, y - .4, y - .375, 1.04 + k * .395 - .012, 1.04 + k * .395 + .012, TRIM, .004)
    B(mid - .08, mid + .08, y - .39, y, 1.0, 3.62, PANEL)
bookcase(-3.78, -1.8); bookcase(1.8, 3.78)
for a, b in ((-1.45, -.72), (-.68, .68), (.72, 1.45)):
    raised(a, b, .3, 1.0, YB, PANEL); raised(a, b, 1.15, 3.5, YB, PANEL)
place("fancy_picture_frame_02", 0.1, YB - .12, 2.55, 0, 1.6, anchor="mid")
for sx in (-.98, 1.02):
    B(sx - .08, sx + .08, YB - .08, YB - .03, 2.55, 2.95, plain("plate", (.35, .3, .22), .4, .8))
    lathe([(.11, 0), (.05, .14), (.015, .17)], (sx, YB - .18, 2.62), IRON, 24)

# ---- left wall with arched windows -----------------------------------------------
def arch_wall(yc, w, z0, zs):
    """Window frame, glazing bars and the wall filling above the arch."""
    r = w / 2
    B(XL - .25, XL, yc - r, yc + r, 0, z0, PANEL)
    B(XL - .05, XL + .1, yc - r - .08, yc + r + .08, z0 - .06, z0 + .03, TRIM, .015)
    n = 24
    for i in range(n):
        a, b = -r + w * i / n, -r + w * (i + 1) / n
        zz = zs + math.sqrt(max(r * r - ((a + b) / 2) ** 2, 0))
        B(XL - .25, XL, yc + a, yc + b + .002, zz, H, PANEL, 0)
    seg = 28
    for i in range(seg):
        t = math.pi * (i + .5) / seg; L = math.pi * r / seg * 1.15
        o = box((.12, .085, L), (XL + .01, yc + r * math.cos(t), zs + r * math.sin(t)), LIGHT, 0, .006); o.rotation_euler.x = t
    for dy in (-r, r): B(XL - .05, XL + .07, yc + dy - .045, yc + dy + .045, z0, zs, LIGHT)
    for dy in (-r / 3, 0, r / 3): B(XL - .04, XL - .01, yc + dy - .016, yc + dy + .016, z0, zs + math.sqrt(r * r - dy * dy), LIGHT, .003)
    zz = z0 + .42
    while zz < zs + .05:
        B(XL - .04, XL - .01, yc - r, yc + r, zz - .016, zz + .016, LIGHT, .003); zz += .42
    B(XL - .03, XL, yc - r, yc + r, (z0 + zs) / 2 - .035, (z0 + zs) / 2 + .035, LIGHT, .004)

WINDOWS = ((3.0, 1.3), (4.75, 1.35), (8.35, 1.3))
edges = [-1.5] + [v for yc, w in WINDOWS for v in (yc - w / 2, yc + w / 2)] + [YB]
for a, b in zip(edges[::2], edges[1::2]):
    if b - a < .02: continue
    B(XL - .25, XL, a, b, 0, H, DARK)
    B(XL, XL + .06, a + .03, b - .03, .1, .9, PANEL)
    B(XL, XL + .09, a, b, .95, 1.05, TRIM, .02)
    for yy in (a + .07, b - .07):
        B(XL, XL + .1, yy - .07, yy + .07, 0, H - .2, TRIM, .02)
for yc, w in WINDOWS: arch_wall(yc, w, .98, 2.85)
B(XL, XL + .16, -1.5, YB, 3.72, 3.9, TRIM, .03)
B(XL, XL + .02, 5.6, 7.55, 1.2, 3.4, plain("slate", (.045, .055, .065), .7))
for a in ((5.56, 7.59, 3.4, 3.48), (5.56, 7.59, 1.12, 1.2), (5.56, 5.64, 1.2, 3.4), (7.51, 7.59, 1.2, 3.4)):
    B(XL, XL + .07, a[0], a[1], a[2], a[3], TRIM, .015)
place("kite_shield", XL + .12, 6.15, 2.05, math.pi / 2, 0.82, anchor="mid")
place("antique_estoc", XL + .09, 6.95, 1.95, math.pi / 2, 0.9, anchor="mid")
for t in (-52, 52):
    place("antique_estoc", XL + .1, 6.5, 3.1, math.pi / 2, 0.75, tilt=(0, math.radians(t)), anchor="mid")
for yy in (5.55, 7.75):
    place("industrial_wall_sconce", XL + .2, yy, 3.25, math.pi / 2, 1.0, anchor="mid")
# counter cabinet under the swords, and the candle table up front
B(XL, XL + .5, 5.55, 7.6, 0, .95, PANEL); B(XL, XL + .56, 5.5, 7.65, .95, 1.01, TRIM, .02)
for a, b in ((5.6, 6.55), (6.6, 7.55)): B(XL + .5, XL + .53, a, b, .14, .86, TRIM, .012)
B(-3.75, -2.95, 3.9, 4.55, .74, .8, TRIM, .015)
for xx in (-3.68, -3.02):
    for yy in (3.97, 4.48): B(xx - .035, xx + .035, yy - .035, yy + .035, 0, .74, DARK)
place("brass_candleholders", -3.35, 4.2, .8, 0.2, 0.82, pick="tallest")

# ---- right wall: tall library shelves, counter, ladder -------------------------
B(XR, XR + .1, -1.5, YB, 0, H, DARK)
B(XR - .55, XR, 2.0, 9.45, 0, 1.12, PANEL); B(XR - .62, XR, 2.0, 9.5, 1.12, 1.2, TRIM, .02)
y = 2.05
while y < 9.3:
    B(XR - .58, XR - .55, y, y + .72, .16, 1.02, TRIM, .014)
    B(XR - .6, XR - .57, y + .1, y + .62, .26, .92, PANEL, .014)
    lathe([(.016, 0), (.016, .03), (.001, .035)], (XR - .615, y + .66, .6), BRASS, 10); y += .78
uprights = (2.0, 3.55, 5.1, 6.6, 8.0, 9.45)
for yy in uprights: B(XR - .42, XR, yy - .06, yy + .06, 1.2, 3.72, PANEL)
for zz in (1.72, 2.25, 2.78, 3.27, 3.72):
    B(XR - .38, XR, 2.0, 9.45, zz - .025, zz + .025, TRIM, .006)
B(XR - .5, XR - .38, 1.9, 9.6, 2.74, 2.84, TRIM, .02)
for a, b in zip(uprights, uprights[1:]):
    for zz in (2.81, 3.30): books(XR - .2, a + .1, b - .08, zz, "y", .34, -math.pi / 2)
    for zz in (1.75, 2.28):
        if random.random() < .65: books(XR - .2, a + .1, a + (b - a) * random.uniform(.45, .9), zz, "y", .33, -math.pi / 2)
for yy in (8.3, 8.75, 9.15):
    B(XR - .46, XR - .43, yy - .012, yy + .012, 1.2, 2.72, TRIM, .003)
for zz in (1.25, 1.75, 2.25, 2.7): B(XR - .46, XR - .43, 8.0, 9.45, zz - .012, zz + .012, TRIM, .003)
place("Television_01", XR - .34, 6.75, 1.2, -math.pi / 2 - .15, 0.95)
place("television_02", XR - .34, 6.05, 1.2, -math.pi / 2 + .1, 0.95)
place("vintage_radio_transceiver", XR - .32, 5.0, 1.2, -math.pi / 2, 0.8)
place("mantel_clock_01", XR - .2, 4.3, 1.745, -math.pi / 2, 1.2)
place("Camera_01", XR - .22, 6.15, 2.275, -math.pi / 2, 1.5)
place("vintage_video_camera", XR - .22, 5.55, 2.275, -math.pi / 2 - .5, 1.8)
place("antique_ceramic_vase_01", XR - .2, 7.35, 1.745, 0, 0.6)
# brass rail and rolling ladder
o = lathe([(.022, 0), (.022, 7.6)], (XR - .52, 1.9, 2.79), IRON, 10); o.rotation_euler.x = -math.pi / 2
def rod(p, q, r, m):
    p, q = Vector(p), Vector(q); d = q - p
    o = lathe([(r, 0), (r, d.length)], p, m, 10)
    o.rotation_mode = "QUATERNION"; o.rotation_quaternion = d.to_track_quat("Z", "Y")
for yy in (3.55, 4.15):
    rod((2.95, yy, 0), (XR - .52, yy, 2.85), .035, LIGHT); rod((XR - .52, yy, 2.85), (XR - .42, yy, 3.6), .028, IRON)
    rod((2.8, yy, .12), (2.78, yy, 1.05), .012, IRON); rod((2.78, yy, 1.05), (3.38, yy, 1.45), .012, IRON)
for i in range(1, 12):
    f = i / 12; xx = 2.95 + (XR - .52 - 2.95) * f; zz = 2.85 * f
    B(xx - .07, xx + .07, 3.55, 4.15, zz - .018, zz + .018, LIGHT, .006)

# ---- desk, seats, ornaments -------------------------------------------------------
def desk(cx, y0, w, d):
    x0, x1 = cx - w / 2, cx + w / 2
    B(x0 - .06, x1 + .06, y0 - .06, y0 + d + .06, .76, .83, LIGHT, .02)
    B(x0, x1, y0, y0 + d, .7, .76, TRIM)
    for a, b in ((x0, x0 + .62), (x1 - .62, x1)):
        B(a, b, y0, y0 + d, .09, .7, PANEL); B(a - .03, b + .03, y0 - .03, y0 + d + .03, 0, .09, TRIM, .015)
        raised(a + .06, b - .06, .15, .66, y0, LIGHT)
    B(x0 + .62, x1 - .62, y0 + .12, y0 + .16, .12, .7, PANEL)
    raised(x0 + .7, x1 - .7, .18, .64, y0 + .12, LIGHT)
    for xx in (x0 + .03, x0 + .59, x1 - .59, x1 - .03):
        lathe([(.035, .09), (.028, .66), (.042, .7)], (xx, y0 - .01, 0), LIGHT, 12)
desk(0.12, 7.6, 2.55, 0.9)
place("concrete_cat_statue", 0.12, 7.95, .83, -0.5, 2.1)
place("dining_chair_02", -0.82, 8.9, 0, 0.1, 1.15)
place("ArmChair_01", -3.0, 8.55, 0, 0.75, 1.1)
place("side_table_tall_01", 3.35, 8.6, 0, 0, 1.0)
place("potted_plant_02", 3.45, 7.0, 0.42, 1.1, 1.25)
lathe([(.001, 0), (.17, 0), (.22, .42), (.19, .42), (.17, .05)], (3.45, 7.0, 0), plain("pot", (.55, .5, .42), .5), 32)
# the vase mid-air, with its flowers
place("antique_ceramic_vase_01", 0.42, 7.05, 0.82, 0.3, 1.0, tilt=(0, math.radians(38)), anchor="mid")
for k in range(5):
    place("periwinkle_plant", 0.58 + random.uniform(-.06, .08), 7.0 + random.uniform(-.05, .05), 0.99 + random.uniform(-.03, .05),
          random.uniform(0, 6.3), 0.42, pick="tallest", tilt=(random.uniform(-.3, .3), random.uniform(.3, .9)))
# desk litter
lathe([(.001, 0), (.045, 0), (.05, .11), (.043, .11), (.04, .01)], (-.95, 7.8, .83), plain("cup", (.7, .66, .56), .3), 20)
for dx, rz in ((-.62, .2), (-.42, -.3), (.85, .15), (1.05, -.25)):
    box((.21, .29, .006), (.12 + dx, 7.82, .834), PAPER, rz, 0)
for xx in (.95, 1.25):
    o = lathe([(.035, -.12), (.035, .12)], (xx, 7.75, .87), PAPER, 14); o.rotation_euler = (0, math.pi / 2, random.uniform(-.4, .4))
# chandelier
place("Chandelier_01", 0.1, 7.0, H + .02, 0, 1.45, anchor="top")
# floor litter and a tipped wire basket
for i in range(42):
    x, y = random.uniform(-2.6, 2.6), random.uniform(5.0, 7.3)
    box((random.uniform(.06, .24), random.uniform(.05, .2), .003), (x, y, .004), PAPER, random.uniform(0, 3.1), 0)
def basket(x, y):
    ax = Matrix.Translation((x, y, .17)) @ Matrix.Rotation(.45, 4, "Z") @ Matrix.Rotation(math.pi / 2 - .1, 4, "Y")
    for i in range(22):
        t = math.tau * i / 22
        a = ax @ Vector((.13 * math.cos(t), .13 * math.sin(t), -.2)); b = ax @ Vector((.17 * math.cos(t), .17 * math.sin(t), .2))
        rod(a, b, .005, IRON)
    for h, r in ((-.2, .13), (-.07, .143), (.07, .157), (.2, .17)):
        for i in range(22):
            t, u = math.tau * i / 22, math.tau * (i + 1) / 22
            rod(ax @ Vector((r * math.cos(t), r * math.sin(t), h)), ax @ Vector((r * math.cos(u), r * math.sin(u), h)), .007, IRON)
basket(-1.75, 5.7)

# ---- light -------------------------------------------------------------------------
wld = bpy.data.worlds.new("w"); sc.world = wld; wld.use_nodes = True
bg = wld.node_tree.nodes["Background"]; bg.inputs[0].default_value = (1.0, 0.86, 0.66, 1); bg.inputs[1].default_value = 2.2
def light(kind, loc, energy, col, rot=(0, 0, 0), size_=None):
    L = bpy.data.lights.new("l", kind); L.energy = energy; L.color = col
    o = bpy.data.objects.new("l", L); sc.collection.objects.link(o); o.location = loc; o.rotation_euler = rot
    if size_ is not None:
        if kind == "AREA": L.size = size_
        else: L.shadow_soft_size = size_
    return o
d = Vector((1.0, 0.40, -0.22)).normalized()
sun = light("SUN", (-9, 3, 6), 20.0, (1.0, 0.72, 0.42)); sun.rotation_mode = "QUATERNION"; sun.rotation_quaternion = d.to_track_quat("-Z", "Y")
sun.data.angle = math.radians(0.8)
for yc, w in WINDOWS: light("AREA", (XL - .45, yc, 2.2), 85, (1.0, 0.82, 0.58), (0, -math.pi / 2, 0), 1.3)
light("AREA", (0, -1.0, 2.8), 130, (1.0, 0.8, 0.6), (math.radians(78), 0, 0), 4.0)
light("POINT", (0.1, 7.0, 3.1), 40, (1.0, 0.68, 0.38), size_=0.35)
# dusty air
vm = bpy.data.materials.new("haze"); vm.use_nodes = True; nt = vm.node_tree
nt.nodes.remove(nt.nodes["Principled BSDF"])
pv = nt.nodes.new("ShaderNodeVolumePrincipled"); pv.inputs["Color"].default_value = (0.9, 0.8, 0.65, 1)
pv.inputs["Density"].default_value = float(os.environ.get("HAZE", "0.016")); pv.inputs["Anisotropy"].default_value = 0.55
nt.links.new(pv.outputs[0], nt.nodes["Material Output"].inputs["Volume"])
B(XL + .01, XR - .01, -1.4, YB - .01, .01, H - .01, vm, 0)

cam = bpy.data.cameras.new("c"); cam.lens = 20; cam.sensor_width = 36; cam.shift_y = 0.013
c = bpy.data.objects.new("c", cam); sc.collection.objects.link(c); sc.camera = c
c.location = (0, 0, 1.7); c.rotation_euler = (math.pi / 2, 0, 0)
sc.render.engine = "CYCLES"; sc.cycles.samples = int(os.environ.get("SPP", "64")); sc.cycles.use_denoising = False
sc.cycles.sample_clamp_indirect = 6.0; sc.cycles.volume_bounces = 0
sc.render.resolution_x = 2000; sc.render.resolution_y = 608
sc.render.resolution_percentage = int(os.environ.get("PCT", "100"))
sc.view_settings.view_transform = "AgX"; sc.view_settings.look = "AgX - Medium High Contrast"; sc.view_settings.exposure = 0.55
sc.render.filepath = OUT
bpy.ops.render.render(write_still=True)
