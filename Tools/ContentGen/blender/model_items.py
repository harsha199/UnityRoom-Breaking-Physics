# model_items.py - the items no free scan exists for (spec 6.1), modelled at real size.
#
#   blender -b --factory-startup --python model_items.py -- <item|all> --out <dir> [--dl <Poly Haven download>]
#
# Writes <dir>/<item>/<item>.blend holding <item> (the closed visual mesh) and <item>_Shell* (convex collision
# shells), <item>.meta.json (the catalogue data build_all needs: kind, preset, RealMaterial, kg, piece count, size,
# interior material, parts) and generated textures in <dir>/<item>/textures. Task 5.4 fractures and exports them.
#
# Conventions: metres, Blender axes (Z up), the front faces -Y (Unity +Z), the pivot is the bottom centre.
# Weapons stand upright: grip at the bottom, head or blade up; a blade's edge faces -Y.
# Parts that break apart as their own chunks (a door, a screen, a table's legs) are separate closed islands 0.2 mm
# from their neighbours, each in vertex group part_<name>.
import json
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import breaklib as bl  # noqa: E402
import shapes as S  # noqa: E402
from shapes import box, box_lh, cylinder, lathe, union, cut, keep, join, tag_part, move, rotate  # noqa: E402

GAP = 0.0002      # between separate parts (fracture2.GAP)
PI = math.pi


# ------------------------------------------------------------------------------------------------ materials

def porcelain(M):
    return M.make("Porcelain_White", (0.93, 0.93, 0.9), roughness=0.12)


def interior(M, kind):
    """The cut-face material for each kind of item."""
    if kind == "Porcelain":
        return M.make("Interior_Porcelain", (0.86, 0.84, 0.8), roughness=0.85)
    if kind == "Glass":
        return M.make("Interior_Glass", (0.78, 0.88, 0.86), roughness=0.05, alpha=0.45)
    if kind == "Electronics":
        return M.generated("Interior_Electronics", "interior_electronics.png", _tex_board, (256, 256), roughness=0.6)
    if kind == "Metal":
        return M.make("Interior_Metal", (0.55, 0.56, 0.57), metallic=1.0, roughness=0.55)
    if kind == "Wood":
        return M.textured("Interior_Wood", "oak_veneer_01", (0.62, 0.45, 0.3), roughness=0.75)
    if kind == "Plastic":
        return M.make("Interior_Plastic", (0.72, 0.72, 0.7), roughness=0.7)
    if kind == "Polycarbonate":
        return M.make("Interior_Polycarbonate", (0.6, 0.78, 0.95), roughness=0.1, alpha=0.4)
    if kind == "WatermelonFlesh":
        return M.generated("Interior_WatermelonFlesh", "watermelon_flesh.png", _tex_flesh, (512, 512), roughness=0.4)
    if kind == "PumpkinFlesh":
        return M.generated("Interior_PumpkinFlesh", "pumpkin_flesh.png", _tex_pumpkin_flesh, (256, 256), roughness=0.6)
    raise KeyError(kind)


def _tex_board(u, v):
    n = S.noise(u, v, 16, 3)
    base = S.mix((0.05, 0.2, 0.08), (0.1, 0.32, 0.12), n)
    chips = (S.noise(u, v, 24, 4, 1) > 0.72)
    return np.where(chips[..., None], np.array((0.08, 0.08, 0.09)), base)


def _tex_flesh(u, v):
    n = S.noise(u, v, 6, 11)
    rgb = S.mix((0.78, 0.07, 0.12), (0.95, 0.25, 0.3), n)
    rng = np.random.default_rng(5)
    for cu, cv in rng.random((26, 2)):
        du = np.minimum(np.abs(u - cu), 1 - np.abs(u - cu))
        dv = np.minimum(np.abs(v - cv), 1 - np.abs(v - cv))
        seed = (du / 0.012) ** 2 + (dv / 0.022) ** 2 < 1
        rgb[seed] = (0.04, 0.03, 0.03)
    return rgb


def _tex_rind(u, v):
    # 12 dark bands running pole to pole (along v) with ragged, branching edges over a mottled pale green.
    # The jitter is mostly low-frequency along the length, so bands meander rather than zigzag.
    jag = (S.noise(u, v, 4, 3, 3) - 0.5) * 1.6 + (S.noise(u, v, 24, 4, 2) - 0.5) * 0.9
    stripe = np.cos(u * TAU * 12 + jag)
    t = np.clip((stripe + 0.05) * 2.2, 0, 1)
    light = S.mix((0.45, 0.6, 0.27), (0.62, 0.74, 0.38), S.noise(u, v, 24, 1))
    dark = S.mix((0.05, 0.2, 0.06), (0.11, 0.3, 0.1), S.noise(u, v, 40, 2))
    return S.mix(light, dark, t)


def _tex_pumpkin(u, v):
    n = S.noise(u, v, 12, 21)
    return S.mix((0.82, 0.38, 0.05), (0.95, 0.52, 0.12), n)


def _tex_pumpkin_flesh(u, v):
    n = S.noise(u, v, 20, 22)
    return S.mix((0.95, 0.55, 0.12), (1.0, 0.68, 0.25), n)


def _tex_pulp(u, v):
    strings = (np.sin(u * TAU * 40 + 6 * S.noise(u, v, 4, 23)) + 1) / 2
    rgb = S.mix((0.85, 0.5, 0.12), (1.0, 0.75, 0.35), strings)
    seeds = S.noise(u, v, 30, 24) > 0.74
    rgb[seeds] = (0.96, 0.92, 0.78)
    return rgb


def _tex_swirl(u, v):
    n1 = S.noise(u, v, 4, 31)
    n2 = S.noise(u, v, 8, 32)
    t = (np.sin((u * 3 + v * 2 + n1 * 4) * TAU) + 1) / 2
    base = S.mix((0.12, 0.02, 0.3), (0.45, 0.1, 0.75), t)
    return S.mix(base, (0.85, 0.82, 0.95), np.clip((n2 - 0.62) * 4, 0, 1))


def _tex_gravel(u, v):
    n = S.noise(u, v, 48, 41, 2)
    m = S.noise(u, v, 20, 42, 1)
    return S.mix(S.mix((0.25, 0.22, 0.2), (0.62, 0.58, 0.5), n), (0.15, 0.3, 0.45), np.clip((m - 0.7) * 3, 0, 1))


TAU = 2 * PI


# ------------------------------------------------------------------------------------------------ tableware

def _plate(M, name, R, H, rim=False):
    """A dinner plate profile scaled to radius R and height H (foot ring, well, raised rim)."""
    sr, sz = R / 0.135, H / 0.025
    pts = [(0, 0.0045), (0.05, 0.0045), (0.056, 0.0), (0.064, 0.0), (0.068, 0.0045), (0.098, 0.0085),
           (0.122, 0.0175), (0.1335, 0.0235), (0.135, 0.0244), (0.1342, 0.025), (0.1315, 0.0248),
           (0.126, 0.0228), (0.112, 0.0172), (0.097, 0.0125), (0.092, 0.0098), (0, 0.0088)]
    prof = [(r * sr, z * sz) for r, z in pts]
    mats = [porcelain(M)]
    seg = None
    if rim:
        mats.append(M.make("Porcelain_Rim", (0.08, 0.16, 0.5), roughness=0.12))
        seg = [0] * (len(prof) - 1)
        seg[11] = 1                  # the band on the top surface, from r 0.126 to 0.112
    ob = lathe(name, prof, mats, seg, segs=72)
    return dict(ob=ob)


def dinner_plate(M):
    return _plate(M, "dinner_plate", 0.135, 0.025)


def dinner_plate_rim(M):
    return _plate(M, "dinner_plate_rim", 0.135, 0.025, rim=True)


def side_plate(M):
    return _plate(M, "side_plate", 0.10, 0.027)


def bowl(M):
    outer = [(0, 0.004), (0.03, 0.004), (0.033, 0.0), (0.04, 0.0), (0.043, 0.006), (0.06, 0.025), (0.071, 0.048),
             (0.075, 0.065)]
    prof = outer + [(0.0718, 0.065), (0.0681, 0.048), (0.0572, 0.0265), (0.041, 0.0108), (0, 0.0082)]
    return dict(ob=lathe("bowl", prof, [porcelain(M)], segs=64))


