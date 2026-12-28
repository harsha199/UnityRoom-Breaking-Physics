# soft_items.py - Part 2's (4.1) modelled items: the fixtures soft goods hang from, the dented mattress, the punching
# bag, the light bulb, the pinata and its candy, and the bedside lamp Poly Haven has no free model of.
#
#   blender -b --factory-startup --python model_items.py -- <item> --out <dir> --dl <Poly Haven download>
#
# Same shape and conventions as model_items.py (metres, Blender axes with Z up, the front faces -Y, the pivot is the
# bottom centre, separate parts 0.2 mm apart in vertex groups part_<name>). An entry may also carry a soft block,
# written into the manifest as "soft" (manifest.SOFT_FIELDS): kind (cloth, pillow, rope, surface, hang), fabric,
# stuffing, kgPerSquareMetre and surfaceMesh. model_items.build adds the size and the hang point (the top centre
# for a hang item) once the pivot is set.
#
# Cloth, pillows and ropes themselves are not modelled: Unity's SoftCloth builds their meshes at runtime.
import math
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import breaklib as bl  # noqa: E402
import shapes as S  # noqa: E402
from shapes import box, box_lh, cylinder, lathe, union, cut, join, tag_part, move, rotate  # noqa: E402

GAP = 0.0002
TAU = 2 * math.pi


# ------------------------------------------------------------------------------------------------ materials

def _steel(M):
    return M.textured("Steel_Plate", "metal_plate", (0.6, 0.61, 0.62), roughness=0.35, metallic=1.0)


def _pine(M):
    return M.textured("Wood_Pine", "coated_pine", (0.75, 0.55, 0.35), roughness=0.5)


def _glass(M):
    return M.make("Glass_Clear", (0.86, 0.93, 0.92), roughness=0.04, alpha=0.22)


def _brass(M):
    return M.make("Brass_Polished", (0.78, 0.6, 0.3), metallic=1.0, roughness=0.25)


def _ticking(M):
    return M.textured("Fabric_Ticking", "cotton_jersey", (0.82, 0.8, 0.76), roughness=0.85)


def _leather(M):
    return M.textured("Leather_Brown", "brown_leather", (0.3, 0.17, 0.1), roughness=0.55)


def _linen(M):
    return M.textured("Fabric_Linen", "rough_linen", (0.72, 0.66, 0.56), roughness=0.9)


def _porcelain(M):
    return M.make("Porcelain_Glaze_Black", (0.05, 0.05, 0.06), roughness=0.1)


def _tex_papier(u, v):
    """Pinata skin: crepe-paper bands in party colours over newsprint, crinkled."""
    bands = np.floor(v * 14).astype(int) % 5
    palette = np.array([(0.95, 0.2, 0.55), (1.0, 0.8, 0.1), (0.1, 0.75, 0.9), (0.55, 0.2, 0.85), (0.98, 0.45, 0.1)])
    rgb = palette[bands]
    crinkle = S.noise(u * 3, v * 20, 24, 7)
    return rgb * (0.78 + 0.3 * crinkle[..., None])


def _tex_wrapper(colours):
    def fn(u, v):
        stripe = (np.floor(u * 10).astype(int) % 2)[..., None]
        a, b = np.array(colours[0]), np.array(colours[1])
        sheen = 0.85 + 0.25 * S.noise(u, v, 30, 3)[..., None]
        return (a * stripe + b * (1 - stripe)) * sheen
    return fn


def _tex_foil(u, v):
    n = S.noise(u, v, 40, 9)
    return S.mix((0.55, 0.42, 0.12), (1.0, 0.86, 0.45), n)


def _tex_toffee(u, v):
    n = S.noise(u, v, 12, 4)
    return S.mix((0.45, 0.24, 0.08), (0.7, 0.42, 0.16), n)


# ------------------------------------------------------------------------------------------------ fixtures

