# room_now.py - the Wooden Room as the saved game scene has it, rebuilt in Blender from the game's own files, and the
# objects this plan proposes on top. For pictures only.   python room_now.py <out.png> <view> now|plan [percent] [samples]
import json, math, os, random, sys
import bpy, bmesh
from mathutils import Matrix, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
import looks, scene_file as sf, unicorn as U
ROOM = os.path.join(sf.KIT, "Assets/_Project/Rooms/Wooden")
TEX = os.environ.get("ROOM_TEX", os.path.join(ROOM, "Textures"))        # a folder with the real files if these are LFS pointers
WOOD = os.path.join(sf.KIT, "Assets/_Project/Art/Wood")
# where the plan puts things: x, y, heading in degrees (0 = to the right, 90 = away from the door)
SPOT = (1.5, 5.4, -70); LOG_TO = (-1.7, 6.75, 0); RUG = (0.75, 2.5, 4.15, 6.75); SHELF_Y = (2.39, 3.61)

lin = lambda c: c / 12.92 if c <= .04045 else ((c + .055) / 1.055) ** 2.4
srgb = lambda c: c * 12.92 if c <= .0031308 else 1.055 * c ** (1 / 2.4) - .055


def image(path, data=False):
    if not os.path.exists(path) or os.path.getsize(path) < 200: return None
    i = bpy.data.images.load(path, check_existing=True)
    if data: i.colorspace_settings.name = "Non-Color"
    return i


def lit(name, albedo=None, normal=None, mask=None, tint=(1, 1, 1), rough=.55, metal=0.0, tiling=1.0, smooth=1.0):
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree; L = nt.links.new; b = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    b.inputs["Base Color"].default_value = (*tint, 1); b.inputs["Roughness"].default_value = rough; b.inputs["Metallic"].default_value = metal
    uv = nt.nodes.new("ShaderNodeTexCoord"); mp = nt.nodes.new("ShaderNodeMapping"); mp.inputs["Scale"].default_value = (tiling, tiling, 1); L(uv.outputs["UV"], mp.inputs[0])
    def tex(img): n = nt.nodes.new("ShaderNodeTexImage"); n.image = img; L(mp.outputs[0], n.inputs[0]); return n
    if albedo:
        mx = nt.nodes.new("ShaderNodeMix"); mx.data_type = "RGBA"; mx.blend_type = "MULTIPLY"; mx.inputs[0].default_value = 1; L(tex(albedo).outputs[0], mx.inputs[6]); mx.inputs[7].default_value = (*tint, 1)
        L(mx.outputs[2], b.inputs["Base Color"])
    if normal: n = nt.nodes.new("ShaderNodeNormalMap"); n.inputs[0].default_value = .8; L(tex(normal).outputs[0], n.inputs[1]); L(n.outputs[0], b.inputs["Normal"])
    if mask:                                                               # metallic in red, smoothness in alpha
        t = tex(mask); s = nt.nodes.new("ShaderNodeMath"); s.operation = "MULTIPLY_ADD"; L(t.outputs[1], s.inputs[0]); s.inputs[1].default_value = -smooth; s.inputs[2].default_value = 1; L(s.outputs[0], b.inputs["Roughness"])
        sp = nt.nodes.new("ShaderNodeSeparateColor"); L(t.outputs[0], sp.inputs[0]); L(sp.outputs[0], b.inputs["Metallic"])
    return m


def room_materials():
    """The builder's own rules (WoodenRoomBuilder.Materials): golden veneers, a polished plank floor."""
    out = {}
    for m in json.load(open(os.path.join(ROOM, "materials.json")))["materials"]:
        g = [srgb(c) for c in m["color"]]; f = lambda k: image(os.path.join(TEX, m[k]), k != "albedo") if m[k] else None
        if m["name"].startswith("old_wooden_floor"):
            out[m["name"]] = lit(m["name"], image(os.path.join(TEX, "walnut_veneer_diff.jpg")), image(os.path.join(TEX, "walnut_veneer_nor.jpg"), True), None, [lin(c) for c in (1, .82, .60)], .24, tiling=m["tiling"]); continue
        if "veneer" in m["name"]: g = [c * k for c, k in zip(g, (1.35, 1.18, .86))]
        out[m["name"]] = lit(m["name"], f("albedo"), f("normal"), f("mask"), [lin(c) for c in g], m["roughness"], m["metallic"], m["tiling"])
    return out


