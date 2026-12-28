# suv_items.py - the garage SUV: a boxy off-roader of our own design (no real make or badge), black with a red roof.
#
# The car is one strong steel frame (a fixture: a chassis doesn't break) with every outer part its own breakable item,
# held on at one point (anchor="car", at anchor_at: fractions of the part's bounds) until a blow tears it off, as a real
# panel is held by hinges, clips or bolts:
#   doors (steel panel + side window: the window, glued into a steel part, shatters right through as tempered glass
#   does), hood and red roof (steel: a hard blow tears a chunk off), windscreen (laminated: spiderwebs, gives way after many heavy blows),
#   tailgate (steel + rear window), headlights (glass), tail lights and bumpers, grille and mirrors (plastic).
#
# Car frame (Blender): x across (+x = the car's left), -y = the front, z up, the ground at z = 0. 4.9 m long without
# bumpers, 2.1 m wide over the flares, 1.98 m tall. PLACEMENT gives each part's bottom centre in that frame, which the
# room layout adds to the car's position (Unity: x, z, -y... see car_layout in this file).
import shapes as S
from shapes import box_lh, cylinder, join, tag_part

L = 2.45          # half length of the body
GAP = 0.004       # between a part and the frame


def _mats(M):
    return dict(
        black=M.make("Paint_Black", (0.015, 0.015, 0.018), metallic=0.6, roughness=0.22),
        red=M.make("Paint_Red", (0.5, 0.015, 0.012), metallic=0.5, roughness=0.25),
        trim=M.make("Plastic_Trim", (0.025, 0.025, 0.027), roughness=0.6),
        chrome=M.make("Chrome", (0.85, 0.86, 0.88), metallic=1.0, roughness=0.12),
        glass=M.make("Glass_Car", (0.06, 0.08, 0.09), roughness=0.03, alpha=0.5),
        rubber=M.make("Rubber_Tyre", (0.025, 0.025, 0.025), roughness=0.9),
        rim=M.make("Rim_Gunmetal", (0.12, 0.12, 0.13), metallic=1.0, roughness=0.35),
        head=M.make("Headlight_Glass", (0.85, 0.9, 0.95), roughness=0.05, alpha=0.4),
        tail=M.make("Taillight_Red", (0.6, 0.02, 0.02), roughness=0.1, alpha=0.75),
        cabin=M.make("Cabin_Dark", (0.03, 0.03, 0.035), roughness=0.8))


# ------------------------------------------------------------------------------------------------ the frame

def suv_frame(M):
    m = _mats(M)
    objs = [box_lh("body", (-0.93, -L, 0.5), (0.93, L, 1.22), m["black"], bevel=0.03),
            box_lh("cabin", (-0.8, -0.85, 1.22), (0.8, 2.3, 1.55), m["cabin"])]
    for s in (-1, 1):
        x0, x1 = sorted((s * 0.86, s * 0.94))
        objs += [box_lh(f"a_pillar{s}", (x0, -0.99, 1.22), (x1, -0.9, 1.82), m["black"]),
                 box_lh(f"b_pillar{s}", (x0, 0.195, 1.22), (x1, 0.245, 1.82), m["black"]),
                 box_lh(f"quarter{s}", (x0, 1.1, 1.22), (x1, 2.42, 1.82), m["black"])]
        # what shows once the wheels are off: brake discs, on jack stands
        for y in (-1.6, 1.75):
            objs.append(cylinder(f"disc{s}{y}", 0.3, 0.05, (0.88 if s > 0 else -0.93, y, 0.5), "X", m["rim"], segs=32))
        for y in (-1.0, 1.0):
            x0, x1 = sorted((s * 0.55, s * 0.7))
            objs.append(box_lh(f"stand{s}{y}", (x0, y - 0.08, 0.0), (x1, y + 0.08, 0.51), m["trim"]))
    ob = join("suv_frame", objs)
    shells = [S.box_shell("suv_frame_Shell_0", (-0.93, -L, 0.5), (0.93, L, 1.22)),            # body
              S.box_shell("suv_frame_Shell_1", (-0.94, -0.99, 1.22), (0.94, 2.42, 1.82))]       # cabin, up to the roof
    return dict(ob=ob, shells=shells, parts=[], centre_axes=())