def curtain_rod(M):
    """A 1.4 m steel rod (25 mm), 16 rings and two ball end caps; it rests on wall brackets."""
    steel = _steel(M)
    rod = cylinder("curtain_rod", 0.0125, 1.32, (-0.66, 0, 0.023), "X", steel, segs=24)
    parts = [rod]
    for x in (-0.68, 0.68):
        parts.append(S.sphere("cap", 0.02, (x, 0, 0.023), steel, segs=16, rings=10))
    for k in range(16):
        x = -0.6 + k * 0.08
        parts.append(S.torus("ring", 0.019, 0.003, (x, 0, 0.023), steel, segs=16, rsegs=6, plane="YZ"))
    ob = join("curtain_rod", parts)
    return dict(ob=ob, shells=[S.box_shell("curtain_rod_Shell", (-0.7, -0.023, 0.0), (0.7, 0.023, 0.046))])


def window_frame(M):
    """A painted pine frame for a 2 x 3 grid of 4.0's 50 x 30 cm window panes, with 3 mm rebates the panes sit in."""
    pine = _pine(M)
    W, H, D = 1.70, 0.76, 0.06
    border, mull = 0.06, 0.04
    parts = [box_lh("left", (-W / 2, -D / 2, 0), (-W / 2 + border, D / 2, H), pine),
             box_lh("right", (W / 2 - border, -D / 2, 0), (W / 2, D / 2, H), pine),
             box_lh("bottom", (-W / 2 + border - 0.001, -D / 2, 0), (W / 2 - border + 0.001, D / 2, border), pine),
             box_lh("top", (-W / 2 + border - 0.001, -D / 2, H - border), (W / 2 - border + 0.001, D / 2, H), pine)]
    x0 = -W / 2 + border
    for k in range(1, 3):                                 # two vertical mullions between three columns
        x = x0 + k * 0.5 + (k - 0.5) * mull
        parts.append(box_lh("mullion", (x - mull / 2, -D / 2, border - 0.001), (x + mull / 2, D / 2, H - border + 0.001), pine))
    z = border + 0.3                                      # one transom between two rows
    parts.append(box_lh("transom", (x0 - 0.001, -D / 2, z), (W / 2 - border + 0.001, D / 2, z + mull), pine))
    for p in parts:
        S.uv_box(p, 0.6)
    ob = join("window_frame", parts)
    shells = [S.box_shell("window_frame_Shell_0", (-W / 2, -D / 2, 0), (-W / 2 + border, D / 2, H)),
              S.box_shell("window_frame_Shell_1", (W / 2 - border, -D / 2, 0), (W / 2, D / 2, H)),
              S.box_shell("window_frame_Shell_2", (-W / 2, -D / 2, 0), (W / 2, D / 2, border)),
              S.box_shell("window_frame_Shell_3", (-W / 2, -D / 2, H - border), (W / 2, D / 2, H))]
    return dict(ob=ob, shells=shells)


def clothesline_post(M):
    """A 1.9 m square steel post on a base plate, with a 0.6 m T-bar and an eye at each end for the line."""
    steel = _steel(M)
    parts = [box_lh("post", (-0.025, -0.025, 0.008), (0.025, 0.025, 1.88), steel, bevel=0.002),
             box_lh("plate", (-0.125, -0.125, 0.0), (0.125, 0.125, 0.0081), steel, bevel=0.001),
             box_lh("bar", (-0.3, -0.02, 1.84), (0.3, 0.02, 1.88), steel, bevel=0.002)]
    for x in (-0.28, 0.28):
        parts.append(S.torus("eye", 0.0085, 0.0025, (x, 0, 1.8885 + 0.0085 - 0.0025 + 0.0005), steel, segs=16, rsegs=6, plane="XZ"))
    ob = join("clothesline_post", parts)
    shells = [S.box_shell("clothesline_post_Shell_0", (-0.025, -0.025, 0.0), (0.025, 0.025, 1.9)),
              S.box_shell("clothesline_post_Shell_1", (-0.125, -0.125, 0.0), (0.125, 0.125, 0.0081)),
              S.box_shell("clothesline_post_Shell_2", (-0.3, -0.02, 1.84), (0.3, 0.02, 1.9))]
    return dict(ob=ob, shells=shells)


