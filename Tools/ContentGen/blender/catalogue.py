# catalogue.py - every Part 1 item build_all.py makes (plan Appendix A, spec 6.6 weapons), as data.
#
# item(...) is one entry. Beyond the Appendix A columns, an entry may say:
#   model           the Poly Haven model id to import (default: the id after "polyhaven:" in source)
#   select / drop   object names to keep / remove from a set ("name*" matches a prefix)
#   drop_materials  faces whose material name contains one of these are removed (wine inside a bottle)
#   drop_island     f(lo, hi) -> True removes that loose part (the extinguisher's stand)
#   rotate          (x, y, z) degrees, applied before the pivot is set (the brass pan hangs handle-up)
#   scale_to        the longest side in metres after scaling (the extinguisher: 0.50 m)
#   scale_to_mass   kg: scaled so volume x density gives this mass (the stones)
#   part_materials  {material-name fragment: RealMaterial}: those faces become their own glued part (screen glass)
#   glass_island    f(lo, hi, item_lo, item_hi) -> True marks a loose part as Glass (a CRT's screen)
#   interior        the interior kind, when the RealMaterial's default is wrong (food flesh)
#   anchor          "wall" | "ceiling" | "hook": one piece is fixed to the world there
#   body_class, rolls, drag_cd, flutters, crack_only, mass_from_catalogue, chunk_from, notes
#   weapon          dict(group, kind, blade=None|"long"|"axe", orient=True, grip_at=None|"top")
#   mass_parts      ((RealMaterial, "head"|"handle"|"whole"), ...)
import model_items
import soft_items


def item(id, display, source, kind, preset, real, kg, pieces=None, zone=None, select=None, weapon=None,
         mass_parts=None, **extra):
    e = dict(id=id, display=display, source=source, kind=kind, preset=preset, real=real, kg=float(kg),
             pieces=tuple(pieces) if pieces else None, zone=zone, select=list(select) if select else None,
             weapon=dict(weapon) if weapon else None, mass_parts=tuple(mass_parts) if mass_parts else None)
    if source.startswith("polyhaven:"):
        e["model"] = source.split(":", 1)[1]
    e.update(extra)
    return e


def ph(id, display, preset, real, kg, pieces, zone, model=None, **extra):
    model = model or id
    return item(id, display, "polyhaven:" + model, "breakable", preset, real, kg, pieces=pieces, zone=zone,
                model=model, **extra)


def modelled(name, **extra):
    s = model_items.spec_for(name)
    kw = dict(pieces=s["pieces"], zone=s.get("zone"))
    if s.get("strength"):
        kw["strength"] = s["strength"]   # a calibrated glue strength (the glass floor)
    if s.get("crack_arrest"):
        kw["crack_arrest"] = s["crack_arrest"]
    kw.update(extra)
    return item(name, s["display"], "modelled:" + name, s["kind"], s["preset"], s["real_material"], s["kg"], **kw)


def _weapon(id, display, preset, real, kg, group, kind, model=None, blade=None, mass_parts=None, **extra):
    model = model or id
    return item(id, display, "polyhaven:" + model, "weapon", preset, real, kg, zone="rack", model=model,
                weapon=dict(group=group, kind=kind, blade=blade, **extra.pop("weapon_extra", {})),
                mass_parts=mass_parts, **extra)


STEEL_HEAD_WOOD_HANDLE = (("Steel", "head"), ("Oak", "handle"))
_TV_SCREEN = lambda lo, hi, ilo, ihi: (hi[1] - lo[1]) < 0.08 and (hi[0] - lo[0]) > 0.3 and lo[1] < ilo[1] + 0.06  # noqa