def fbx(path):
    before = set(bpy.data.objects); bpy.ops.import_scene.fbx(filepath=path); bpy.context.view_layer.update()
    return [o for o in bpy.data.objects if o not in before]


def item(iid, T, cache={}):
    if iid not in cache:
        new = fbx(os.path.join(sf.ITEMS, iid, iid + ".fbx")); keep = []
        d = os.path.join(sf.ITEMS, iid, "textures"); files = os.listdir(d) if os.path.isdir(d) else []
        colour = {f: f.lower().replace("gold", "") for f in files if f.endswith((".jpg", ".png")) and ("_diff" in f.lower() or "albedo" in f.lower() or "_drawing" in f.lower() or (f.startswith("interior") and "_normal" not in f))}
        for o in new:
            if o.type != "MESH" or "Shell" in o.name: continue
            for s in o.material_slots:
                name = s.material.name.split(".")[0].lower(); name = iid + "_diff" if name.endswith("_baked") else iid + "_drawing" if "drawing" in name else name; hit = [f for f, l in colour.items() if l.startswith(name.replace("gold", ""))] or (list(colour) if len(colour) == 1 else [])
                b = next((n for n in s.material.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None); base = tuple(b.inputs["Base Color"].default_value[:3]) if b else (.5, .5, .5)
                metal = .9 if any(k in name for k in ("brass", "iron", "steel", "chandelier", "candle", "sconce")) else 0
                s.material = lit(iid + name, image(os.path.join(d, hit[0])) if hit else None, None, None, base if name == "iron" or not hit else (1, 1, 1), .28 if "polished" in name else .5, 0 if hit else metal)
            keep.append((o.data, o.matrix_world.copy()))
        for o in new: bpy.data.objects.remove(o)
        cache[iid] = keep
    for me, mw in cache[iid]:
        o = bpy.data.objects.new(iid, me); bpy.context.scene.collection.objects.link(o); o.matrix_world = T @ mw


def raw(name, data, mat, T=None):
    vs, uvs, tris = data; me = bpy.data.meshes.new(name); me.from_pydata(vs, [], tris); lay = me.uv_layers.new(name="UVMap")
    for l in me.loops: lay.data[l.index].uv = uvs[l.vertex_index]
    me.materials.append(mat); o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
    if T: o.matrix_world = T
    return o


def bark(name, look):
    m = lit(name, image(os.path.join(WOOD, "Bark_Albedo.jpg")), None, None, (1, 1, 1) if not look else (.75, .62, .5), .85); nt = m.node_tree
    for n in nt.nodes:
        if n.type == "TEX_IMAGE": n.projection = "BOX"; n.projection_blend = .3
        if n.type == "MAPPING":
            n.inputs["Scale"].default_value = (1.1,) * 3; co = next(q for q in nt.nodes if q.type == "TEX_COORD"); nt.links.new(co.outputs["Object"], n.inputs[0])
    t = next(n for n in nt.nodes if n.type == "TEX_IMAGE"); bp = nt.nodes.new("ShaderNodeBump"); bp.inputs["Distance"].default_value = .02; b = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    nt.links.new(t.outputs[0], bp.inputs["Height"]); nt.links.new(bp.outputs[0], b.inputs["Normal"]); gm = nt.nodes.new("ShaderNodeGamma"); gm.inputs[1].default_value = 1.7
    mx = next(n for n in nt.nodes if n.type == "MIX"); nt.links.new(t.outputs[0], gm.inputs[0]); nt.links.new(gm.outputs[0], mx.inputs[6]); return m


def box(x0, x1, y0, y1, z0, z1, mat, bevel=.004):
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1); me = bpy.data.meshes.new("box"); s, c = ((x1 - x0), (y1 - y0), (z1 - z0)), ((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2)
    for v in bm.verts: v.co = Vector([v.co[i] * s[i] for i in range(3)])
    bm.to_mesh(me); bm.free(); lay = me.uv_layers.new(name="UVMap")
    for p in me.polygons:
        n = max(range(3), key=lambda i: abs(p.normal[i])); a, b = [i for i in range(3) if i != n]
        if s[a] > s[b]: a, b = b, a
        for li in p.loop_indices: co = me.vertices[me.loops[li].vertex_index].co; lay.data[li].uv = (co[a], co[b])
    me.materials.append(mat); o = bpy.data.objects.new("box", me); bpy.context.scene.collection.objects.link(o); o.location = c
    if bevel: md = o.modifiers.new("b", "BEVEL"); md.width = bevel; md.segments = 2
    return o


def place_log(center, new, data):
    """The matrix that takes a log from where the scene has it to its new place."""
    old = center; return Matrix.Translation((new[0], new[1], 0)) @ Matrix.Rotation(math.radians(new[2] - old[2]), 4, "Z") @ Matrix.Translation((-old[0], -old[1], 0))


# ---- the proposal ----------------------------------------------------------------------------------------------------
class Books:
    """Single books in mixed colours: covers, a page block and gilt lines, all in one mesh per colour."""
    def __init__(self):
        r = lambda n, c, k=.55: looks.plain(n, c, k)
        self.cover = [looks.plain("book green", looks.GREEN, .5), looks.plain("book oxblood", looks.OXBLOOD, .5), looks.plain("book tan", looks.TAN, .6), looks.plain("book cream", looks.CREAM, .7), looks.plain("book brown", "#4a2c1a", .55)]
        self.share = (30, 30, 20, 8, 12); self.pages, self.gilt = looks.plain("pages", "#e3d6b8", .9), looks.plain("gilt", (.8, .55, .2), .35, 1.0)
        self.bm = {m.name: (bmesh.new(), m) for m in self.cover + [self.pages, self.gilt]}; self.rng = random.Random(18); self.n = 0
    def slab(self, mat, T, a, b):
        bm = self.bm[mat.name][0]; v = [bm.verts.new(T @ Vector((x, y, z))) for x in (a[0], b[0]) for y in (a[1], b[1]) for z in (a[2], b[2])]
        for f in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)): bm.faces.new([v[i] for i in f])
    def book(self, T, w, h, d, kind=None):
        """Spine at -y, standing on z = 0, from x = 0 to w."""
        c = self.cover[kind] if kind is not None else self.rng.choices(self.cover, self.share)[0]; t = .003
        self.slab(c, T, (0, -d, 0), (t, 0, h)); self.slab(c, T, (w - t, -d, 0), (w, 0, h)); self.slab(c, T, (t, -d, 0), (w - t, -d + .004, h)); self.slab(self.pages, T, (t, -d + .004, .004), (w - t, -.005, h - .005))
        for f in (.12, .20, .80, .88): self.slab(self.gilt, T, (.002, -d - .0006, h * f), (w - .002, -d + .001, h * f + .003))
        self.n += 1
    def row(self, start, along, facing, length, clear, depth=.165, fill=1.0):
        """Books from 'start' for 'length' metres along a shelf; 'clear' is the free height. In runs of one colour, as sets are kept."""
        along, facing = Vector(along), Vector(facing); x = 0.0; run, kind, h0, w0 = 0, 0, 0, 0
        while x < length * fill - .03:
            if run == 0: run = self.rng.choice((1, 2, 3, 5, 6)); kind = self.rng.choices(range(5), self.share)[0]; h0 = min(clear - .03, self.rng.uniform(.215, .30)); w0 = self.rng.uniform(.026, .048)
            w, h = w0 * self.rng.uniform(.93, 1.07), h0 if run else h0; run -= 1
            if x + w > length: break
            lean = math.radians(self.rng.uniform(9, 14)) if self.rng.random() < .025 else 0
            o = Vector(start) + along * x; R = Matrix((along, -facing, (0, 0, 1))).transposed().to_4x4()
            self.book(Matrix.Translation(o) @ R @ Matrix.Rotation(lean, 4, "Y"), w, h, depth * self.rng.uniform(.93, 1.0), kind); x += w + .0008 + (h * math.sin(lean) if lean else 0)
            if self.rng.random() < .03: x += self.rng.uniform(.04, .12); run = 0
    def finish(self):
        for name, (bm, m) in self.bm.items():
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces); me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free(); me.materials.append(m); bpy.context.scene.collection.objects.link(bpy.data.objects.new(name, me))