def clothes_peg(M):
    """A wooden spring peg: two 72 mm prongs and a steel spring coil."""
    pine = _pine(M)
    steel = _steel(M)
    parts = [box_lh("prong0", (-0.005, -0.006, 0.0), (-0.0005, 0.006, 0.072), pine, bevel=0.0008),
             box_lh("prong1", (0.0005, -0.006, 0.0), (0.005, 0.006, 0.072), pine, bevel=0.0008),
             S.torus("spring", 0.0052, 0.0008, (0, 0, 0.042), steel, segs=16, rsegs=6, plane="XZ")]
    ob = join("clothes_peg", parts)
    return dict(ob=ob, shells=[S.box_shell("clothes_peg_Shell", (-0.006, -0.006, 0.0), (0.006, 0.006, 0.072))])


def ceiling_hook(M):
    """A round steel plate screwed to the ceiling with a J-hook hanging under it (pivot at the hook's tip)."""
    steel = _steel(M)
    plate = cylinder("plate", 0.04, 0.006, (0, 0, 0.094), "Z", steel, segs=32)
    stem = cylinder("stem", 0.005, 0.05, (0, 0, 0.045), "Z", steel, segs=12)
    hook = S.torus("hook", 0.018, 0.005, (0.018, 0, 0.023), steel, segs=24, rsegs=8, plane="XZ")
    hook = S.keep(hook, box_lh("half", (-0.05, -0.05, -0.01), (0.1, 0.05, 0.023), steel))
    tip = S.sphere("tip", 0.005, (0.036, 0, 0.023), steel, segs=10, rings=6)
    union(plate, stem, hook, tip)
    plate.name = "ceiling_hook"
    return dict(ob=plate, shells=[S.box_shell("ceiling_hook_Shell", (-0.04, -0.04, 0.0), (0.04, 0.04, 0.1))],
                centre_axes=(1,))


def chain_link(M):
    """One welded steel link, 6 mm wire, 40 x 24 mm: instanced along chains (chandelier, punching bag)."""
    steel = _steel(M)
    ob = S.torus("chain_link", 0.009, 0.003, (0, 0, 0.012), steel, segs=20, rsegs=8, plane="XZ")
    S.scale(ob, (1.0, 1.0, 0.04 / 0.024), about=(0, 0, 0))
    return dict(ob=ob)


# ------------------------------------------------------------------------------------------------ soft goods

def mattress(M):
    """A 1.4 x 2.0 x 0.22 m mattress in cotton ticking, rounded, with piping round the top and bottom edges."""
    tick = _ticking(M)
    body = box("mattress", (1.4 - 0.012, 2.0 - 0.012, 0.22 - 0.012), (0, 0, 0.11), tick, bevel=0.035, segments=3)
    S.uv_box(body, 0.5)
    pipes = []
    r = 0.006
    for z in (r, 0.22 - r):
        for (a, b, axis) in (((-0.66, -1.0 + r, z), 1.32, "X"), ((-0.66, 1.0 - r, z), 1.32, "X")):
            pipes.append(cylinder("piping", r, b, a, axis, tick, segs=8))
        for x in (-0.7 + r, 0.7 - r):
            pipes.append(cylinder("piping", r, 1.92, (x, -0.96, z), "Y", tick, segs=8))
    ob = join("mattress", [body] + pipes)
    return dict(ob=ob, shells=[S.box_shell("mattress_Shell", (-0.7, -1.0, 0.0), (0.7, 1.0, 0.22))])


def punching_bag(M):
    """A heavy bag: brown leather, 0.35 m across and 1.2 m tall with its straps, filled with sand and rags."""
    leather = _leather(M)
    steel = _steel(M)
    R = 0.175
    prof = [(0, 0)] + [(R * math.sin(a), R * (1 - math.cos(a)) * 0.35) for a in np.linspace(0.15, math.pi / 2, 6)]
    prof += [(R, 1.02)] + [(R * math.cos(a), 1.02 + 0.06 * math.sin(a)) for a in np.linspace(0.2, math.pi / 2, 5)][:-1]
    prof += [(0, 1.08)]
    body = lathe("punching_bag", prof, [leather], segs=40)
    S.uv_cylinder(body, axis=2, v_len=1.08, u_repeat=2.0)
    parts = [body]
    for k in range(4):                                   # four straps from the shoulder up to the ring
        a = k * TAU / 4 + TAU / 8
        x, y = math.cos(a), math.sin(a)
        strap = box("strap", (0.03, 0.006, 0.17), (0, 0, 0), leather)
        rotate(strap, math.atan2(0.15, 0.1), "Y")
        rotate(strap, a, "Z")
        move(strap, (0.07 * x, 0.07 * y, 1.11))
        parts.append(strap)
    parts.append(S.torus("ring", 0.022, 0.004, (0, 0, 1.2 - 0.026), steel, segs=20, rsegs=8, plane="XZ"))
    ob = join("punching_bag", parts)
    return dict(ob=ob, shells=[S.shell_of("punching_bag_Shell", body)])