# ------------------------------------------------------------------------------------------------ the parts

def _door(M, y0, y1):
    m = _mats(M)
    panel = box_lh("panel", (0.94, y0, 0.56), (1.0, y1, 1.22), m["black"], bevel=0.008)
    S.union(panel, box_lh("handle", (1.0, y0 + 0.2, 1.1), (1.02, y0 + 0.38, 1.13), m["chrome"]))
    return dict(ob=panel, parts=[])


def _window(M, y0, y1):
    m = _mats(M)
    return dict(ob=box_lh("window", (0.952, y0 + 0.02, 1.226), (0.972, y1 - 0.02, 1.8), m["glass"]), parts=[])


def suv_window_front(M):
    return _window(M, -0.92, 0.19)


def suv_window_rear(M):
    return _window(M, 0.25, 1.1)


def suv_door_front(M):
    return _door(M, -0.92, 0.19)


def suv_door_rear(M):
    return _door(M, 0.25, 1.1)


def suv_hood(M):
    m = _mats(M)
    ob = box_lh("hood", (-0.93, -L, 1.22 + GAP), (0.93, -1.0, 1.29), m["black"], bevel=0.02)
    return dict(ob=ob, parts=[])


def suv_roof(M):
    m = _mats(M)
    roof = box_lh("roof", (-0.95, -1.0, 1.82 + GAP), (0.95, 2.5, 1.92), m["red"], bevel=0.03)
    S.union(roof, *[box_lh(f"rail{x}", (x - 0.025, -0.6, 1.915), (x + 0.025, 2.1, 1.98), m["trim"]) for x in (-0.72, 0.72)])
    return dict(ob=roof, parts=[])


def suv_windscreen(M):
    m = _mats(M)
    return dict(ob=box_lh("windscreen", (-0.855, -0.985, 1.226), (0.855, -0.965, 1.815), m["glass"]), parts=[])


def suv_tailgate(M):
    m = _mats(M)
    panel = box_lh("panel", (-0.93, L + GAP, 0.82), (0.93, L + 0.06, 1.22), m["black"], bevel=0.01)
    return dict(ob=panel, parts=[])


def suv_rear_glass(M):
    m = _mats(M)
    return dict(ob=box_lh("window", (-0.84, L + 0.01, 1.226), (0.84, L + 0.03, 1.8), m["glass"]), parts=[])


def suv_headlight(M):
    m = _mats(M)
    lens = box_lh("lens", (0.55, -L - 0.05, 0.95), (0.81, -L - GAP, 1.12), m["head"], bevel=0.01)
    return dict(ob=lens, parts=[])


def suv_taillight(M):
    m = _mats(M)
    return dict(ob=box_lh("tail", (0.63, L + 0.065, 0.95), (0.9, L + 0.1, 1.18), m["tail"], bevel=0.008), parts=[])


def suv_grille(M):
    m = _mats(M)
    g = box_lh("grille", (-0.5, -L - 0.03, 0.82), (0.5, -L - GAP, 1.17), m["trim"], bevel=0.008)
    S.union(g, *[box_lh(f"slat{k}", (-0.44 + k * 0.11 - 0.018, -L - 0.055, 0.84), (-0.44 + k * 0.11 + 0.018, -L - 0.029, 1.15), m["chrome"])
                 for k in range(9)])
    return dict(ob=g, parts=[])


def suv_bumper(M):
    m = _mats(M)
    b = box_lh("bumper", (-1.02, -L - 0.22, 0.42), (1.02, -L - GAP, 0.78), m["trim"], bevel=0.03)
    S.union(b, box_lh("skid", (-0.55, -L - 0.24, 0.36), (0.55, -L - 0.08, 0.46), m["chrome"], bevel=0.015))
    return dict(ob=b, parts=[])


