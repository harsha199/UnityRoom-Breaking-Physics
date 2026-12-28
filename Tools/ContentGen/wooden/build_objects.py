# build_objects.py - the Wooden Room's new objects, modelled here and cut into breakables with the kit's own item pipeline.
#   blender -b --factory-startup --python build_objects.py -- <work dir> [--only id,id]
# Items go to Assets/Models/Modelled/wd_*/. Wood uses the pictures the room's other objects already carry, so the app
# holds them once. Where they stand is Assets/_Project/Data/Rooms/WoodenRoom.objects.json; Docs/OBJECTS.md lists them all.
#
# A part may say how it behaves (model_items' "parts"):
#   whole   it never breaks: metal comes off, falls and rings
#   moves   manifest.MOVES, for a part that rolls or flutters once it is loose
#   wheel   it turns in the whole item: build_all._machine_block
import json, math, os, shutil, sys
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [os.path.join(HERE, "..", "blender"), HERE]
sys.dont_write_bytecode = True
import bmesh, bpy
import numpy as np
from mathutils import Vector
from mathutils.geometry import tessellate_polygon
import breaklib as bl, build_all, catalogue, model_items, shapes as S

KIT = build_all.KIT
MODELLED = os.path.join(KIT, "Assets", "Models", "Modelled")
GAP = model_items.GAP
TAU = 2 * math.pi


# ---- materials --------------------------------------------------------------------------------------------------------

def wood(M, name, owner):
    """A veneer in the room's golden tint, from the pictures of the object that already has it."""
    d = os.path.join(MODELLED, owner, "textures")
    return M.make(name + "gold", (0.6, 0.45, 0.3), roughness=0.5, image=os.path.join(d, name + "gold_diff_1k.jpg"),
                  normal=os.path.join(d, name + "_nor.jpg"))


def metal(name, colour, roughness):
    """Plain metal: in Unity, a machine's slots called Brass_... and Steel_... get their shine from MetalContent.ForPart."""
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    p = m.node_tree.nodes["Principled BSDF"]
    p.inputs["Base Color"].default_value = (*colour, 1.0)
    p.inputs["Metallic"].default_value, p.inputs["Roughness"].default_value = 1.0, roughness
    m.diffuse_color, m.metallic, m.roughness = (*colour, 1.0), 1.0, roughness
    return m


def brass(): return metal("Brass_Polished", (0.80, 0.56, 0.24), 0.28)
def steel(): return metal("Steel_Polished", (0.62, 0.62, 0.64), 0.3)


def grain(ob, along, tile=0.3):
    """Box projection with the veneer's grain (up its picture) along one axis of the board."""
    me = ob.data
    uv = me.uv_layers[0] if me.uv_layers else me.uv_layers.new(name="UVMap")
    for f in me.polygons:
        n = max(range(3), key=lambda i: abs(f.normal[i]))
        a, b = [i for i in range(3) if i != n]
        if a == along: a, b = b, a
        for li in f.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            uv.data[li].uv = (co[a] / tile, co[b] / tile)
    return ob


# ---- gears ------------------------------------------------------------------------------------------------------------

def gear_lines(teeth, module, spokes, hub, tooth_points=4):
    """A gear's outline and the openings between its spokes, about (0, 0). Tooth 0 points along +x."""
    r = teeth * module / 2
    tip, root = r + 0.92 * module, r - 1.15 * module
    line = []
    for i in range(teeth):
        for f, rad in ((-.36, root), (-.13, tip), (.13, tip), (.36, root)):
            a = TAU * (i + f) / teeth
            line.append((rad * math.cos(a), rad * math.sin(a)))
    holes, rim = [], root - 1.5 * module
    if spokes and rim - hub > 2.5 * module:
        half = 0.75 * module                                    # half a spoke's width
        for k in range(spokes):
            a0, a1 = TAU * k / spokes, TAU * (k + 1) / spokes
            g0, g1 = half / hub, half / rim
            outer = [a0 + g1 + (a1 - a0 - 2 * g1) * i / 6 for i in range(7)]
            inner = [a1 - g0 - (a1 - a0 - 2 * g0) * i / 2 for i in range(3)]
            holes.append([(rim * math.cos(a), rim * math.sin(a)) for a in outer] + [(hub * math.cos(a), hub * math.sin(a)) for a in inner])
    return line, holes