# ------------------------------------------------------------------------------------------------ breakables

def light_bulb(M):
    """An A60 bulb: a 0.8 mm blown-glass envelope on a brass E27 screw cap."""
    glass, brass = _glass(M), _brass(M)
    outer = [(0.0135, 0.031), (0.016, 0.045), (0.026, 0.062), (0.0295, 0.078), (0.03, 0.088),
             (0.0285, 0.098), (0.023, 0.106), (0.013, 0.1095), (0.0, 0.11)]
    inner = [(x - 0.0008 if x > 0 else 0.0, z - 0.0008 if z > 0.1 else z) for x, z in outer]
    prof = [(0.0, 0.11)] + outer[::-1][1:] + [(0.0127, 0.031)] + inner[:-1] + [(0.0, 0.1092)]
    bulb = lathe("light_bulb", prof, [glass], segs=32)
    tag_part(bulb, "glass")
    cap_prof = [(0, 0), (0.004, 0), (0.006, 0.003)]
    for k in range(5):                                   # the screw thread, as ridges
        z = 0.006 + k * 0.0046
        cap_prof += [(0.0128, z), (0.0136, z + 0.0023)]
    cap_prof += [(0.0128, 0.0308 - GAP), (0, 0.0308 - GAP)]
    cap = lathe("cap", cap_prof, [brass], segs=24)
    tag_part(cap, "cap")
    ob = join("light_bulb", [bulb, cap])
    shells = [S.shell_of("light_bulb_Shell_0", ob, where=lambda p: p[2] >= 0.03),
              S.shell_of("light_bulb_Shell_1", ob, where=lambda p: p[2] <= 0.032)]
    return dict(ob=ob, shells=shells, parts=[{"name": "glass"}, {"name": "cap", "material": "Brass"}])


def _star_dirs():
    """The seven cones: one up, six round a ring tilted a little down."""
    dirs = [(0.0, 0.0, 1.0)]
    for k in range(6):
        a = k * TAU / 6
        dirs.append((math.cos(a) * math.cos(-0.25), math.sin(a) * math.cos(-0.25), math.sin(-0.25)))
    return dirs


def pinata(M):
    """A seven-cone star pinata: a hollow papier-mache ball (5 mm wall), seven cones, tissue fringes at the tips."""
    skin = M.generated("PapierMache_Party", "papier_party.png", _tex_papier, (512, 512), roughness=0.9)
    tissue = M.make("Tissue_Pink", (1.0, 0.35, 0.65), roughness=0.95)
    centre = (0.0, 0.0, 0.0)
    R, L, rb = 0.17, 0.26, 0.065
    ball = S.sphere("pinata", R, centre, skin, segs=28, rings=14)
    cones = []
    for d in _star_dirs():
        c = cylinder("cone", rb, L, (0, 0, 0), "Z", skin, segs=16, r2=0.008)
        # point it along d: rotate +Z onto d
        tilt = math.acos(max(-1.0, min(1.0, d[2])))
        if tilt > 1e-6:
            rotate(c, tilt, "Y")
            rotate(c, math.atan2(d[1], d[0]), "Z")
        move(c, (d[0] * (R - 0.03), d[1] * (R - 0.03), d[2] * (R - 0.03)))
        cones.append(c)
        tip = [d[k] * (R - 0.03 + L) for k in range(3)]
        for j in range(3):                               # three tissue streamers per tip, hanging down
            s = box("fringe", (0.018, 0.002, 0.09), (0, 0, -0.045), tissue)
            rotate(s, j * TAU / 3, "Z")
            move(s, (tip[0], tip[1], tip[2] + 0.004))
            cones.append(s)
    union(ball, *cones)
    cut(ball, S.sphere("hollow", R - 0.005, centre, skin, segs=24, rings=12))
    S.uv_box(ball, 0.3)
    ball.name = "pinata"
    return dict(ob=ball)