def _glass_mat(M):
    return M.make("Glass_Clear", (0.86, 0.93, 0.92), roughness=0.04, alpha=0.22)


def tumbler(M):
    prof = [(0, 0), (0.036, 0), (0.0385, 0.002), (0.04, 0.1), (0.0375, 0.1), (0.036, 0.009), (0, 0.009)]
    return dict(ob=lathe("tumbler", prof, [_glass_mat(M)], segs=48))


def window_pane(M):
    """A 50 x 30 cm pane of 4 mm float glass, standing on its long edge (spec §6.13's throwing target)."""
    return dict(ob=box("window_pane", (0.5, 0.004, 0.3), (0, 0, 0.15), mat=_glass_mat(M)))


def glass_floor_panel(M):
    """A 1 x 1 m walk-on panel of 10 mm float glass. It lies flat on its steel frame's ledge, held by nothing but
    its weight, so a heavy enough hit cracks it where it lands and a few more bring it down into the frame."""
    return dict(ob=box("glass_floor_panel", (1.0, 1.0, 0.010), (0, 0, 0.005), mat=_glass_mat(M)))


def glass_floor_frame(M):
    """The steel ring the glass floor panel rests on: 1.04 m square outside, a 0.92 m opening, 6 cm tall."""
    steel = M.make("Steel_Brushed", (0.63, 0.64, 0.65), metallic=1.0, roughness=0.32)
    o, i, h = 0.52, 0.46, 0.06
    bars = [box_lh("frame_n", (-o, i, 0), (o, o, h), steel), box_lh("frame_s", (-o, -o, 0), (o, -i, h), steel),
            box_lh("frame_e", (i, -i, 0), (o, i, h), steel), box_lh("frame_w", (-o, -i, 0), (-i, i, h), steel)]
    ob = bars[0]
    ob.name = ob.data.name = "glass_floor_frame"
    union(ob, *bars[1:])
    return dict(ob=ob)


def pint_glass(M):
    prof = [(0, 0), (0.029, 0), (0.031, 0.002), (0.0425, 0.15), (0.039, 0.15), (0.0275, 0.012), (0, 0.012)]
    return dict(ob=lathe("pint_glass", prof, [_glass_mat(M)], segs=48))


def wine_glass(M):
    prof = [(0, 0), (0.035, 0), (0.035, 0.0025), (0.006, 0.0055), (0.004, 0.012), (0.004, 0.085), (0.010, 0.095),
            (0.03, 0.115), (0.039, 0.14), (0.04, 0.155), (0.037, 0.185), (0.033, 0.21), (0.0315, 0.21),
            (0.0355, 0.185), (0.0385, 0.155), (0.0375, 0.14), (0.0285, 0.117), (0.009, 0.1), (0, 0.098)]
    return dict(ob=lathe("wine_glass", prof, [_glass_mat(M)], segs=48))


def coupe(M):
    prof = [(0, 0), (0.035, 0), (0.035, 0.004), (0.03, 0.0055), (0.009, 0.0085), (0.005, 0.014), (0.005, 0.088),
            (0.01, 0.094), (0.025, 0.1), (0.045, 0.108), (0.055, 0.118), (0.0575, 0.13), (0.0553, 0.13),
            (0.0527, 0.12), (0.0432, 0.1105), (0.0242, 0.1035), (0.008, 0.099), (0, 0.0985)]
    ob = lathe("coupe", prof, [_glass_mat(M)], segs=48)
    shells = [S.shell_of("coupe_Shell_0", ob, where=lambda p: p[2] >= 0.092),
              S.shell_of("coupe_Shell_1", ob, where=lambda p: 0.007 <= p[2] <= 0.096 and math.hypot(p[0], p[1]) < 0.012),
              S.shell_of("coupe_Shell_2", ob, where=lambda p: p[2] <= 0.0081)]
    return dict(ob=ob, shells=shells)


def coffee_mug(M):
    prof = [(0, 0), (0.037, 0), (0.04, 0.003), (0.04, 0.095), (0.035, 0.095), (0.035, 0.009), (0.032, 0.007), (0, 0.007)]
    body = lathe("coffee_mug", prof, [porcelain(M)], segs=48)
    ring = S.torus("handle", 0.026, 0.0065, (0.048, 0, 0.05), porcelain(M), segs=32, rsegs=10, plane="XZ")
    half = keep(ring, box_lh("half", (0.0375, -0.05, -0.1), (0.2, 0.05, 0.2)))
    union(body, half)
    return dict(ob=body)


# ------------------------------------------------------------------------------------------------ kitchen

def dishwasher(M):
    steel = M.make("Steel_Brushed", (0.63, 0.64, 0.65), metallic=1.0, roughness=0.32)
    black = M.make("Plastic_Black", (0.03, 0.03, 0.03), roughness=0.45)
    wire = M.make("Wire_Coated", (0.78, 0.78, 0.8), roughness=0.45)
    smoke = M.make("Glass_Smoked", (0.15, 0.17, 0.18), roughness=0.05, alpha=0.55)
    body = box_lh("body", (-0.3, -0.234, 0.0), (0.3, 0.3, 0.85), steel)
    cut(body, box_lh("tub", (-0.27, -0.244, 0.12), (0.27, 0.27, 0.80), steel))
    strip = box_lh("strip", (-0.299, -0.274, 0.822), (0.299, -0.229, 0.85), black)
    for i in range(5):
        x = -0.2 + i * 0.05
        union(strip, cylinder(f"btn{i}", 0.006, 0.004, (x, -0.273, 0.836), "-Y", steel, segs=12))
    toe = box_lh("toe", (-0.299, -0.264, 0.0), (0.299, -0.229, 0.098), black)
    union(body, strip, toe)
    racks = []
    for z in (0.22, 0.5):
        # square-section wire (exact booleans on thin crossing cylinders leave open edges); no shared planes
        rods = [box_lh("ry", (x - 0.003, -0.232, z - 0.003), (x + 0.003, 0.2735, z + 0.003), wire) for x in (-0.255, 0.255)]
        rods += [box_lh("rx", (-0.2725, y - 0.003, z - 0.0031), (0.2725, y + 0.003, z + 0.0029), wire) for y in (-0.25, 0.25)]
        rods += [box_lh("rc", (-0.2715, y - 0.0025, z + 0.0015), (0.2715, y + 0.0025, z + 0.0065), wire)
                 for y in (-0.2 + k * 0.05 for k in range(9))]
        rack = rods[0]
        union(rack, *rods[1:])
        racks.append(rack)
    union(body, *racks)
    tag_part(body, "body")
    ob = join("dishwasher", [body])
    # The door is its own item (dishwasher_door) so it can swing; the body is hollow, so its collision is boxes (a single
    # convex hull would fill the tub that the plates and glasses sit in).
    shells = [S.box_shell("dishwasher_Shell_0", (-0.3, -0.264, 0.0), (0.3, 0.3, 0.12)),    # base and toe
              S.box_shell("dishwasher_Shell_1", (-0.3, -0.234, 0.12), (-0.27, 0.3, 0.80)),   # left wall
              S.box_shell("dishwasher_Shell_2", (0.27, -0.234, 0.12), (0.3, 0.3, 0.80)),     # right wall
              S.box_shell("dishwasher_Shell_3", (-0.3, -0.274, 0.80), (0.3, 0.3, 0.85)),     # top and control strip (no back wall: the shell budget is six, and the wall behind it is the room's)
              S.box_shell("dishwasher_Shell_4", (-0.2725, -0.25, 0.217), (0.2725, 0.25, 0.2265)),  # lower rack: things stand on it
              S.box_shell("dishwasher_Shell_5", (-0.2725, -0.25, 0.497), (0.2725, 0.25, 0.5065))]  # upper rack
    return dict(ob=ob, shells=shells, parts=[{"name": "body", "material": "Steel"}])