def all_books(B):
    for x0, x1 in ((-3.78, -1.8), (1.8, 3.78)):
        mid = (x0 + x1) / 2
        for a, b in ((x0 + .05, mid - .09), (mid + .09, x1 - .05)):
            for z, clear, fill in ((2.80, .30, 1), (3.14, .38, 1), (1.04, .44, B.rng.uniform(.6, .97)), (1.52, .44, B.rng.uniform(.6, .97)), (2.0, .44, B.rng.uniform(.6, .97))):
                B.row((a, 9.93, z), (1, 0, 0), (0, -1, 0), b - a, clear, fill=fill)
    up = (2.0, 3.55, 5.1, 6.6, 8.0, 9.45)
    has = {(1.75, 0): .6, (1.75, 1): .45, (2.28, 1): .8, (1.75, 2): .85, (1.75, 3): .3, (2.28, 3): .9, (2.28, 4): .92}
    for i, (a, b) in enumerate(zip(up, up[1:])):
        for z, clear in ((2.81, .44), (3.30, .40), (1.75, .48), (2.28, .47)):
            fill = 1 if z > 2.5 else has.get((z, i), 0)
            if fill: B.row((4.17, b - .07, z), (0, -1, 0), (-1, 0, 0), b - a - .14, clear, fill=fill)