def bedside_lamp(M):
    """A bedside lamp: a black-glazed ceramic base and a linen drum shade on a brass stem (no free model exists)."""
    por, linen, brass = _porcelain(M), _linen(M), _brass(M)
    outer = [(0.07, 0.0), (0.075, 0.01), (0.085, 0.06), (0.08, 0.14), (0.05, 0.2), (0.022, 0.235), (0.02, 0.25)]
    wall = 0.006                                         # a hollow slip-cast base, 6 mm wall, closed top and bottom
    inner = [(0.064, wall), (0.069, 0.012), (0.079, 0.06), (0.074, 0.14), (0.045, 0.197), (0.014, 0.25 - wall)]
    prof = [(0, 0)] + outer + [(0.0, 0.25)]
    base = lathe("base", prof, [por], segs=40)
    cut(base, lathe("hollow", [(0, wall)] + inner + [(0.0, 0.25 - wall)], [por], segs=40))
    tag_part(base, "base")
    stem = cylinder("stem", 0.006, 0.14, (0, 0, 0.25 + GAP), "Z", brass, segs=12)
    tag_part(stem, "stem")
    t = 0.003                                            # a stiffened linen drum on a card liner
    shade = lathe("shade", [(0.0, 0.3 + 2 * GAP), (0.15, 0.3 + 2 * GAP), (0.1, 0.5), (0.0, 0.5)], [linen], segs=40)
    cut(shade, lathe("inside", [(0.0, 0.29), (0.15 - t, 0.29), (0.15 - t, 0.3 + 2 * GAP + 0.0001), (0.1 - t, 0.5 + 0.01),
                                (0.0, 0.5 + 0.01)], [linen], segs=40))
    tag_part(shade, "shade")
    ob = join("bedside_lamp", [base, stem, shade])
    shells = [S.shell_of("bedside_lamp_Shell_0", ob, where=lambda p: p[2] <= 0.25),
              S.shell_of("bedside_lamp_Shell_1", ob, where=lambda p: p[2] >= 0.3)]
    return dict(ob=ob, shells=shells,
                parts=[{"name": "base"}, {"name": "stem", "material": "Brass"}, {"name": "shade", "material": "Fabric"}])


# ------------------------------------------------------------------------------------------------ candy

def candy_wrapped(M):
    """A twist-wrapped boiled sweet: an oval in striped cellophane, its two twists."""
    wrap = M.generated("Wrapper_RedWhite", "wrapper_red.png", _tex_wrapper([(0.9, 0.1, 0.15), (0.97, 0.95, 0.92)]), (128, 64), roughness=0.2)
    body = S.sphere("candy_wrapped", 0.0, (0, 0, 0.009), wrap, segs=16, rings=8, semi=(0.015, 0.009, 0.009))
    twists = []
    for sgn in (-1, 1):
        t = cylinder("twist", 0.0015, 0.016, (0, 0, 0), "X", wrap, segs=8, r2=0.006)
        if sgn < 0:
            rotate(t, math.pi, "Z")
        move(t, (sgn * 0.013, 0, 0.009))
        twists.append(t)
    ob = join("candy_wrapped", [body] + twists)
    return dict(ob=ob)


def candy_toffee(M):
    wax = M.generated("Toffee_Wax", "toffee.png", _tex_toffee, (64, 64), roughness=0.35)
    ob = box("candy_toffee", (0.03, 0.02, 0.012), (0, 0, 0.006), wax, bevel=0.002)
    return dict(ob=ob)


def candy_lollipop(M):
    sweet = M.generated("Lolly_Swirl", "lolly.png", _tex_wrapper([(0.95, 0.25, 0.6), (1.0, 0.95, 0.9)]), (64, 64), roughness=0.15)
    stick = M.make("Paper_Stick", (0.95, 0.95, 0.92), roughness=0.8)
    disc = cylinder("candy_lollipop", 0.0175, 0.009, (0, -0.0045, 0.0625), "Y", sweet, segs=24)
    st = cylinder("stick", 0.002, 0.0625, (0, 0, 0), "Z", stick, segs=8)
    ob = join("candy_lollipop", [disc, st])
    return dict(ob=ob)