def dishwasher_door(M):
    steel = M.make("Steel_Brushed", (0.63, 0.64, 0.65), metallic=1.0, roughness=0.32)
    smoke = M.make("Glass_Smoked", (0.15, 0.17, 0.18), roughness=0.05, alpha=0.55)
    door = box_lh("door", (-0.299, -0.274, 0.1), (0.299, -0.236, 0.82), steel)
    cut(door, box_lh("window", (-0.18, -0.284, 0.45), (0.18, -0.224, 0.67), steel))
    union(door, cylinder("bar", 0.008, 0.4, (-0.2, -0.292, 0.78), "X", steel, segs=12),
          box_lh("post0", (-0.19, -0.292, 0.772), (-0.17, -0.272, 0.788), steel),
          box_lh("post1", (0.17, -0.292, 0.772), (0.19, -0.272, 0.788), steel))
    pane = box_lh("pane", (-0.179, -0.2635, 0.451), (0.179, -0.2465, 0.669), smoke)
    ob = join("dishwasher_door", [door, pane])
    # Hinge line = the door's bottom edge, which the pivot normalisation puts at the item's origin.
    shells = [S.box_shell("dishwasher_door_Shell_0", (-0.299, -0.292, 0.1), (0.299, -0.236, 0.82))]
    return dict(ob=ob, shells=shells, parts=[])


def chef_knife(M):
    blade_m = M.make("Steel_Polished", (0.8, 0.8, 0.82), metallic=1.0, roughness=0.15)
    handle_m = M.make("Plastic_Black", (0.03, 0.03, 0.03), roughness=0.45)
    import bmesh
    # Blade in the Y-Z plane, edge toward -Y, tip up; thickness 2.4 mm at the spine to 0.3 mm at the edge.
    poly = [(0.015, 0.12), (0.015, 0.25), (0.012, 0.29), (0.005, 0.32), (-0.012, 0.305), (-0.025, 0.27),
            (-0.03, 0.22), (-0.03, 0.12)]
    bm = bmesh.new()
    face = bm.faces.new([bm.verts.new((0, y, z)) for y, z in poly])
    bmesh.ops.triangulate(bm, faces=[face])
    ext = bmesh.ops.extrude_face_region(bm, geom=list(bm.faces))
    top = {v for v in ext["geom"] if isinstance(v, bmesh.types.BMVert)}
    for v in bm.verts:
        t = 0.0003 + (0.0024 - 0.0003) * (v.co.y + 0.03) / 0.045
        v.co.x = t / 2 if v in top else -t / 2
    blade = S.obj_from_bm("blade", bm, [blade_m])
    bolster = box_lh("bolster", (-0.006, -0.026, 0.112), (0.006, 0.008, 0.125), blade_m, bevel=0.002)
    handle = box_lh("handle", (-0.0085, -0.0195, 0.0), (0.0085, 0.0045, 0.115), handle_m, bevel=0.003, segments=3)
    rivets = [cylinder(f"rivet{i}", 0.0028, 0.019, (-0.0095, -0.0075, z), "X", blade_m, segs=12)
              for i, z in enumerate((0.022, 0.058, 0.094))]
    union(blade, bolster, handle, *rivets)
    blade.name = "chef_knife"
    shells = [S.shell_of("chef_knife_Shell_0", blade, where=lambda p: p[2] >= 0.111),
              S.shell_of("chef_knife_Shell_1", blade, where=lambda p: p[2] <= 0.126)]
    return dict(ob=blade, shells=shells, parts=[])