def poly_haven_items():
    return [
        # kitchen
        ph("electric_stove", "Electric Stove", "Electronics", "Electronics", 35, (12, 20), "K",
           part_materials={"glass": "Glass"}),
        ph("vintage_electric_kettle", "Kettle", "Metal", "Steel", 1.2, (6, 10), "K", part_materials={"glass": "Glass"}),
        ph("pot_enamel_01", "Enamel Pot", "Metal", "Steel", 1.5, (6, 8), "K"),
        ph("wooden_cutting_board", "Cutting Board", "Wood_Light", "Oak", 1.0, (16, 24), "K"),
        ph("brass_pan_01", "Brass Pan", "Metal", "Brass", 1.2, (6, 8), "K", rotate=(90, 0, 0), anchor="hook"),
        ph("wine_bottle_a", "Wine Bottle", "Glass", "Glass", 0.5, (48, 72), "K", model="wine_bottles_01",
           select=["wine_bottles_01_alsace"], drop_materials=["wine_bottles_01_wine"], rolls=True),
        ph("wine_bottle_b", "Wine Bottle", "Glass", "Glass", 0.5, (48, 72), "R", model="wine_bottles_01",
           select=["wine_bottles_01_bordeaux"], drop_materials=["wine_bottles_01_wine"], rolls=True),
        ph("wine_bottle_c", "Wine Bottle", "Glass", "Glass", 0.5, (48, 72), "R", model="wine_bottles_01",
           select=["wine_bottles_01_burgundy"], drop_materials=["wine_bottles_01_wine"], rolls=True),
        # living room: the tea set
        ph("tea_set_01_teapot", "Teapot", "Ceramic", "Porcelain", 0.8, (30, 40), "L", model="tea_set_01",
           select=["tea_set_01_teapot_01", "tea_set_01_teapot_01_lid"]),
        ph("tea_set_01_teacup", "Teacup", "Ceramic", "Porcelain", 0.2, (30, 40), "L", model="tea_set_01",
           select=["tea_set_01_cup_small_01"]),
        ph("tea_set_01_saucer", "Saucer", "Ceramic", "Porcelain", 0.15, (30, 40), "L", model="tea_set_01",
           select=["tea_set_01_saucer_circular_04"]),
        ph("tea_set_01_sugar_bowl", "Sugar Bowl", "Ceramic", "Porcelain", 0.3, (30, 40), "L", model="tea_set_01",
           select=["tea_set_01_sugar_cup_01", "tea_set_01_sugar_cup_01_lid"]),
        # dining
        ph("wooden_table_02", "Dining Table", "Wood_Heavy", "Oak", 20, (16, 32), "D"),
        ph("dining_chair_02", "Dining Chair", "Wood_Heavy", "Oak", 5, (16, 32), "D"),
        ph("painted_wooden_chair_01", "Painted Chair", "Wood_Heavy", "Oak", 5, (16, 32), "D"),
        ph("modern_ceiling_lamp_01", "Ceiling Lamp", "Glass", "Glass", 1.5, (40, 56), "D", anchor="ceiling",
           part_materials={"modern_ceiling_lamp_01": "Steel"}),
        ph("antique_ceramic_vase_01", "Antique Vase", "Ceramic", "Porcelain", 2.0, (30, 48), "D"),
        ph("ceramic_vase_01", "Terracotta Vase", "Terracotta", "Terracotta", 1.5, (30, 48), "L", rolls=True),
        ph("ceramic_vase_02", "Round Vase", "Terracotta", "Terracotta", 1.2, (30, 48), "L", rolls=True),
        ph("ceramic_vase_03", "Tall Vase", "Terracotta", "Terracotta", 1.0, (30, 48), "D", rolls=True),
        # living room: electronics and tables
        ph("Television_01_CRT", "CRT TV", "Electronics", "Electronics", 9, (16, 24), "L", model="Television_01",
           glass_island=_TV_SCREEN),
        ph("television_02", "Old TV", "Electronics", "Electronics", 7, (16, 24), "L", phone_tex=1024, glass_island=_TV_SCREEN),
        ph("vintage_microwave", "Microwave", "Electronics", "Electronics", 12, (12, 20), "K", phone_tex=1024, scale_to=0.52,
           glass_island=_TV_SCREEN),
        ph("ceramic_vase_04", "Clay Vase", "Terracotta", "Terracotta", 1.4, (30, 48), "G", phone_tex=1024, rolls=True),
        ph("boombox", "Boombox", "Electronics", "Electronics", 3, (12, 16), "L", phone_tex=1024),
        ph("vintage_radio_transceiver", "Radio", "Electronics", "Electronics", 4, (12, 16), "L",
           select=["vintage_radio_transceiver", "vintage_radio_transceiver_dial"]),
        ph("classic_laptop", "Laptop", "Electronics", "Electronics", 2.2, (12, 20), "L", phone_tex=1024,
           part_materials={"classic_laptop_screen": "Glass"}),
        ph("coffee_table_round_01", "Low Table", "Wood_Heavy", "Oak", 12, (16, 24), "L"),
        # office
        ph("metal_office_desk", "Office Desk", "Metal", "Steel", 45, (6, 10), "O",
           drop=["metal_office_desk_tray_01", "metal_office_desk_tray_02"]),
        ph("vintage_stapler", "Stapler", "Metal", "Steel", 0.4, (4, 6), "O", drop=["vintage_stapler_staple_single"]),
        *[ph("stationery_supplies_" + n, d, p, r, kg, (6, 8), "O", model="stationery_supplies",
             select=["stationery_supplies_" + n], **{"phone_tex": 512, **x})
          for n, d, p, r, kg, x in (
              ("eraser", "Eraser", "Plastic", "HDPE", 0.01, {}),
              ("pen_blue", "Blue Pen", "Plastic", "ABS", 0.01, dict(rolls=True)),
              ("pen_fancy", "Fountain Pen", "Plastic", "ABS", 0.02, dict(rolls=True)),
              ("pen_red", "Red Pen", "Plastic", "ABS", 0.01, dict(rolls=True)),
              ("pencil_new_a", "Pencil", "Wood_Light", "Pine", 0.005, dict(rolls=True)),
              ("pencil_new_b", "Pencil (sharpened)", "Wood_Light", "Pine", 0.005, dict(rolls=True)),
              ("pencil_old", "Pencil Stub", "Wood_Light", "Pine", 0.004, dict(rolls=True)),
              ("pencil_used", "Used Pencil", "Wood_Light", "Pine", 0.004, dict(rolls=True)),
              ("pencilcup", "Pencil Cup", "Plastic", "ABS", 0.05, {}))],
        ph("desk_lamp_arm_01", "Desk Lamp", "Metal", "Steel", 1.5, (8, 12), "O",
           part_materials={"desk_lamp_arm_01_light": "Glass"},
           size=(0.202, 0.614, 0.893)),       # listed 0.617 x 0.408 x 0.879: the 0.408 matches no part of the model
        ph("WetFloorSign_01", "Wet Floor Sign", "Plastic", "HDPE", 0.9, (6, 8), "O"),
        # A quartz clock with a glass face: its face shatters and its casing glances off a blade (spec 6.5, electronics).
        ph("wall_clock", "Wall Clock", "Electronics", "ABS", 1.0, (24, 40), "O", anchor="wall",
           part_materials={"wall_clock_glass": "Glass"}),
        # party and gallery
        ph("round_wooden_table_01", "Round Table", "Wood_Heavy", "Oak", 18, (16, 24), "P",
           drop=["round_wooden_table_01_bolts"]),
        ph("marble_bust_01", "Marble Bust", "Stone", "Marble", 15, (24, 40), "G"),
        ph("concrete_cat_statue", "Cat Statue", "Stone", "Concrete", 8, (24, 32), "G"),
        ph("horse_statue_01", "Horse Statue", "Ceramic", "Porcelain", 1.5, (30, 40), "G"),
        ph("ornate_mirror_01", "Ornate Mirror", "Glass", "Glass", 4, (40, 60), "G", anchor="wall"),
        # rack area: food
        ph("food_apple_01", "Apple", "Food", "Fruit", 0.2, (8, 12), "R", interior="Apple", rolls=True),
        ph("food_pears_asian_01", "Pear", "Food", "Fruit", 0.25, (8, 12), "R", select=["food_pears_asian_01_c"],
           interior="Pear", rolls=True),
        ph("food_pomegranate_01", "Pomegranate", "Food", "Fruit", 0.3, (8, 12), "R", interior="Pomegranate",
           rolls=True),
        ph("bananas", "Banana", "Food", "Fruit", 0.12, (8, 12), "R", select=["bananas_a"], interior="Banana"),
        ph("carrot_cake", "Carrot Cake", "Food", "Cake", 1.5, (8, 12), "R", interior="CarrotCake"),
        ph("strawberry_chocolate_cake", "Chocolate Cake", "Food", "Cake", 1.8, (8, 12), "R",
           interior="ChocolateCake"),
        # rack area: containers
        ph("wooden_crate_01", "Pine Crate", "Wood_Light", "Pine", 4, (16, 24), "R", body_class="Stacked"),
        ph("cardboard_box_01", "Cardboard Box", "Cardboard", "Cardboard", 0.4, (6, 12), "R"),
        ph("plastic_bottle_gallon", "Plastic Bottle", "Plastic", "HDPE", 0.12, (6, 8), "R", rolls=True),
        ph("metal_trash_can", "Trash Can", "Metal", "Steel", 6, (6, 8), "R", rolls=True,
           select=["metal_trash_can", "metal_trash_can_handle_left", "metal_trash_can_handle_right"]),
        ph("metal_trash_can_rust", "Rusty Trash Can", "Metal", "Steel", 6, (6, 8), "R", model="metal_trash_can",
           rolls=True, select=["metal_trash_can_rust", "metal_trash_can_rust_handle_left",
                               "metal_trash_can_rust_handle_right"]),
    ]