def rug():
    x0, x1, y0, y1 = RUG; g = looks.plain("rug", looks.GREEN, .95, bump=.6); c = looks.plain("rug line", looks.CREAM, .95, bump=.6); d = looks.plain("rug dark", "#143c33", .95, bump=.6)
    box(x0, x1, y0, y1, .001, .009, g, .003)
    for k, m, w in ((.07, c, .018), (.125, c, .045), (.215, c, .012)):
        for a in ((x0 + k, x1 - k, y0 + k, y0 + k + w), (x0 + k, x1 - k, y1 - k - w, y1 - k), (x0 + k, x0 + k + w, y0 + k + w, y1 - k - w), (x1 - k - w, x1 - k, y0 + k + w, y1 - k - w)): box(*a, .009, .0098, m, 0)
    n = 74
    for i in range(n):
        x = x0 + (x1 - x0) * (i + .5) / n
        for y, s in ((y0, -1), (y1, 1)): box(x - .006, x + .006, min(y, y + s * .06), max(y, y + s * .06), .001, .005, c, 0)


def low_shelf(B):
    w = looks.wood("pine boards", "#f0cf98", 1.7, .75, 1.3); y0, y1 = SHELF_Y; x0, x1, t = -4.245, -3.965, .019; brass = looks.plain("screws", (.8, .55, .2), .3, 1)
    for y in (y0, y1 - t): box(x0, x1, y, y + t, 0, .692, w, .0015)
    box(x0, x1 + .012, y0 - .012, y1 + .012, .692, .711, w, .002)
    for z in (.075, .375): box(x0, x1 - .004, y0 + t, y1 - t, z, z + t, w, .0015)
    box(x0, x0 + .006, y0 + t, y1 - t, .075, .692, w, 0); box(x1 - .035, x1 - .020, y0 + t, y1 - t, 0, .075, w, .0015)
    for z in (.085, .385):
        for x in (x0 + .05, x0 + .14, x0 + .23):
            for y in (y0 - .0005, y1 + .0005): bpy.context.scene.collection.objects.link(screw(x, y, z, brass))
    B.row((x0 + .19, y1 - t - .01, .094), (0, -1, 0), (1, 0, 0), y1 - y0 - 2 * t - .02, .28, .17, .72); B.row((x0 + .19, y1 - t - .01, .394), (0, -1, 0), (1, 0, 0), y1 - y0 - 2 * t - .02, .29, .17, .60)