def plate(name, line, holes, front, back, mat):
    """A flat shape in the x-z plane, from y = front to y = back: closed, with sharp edges."""
    bm = bmesh.new()
    rings = [line] + holes
    flat = [p for ring in rings for p in ring]
    near = [bm.verts.new((x, front, z)) for x, z in flat]
    far = [bm.verts.new((x, back, z)) for x, z in flat]
    for a, b, c in tessellate_polygon([[Vector((x, z, 0)) for x, z in ring] for ring in rings]):
        bm.faces.new((near[a], near[b], near[c]))
        bm.faces.new((far[a], far[c], far[b]))
    start = 0
    for ring in rings:
        n = len(ring)
        for i in range(n):
            j = start + (i + 1) % n
            bm.faces.new((near[start + i], near[j], far[j], far[start + i]))
        start += n
    return S.obj_from_bm(name, bm, [mat])


def turned(points, angle, at):
    c, s = math.cos(angle), math.sin(angle)
    return [(at[0] + x * c - z * s, at[1] + x * s + z * c) for x, z in points]


def spun(name, profile, sides, mat):
    """A round thing from its (radius, height) profile, which starts and ends on the axis. Few sides: it is small."""
    bm = bmesh.new()
    ends = [bm.verts.new((0, 0, profile[k][1])) for k in (0, -1)]
    rings = [[bm.verts.new((r * math.cos(TAU * i / sides), r * math.sin(TAU * i / sides), z)) for i in range(sides)] for r, z in profile[1:-1]]
    for i in range(sides):
        j = (i + 1) % sides
        bm.faces.new((ends[0], rings[0][j], rings[0][i]))
        bm.faces.new((ends[1], rings[-1][i], rings[-1][j]))
        for a, b in zip(rings, rings[1:]): bm.faces.new((a[i], a[j], b[j], b[i]))
    return S.obj_from_bm(name, bm, [mat])


# ---- the gear model: six brass gears on a board, turned by a hand crank ------------------------------------------------

MODULE = 0.004
#         name  teeth spokes driven by, on its shaft, x and z of its axle (None: worked out), layer
CRANK_AT = (-0.118, 0.0800)
GEARS = [("g1", 16, 0, None, False, None, 0), ("g2", 32, 5, "g1", False, 70, 0), ("g3", 14, 0, "g2", False, -50, 0),
         ("g4", 26, 5, "g3", True, None, 1), ("g5", 14, 0, "g4", False, -10, 1), ("g6", 20, 4, "g5", False, -10, 1)]
LAYER = ((0.0170, 0.0240), (0.0060, 0.0130))                    # front and back of each layer of gears
BOARD = (0.0300, 0.0420)
PAPER = (0.052, 0.157, 0.136, 0.284)                            # x0, x1, z0, z1: an A6 sheet


def gear_places():
    """Each gear's centre and how far it is turned, so that every tooth stands in a gap."""
    out = {}
    for name, teeth, spokes, by, same, way, layer in GEARS:
        if by is None: out[name] = (CRANK_AT, 0.0)
        elif same: out[name] = (out[by][0], 0.0)
        else:
            t0 = next(g[1] for g in GEARS if g[0] == by)
            p, a = out[by]
            phi = math.radians(way)
            d = (teeth + t0) * MODULE / 2
            out[name] = ((p[0] + d * math.cos(phi), p[1] + d * math.sin(phi)), phi + math.pi - math.pi / teeth - (a - phi) * t0 / teeth)
    return out