def candy_foil(M):
    foil = M.generated("Foil_Gold", "foil_gold.png", _tex_foil, (128, 128), roughness=0.25, metallic=1.0)
    ob = S.sphere("candy_foil", 0.0145, (0, 0, 0.0145), foil, segs=16, rings=10)
    return dict(ob=ob)


# ------------------------------------------------------------------------------------------------ the catalogue

def _item(fn, display, kind, preset, real, kg, pieces, size, interior=None, soft=None, **extra):
    e = dict(fn=fn, display=display, kind=kind, preset=preset, real_material=real, kg=kg, pieces=pieces,
             size=size, interior=interior, **extra)
    if soft:
        e["soft"] = dict(soft)
    return e


def _soft(kind, fabric="", stuffing="none", kg_m2=0.0, surface_mesh=""):
    return dict(kind=kind, fabric=fabric, stuffing=stuffing, kgPerSquareMetre=kg_m2, surfaceMesh=surface_mesh)


# The plan's "visual" (chain link, peg) is a fixture here: manifest kinds are breakable, weapon, fixture, throwable.
ITEMS = {
    "curtain_rod": _item(curtain_rod, "Curtain Rod", "fixture", "Metal", "Steel", 1.2, None, (1.4, 0.046, 0.046), zone="H"),
    "window_frame": _item(window_frame, "Window Frame", "fixture", "Wood_Light", "Pine", 8.0, None, (1.7, 0.06, 0.76), zone="H"),
    "clothesline_post": _item(clothesline_post, "Clothesline Post", "fixture", "Metal", "Steel", 6.0, None, (0.6, 0.25, 1.9), zone="H"),
    "clothes_peg": _item(clothes_peg, "Clothes Peg", "fixture", "Wood_Light", "Pine", 0.005, None, (0.012, 0.012, 0.072), zone="H"),
    "ceiling_hook": _item(ceiling_hook, "Ceiling Hook", "fixture", "Metal", "Steel", 0.3, None, (0.08, 0.08, 0.1), zone="H"),
    "chain_link": _item(chain_link, "Chain Link", "fixture", "Metal", "Steel", 0.02, None, (0.024, 0.006, 0.04), zone="H"),
    "mattress": _item(mattress, "Mattress", "fixture", "Rubber_Mat", "Foam", 25.0, None, (1.4, 2.0, 0.22), zone="B",
                      soft=_soft("surface", "cotton", "cotton", 0.3, "mattress")),
    "punching_bag": _item(punching_bag, "Punching Bag", "fixture", "Rubber_Mat", "Leather", 30.0, None, (0.35, 0.35, 1.2), zone="H",
                          soft=_soft("hang", "leather", "sand", 1.2), notes="30 kg: sand and rags in a leather shell"),
    "light_bulb": _item(light_bulb, "Light Bulb", "breakable", "Glass", "Glass", 0.03, (24, 40), (0.06, 0.06, 0.11), "Glass", zone="H"),
    "pinata": _item(pinata, "Pinata", "breakable", "PapierMache", "PapierMache", 0.8, (6, 10), (None, None, None), None, zone="P",   # cells; a hollow shell splits some in two: 8-14 pieces
                    soft=_soft("hang", stuffing="none")),
    "candy_wrapped": _item(candy_wrapped, "Wrapped Sweet", "throwable", "Rubber_Mat", "Candy", 0.007, None, (0.058, 0.018, 0.018), zone="P"),
    "candy_toffee": _item(candy_toffee, "Toffee", "throwable", "Rubber_Mat", "Candy", 0.009, None, (0.03, 0.02, 0.012), zone="P"),
    "candy_lollipop": _item(candy_lollipop, "Lollipop", "throwable", "Rubber_Mat", "Candy", 0.014, None, (0.035, 0.009, 0.08), zone="P"),
    "candy_foil": _item(candy_foil, "Foil Chocolate", "throwable", "Rubber_Mat", "Candy", 0.020, None, (0.029, 0.029, 0.029), zone="P"),
    "bedside_lamp": _item(bedside_lamp, "Bedside Lamp", "breakable", "Ceramic", "Porcelain", 2.0, (24, 32), (0.3, 0.3, 0.5), "Porcelain", zone="B"),
}