def iron_rod(M):
    rust = M.textured("Rust_Rebar", "rusty_metal_03", (0.4, 0.2, 0.1), roughness=0.85, metallic=0.4)
    n_around, n_rings, L = 10, 200, 1.0
    import bmesh
    bm = bmesh.new()
    rings = []
    for j in range(n_rings + 1):
        z = L * j / n_rings
        ring = []
        for i in range(n_around):
            a = TAU * i / n_around
            r = 0.0099                                        # core: Ø20 rebar carries 2.47 kg/m
            if i in (0, n_around // 2):
                r = 0.0102                                    # the two lengthwise ribs
            elif 0 < j < n_rings and (j + (0 if i < n_around // 2 else 1)) % 3 == 0:
                r = 0.0102                                    # crosswise ribs, staggered side to side
            ring.append(bm.verts.new((r * math.cos(a), r * math.sin(a), z)))
        rings.append(ring)
    for j in range(n_rings):
        for i in range(n_around):
            i2 = (i + 1) % n_around
            bm.faces.new((rings[j][i], rings[j][i2], rings[j + 1][i2], rings[j + 1][i]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])
    ob = S.obj_from_bm("iron_rod", bm, [rust])
    S.uv_cylinder(ob, 2, v_len=0.25)
    return dict(ob=ob)


def frying_pan(M):
    pan_m = M.make("Aluminium_NonStick", (0.05, 0.05, 0.055), metallic=0.2, roughness=0.3)
    grip = M.make("Plastic_Black", (0.03, 0.03, 0.03), roughness=0.45)
    prof = [(0, 0), (0.105, 0), (0.115, 0.004), (0.13, 0.03), (0.14, 0.05), (0.1366, 0.05), (0.1266, 0.0328),
            (0.112, 0.0075), (0.103, 0.004), (0, 0.004)]
    pan = lathe("frying_pan", prof, [pan_m], segs=64)
    rotate(pan, PI / 2, "X")                  # the cooking face toward -Y, the disc upright in X-Z
    move(pan, (0, 0, 0.19 + 0.14))
    handle = box_lh("handle", (-0.013, -0.046, 0.0), (0.013, -0.03, 0.215), grip, bevel=0.004, segments=3)
    union(pan, handle)
    shells = [S.shell_of("frying_pan_Shell_0", pan, where=lambda p: p[2] >= 0.185),
              S.shell_of("frying_pan_Shell_1", pan, where=lambda p: p[2] <= 0.2)]
    return dict(ob=pan, shells=shells)


def bowling_ball(M):
    resin = M.generated("Resin_Bowling", "bowling_swirl.png", _tex_swirl, (1024, 512), roughness=0.08)
    ball = S.sphere("bowling_ball", 0.108, (0, 0, 0), resin, segs=48, rings=24)
    rotate(ball, PI / 2, "Y")                 # poles to the sides, so the holes on top cut even quads
    move(ball, (0, 0, 0.108))
    top = 0.216
    holes = [cylinder("thumb", 0.0125, 0.075, (0, 0.045, top - 0.065), "Z", resin, segs=16),
             cylinder("f1", 0.0105, 0.06, (-0.0125, -0.03, top - 0.05), "Z", resin, segs=16),
             cylinder("f2", 0.0105, 0.06, (0.0125, -0.03, top - 0.05), "Z", resin, segs=16)]
    cut(ball, *holes)
    S.uv_cylinder(ball, 0, (0, 0, 0.108), v_len=0.216)
    return dict(ob=ball)


# ------------------------------------------------------------------------------------------------ food

def watermelon(M):
    rind = M.generated("Watermelon_Rind", "watermelon_rind.png", _tex_rind, (1024, 512), roughness=0.35)
    ob = S.sphere("watermelon", 0, (0, 0, 0.1), rind, segs=48, rings=24, semi=(0.15, 0.1, 0.1))
    S.uv_cylinder(ob, 0, (0, 0, 0.1), v_len=0.3)
    return dict(ob=ob)


def pumpkin(M):
    skin = M.generated("Pumpkin_Skin", "pumpkin_skin.png", _tex_pumpkin, (512, 512), roughness=0.45)
    pulp = M.generated("Pumpkin_Pulp", "pumpkin_pulp.png", _tex_pulp, (512, 512), roughness=0.8)
    stem_m = M.make("Pumpkin_Stem", (0.33, 0.3, 0.16), roughness=0.8)

    def outer(u, v):
        a, phi = TAU * u, PI * v
        rib = 1 - 0.07 * (1 - abs(math.cos(5 * a))) ** 1.2
        r = 0.15 * math.sin(phi) * rib
        z = 0.1025 * (1 - math.cos(phi))
        z -= 0.03 * math.exp(-((PI - phi) / 0.45) ** 2)      # the dimple round the stem
        z += 0.012 * math.exp(-(phi / 0.45) ** 2)            # and underneath
        return (r * math.cos(a), r * math.sin(a), z)

    def inner(u, v):
        a, phi = TAU * u, PI * v
        return (0.121 * math.sin(phi) * math.cos(a), 0.121 * math.sin(phi) * math.sin(a), 0.1 - 0.074 * math.cos(phi))

    shell = S.param_closed("pumpkin", outer, 64, 28, [skin])
    lo, _ = bl.bounds(shell)
    move(shell, (0, 0, -lo.z))
    _, hi = bl.bounds(shell)
    lo, hi = bl.bounds(shell)
    S.scale(shell, (0.3 / (hi.x - lo.x), 0.3 / (hi.y - lo.y), 0.205 / hi.z))
    S.uv_cylinder(shell, 2, v_len=0.2)
    top = max(c[2] for c in bl.coords(shell) if math.hypot(c[0], c[1]) < 0.01)
    stem = cylinder("stem", 0.016, 0.22 - top + 0.008, (0, 0, top - 0.008), "Z", stem_m, segs=10, r2=0.011)
    union(shell, stem)
    cavity = S.param_closed("cavity", inner, 32, 14, [pulp])
    cavity.data.flip_normals()
    S.uv_cylinder(cavity, 2, v_len=0.15)
    ob = join("pumpkin", [shell, cavity])
    return dict(ob=ob, shells=[S.shell_of("pumpkin_Shell", shell if shell.name in bpy.data.objects else ob)])


# ------------------------------------------------------------------------------------------------ office

def printer(M):
    white = M.make("Plastic_LightGrey", (0.78, 0.78, 0.76), roughness=0.45)
    grey = M.make("Plastic_Grey", (0.3, 0.3, 0.31), roughness=0.45)
    black = M.make("Plastic_Black", (0.03, 0.03, 0.03), roughness=0.45)
    paper = M.make("Paper_White", (0.95, 0.95, 0.93), roughness=0.9)
    body = box_lh("printer", (-0.225, -0.195, 0.0), (0.225, 0.195, 0.27), white, bevel=0.008, segments=3)
    cut(body, box_lh("out_tray", (-0.15, -0.12, 0.245), (0.15, 0.08, 0.3), grey))
    union(body, box_lh("stack", (-0.105, -0.11, 0.2448), (0.105, 0.04, 0.2488), paper),
          box_lh("drawer", (-0.2, -0.205, 0.012), (0.2, -0.19, 0.085), grey, bevel=0.003),
          box_lh("panel", (0.12, -0.17, 0.262), (0.215, -0.1, 0.3), black, bevel=0.004))
    return dict(ob=body)


def printer_stand(M):
    oak = M.textured("Wood_Oak", "oak_veneer_01", (0.62, 0.45, 0.3), roughness=0.55)
    ob = box_lh("printer_stand", (-0.25, -0.225, 0.0), (0.25, 0.225, 0.6), oak, bevel=0.003)
    cut(ob, box_lh("shelf", (-0.23, -0.24, 0.05), (0.23, 0.205, 0.3), oak))
    S.uv_box(ob, 0.6)
    return dict(ob=ob)


def paper_sheet(M):
    paper = M.make("Paper_White", (0.95, 0.95, 0.93), roughness=0.9)
    return dict(ob=box_lh("paper_sheet", (-0.105, -0.1485, 0.0), (0.105, 0.1485, 0.0005), paper))


def monitor(M):
    black = M.make("Plastic_Black", (0.03, 0.03, 0.03), roughness=0.45)
    screen = M.make("Glass_Screen", (0.02, 0.02, 0.025), roughness=0.04)
    panel = box_lh("panel", (-0.27, -0.015, 0.14), (0.27, 0.015, 0.46), black, bevel=0.003)
    cut(panel, box_lh("recess", (-0.255, -0.02, 0.155), (0.255, -0.011, 0.445), black))
    neck = box_lh("neck", (-0.025, 0.0, 0.01), (0.025, 0.045, 0.2), black, bevel=0.004)
    union(panel, box_lh("back", (-0.15, 0.0, 0.2), (0.15, 0.04, 0.4), black, bevel=0.01), neck,
          box_lh("base", (-0.11, -0.06, 0.0), (0.11, 0.12, 0.012), black, bevel=0.003))
    tag_part(panel, "casing")
    glass = box_lh("screen", (-0.254, -0.0145, 0.156), (0.254, -0.0115, 0.444), screen)
    tag_part(glass, "screen")
    ob = join("monitor", [panel, glass])
    shells = [S.shell_of("monitor_Shell_0", ob, where=lambda p: p[2] >= 0.139),
              S.shell_of("monitor_Shell_1", ob, where=lambda p: p[2] <= 0.2 and p[1] > -0.07 and abs(p[0]) < 0.12)]
    return dict(ob=ob, shells=shells, parts=[{"name": "casing", "material": "Electronics"},
                                             {"name": "screen", "material": "Glass"}],
                centre_axes=(0,))


def keyboard(M):
    case_m = M.make("Plastic_Black", (0.03, 0.03, 0.03), roughness=0.45)
    key_m = M.make("Plastic_Key", (0.08, 0.08, 0.09), roughness=0.55)
    case = box_lh("case", (-0.22, -0.065, 0.0), (0.22, 0.065, 0.016), case_m, bevel=0.003)
    for v in case.data.vertices:                     # a wedge: the back stands 5.8 mm higher
        if v.co.z > 0.008:
            v.co.z += 0.0058 * (v.co.y + 0.065) / 0.13

    def top_at(y):
        return 0.016 + 0.0058 * (y + 0.065) / 0.13

    u = 0.019
    rows = [  # (row y, [(x start in u, width in u), ...]) from the front row (space bar) back to the F-row
        (-0.047, [(0, 1.25), (1.25, 1.25), (2.5, 1.25), (3.75, 6.25), (10, 1.25), (11.25, 1.25), (12.5, 1.25),
                  (13.75, 1.25)]),
        (-0.028, [(0, 2.25)] + [(2.25 + k, 1) for k in range(10)] + [(12.25, 2.75)]),
        (-0.009, [(0, 1.75)] + [(1.75 + k, 1) for k in range(11)] + [(12.75, 2.25)]),
        (0.010, [(0, 1.5)] + [(1.5 + k, 1) for k in range(12)] + [(13.5, 1.5)]),
        (0.029, [(k, 1) for k in range(13)] + [(13, 2)]),
        (0.052, [(0, 1)] + [(2 + k, 1) for k in range(4)] + [(6.5 + k, 1) for k in range(4)]
         + [(11 + k, 1) for k in range(4)]),
    ]
    nav = [(-0.047, [(15.5, 1), (16.5, 1), (17.5, 1)]), (-0.028, [(16.5, 1)]),
           (0.010, [(15.5, 1), (16.5, 1), (17.5, 1)]), (0.029, [(15.5, 1), (16.5, 1), (17.5, 1)]),
           (0.052, [(15.5, 1), (16.5, 1), (17.5, 1)])]
    pad = [(-0.047, [(19, 2), (21, 1)]), (-0.028, [(19, 1), (20, 1), (21, 1)]),
           (-0.009, [(19, 1), (20, 1), (21, 1)]), (0.010, [(19, 1), (20, 1), (21, 1)]),
           (0.029, [(19, 1), (20, 1), (21, 1), (22, 1)])]
    keys, clumps = [], []
    x0 = -0.2165
    for block in (rows, nav, pad):
        for y, ks in block:
            run = []
            for xs, w in ks:
                lo_x, hi_x = x0 + xs * u + 0.0008, x0 + (xs + w) * u - 0.0008
                base = top_at(y + 0.008) + GAP
                k = box_lh(f"key_{len(keys):03d}", (lo_x, y - 0.0085, base), (hi_x, y + 0.0085, base + 0.008), key_m)
                S.tag_group(k, f"key_{len(keys):03d}")
                run.append(f"key_{len(keys):03d}")
                keys.append(k)
            while run:                         # clumps of 3-6 neighbouring keys along a row
                take = len(run) if len(run) <= 6 else (4 if len(run) - 4 >= 3 else 3)
                clumps.append(run[:take])
                run = run[take:]
    # The tall numpad keys ('+', Enter) on the right edge of the pad.
    for y0, y1 in ((-0.0565, -0.0185), (0.0005, 0.0385)):
        base = top_at(y1) + GAP
        k = box_lh(f"key_{len(keys):03d}", (x0 + 22 * u + 0.0008, y0, base), (x0 + 23 * u - 0.0008, y1, base + 0.008), key_m)
        S.tag_group(k, f"key_{len(keys):03d}")
        clumps[-1].append(f"key_{len(keys):03d}") if len(clumps[-1]) < 6 else clumps.append([f"key_{len(keys):03d}"])
        keys.append(k)
    small = [c for c in clumps if len(c) < 3]
    for c in small:                            # merge leftovers into the previous clump (max 6) or keep
        i = clumps.index(c)
        if i > 0 and len(clumps[i - 1]) + len(c) <= 6:
            clumps[i - 1] += c
            clumps.remove(c)
    tag_part(case, "case")
    key_obs = keys
    for k in key_obs:
        tag_part(k, "keys")
    ob = join("keyboard", [case] + key_obs)
    return dict(ob=ob, parts=[{"name": "case", "material": "Electronics"}, {"name": "keys", "material": "Electronics"}],
                clumps=clumps)


def mouse(M):
    black = M.make("Plastic_Black", (0.03, 0.03, 0.03), roughness=0.45)
    ob = S.sphere("mouse", 0, (0, 0, 0.0), black, segs=40, rings=20, semi=(0.03, 0.055, 0.038))
    for v in ob.data.vertices:              # narrower at the front (-Y)
        if v.co.y < 0:
            v.co.x *= 1 - 0.18 * (-v.co.y / 0.055)
    keep(ob, box_lh("upper", (-0.1, -0.1, 0.004), (0.1, 0.1, 0.1), black))
    move(ob, (0, 0, -0.004))
    return dict(ob=ob)


def phone(M):
    body_m = M.make("Plastic_Black", (0.03, 0.03, 0.03), roughness=0.45)
    keys_m = M.make("Plastic_Grey", (0.3, 0.3, 0.31), roughness=0.45)
    screen = M.make("Glass_Screen", (0.02, 0.02, 0.025), roughness=0.04)
    ob = box_lh("phone", (-0.025, -0.075, 0.0), (0.025, 0.075, 0.022), body_m, bevel=0.006, segments=3)
    parts = [box_lh("screen", (-0.017, 0.015, 0.0215), (0.017, 0.055, 0.0235), screen)]
    for r in range(4):
        for c in range(3):
            parts.append(box_lh("k", (-0.017 + c * 0.012, -0.06 + r * 0.016, 0.021), (-0.009 + c * 0.012, -0.05 + r * 0.016, 0.025),
                                keys_m, bevel=0.001))
    union(ob, *parts)
    return dict(ob=ob)


def phone_base(M):
    body_m = M.make("Plastic_Black", (0.03, 0.03, 0.03), roughness=0.45)
    ob = box_lh("phone_base", (-0.05, -0.06, 0.0), (0.05, 0.06, 0.03), body_m, bevel=0.006, segments=3)
    union(ob, box_lh("back", (-0.05, 0.01, 0.0), (0.05, 0.06, 0.05), body_m, bevel=0.006, segments=3))
    cut(ob, box_lh("cradle", (-0.027, -0.05, 0.018), (0.027, 0.05, 0.06), body_m))
    return dict(ob=ob)


def water_cooler(M):
    white = M.make("Plastic_White", (0.86, 0.86, 0.84), roughness=0.4)
    grey = M.make("Plastic_Grey", (0.3, 0.3, 0.31), roughness=0.45)
    blue = M.make("Plastic_Blue", (0.1, 0.3, 0.8), roughness=0.4)
    red = M.make("Plastic_Red", (0.8, 0.1, 0.08), roughness=0.4)
    ob = box_lh("water_cooler", (-0.16, -0.16, 0.0), (0.16, 0.16, 0.92), white, bevel=0.012, segments=3)
    union(ob, cylinder("collar", 0.12, 0.085, (0, 0, 0.915), "Z", white, segs=40))
    cut(ob, cylinder("seat", 0.03, 0.07, (0, 0, 0.94), "Z", grey, segs=24),
        box_lh("bay", (-0.1, -0.17, 0.6), (0.1, -0.1, 0.78), grey))
    union(ob, box_lh("tray", (-0.095, -0.165, 0.6), (0.095, -0.1, 0.612), grey),
          cylinder("tap0", 0.011, 0.045, (-0.04, -0.095, 0.75), "-Y", blue, segs=16),
          cylinder("tap1", 0.011, 0.045, (0.04, -0.095, 0.75), "-Y", red, segs=16))
    return dict(ob=ob)


def cooler_bottle(M):
    pc = M.make("Polycarbonate_Blue", (0.55, 0.75, 0.95), roughness=0.08, alpha=0.35)
    outer = [(0, 0), (0.12, 0), (0.135, 0.015), (0.135, 0.33), (0.13, 0.36), (0.08, 0.42), (0.03, 0.45),
             (0.028, 0.455), (0.028, 0.49)]
    w = 0.0015
    prof = outer + [(0.028 - 0.004, 0.49), (0.0265 - w, 0.455), (0.0285 - w, 0.45), (0.0785 - w, 0.42),
                    (0.1285 - w, 0.36), (0.1335 - w, 0.33), (0.1335 - w, 0.0155), (0.1192 - w, w), (0, w)]
    return dict(ob=lathe("cooler_bottle", prof, [pc], segs=64))


# ------------------------------------------------------------------------------------------------ aquarium

def aquarium(M):
    glass = M.make("Glass_Aquarium", (0.8, 0.9, 0.88), roughness=0.03, alpha=0.2)
    trim = M.make("Plastic_Black", (0.03, 0.03, 0.03), roughness=0.45)
    gravel_m = M.generated("Gravel", "gravel.png", _tex_gravel, (512, 512), roughness=0.9)
    tank = box_lh("tank", (-0.3, -0.15, 0.0), (0.3, 0.15, 0.36), glass)
    cut(tank, box_lh("inside", (-0.294, -0.144, 0.006), (0.294, 0.144, 0.4), glass))
    frame = box_lh("frame", (-0.301, -0.151, 0.344), (0.301, 0.151, 0.36), trim)
    cut(frame, box_lh("frame_in", (-0.292, -0.142, 0.3), (0.292, 0.142, 0.4), trim))
    base = box_lh("base_frame", (-0.301, -0.151, 0.0), (0.301, 0.151, 0.012), trim)
    cut(base, box_lh("base_in", (-0.292, -0.142, -0.1), (0.292, 0.142, 0.1), trim))
    union(tank, frame, base)
    tag_part(tank, "glass")
    import bmesh
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=30, y_segments=15, size=0.5)
    for v in bm.verts:
        v.co = Vector((v.co.x * 0.5876, v.co.y * 0.2876, 0))
    top = bmesh.ops.extrude_face_region(bm, geom=list(bm.faces))
    rng = np.random.default_rng(7)
    moved = [v for v in top["geom"] if isinstance(v, bmesh.types.BMVert)]
    for v in bm.verts:
        v.co.z = 0.0062
    for v in moved:
        edge = min(0.2938 - abs(v.co.x), 0.1438 - abs(v.co.y))
        v.co.z = 0.03 + (0.008 * rng.random() if edge > 0.005 else 0.0)
    gravel = S.obj_from_bm("gravel", bm, [gravel_m])
    S.uv_box(gravel, 0.15)
    tag_part(gravel, "gravel")
    ob = join("aquarium", [tank, gravel])
    return dict(ob=ob, parts=[{"name": "glass", "material": "Glass"}, {"name": "gravel", "material": "Sandstone"}])


def aquarium_stand(M):
    oak = M.textured("Wood_Oak", "oak_veneer_01", (0.62, 0.45, 0.3), roughness=0.55)
    ob = box_lh("aquarium_stand", (-0.31, -0.16, 0.0), (0.31, 0.16, 0.7), oak, bevel=0.004)
    cut(ob, box_lh("shelf", (-0.28, -0.17, 0.06), (0.28, 0.13, 0.32), oak))
    S.uv_box(ob, 0.6)
    return dict(ob=ob)


def aquarium_castle(M):
    stone = M.make("Porcelain_Castle", (0.74, 0.68, 0.56), roughness=0.7)
    ob = box_lh("aquarium_castle", (-0.05, -0.04, 0.0), (0.05, 0.04, 0.03), stone)
    parts = [box_lh("keep", (-0.025, -0.02, 0.0), (0.025, 0.02, 0.09), stone)]
    for x in (-0.032, 0.032):
        parts.append(cylinder("tower", 0.017, 0.12, (x, 0.0, 0.0), "Z", stone, segs=16))
        for k in range(4):
            a = TAU * k / 4 + PI / 4
            parts.append(box_lh("merlon", (x + 0.012 * math.cos(a) - 0.004, 0.012 * math.sin(a) - 0.004, 0.115),
                                (x + 0.012 * math.cos(a) + 0.004, 0.012 * math.sin(a) + 0.004, 0.12), stone))
    union(ob, *parts)
    cut(ob, box_lh("door", (-0.009, -0.05, 0.0), (0.009, -0.01, 0.03), stone))
    return dict(ob=ob)


def aquarium_plant(M):
    green = M.make("Plastic_Green", (0.08, 0.5, 0.15), roughness=0.4)
    dark = M.make("Plastic_Black", (0.03, 0.03, 0.03), roughness=0.45)
    ob = cylinder("aquarium_plant", 0.03, 0.015, (0, 0, 0), "Z", dark, segs=24)
    leaves = []
    for k in range(5):
        leaf = box_lh("leaf", (-0.006, -0.0015, 0.0), (0.006, 0.0015, 0.1715), green)
        for v in leaf.data.vertices:
            v.co.x *= 1 - 0.7 * v.co.z / 0.1715
        move(leaf, (0, -0.012, 0))
        rotate(leaf, 0.12, "X", about=(0, -0.012, 0))
        rotate(leaf, TAU * k / 5, "Z", about=(0, 0, 0))
        move(leaf, (0, 0, 0.01))
        leaves.append(leaf)
    union(ob, *leaves)
    return dict(ob=ob)


# ------------------------------------------------------------------------------------------------ fixtures

def kitchen_counter(M):
    oak = M.textured("Wood_Oak", "oak_veneer_01", (0.62, 0.45, 0.3), roughness=0.55)
    paint = M.make("Paint_Charcoal", (0.12, 0.12, 0.13), roughness=0.6)
    steel = M.make("Steel_Brushed", (0.63, 0.64, 0.65), metallic=1.0, roughness=0.32)
    body = box_lh("carcass", (-0.9, -0.255, 0.1), (0.9, 0.3, 0.86), paint)
    union(body, box_lh("plinth", (-0.88, -0.23, 0.0), (0.88, 0.3, 0.101), paint))
    doors = []
    for k in range(3):
        x0 = -0.9 + k * 0.6 + 0.002
        doors.append(box_lh("door", (x0, -0.274, 0.104), (x0 + 0.596, -0.2545, 0.856), paint, bevel=0.002))
        doors.append(cylinder("pull", 0.006, 0.16, (x0 + 0.298 - 0.08, -0.29, 0.8), "X", steel, segs=12))
        doors.append(box_lh("post", (x0 + 0.29, -0.29, 0.794), (x0 + 0.306, -0.272, 0.806), steel))
    top = box_lh("top", (-0.9, -0.3, 0.859), (0.9, 0.3, 0.9), oak, bevel=0.002)
    S.uv_box(top, 0.8)
    union(body, *doors, top)
    shells = [S.box_shell("kitchen_counter_Shell_0", (-0.9, -0.3, 0.859), (0.9, 0.3, 0.9)),
              S.box_shell("kitchen_counter_Shell_1", (-0.9, -0.3, 0.0), (0.9, 0.3, 0.86))]
    body.name = "kitchen_counter"
    return dict(ob=body, shells=shells)


def kitchen_shelves(M):
    pine = M.textured("Wood_Pine", "coated_pine", (0.75, 0.55, 0.35), roughness=0.5)
    boards = [box_lh("side0", (-0.6, -0.15, 0.0), (-0.582, 0.15, 1.6), pine),
              box_lh("side1", (0.582, -0.15, 0.0), (0.6, 0.15, 1.6), pine)]
    levels = (0.0, 0.52, 1.04, 1.582)
    boards += [box_lh(f"shelf{k}", (-0.583, -0.15, z), (0.583, 0.15, z + 0.018), pine) for k, z in enumerate(levels)]
    ob = boards[0]
    union(ob, *boards[1:])
    S.uv_box(ob, 0.8)
    ob.name = "kitchen_shelves"
    shells = [S.box_shell("kitchen_shelves_Shell_0", (-0.6, -0.15, 0.0), (-0.582, 0.15, 1.6)),
              S.box_shell("kitchen_shelves_Shell_1", (0.582, -0.15, 0.0), (0.6, 0.15, 1.6))]
    shells += [S.box_shell(f"kitchen_shelves_Shell_{k + 2}", (-0.6, -0.15, z), (0.6, 0.15, z + 0.018))
               for k, z in enumerate(levels)]
    return dict(ob=ob, shells=shells)


def hook_rail(M):
    steel = M.make("Steel_Brushed", (0.63, 0.64, 0.65), metallic=1.0, roughness=0.32)
    rail = cylinder("hook_rail", 0.008, 1.0, (-0.5, -0.02, 0.105), "X", steel, segs=16)
    parts = []
    for x in (-0.45, 0.45):
        parts.append(box_lh("arm", (x - 0.006, -0.022, 0.099), (x + 0.006, 0.0345, 0.111), steel))
        parts.append(box_lh("plate", (x - 0.02, 0.034, 0.075), (x + 0.02, 0.04, 0.135), steel, bevel=0.002))
    for k in range(5):
        x = -0.3 + k * 0.15
        hook = S.torus("hook", 0.018, 0.0025, (x, -0.02, 0.089), steel, segs=24, rsegs=8, plane="YZ")
        hook = keep(hook, box_lh("lower", (x - 0.1, -0.1, -0.1), (x + 0.1, -0.02, 0.2), steel))
        parts.append(hook)
        parts.append(S.sphere("tip", 0.0035, (x, -0.02, 0.071), steel, segs=10, rings=6))
    union(rail, *parts)
    return dict(ob=rail, shells=[S.box_shell("hook_rail_Shell", *bl.bounds(rail))])


def plinth(M):
    paint = M.make("Paint_White", (0.82, 0.82, 0.8), roughness=0.6)
    ob = box_lh("plinth", (-0.18, -0.18, 0.0), (0.18, 0.18, 1.0), paint)
    union(ob, box_lh("foot", (-0.2, -0.2, 0.0), (0.2, 0.2, 0.04), paint, bevel=0.003),
          box_lh("cap", (-0.2, -0.2, 0.97), (0.2, 0.2, 1.0), paint, bevel=0.003))
    return dict(ob=ob)


def weapon_rack(M):
    pine = M.textured("Wood_Pine", "coated_pine", (0.75, 0.55, 0.35), roughness=0.5)
    board = box_lh("weapon_rack", (-0.9, 0.03, 0.0), (0.9, 0.06, 1.3), pine, bevel=0.003)
    rails = []
    for k, z in enumerate((0.25, 0.65, 1.05)):
        rail = box_lh(f"rail{k}", (-0.87, -0.06, z), (0.87, 0.031, z + 0.04), pine, bevel=0.002)
        cut(rail, *[box_lh("slot", (-0.725 + i * 0.29 - 0.025, -0.07, z - 0.01), (-0.725 + i * 0.29 + 0.025, -0.02, z + 0.05), pine)
                    for i in range(6)])
        rails.append(rail)
    union(board, *rails)
    S.uv_box(board, 0.8)
    shells = [S.box_shell("weapon_rack_Shell_0", (-0.9, 0.03, 0.0), (0.9, 0.06, 1.3))]
    shells += [S.box_shell(f"weapon_rack_Shell_{k + 1}", (-0.87, -0.06, z), (0.87, 0.031, z + 0.04))
               for k, z in enumerate((0.25, 0.65, 1.05))]
    return dict(ob=board, shells=shells)


def fruit_table(M):
    oak = M.textured("Wood_Oak", "oak_veneer_01", (0.62, 0.45, 0.3), roughness=0.55)
    h_top = 0.035
    z_top = 0.75 - h_top
    parts = []
    top = box_lh("top", (-0.6, -0.3, z_top), (0.6, 0.3, 0.75), oak, bevel=0.003)
    tag_part(top, "top")
    parts.append(top)
    legs = [(-0.52, -0.22), (0.52, -0.22), (-0.52, 0.22), (0.52, 0.22)]
    for k, (x, y) in enumerate(legs):
        leg = box_lh(f"leg{k}", (x - 0.025, y - 0.025, 0.0), (x + 0.025, y + 0.025, z_top - GAP), oak, bevel=0.002)
        tag_part(leg, f"leg_{k}")
        parts.append(leg)
    aprons = [((-0.495 + GAP, -0.236), (0.495 - GAP, -0.214)), ((-0.495 + GAP, 0.214), (0.495 - GAP, 0.236)),
              ((-0.536, -0.195 + GAP), (-0.504, 0.195 - GAP)), ((0.504, -0.195 + GAP), (0.536, 0.195 - GAP))]
    for k, ((x0, y0), (x1, y1)) in enumerate(aprons):
        a = box_lh(f"apron{k}", (x0, y0, z_top - 0.09), (x1, y1, z_top - GAP), oak)
        tag_part(a, f"apron_{k}")
        parts.append(a)
    for p in parts:
        S.uv_box(p, 0.8)
    ob = join("fruit_table", parts)
    shells = [S.box_shell("fruit_table_Shell_0", (-0.6, -0.3, z_top), (0.6, 0.3, 0.75))]
    shells += [S.box_shell(f"fruit_table_Shell_{k + 1}", (x - 0.025, y - 0.025, 0.0), (x + 0.025, y + 0.025, z_top))
               for k, (x, y) in enumerate(legs)]
    return dict(ob=ob, shells=shells,
                parts=[{"name": "top"}] + [{"name": f"leg_{k}"} for k in range(4)] + [{"name": f"apron_{k}"} for k in range(4)])


# ------------------------------------------------------------------------------------------------ the catalogue

def _item(fn, display, kind, preset, real, kg, pieces, size, interior=None, **extra):
    return dict(fn=fn, display=display, kind=kind, preset=preset, real_material=real, kg=kg, pieces=pieces,
                size=size, interior=interior, **extra)


ITEMS = {
    "dinner_plate": _item(dinner_plate, "Dinner Plate", "breakable", "Ceramic", "Porcelain", 0.55, (30, 48), (0.27, 0.27, 0.025), "Porcelain", mass_from_geometry=True, zone="K"),
    "dinner_plate_rim": _item(dinner_plate_rim, "Dinner Plate (printed rim)", "breakable", "Ceramic", "Porcelain", 0.55, (30, 48), (0.27, 0.27, 0.025), "Porcelain", mass_from_geometry=True, zone="K"),
    "side_plate": _item(side_plate, "Side Plate", "breakable", "Ceramic", "Porcelain", 0.35, (30, 40), (0.20, 0.20, None), "Porcelain", mass_from_geometry=True, zone="K"),
    "bowl": _item(bowl, "Bowl", "breakable", "Ceramic", "Porcelain", 0.3, (30, 40), (0.15, 0.15, 0.065), "Porcelain", mass_from_geometry=True, zone="K"),
    "tumbler": _item(tumbler, "Tumbler", "breakable", "Glass", "Glass", 0.25, (40, 56), (0.08, 0.08, 0.10), "Glass", mass_from_geometry=True, zone="K"),
    "wine_glass": _item(wine_glass, "Wine Glass", "breakable", "Glass", "Glass", 0.15, (40, 56), (0.08, 0.08, 0.21), "Glass", mass_from_geometry=True, zone="K"),
    "pint_glass": _item(pint_glass, "Pint Glass", "breakable", "Glass", "Glass", 0.4, (40, 60), (0.085, 0.085, 0.15), "Glass", mass_from_geometry=True, zone="K"),
    "coffee_mug": _item(coffee_mug, "Coffee Mug", "breakable", "Ceramic", "Porcelain", 0.35, (30, 40), (None, 0.08, 0.095), "Porcelain", mass_from_geometry=True, centre_axes=(1,), zone="K"),
    "glass_floor_panel": _item(glass_floor_panel, "Glass Floor", "breakable", "Glass", "Glass", 25.0, (60, 90), (1.0, 1.0, 0.010), "Glass", mass_from_geometry=True, zone="M", strength=0.4, crack_arrest=1.0),  # calibrated by Tests_AK_GlassFloor
    "glass_floor_frame": _item(glass_floor_frame, "Glass Floor Frame", "fixture", "Metal", "Steel", 40.0, None, (1.04, 1.04, 0.06), zone="M"),
    "window_pane": _item(window_pane, "Window Pane", "breakable", "Glass", "Glass", 1.5, (40, 72), (0.5, 0.004, 0.3), "Glass", mass_from_geometry=True),
    "coupe": _item(coupe, "Champagne Coupe", "breakable", "Glass", "Glass", 0.18, (40, 48), (0.115, 0.115, 0.13), "Glass", mass_from_geometry=True, zone="P"),
    "dishwasher": _item(dishwasher, "Dishwasher", "breakable", "Metal", "Steel", 34.0, (8, 12), (0.6, 0.577, 0.85), "Metal", zone="K"),
    "dishwasher_door": _item(dishwasher_door, "Dishwasher Door", "fixture", "Metal", "Steel", 6.0, None, (0.6, 0.064, 0.72), zone="K"),
    "chef_knife": _item(chef_knife, "Chef's Knife", "weapon", "Metal", "Steel", 0.2, None, (None, None, 0.32), zone="rack"),
    "iron_rod": _item(iron_rod, "Iron Rod", "weapon", "Metal", "Steel", 2.5, None, (0.02, 0.02, 1.0), mass_from_geometry=True, zone="rack"),
    "frying_pan": _item(frying_pan, "Frying Pan", "weapon", "Metal", "Aluminium", 1.1, None, (0.28, 0.05, None), mass_from_geometry=True, zone="rack"),
    "bowling_ball": _item(bowling_ball, "Bowling Ball", "weapon", "Stone", "BowlingResin", 6.4, None, (0.216, 0.216, 0.216), mass_from_geometry=True, zone="rack"),
    "watermelon": _item(watermelon, "Watermelon", "breakable", "Food", "Watermelon", 6.0, (10, 20), (0.30, 0.20, 0.20), "WatermelonFlesh", mass_from_geometry=True, zone="R"),
    "pumpkin": _item(pumpkin, "Pumpkin", "breakable", "Food", "Pumpkin", 5.0, (10, 20), (0.30, 0.30, 0.22), "PumpkinFlesh", mass_from_geometry=True, zone="R"),
    "printer": _item(printer, "Laser Printer", "breakable", "Electronics", "Electronics", 9.0, (16, 24), (0.45, 0.40, 0.30), "Electronics", zone="O"),
    "printer_stand": _item(printer_stand, "Printer Stand", "fixture", "Wood_Heavy", "Oak", 10.0, None, (0.5, 0.45, 0.6), zone="O"),
    "paper_sheet": _item(paper_sheet, "Paper Sheet", "throwable", "Cardboard", "Paper", 0.005, None, (0.21, 0.297, None), flutters=True, zone="O"),
    "monitor": _item(monitor, "Monitor", "breakable", "Electronics", "Electronics", 4.0, (16, 24), (0.54, None, 0.46), "Electronics", zone="O"),
    "keyboard": _item(keyboard, "Keyboard", "breakable", "Electronics", "Electronics", 0.9, (30, 60), (0.44, 0.13, 0.03), "Plastic", zone="O"),
    "mouse": _item(mouse, "Mouse", "breakable", "Electronics", "Electronics", 0.1, (6, 6), (0.06, 0.11, 0.034), "Plastic", zone="O"),
    "phone": _item(phone, "Desk Phone", "breakable", "Electronics", "Electronics", 0.2, (8, 12), (0.05, 0.15, 0.025), "Electronics", zone="O"),
    "phone_base": _item(phone_base, "Phone Base", "breakable", "Electronics", "Electronics", 0.3, (8, 12), (0.10, 0.12, 0.05), "Electronics", zone="O"),
    "water_cooler": _item(water_cooler, "Water Cooler", "breakable", "Plastic", "ABS", 12.0, (8, 12), (0.32, 0.32, 1.0), "Plastic", zone="O"),
    "cooler_bottle": _item(cooler_bottle, "Cooler Bottle (19 L)", "breakable", "Polycarbonate", "Polycarbonate", 20.0, None, (0.27, 0.27, 0.49), "Polycarbonate", crack_only=True, notes="20 kg full: 19 L of water in a 0.8 kg bottle", zone="O"),
    "aquarium": _item(aquarium, "Aquarium", "breakable", "Glass", "Glass", 12.0, (40, 60), (0.60, 0.30, 0.36), "Glass", zone="L", strength=0.15),  # calibrated by Tests_AN_Breaking
    "aquarium_stand": _item(aquarium_stand, "Aquarium Stand", "breakable", "Wood_Heavy", "Oak", 15.0, (16, 24), (0.62, 0.32, 0.70), "Wood", zone="L"),
    "aquarium_castle": _item(aquarium_castle, "Ceramic Castle", "breakable", "Ceramic", "Porcelain", 0.3, (24, 30), (0.10, 0.08, 0.12), "Porcelain", zone="L"),
    "aquarium_plant": _item(aquarium_plant, "Plastic Plant", "breakable", "Plastic", "HDPE", 0.05, (6, 8), (None, None, 0.18), "Plastic", zone="L"),
    "kitchen_counter": _item(kitchen_counter, "Kitchen Counter", "fixture", "Wood_Heavy", "Oak", 60.0, None, (1.8, 0.6, 0.9), zone="K"),
    "kitchen_shelves": _item(kitchen_shelves, "Kitchen Shelves", "fixture", "Wood_Light", "Pine", 15.0, None, (1.2, 0.3, 1.6), zone="K"),
    "hook_rail": _item(hook_rail, "Hook Rail", "fixture", "Metal", "Steel", 1.5, None, (1.0, 0.08, None), zone="K"),
    "plinth": _item(plinth, "Plinth", "fixture", "Wood_Heavy", "Plywood", 25.0, None, (0.4, 0.4, 1.0), zone="G"),
    "weapon_rack": _item(weapon_rack, "Weapon Rack", "fixture", "Wood_Light", "Pine", 20.0, None, (1.8, 0.12, 1.3), zone="R"),
    "fruit_table": _item(fruit_table, "Fruit Table", "breakable", "Wood_Heavy", "Oak", 15.0, (16, 24), (1.2, 0.6, 0.75), "Wood", zone="R"),
}


import suv_items  # noqa: E402
ITEMS.update(suv_items.items(_item))   # the garage SUV, part by part


# ------------------------------------------------------------------------------------------------ building

def _normalise_pivot(objs, centre_axes):
    lo, hi = bl.bounds(*objs)
    d = [0.0, 0.0, -lo.z]
    for k in centre_axes:
        d[k] = -(lo[k] + hi[k]) / 2
    for o in objs:
        move(o, d)
    return d


def spec_for(name):
    """The item's entry: model_items.ITEMS, or Part 2's soft_items.ITEMS."""
    if name in ITEMS:
        return ITEMS[name]
    import soft_items
    return soft_items.ITEMS[name]


HAND_SIZED = (0.08, 0.35)   # m, longest side: what a hand holds up to the face (quality_gate.py AI03)
HAND_TRIS = 2000
NO_REFINE = {"chef_knife", "phone_base"}   # thin blade and cradle: a bevel there leaves holes the repair step remeshes
REFINE_MAX_TRIS = 4600      # 0.92 of qa_model.SMALL_TRIS, the margin build_all keeps


def refine(ob, spec):
    """4.3: a hand-sized prop under the triangle bar gets its hard edges rounded (a 1.5 mm bevel), then, if it is
    still coarse (a smooth organic shape has no edges to round), one level of subdivision. Flat sheets stay flat."""
    lo, hi = bl.bounds(ob)
    longest = max(hi[k] - lo[k] for k in range(3))
    if spec.get("flutters") or spec["kind"] not in ("breakable", "throwable", "weapon") or spec["fn"].__name__ in NO_REFINE:
        return
    if not (HAND_SIZED[0] <= longest <= HAND_SIZED[1]) or bl.tris(ob) >= HAND_TRIS:
        return
    def attempt(kind):
        before = ob.data.copy()
        mod = ob.modifiers.new("refine", kind)
        if kind == "BEVEL":
            mod.width, mod.segments, mod.limit_method, mod.angle_limit = 0.0015, 2, "ANGLE", math.radians(30)
            mod.use_clamp_overlap = True
        else:
            mod.levels = mod.render_levels = 1
        bl.apply_modifiers(ob)
        closed = _closed(ob.data)
        if bl.tris(ob) > REFINE_MAX_TRIS or not closed:   # thin parts can make a bevel tear or explode: keep the old mesh
            old = ob.data
            ob.data = before
            bpy.data.meshes.remove(old)
        else:
            bpy.data.meshes.remove(before)
    attempt("BEVEL")
    if bl.tris(ob) < HAND_TRIS:
        attempt("SUBSURF")
    S.smooth_by_angle(ob)


def _closed(me):
    """Every edge shared by exactly two faces: the repair step would otherwise remesh the item."""
    import bmesh
    bm = bmesh.new(); bm.from_mesh(me)
    ok = all(len(e.link_faces) == 2 for e in bm.edges)
    bm.free()
    return ok


def within_budget(ob, budget):
    """A modelled item over its triangle budget is collapsed to it (a smooth lathe loses nothing visible at this ratio)."""
    n = bl.tris(ob)
    if n <= budget:
        return
    dec = ob.modifiers.new("budget", "DECIMATE")
    dec.ratio = budget / n
    bl.apply_modifiers(ob)
    S.smooth_by_angle(ob)


def build(name, out_dir, dl=None):
    """Builds one item into out_dir: <name>.blend, <name>.meta.json, textures/. Returns the meta dict."""
    spec = spec_for(name)
    bl.reset()
    os.makedirs(out_dir, exist_ok=True)
    M = S.Materials(dl, os.path.join(out_dir, "textures"))
    res = spec["fn"](M)
    ob = res["ob"]
    ob.name = ob.data.name = name
    if spec["interior"]:
        inner = interior(M, spec["interior"])
        if inner.name not in ob.data.materials:
            ob.data.materials.append(inner)
    shells = res.get("shells") or [S.shell_of(name + "_Shell", ob)]
    for s in shells:
        s.data.name = s.name
    centre_axes = res.get("centre_axes", spec.get("centre_axes", (0, 1)))
    moved = _normalise_pivot([ob] + shells, centre_axes)
    if not ob.data.uv_layers:
        S.uv_box(ob, 0.25)
    S.smooth_by_angle(ob)
    refine(ob, spec)
    lo, hi = bl.bounds(ob)
    if spec["kind"] != "weapon" and max(hi[k] - lo[k] for k in range(3)) < 0.6:
        within_budget(ob, REFINE_MAX_TRIS)
    meta = {"id": name, "display": spec["display"], "kind": spec["kind"], "preset": spec["preset"],
            "real_material": spec["real_material"], "kg": spec["kg"],
            "pieces": list(spec["pieces"]) if spec["pieces"] else None, "size": list(spec["size"]),
            "interior": ("Interior_" + spec["interior"]) if spec["interior"] else None,
            "shells": [s.name for s in shells], "parts": res.get("parts", []),
            "mass_from_geometry": bool(spec.get("mass_from_geometry")), "centre_axes": list(centre_axes),
            "zone": spec.get("zone")}
    for k in ("crack_only", "flutters", "notes"):
        if k in spec:
            meta[k] = spec[k]
    if "clumps" in res:
        meta["clumps"] = res["clumps"]
    if "machine" in res:
        meta["machine"], meta["moved"] = res["machine"], list(moved)
    if spec.get("soft"):
        lo, hi = bl.bounds(ob)
        soft = dict(spec["soft"])
        soft["size"] = [round(float(hi[k] - lo[k]), 5) for k in range(3)]          # Blender axes
        top = (0.0, 0.0, round(float(hi.z), 5))                                     # the top centre (pivot is bottom centre)
        soft["hangPoint"] = list(res.get("hang", top)) if soft["kind"] == "hang" else [0.0, 0.0, 0.0]
        meta["soft"] = soft
    ob["rr_meta"] = json.dumps(meta)
    for o in list(bpy.data.objects):
        if o is not ob and o not in shells:
            bl.remove(o)
    with open(os.path.join(out_dir, name + ".meta.json"), "w") as f:
        json.dump(meta, f, indent=2)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(out_dir, name + ".blend"), check_existing=False)
    return json.loads(json.dumps(meta))


def main(argv):
    import argparse
    ap = argparse.ArgumentParser()
    ap.add_argument("item")
    ap.add_argument("--out", required=True)
    ap.add_argument("--dl", default=None)
    a = ap.parse_args(argv)
    import soft_items
    names = list(ITEMS) if a.item == "all" else list(soft_items.ITEMS) if a.item == "soft" else [a.item]
    for n in names:
        build(n, os.path.join(a.out, n), a.dl)
        print("BUILT", n)


if __name__ == "__main__" and "--" in sys.argv:
    main(sys.argv[sys.argv.index("--") + 1:])