def drawing(path, size=512):
    """The model's own plan in brown ink on old paper: every gear where it is on the board."""
    x0, x1, z0, z1 = PAPER
    u, v = np.meshgrid((np.arange(size) + .5) / size, (np.arange(size) + .5) / size)
    w, h = (x1 - x0) * 1000, (z1 - z0) * 1000                   # millimetres of paper
    X, Y = u * w, v * h
    grime = S.noise(u, v, 5, 7) * .6 + S.noise(u, v, 30, 8) * .4
    edge = np.minimum(np.minimum(X, w - X), np.minimum(Y, h - Y))
    paper = S.mix((.93, .87, .73), (.84, .74, .55), np.clip(grime * .75 + np.exp(-edge / 5) * .55, 0, 1))
    ink = np.zeros_like(u)

    def line(d, wide=.32): np.maximum(ink, np.clip((wide - np.abs(d)) / .22 + .5, 0, 1), out=ink)
    k, ox, oy = 0.285, 51.0, 62.0                                # the scale of the plan, and where the board's middle comes on it
    places = gear_places()
    for name, teeth, spokes, by, same, way, layer in GEARS:
        (cx, cz), turn = places[name]
        X0, Y0 = ox + (cx + .005) * 1000 * k, oy + (cz - .13) * 1000 * k
        dx, dy = X - X0, Y - Y0
        r, a = np.hypot(dx, dy), np.arctan2(dy, dx) - turn
        R = teeth * MODULE / 2 * 1000 * k
        f = np.abs((a / TAU * teeth) % 1.0 - .5) * 2              # 1 in the middle of a tooth, 0 in the middle of a gap
        reach = R + 1000 * MODULE * k * np.interp(1 - f, (0, .26, .72, 1), (.92, .92, -1.15, -1.15))
        line((r - reach) * .8)
        line(np.where((a * 7 / math.pi) % 1 < .7, r - R, 9), .16)                                  # the pitch circle, dashed
        line(np.where(r < R * 1.25, dx, 9), .13); line(np.where(r < R * 1.25, dy, 9), .13)          # its centre lines
        line(r - 1.6)
    for m, wide in ((4.0, .35), (5.2, .15)):
        inside = np.minimum(np.minimum(X - m, w - m - X), np.minimum(Y - m, h - m - Y))
        line(inside, wide)
    for y, a, b in ((18, 12, 93), (22, 12, 70), (26, 12, 84)):   # lines of writing too small to read
        wave = .7 * np.sin(X * 2.6 + y) * np.sin(X * .9 + y)
        line(np.where((X > a) & (X < b) & (np.sin(X * .55 + y * 1.7) > -.75), Y - y - wave, 9), .2)
    line(np.where((X > 12) & (X < 93), Y - 118, 9), .2)
    for x in np.arange(12, 93.1, 4.05): line(np.where((Y > 118) & (Y < 120), X - x, 9), .15)       # a scale bar
    S.write_png(path, S.mix(paper, (.27, .15, .08), ink * (.72 + .28 * S.noise(u, v, 60, 9))))