def suv_mirror(M):
    m = _mats(M)
    housing = box_lh("housing", (1.0 + GAP, -0.92, 1.3), (1.18, -0.76, 1.44), m["black"], bevel=0.015)
    tag_part(housing, "housing")
    glass = box_lh("glass", (1.03, -0.759, 1.32), (1.16, -0.752, 1.42), m["chrome"])
    tag_part(glass, "glass")
    ob = join("mirror", [housing, glass])
    return dict(ob=ob, shells=[S.shell_of("mirror_Shell", ob)],
                parts=[{"name": "housing", "material": "ABS"}, {"name": "glass", "material": "Glass"}])


def _arch(M, name, y0, y1, a0, a1):
    """A side body panel over a wheel (y0..y1) with its arch trim (a0..a1), clear above the tyre."""
    m = _mats(M)
    panel = box_lh("panel", (0.934, y0, 1.03), (1.0, y1, 1.216), m["black"], bevel=0.008)
    S.union(panel, box_lh("arch", (0.935, a0, 1.004), (1.1, a1, 1.05), m["trim"], bevel=0.01))
    panel.name = name
    return dict(ob=panel, parts=[])


def suv_fender(M):
    return _arch(M, "fender", -L, -0.93, -2.22, -0.98)


def suv_quarter(M):
    return _arch(M, "quarter", 1.11, L, 1.13, 2.37)


def suv_quarter_glass(M):
    m = _mats(M)
    return dict(ob=box_lh("window", (0.944, 1.11, 1.226), (0.975, 2.42, 1.815), m["black"], bevel=0.006), parts=[])


def suv_step(M):
    m = _mats(M)
    return dict(ob=box_lh("step", (0.944, -0.92, 0.46), (1.06, 1.09, 0.545), m["trim"], bevel=0.01), parts=[])


def suv_wheel(M):
    m = _mats(M)
    tyre = cylinder("tyre", 0.5, 0.18, (0.938, 0.0, 0.5), "X", m["rubber"], segs=28)
    S.union(tyre, cylinder("rim", 0.3, 0.026, (1.112, 0.0, 0.5), "X", m["rim"], segs=14))
    return dict(ob=tyre, parts=[])


def _mirrored(fn):
    """The right-hand twin of a left-side part: the same part mirrored across x (normals flipped back outward)."""
    def right(M):
        res = fn(M)
        for o in [res["ob"]] + list(res.get("shells") or []):
            for v in o.data.vertices:
                v.co.x = -v.co.x
            o.data.flip_normals()
            o.data.update()
        return res
    right.__name__ = fn.__name__ + "_r"
    return right


# ------------------------------------------------------------------------------------------------ catalogue