def screw(x, y, z, mat):
    bm = bmesh.new(); bmesh.ops.create_cone(bm, cap_ends=True, segments=14, radius1=.0045, radius2=.0045, depth=.002); me = bpy.data.meshes.new("screw"); bm.to_mesh(me); bm.free(); me.materials.append(mat)
    o = bpy.data.objects.new("screw", me); o.location = (x, y, z); o.rotation_euler = (math.pi / 2, 0, 0); return o


def put_unicorn(mats, x, y, z, heading, s=1.0, turn=1.0):
    k = U.build(mats, turn=turn); U.stand(k, Matrix.Translation((x, y, z)) @ Matrix.Rotation(math.radians(heading), 4, "Z") @ Matrix.Scale(s, 4)); return k


# ---- everything together ---------------------------------------------------------------------------------------------
def build(plan, unicorn=True):
    looks.clear(); D = sf.docs(); mats = room_materials(); sc = bpy.context.scene
    for f in ("wooden_arch", "wooden_props"):
        for o in fbx(os.path.join(ROOM, "Models", f + ".fbx")):
            if o.type != "MESH": continue
            if plan and o.name.startswith("book_"): bpy.data.objects.remove(o); continue
            for s in o.material_slots:
                if s.material and s.material.name in mats: s.material = mats[s.material.name]
                elif s.material: s.material = next((m for n, m in mats.items() if n.split(".")[0] == s.material.name.split(".")[0]), s.material)
    for e in sf.items(D):
        if plan and e["id"] == "wd_books": continue
        item(e["id"], Matrix.Translation((e["x"], e["y"], e["z"])) @ Matrix.Rotation(math.radians(e["yaw"]), 4, "Z") @ Matrix.Scale(e["scale"], 4))
    for e in json.load(open(os.path.join(sf.KIT, "Assets/_Project/Data/Rooms/WoodenRoom.objects.json")))["objects"]:           # made for the room since
        item(e["id"], Matrix.Translation((e["x"], e["y"], e["z"])) @ Matrix.Rotation(math.radians(e.get("yaw", 0)), 4, "Z") @ Matrix.Scale(e.get("scale", 1), 4))
    pick = lambda n: next(m for k, m in mats.items() if n in k)
    box(-4.5, 4.5, -1.75, -1.5, 0, 4.1, pick("smoked_walnut"), 0); box(-4.25, 4.25, -1.5, -1.44, .1, .9, pick("american_walnut"), 0); box(-4.25, 4.25, -1.5, -1.41, .95, 1.05, pick("walnut_veneer"), 0)
    M = sf.meshes(D)
    stone = lit("stone", image(os.path.join(TEX, "stone_atlas_diff.jpg")), image(os.path.join(TEX, "stone_atlas_nor.jpg"), True), None, (1, 1, 1), .5); raw("stone", M["Stone patches"][0], stone).location.z = .0015
    young, old = bark("bark", 0), bark("old bark", 1)
    for n, l in M.items():
        if "Log" not in n: continue
        T = place_log((1.2, 4.9, 15), LOG_TO, None) if (plan or os.environ.get("MOVED")) and n.startswith("Big Log") else None
        if os.environ.get("UPRIGHT") and n.startswith("Old Small Log"): T = place_log((-.06, 5.72, 17), [float(v) for v in os.environ["UPRIGHT"].split(",")], None)      # the option in question 4
        o = raw(n, l[0], old if n.startswith("Old") else young, T)
        for p in o.data.polygons: p.use_smooth = True
    glow = bpy.data.materials.new("sky"); glow.use_nodes = True; nt = glow.node_tree; e = nt.nodes.new("ShaderNodeEmission"); e.inputs[0].default_value = (1, .90, .72, 1); e.inputs[1].default_value = 7; nt.links.new(e.outputs[0], next(n for n in nt.nodes if n.type == "OUTPUT_MATERIAL").inputs[0])
    for d in M["sky"]:
        o = raw("sky", d, glow); o.visible_shadow = o.visible_diffuse = o.visible_glossy = o.visible_transmission = False
    shaft = bpy.data.materials.new("shaft"); shaft.use_nodes = True; nt = shaft.node_tree; L = nt.links.new
    uv = nt.nodes.new("ShaderNodeTexCoord"); sp = nt.nodes.new("ShaderNodeSeparateXYZ"); L(uv.outputs["UV"], sp.inputs[0])
    def mth(op, a, b=None, v=None):
        n = nt.nodes.new("ShaderNodeMath"); n.operation = op; L(a, n.inputs[0])
        if b is not None: L(b, n.inputs[1])
        if v is not None: n.inputs[1].default_value = v
        return n.outputs[0]
    across = mth("POWER", mth("SINE", mth("MULTIPLY", sp.outputs[1], v=math.pi)), v=2.0); inv = nt.nodes.new("ShaderNodeMath"); inv.operation = "SUBTRACT"; inv.inputs[0].default_value = 1; L(sp.outputs[0], inv.inputs[1])
    em = nt.nodes.new("ShaderNodeEmission"); em.inputs[0].default_value = (1, .74, .42, 1); L(mth("MULTIPLY", mth("MULTIPLY", across, inv.outputs[0]), v=.20), em.inputs[1]); tr = nt.nodes.new("ShaderNodeBsdfTransparent"); ad = nt.nodes.new("ShaderNodeAddShader"); L(em.outputs[0], ad.inputs[0]); L(tr.outputs[0], ad.inputs[1])
    L(ad.outputs[0], next(n for n in nt.nodes if n.type == "OUTPUT_MATERIAL").inputs[0])
    for d in M["shaft"]:
        o = raw("shaft", d, shaft); o.visible_shadow = o.visible_diffuse = o.visible_glossy = False
    if plan:
        B = Books(); all_books(B); low_shelf(B); B.finish(); print("BOOKS", B.n); rug()
        um = looks.unicorn_mats()
        if unicorn: put_unicorn(um, SPOT[0], SPOT[1], .010, SPOT[2])
        put_unicorn(um, -4.09, 2.95, .711, -62, .2 / 1.2, 1.6)
    # the game's light: late sun from the left, glowing windows, a soft fill behind you, the chandelier
    w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (1, .8, .58, 1); w.node_tree.nodes["Background"].inputs[1].default_value = .5
    looks.light("SUN", (-9, 3, 6), 26, (1, .70, .40), (1, .40, -.45), math.radians(.7))
    for y in (3.0, 4.75, 8.35): looks.light("AREA", (-4.32, y, 2.2), 95, (1, .84, .62), (1, 0, 0), 1.3)
    looks.light("AREA", (0, -1.2, 2.9), 110, (1, .82, .64), (0, 1, -.15), 3.2); looks.light("POINT", (.1, 7, 3.0), 45, (1, .70, .42), size=.25); looks.light("AREA", (1.2, 4.0, 3.8), 40, (1, .84, .66), (0, 0, -1), 3.0)


VIEWS = {   # eye (1.7 m), what it looks at, lens
    "start": ((0, 1.2, 1.7), (.18, 9, 1.30), 19), "door_right": ((3.45, -.9, 1.7), (-.55, 6.2, .95), 20), "window_corner": ((-3.75, 9.0, 1.7), (1.55, 3.9, .75), 19),
    "library_corner": ((3.0, 9.15, 1.7), (-.55, 3.4, .75), 19), "unicorn": ((.25, 3.75, 1.45), (1.50, 5.45, .66), 26), "shelf": ((-2.2, 2.2, 1.55), (-4.1, 3.05, .62), 28), "counter": ((2.75, 5.05, 1.62), (4.0, 5.56, 1.30), 32)}
if __name__ == "__main__":
    out, view, mode = sys.argv[1:4]; pct, spp = [int(v) for v in (sys.argv[4:] + ["100", "128"][len(sys.argv) - 4:])][:2]
    build(mode == "plan"); looks.camera(*VIEWS[view]); looks.render(out, 1600, 900, pct, spp, exposure=float(os.environ.get("EV", "0.35")))