def gear_model(M):
    walnut, br, st = wood(M, "walnut_veneer", "wd_bench"), brass(), steel()
    objs, parts = [], []

    def part(ob, name, material, **how):
        S.tag_part(ob, name)
        objs.append(ob)
        parts.append(dict(name=name, material=material, **how))

    top = 0.024
    part(grain(S.box_lh("base", (-0.18, -0.07, 0.0), (0.18, 0.07, top), walnut, bevel=0.003), 0), "base", "Oak")
    part(grain(S.box_lh("board", (-0.17, BOARD[0], top + GAP), (0.17, BOARD[1], 0.294), walnut, bevel=0.0015), 0), "board", "Oak")

    places = gear_places()
    teeth_of = {g[0]: g[1] for g in GEARS}
    for name, teeth, spokes, by, same, way, layer in GEARS:
        (cx, cz), turn = places[name]
        front, back = LAYER[layer]
        line, holes = gear_lines(teeth, MODULE, spokes, 0.012)
        g = plate(name, turned(line, turn, (cx, cz)), [turned(h, turn, (cx, cz)) for h in holes], front, back, br)
        # its hub reaches forward to the crank (g1), to the gear on the same shaft (g3), or ends as a small boss
        reach, r = {"g1": (0.0022, 0.0075), "g3": (LAYER[1][1] + GAP, 0.0085)}.get(name, (front - 0.003, 0.0075))
        S.union(g, S.cylinder("hub", r, front + 0.001 - reach, (cx, reach, cz), "Y", br, segs=20))
        S.uv_box(g, 0.1)
        wheel = dict(centre=(cx, (front + back) / 2, cz), axis=(0, -1, 0), teeth=teeth, driven_by=by, same_shaft=same)
        part(g, name, "Brass", whole=True, wheel=wheel, moves={"rollRadius": round(teeth * MODULE / 2 + 0.92 * MODULE, 5)})
        if not same:                                             # its steel pin, from the board to the gear
            pin = S.cylinder("pin", 0.0045, BOARD[0] - back - 2 * GAP, (cx, back + GAP, cz), "Y", st, segs=14)
            S.uv_box(pin, 0.1)
            part(pin, "pin_" + name, "Steel", whole=True, moves={"rollRadius": 0.0045})

    # the crank: an arm on the first gear's hub and a wooden knob
    (cx, cz), lean = CRANK_AT, math.radians(122)
    length, wide, front, back = 0.048, 0.0075, -0.0058, 0.0020
    arm = [(math.cos(a) * wide, math.sin(a) * wide) for a in [math.pi / 2 + math.pi * i / 6 for i in range(7)]] \
        + [(length + math.cos(a) * wide, math.sin(a) * wide) for a in [-math.pi / 2 + math.pi * i / 6 for i in range(7)]]
    ob = plate("crank", turned(arm, lean, (cx, cz)), [], front, back, st)
    S.uv_box(ob, 0.1)
    on = dict(axis=(0, -1, 0), teeth=0, same_shaft=True)
    part(ob, "crank", "Steel", whole=True, wheel=dict(on, centre=(cx, (front + back) / 2, cz), driven_by="g1"))
    kx, kz = cx + length * math.cos(lean), cz + length * math.sin(lean)
    profile = [(0.0, 0.0), (0.0062, 0.0), (0.0066, 0.004), (0.0088, 0.014), (0.0090, 0.022), (0.0074, 0.0285), (0.0, 0.0305)]
    knob = spun("knob", profile, 18, walnut)
    S.rotate(knob, math.pi / 2, "X")                             # up becomes toward you
    S.move(knob, (kx, front - GAP, kz))
    grain(knob, 1, 0.12)
    part(knob, "knob", "Pine", whole=True, wheel=dict(on, centre=(cx, front, cz), driven_by="crank"))

    # the drawing, held by two brass tacks
    x0, x1, z0, z1 = PAPER
    ink = os.path.join(M.tex_dir, "wd_gear_model_drawing.png")
    drawing(ink)
    paper = M.make("Paper_Drawing", (0.9, 0.84, 0.7), roughness=0.9, image=ink)
    y1 = BOARD[0] - GAP
    sheet = S.box_lh("drawing", (x0, y1 - 0.0003, z0), (x1, y1, z1), paper)
    uv = sheet.data.uv_layers.new(name="UVMap")
    for l in sheet.data.loops:
        co = sheet.data.vertices[l.vertex_index].co
        uv.data[l.index].uv = ((co.x - x0) / (x1 - x0), (co.z - z0) / (z1 - z0))
    tacks = [S.cylinder("tack", 0.0030, 0.0014, (x, y1 - 0.0002, z1 - 0.006), "-Y", br, segs=10, r2=0.0018) for x in (x0 + 0.006, x1 - 0.006)]
    for t in tacks: S.uv_box(t, 0.1)
    sheet = bl.join([sheet] + tacks, "drawing")
    part(sheet, "drawing", "Paper", whole=True, moves={"dragCd": 1.2, "dragArea": round((x1 - x0) * (z1 - z0), 5),
                                                      "sheetNormal": (0, -1, 0), "sheetChord": (round(x1 - x0, 4), 0, 0)})

    ob = S.join("wd_gear_model", objs)
    shells = [S.box_shell("wd_gear_model_Shell_0", (-0.18, -0.07, 0.0), (0.18, 0.07, top)),
              S.box_shell("wd_gear_model_Shell_1", (-0.17, BOARD[0], top), (0.17, BOARD[1], 0.294)),
              S.box_shell("wd_gear_model_Shell_2", (-0.154, 0.003, 0.030), (0.164, BOARD[0], 0.156)),
              S.box_shell("wd_gear_model_Shell_3", (-0.153, 0.014, 0.156), (-0.017, BOARD[0], 0.238)),
              S.box_shell("wd_gear_model_Shell_4", (min(cx, kx) - 0.009, -0.036, cz - 0.0075), (max(cx, kx) + 0.009, 0.003, kz + 0.009))]
    return dict(ob=ob, parts=parts, shells=shells, machine=dict(jolt_spin=420.0, slowing=140.0, road_wheel=0.0))