def poly_haven_weapons():
    return [
        _weapon("baseball_bat", "Baseball Bat", "Wood_Heavy", "Oak", 0.9, "blunt", "blunt"),
        _weapon("crowbar_01", "Crowbar", "Metal", "Steel", 1.5, "blunt", "blunt, hooked end"),
        _weapon("sledgehammer_01", "Sledgehammer", "Metal", "Steel", 4.5, "blunt", "blunt, heavy",
                mass_parts=STEEL_HEAD_WOOD_HANDLE),
        _weapon("ornate_medieval_mace", "Mace", "Metal", "Steel", 1.8, "blunt", "blunt, spiked"),
        _weapon("ornate_war_hammer", "War Hammer", "Metal", "Steel", 2.0, "blunt", "blunt, heavy head"),
        _weapon("cross_pein_hammer", "Hammer", "Metal", "Steel", 0.7, "blunt", "blunt, small heavy head",
                mass_parts=STEEL_HEAD_WOOD_HANDLE),
        _weapon("pipe_wrench", "Pipe Wrench", "Metal", "CastIron", 1.8, "blunt", "blunt, toothed jaw"),
        _weapon("antique_katana_01", "Katana", "Metal", "Steel", 1.1, "blade", "blade", blade="long",
                mass_parts=STEEL_HEAD_WOOD_HANDLE),
        _weapon("wooden_handle_saber", "Saber", "Metal", "Steel", 0.9, "blade", "blade", blade="long",
                mass_parts=STEEL_HEAD_WOOD_HANDLE),
        _weapon("machete", "Machete", "Metal", "Steel", 0.6, "blade", "blade", blade="long",
                mass_parts=STEEL_HEAD_WOOD_HANDLE),
        _weapon("wooden_axe", "Axe", "Metal", "Steel", 1.6, "blade", "blade, heavy", blade="axe",
                mass_parts=STEEL_HEAD_WOOD_HANDLE),
        _weapon("stone_a", "Stone (small)", "Stone", "Sandstone", 0.3, "thrown", "thrown", model="rock_09",
                scale_to_mass=0.3),
        _weapon("stone_b", "Stone (moon rock)", "Stone", "Sandstone", 0.45, "thrown", "thrown", model="moon_rock_03",
                scale_to_mass=0.45),
        _weapon("stone_c", "Stone (large)", "Stone", "Sandstone", 0.6, "thrown", "thrown", model="rock_09",
                scale_to_mass=0.6),
        _weapon("baseball_01", "Baseball", "Rubber_Mat", "Baseball", 0.145, "thrown", "thrown, hard", rolls=True,
                drag_cd=0.35),
        _weapon("football", "Football", "Rubber_Mat", "Football", 0.43, "thrown", "thrown, soft and bouncy",
                select=["football_inflated"], rolls=True, drag_cd=0.25),
        _weapon("korean_fire_extinguisher_01", "Fire Extinguisher", "Metal", "Steel", 4.5, "spray", "spray, then throw",
                scale_to=0.50, drop_island=lambda lo, hi: lo[2] < 0.005 and (hi[0] - lo[0]) > 0.2,
                mass_from_catalogue=True, weapon_extra=dict(grip_at="top"),
                notes="scaled from 66 cm to the common 2 kg-powder size (~50 cm, 4.5 kg full)"),
    ]