def items(_item):
    """The SUV's entries for model_items.ITEMS. anchor_at: the anchor's place as fractions of the part's bounds."""
    car = dict(zone="Garage", anchor="car")
    # strength: the mount's glue against the preset's (calibrated by Tests_AM_Car against a 43 N·s sledgehammer blow)
    out = {
        "suv_frame": _item(suv_frame, "SUV Frame", "fixture", "Metal", "Steel", 1800.0, None, (None, None, None), zone="Garage"),
        "suv_door_front": _item(suv_door_front, "SUV Front Door", "breakable", "Sheet_Metal", "Steel", 28.0, (14, 18), (None, None, None), "Metal", anchor_at=(0.0, 0.05, 0.5), strength=0.4, **car),
        "suv_door_rear": _item(suv_door_rear, "SUV Rear Door", "breakable", "Sheet_Metal", "Steel", 24.0, (14, 18), (None, None, None), "Metal", anchor_at=(0.0, 0.05, 0.5), strength=0.4, **car),
        "suv_window_front": _item(suv_window_front, "SUV Front Window", "breakable", "Tempered_Glass", "Glass", 4.0, (40, 56), (None, None, None), "Glass", anchor_at=(0.5, 0.5, 0.0), **car),
        "suv_window_rear": _item(suv_window_rear, "SUV Rear Window", "breakable", "Tempered_Glass", "Glass", 3.5, (36, 50), (None, None, None), "Glass", anchor_at=(0.5, 0.5, 0.0), **car),
        "suv_hood": _item(suv_hood, "SUV Hood", "breakable", "Sheet_Metal", "Steel", 22.0, (3, 4), (None, None, None), "Metal", anchor_at=(0.5, 1.0, 0.5), strength=0.4, **car),
        "suv_roof": _item(suv_roof, "SUV Roof", "breakable", "Sheet_Metal", "Steel", 28.0, (10, 14), (None, None, None), "Metal", anchor_at=(0.5, 0.0, 0.0), strength=0.4, **car),
        "suv_windscreen": _item(suv_windscreen, "SUV Windscreen", "breakable", "Laminated_Glass", "Glass", 14.0, (40, 60), (None, None, None), "Glass", crack_only=True, anchor_at=(0.5, 0.5, 0.0), **car),
        "suv_tailgate": _item(suv_tailgate, "SUV Tailgate", "breakable", "Sheet_Metal", "Steel", 22.0, (8, 12), (None, None, None), "Metal", anchor_at=(0.05, 0.0, 0.5), strength=0.4, **car),
        "suv_rear_glass": _item(suv_rear_glass, "SUV Rear Glass", "breakable", "Tempered_Glass", "Glass", 8.0, (44, 60), (None, None, None), "Glass", anchor_at=(0.5, 0.5, 0.0), **car),
        "suv_headlight": _item(suv_headlight, "SUV Headlight", "breakable", "Glass", "Glass", 1.5, (12, 18), (None, None, None), "Glass", anchor_at=(0.5, 1.0, 0.5), phone_tex=256, **car),
        "suv_taillight": _item(suv_taillight, "SUV Tail Light", "breakable", "Plastic", "ABS", 0.8, (8, 12), (None, None, None), "Plastic", anchor_at=(0.5, 0.0, 0.5), strength=0.1, phone_tex=256, **car),
        "suv_grille": _item(suv_grille, "SUV Grille", "breakable", "Plastic", "ABS", 3.0, (8, 12), (None, None, None), "Plastic", anchor_at=(0.5, 1.0, 0.5), strength=0.01, **car),
        "suv_bumper": _item(suv_bumper, "SUV Bumper", "breakable", "Plastic", "ABS", 8.0, (6, 10), (None, None, None), "Plastic", anchor_at=(0.5, 1.0, 0.5), strength=0.015, **car),
        "suv_mirror": _item(suv_mirror, "SUV Mirror", "breakable", "Plastic", "ABS", 1.2, (4, 6), (None, None, None), "Plastic", anchor_at=(0.0, 0.5, 0.5), strength=0.12, phone_tex=256, **car),
        "suv_fender": _item(suv_fender, "SUV Fender", "breakable", "Sheet_Metal", "Steel", 14.0, (6, 9), (None, None, None), "Metal", anchor_at=(0.0, 0.5, 1.0), strength=0.4, phone_tex=256, **car),
        "suv_quarter": _item(suv_quarter, "SUV Rear Fender", "breakable", "Sheet_Metal", "Steel", 16.0, (6, 9), (None, None, None), "Metal", anchor_at=(0.0, 0.5, 1.0), strength=0.25, phone_tex=256, **car),
        "suv_quarter_glass": _item(suv_quarter_glass, "SUV Side Panel", "breakable", "Sheet_Metal", "Steel", 18.0, (8, 12), (None, None, None), "Metal", anchor_at=(0.0, 0.0, 0.5), strength=0.25, phone_tex=256, **car),
        "suv_step": _item(suv_step, "SUV Side Step", "breakable", "Plastic", "ABS", 6.0, (6, 9), (None, None, None), "Plastic", anchor_at=(0.0, 0.5, 0.5), strength=0.015, phone_tex=256, **car),
        "suv_wheel": _item(suv_wheel, "SUV Wheel", "breakable", "Sheet_Metal", "Steel", 30.0, (4, 6), (None, None, None), "Metal", anchor_at=(0.0, 0.5, 0.5), strength=0.3, phone_tex=256, **car),
    }
    for name in RIGHT_HANDED:   # the right-hand twins: mirrored meshes, the anchor mirrored with them
        e = dict(out[name])
        e["fn"] = _mirrored(e["fn"])
        e["display"] += " (right)"
        f = e["anchor_at"]
        e["anchor_at"] = (1.0 - f[0], f[1], f[2])
        out[name + "_r"] = e
    return out