def unicorn(M):
    import unicorn as u
    return u.unicorn(M)


ITEMS = {
    # id: maker, display, (preset, real material, cut face), kg, pieces
    "wd_gear_model": (gear_model, "Gear Model", ("Wood_Light", "Oak", "Wood"), 3.4, (24, 26)),
    "wd_unicorn": (unicorn, "Winged Unicorn", ("Wood_Light", "Oak", "Wood"), 25.0, (69, 72)),
}


WHEELED = {"wd_unicorn": 1.2}                                    # on wheels: walking into it brings it up to this, m/s


def main(argv):
    work = os.path.abspath(argv[0])
    only = argv[argv.index("--only") + 1].split(",") if "--only" in argv else list(ITEMS)
    # the wood on cut faces comes from the download folder: the room's objects carry the same picture
    dl = os.path.join(work, "dl")
    d = os.path.join(dl, "textures", "oak_veneer_01")
    os.makedirs(d, exist_ok=True)
    for f in ("oak_veneer_01_diff_2k.jpg", "oak_veneer_01_nor_gl_2k.jpg"):
        shutil.copyfile(os.path.join(MODELLED, "wd_bench", "textures", f), os.path.join(d, f))
    failed = 0
    for iid in only:
        fn, display, (preset, real, face), kg, pieces = ITEMS[iid]
        model_items.ITEMS[iid] = model_items._item(fn, display, "breakable", preset, real, kg, pieces, (None, None, None), face)
        entry = catalogue.modelled(iid)
        entry["phone_tex"] = 512
        if iid in WHEELED: entry["wheeled_speed"] = WHEELED[iid]
        folder = os.path.join(MODELLED, iid)                    # build_item empties it: Unity's .meta files stay
        metas = {os.path.relpath(os.path.join(p, f), folder): open(os.path.join(p, f), "rb").read()
                 for p, _, files in os.walk(folder) for f in files if f.endswith(".meta")}
        rep = build_all.build_item(entry, dl, os.path.dirname(MODELLED))
        for f, data in metas.items():
            if os.path.exists(os.path.join(folder, f[:-5])):
                open(os.path.join(folder, f), "wb").write(data)
        with open(os.path.join(work, iid + ".json"), "w") as f: json.dump(rep, f, indent=1)
        failed += rep["status"] != "pass"
        print("ITEM", rep["status"], iid, "pieces", rep.get("pieces"), "kg", rep.get("massKg"), rep.get("notes"), rep.get("problems"), flush=True)
    print("ALLDONE", "failed" if failed else "ok", flush=True)


if __name__ == "__main__":
    main(sys.argv[sys.argv.index("--") + 1:])