def modelled_items():
    out = []
    for name, s in model_items.ITEMS.items():
        extra = {}
        if name == "iron_rod":
            extra = dict(weapon=dict(group="blunt", kind="blunt"), rolls=True)
        elif name == "frying_pan":
            extra = dict(weapon=dict(group="blunt", kind="blunt, wide flat face", orient=False))
        elif name == "chef_knife":
            extra = dict(weapon=dict(group="blade", kind="blade, short reach", blade="long"),
                         mass_parts=(("Steel", "head"), ("ABS", "handle")))
        elif name == "bowling_ball":
            extra = dict(weapon=dict(group="rolled", kind="rolled or thrown"), rolls=True, drag_cd=0.47)
        elif name in ("watermelon", "pumpkin"):
            extra = dict(chunk_from="surface", rolls=True)
        elif name == "cooler_bottle":
            extra = dict(pieces=(8, 8), crack_only=True, mass_from_catalogue=True, rolls=True)
        elif name == "coupe":
            extra = dict(body_class="Stacked")
        elif name in ("tumbler", "pint_glass"):
            extra = dict(rolls=True)
        elif name == "paper_sheet":
            extra = dict(flutters=True, drag_cd=1.2)
        elif name.startswith("suv_"):
            extra = dict(phone_tex=s.get("phone_tex", 512))
            if s.get("anchor"):
                extra.update(anchor=s["anchor"], anchor_at=tuple(s["anchor_at"]))
        elif name.startswith("glass_floor_"):
            extra = dict(phone_tex=512)   # plain glass and steel: 512 px is plenty, and the room's texture budget is full
        e = modelled(name, **extra)
        out.append(e)
    return out