RIGHT_HANDED = ("suv_door_front", "suv_door_rear", "suv_window_front", "suv_window_rear", "suv_headlight", "suv_taillight", "suv_mirror",
                "suv_fender", "suv_quarter", "suv_quarter_glass", "suv_step", "suv_wheel")


# Each placed part: (item, its bottom centre in the car frame (Blender x, y, z), yaw in degrees about z). A part made for
# the car's left side (+x) or front (-y) goes on the other side turned half round: x and y both flip, as yaw 180 does.
def _bc(lo, hi):
    return ((lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, lo[2])


PLACEMENT = [
    ("suv_frame", (0.0, 0.0, 0.0), 0),
]
for _id, lo, hi, both, flip_y in [
        ("suv_door_front", (0.94, -0.92, 0.56), (1.02, 0.19, 1.22), True, False),
        ("suv_door_rear", (0.94, 0.25, 0.56), (1.02, 1.1, 1.22), True, False),
        ("suv_window_front", (0.952, -0.90, 1.226), (0.972, 0.17, 1.8), True, False),
        ("suv_window_rear", (0.952, 0.27, 1.226), (0.972, 1.08, 1.8), True, False),
        ("suv_rear_glass", (-0.84, L + 0.01, 1.226), (0.84, L + 0.03, 1.8), False, False),
        ("suv_hood", (-0.93, -L, 1.224), (0.93, -1.0, 1.29), False, False),
        ("suv_roof", (-0.95, -1.0, 1.824), (0.95, 2.5, 1.98), False, False),
        ("suv_windscreen", (-0.855, -0.997, 1.226), (0.855, -0.977, 1.815), False, False),   # proud of the cabin shell, so a blow lands on the glass
        ("suv_tailgate", (-0.93, L + GAP, 0.82), (0.93, L + 0.06, 1.22), False, False),
        ("suv_headlight", (0.55, -L - 0.05, 0.95), (0.81, -L - GAP, 1.12), True, False),
        ("suv_taillight", (0.63, L + 0.065, 0.95), (0.9, L + 0.1, 1.18), True, False),
        ("suv_grille", (-0.5, -L - 0.055, 0.82), (0.5, -L - GAP, 1.17), False, False),
        ("suv_bumper", (-1.02, -L - 0.24, 0.36), (1.02, -L - GAP, 0.78), False, True),
        ("suv_mirror", (1.0 + GAP, -0.92, 1.3), (1.18, -0.752, 1.44), True, False),
        ("suv_fender", (0.934, -L, 1.004), (1.1, -0.93, 1.216), True, False),
        ("suv_quarter", (0.934, 1.11, 1.004), (1.1, L, 1.216), True, False),
        ("suv_quarter_glass", (0.944, 1.11, 1.226), (0.975, 2.42, 1.815), True, False),
        ("suv_step", (0.944, -0.92, 0.46), (1.06, 1.09, 0.545), True, False),
        ("suv_wheel", (0.938, -2.1, 0.0), (1.138, -1.1, 1.0), True, False),
        ("suv_wheel", (0.938, 1.25, 0.0), (1.138, 2.25, 1.0), True, False)]:
    x, y, z = _bc(lo, hi)
    PLACEMENT.append((_id, (x, y, z), 0))
    if both:     # the right side: mirrored across x (a part turned half round would also swap front and back)
        PLACEMENT.append((_id + "_r", (-x, y, z), 0))
    if flip_y:   # the rear bumper: the front one turned half round
        PLACEMENT.append((_id, (-x, -y, z), 180))