def _soft(kind, fabric="", stuffing="none", kg_m2=0.0, surface_mesh=""):
    return dict(kind=kind, fabric=fabric, stuffing=stuffing, kgPerSquareMetre=kg_m2, surfaceMesh=surface_mesh)


def part2_items():
    """Part 2 (4.1): the bedroom and living-room furniture from Poly Haven, and soft_items.py's modelled items.
    A "soft" entry becomes the manifest's soft block (manifest.SOFT_FIELDS); build_all adds its size and hang point."""
    out = [
        ph("GothicBed_01", "Gothic Bed", "Wood_Heavy", "Oak", 60, (16, 32), "B"),
        # a 45 x 6 cm zero-thickness strip on the apron's face can't be closed: dropped (the apron is behind it)
        ph("ClassicNightstand_01", "Nightstand", "Wood_Heavy", "Oak", 12, (16, 24), "B",
           drop_island=lambda lo, hi: (hi[1] - lo[1]) < 0.001 and (hi[0] - lo[0]) > 0.4 and 0.12 < lo[2] and hi[2] < 0.2),
        # the frame breaks as glued oak; its seat cushions are their own item, the dented and slit surface (Task 4.3)
        ph("sofa_02", "Sofa", "Wood_Heavy", "Oak", 40, (16, 24), "L", select=["sofa_02_Base"]),
        item("sofa_02_seat", "Sofa Cushions", "polyhaven:sofa_02", "fixture", "Rubber_Mat", "Foam", 6, zone="L",
             model="sofa_02", select=["sofa_02_Seat"], soft=_soft("surface", "velvet", "cotton", 0.4, "sofa_02_seat")),
        ph("alarm_clock_01", "Alarm Clock", "Electronics", "ABS", 0.45, (12, 20), "B",
           part_materials={"alarm_clock_01_Glass": "Glass"},
           size=(0.067, 0.132, 0.174)),     # listed 0.168 x 0.174 x 0.228: the model is a 13 cm clock, 17 cm tall
        item("Ottoman_01", "Ottoman", "polyhaven:Ottoman_01", "fixture", "Rubber_Mat", "Foam", 9, zone="L",
             soft=_soft("surface", "leather", "cotton", 0.6, "Ottoman_01")),
        # the hanging lights are brass on Poly Haven (the spec's lantern was steel): Brass with glass parts
        ph("Lantern_01", "Lantern", "Metal", "Brass", 1.2, (12, 20), "H", part_materials={"Lantern_01_glass": "Glass"},
           soft=_soft("hang")),
        ph("Chandelier_02", "Chandelier", "Metal", "Brass", 6, (16, 24), "H",
           part_materials={"Chandelier_02_bulb": "Glass"}, soft=_soft("hang")),
    ]
    for name, s in soft_items.ITEMS.items():
        extra = {}
        if s.get("soft"):
            extra["soft"] = dict(s["soft"])
        if s["kind"] == "throwable":
            extra["body_class"] = "SmallDebris"
        out.append(modelled(name, **extra))
    return out


def all_items():
    return poly_haven_items() + poly_haven_weapons() + modelled_items() + part2_items()
