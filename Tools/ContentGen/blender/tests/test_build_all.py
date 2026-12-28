# Tests for the Task 5.4 pipeline: repair, contact bonds, shells, piece allocation, weapons, credits, and whole
# items built end to end from small synthetic glTF "downloads".
# Run: blender -b --factory-startup --python Tools/ContentGen/blender/tests/test_build_all.py [-- <name filter>]
import json
import math
import os
import shutil
import sys
import tempfile
import traceback

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
LIB = os.path.dirname(HERE)
sys.path.insert(0, LIB)
sys.dont_write_bytecode = True

import bpy  # noqa: E402
import bmesh  # noqa: E402
from mathutils import Vector  # noqa: E402

import breaklib as bl  # noqa: E402
import shapes as S  # noqa: E402

TMP = tempfile.mkdtemp(prefix="rr_build_all_")


def near(a, b, tol):
    return abs(a - b) <= tol


# ------------------------------------------------------------------------------------------------ helpers

def open_box(name, lo, hi):
    """A box with its top face missing (an open boundary loop of 4 edges)."""
    ob = S.box_lh(name, lo, hi)
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    top = max(bm.faces, key=lambda f: f.calc_center_median().z)
    bm.faces.remove(top)
    bm.to_mesh(ob.data)
    bm.free()
    return ob


def sheet(name, size, z):
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=size / 2)
    for v in bm.verts:
        v.co.z = z
    return S.obj_from_bm(name, bm, [])


def write_gltf(model_id, objects):
    """Saves objects as <TMP>/dl/models/<id>/<id>_2k.gltf, the layout fetch_polyhaven.py writes."""
    folder = os.path.join(TMP, "dl", "models", model_id)
    os.makedirs(folder, exist_ok=True)
    bl.select_only(*objects)
    bpy.ops.export_scene.gltf(filepath=os.path.join(folder, model_id + "_2k.gltf"), use_selection=True,
                              export_format="GLTF_SEPARATE", export_apply=True)
    return folder


def toy_table():
    bl.reset()
    M = S.Materials(None, os.path.join(TMP, "tex"))
    wood = M.make("toy_wood", (0.6, 0.4, 0.2))
    top = S.box_lh("toy_table", (-0.4, -0.25, 0.47), (0.4, 0.25, 0.5), wood)
    legs = [S.box_lh(f"leg{i}", (x - 0.02, y - 0.02, 0.0), (x + 0.02, y + 0.02, 0.47), wood)
            for i, (x, y) in enumerate(((-0.35, -0.2), (0.35, -0.2), (-0.35, 0.2), (0.35, 0.2)))]
    ob = S.join("toy_table", [top] + legs)
    write_gltf("toy_table", [ob])


def toy_hammer():
    bl.reset()
    M = S.Materials(None, os.path.join(TMP, "tex"))
    steel = M.make("toy_steel", (0.5, 0.5, 0.55), metallic=1.0)
    handle = S.cylinder("toy_hammer", 0.015, 0.33, (0, 0, 0), "Z", steel, segs=16)
    head = S.box_lh("head", (-0.07, -0.02, 0.29), (0.05, 0.02, 0.34), steel)   # along X, bulkier end at -X
    S.union(handle, head)
    write_gltf("toy_hammer", [handle])


def toy_set():
    bl.reset()
    a = S.box_lh("set_a", (-0.3, -0.05, 0), (-0.2, 0.05, 0.1))
    b = S.box_lh("set_b", (0.1, -0.04, 0), (0.18, 0.04, 0.3))
    write_gltf("toy_set", [a, b])


# ------------------------------------------------------------------------------------------------ tests

def b01_repair_fills_an_open_box():
    import repair
    bl.reset()
    ob = open_box("ob", (0, 0, 0), (0.1, 0.1, 0.1))
    assert bl.open_edges(ob) > 0
    rep = repair.make_closed(ob)
    assert bl.open_edges(ob) == 0, rep
    assert near(bl.volume(ob), 0.001, 0.00002), bl.volume(ob)
    assert rep["filled"] == 1 and rep["failed"] == 0, rep


def b02_repair_solidifies_a_sheet_and_keeps_solids():
    import repair
    bl.reset()
    cube = S.box_lh("cube", (0, 0, 0), (0.1, 0.1, 0.1))
    pane = sheet("pane", 0.2, 0.3)
    ob = S.join("ob", [cube, pane])
    rep = repair.make_closed(ob, sheet_thickness=0.003)
    assert bl.open_edges(ob) == 0, rep
    assert rep["solidified"] == 1, rep
    # cube 0.001 + pane 0.2 x 0.2 x 0.003 = 0.00012
    assert near(bl.volume(ob), 0.00112, 0.00003), bl.volume(ob)


def b03_contact_bonds_glue_stacked_parts():
    import bonds
    bl.reset()
    low = S.box_lh("low", (0, 0, 0), (0.1, 0.1, 0.05))
    high = S.box_lh("high", (0, 0, 0.0502), (0.1, 0.1, 0.1))
    out = bonds.find_contact_bonds([low, high], parts=[0, 1], tol=0.002)
    assert len(out) == 1, out
    b = out[0]
    assert {b["a"], b["b"]} == {0, 1}
    assert near(b["area"], 0.01, 0.0012), b["area"]
    assert near(b["centroid"][2], 0.0501, 0.002), b["centroid"]
    n = Vector(b["normal"])
    a_to_b = Vector((0, 0, 1)) if b["a"] == 0 else Vector((0, 0, -1))
    assert n.dot(a_to_b) > 0.95, (b["normal"], b["a"])
    assert b["between"] is True


def b04_contact_bonds_ignore_parts_apart_and_same_part():
    import bonds
    bl.reset()
    a = S.box_lh("a", (0, 0, 0), (0.1, 0.1, 0.05))
    b = S.box_lh("b", (0, 0, 0.1), (0.1, 0.1, 0.15))          # 5 cm apart
    c = S.box_lh("c", (0.1002, 0, 0), (0.2, 0.1, 0.05))       # touches a, same part as a
    assert bonds.find_contact_bonds([a, b, c], parts=[0, 1, 0], tol=0.002) == []


def b05_shells_split_an_l_shape():
    import shellgen
    bl.reset()
    ob = S.box_lh("L", (0, 0, 0), (0.5, 0.1, 0.1))
    S.union(ob, S.box_lh("up", (0, 0, 0.0999), (0.1, 0.1, 0.5)))
    shells = shellgen.decompose(ob, "L_Shell")
    assert 2 <= len(shells) <= 6, len(shells)
    total = sum(bl.volume(s) for s in shells)
    assert total <= 1.3 * bl.volume(ob), (total, bl.volume(ob))
    for s in shells:
        assert len(s.data.polygons) <= 255
    # every vertex of the L sits inside (or on) some shell
    import qa_model
    for s in shells:
        assert qa_model._convex(s), s.name
    lo, hi = bl.bounds(*shells)
    olo, ohi = bl.bounds(ob)
    assert (lo - olo).length < 0.003 and (hi - ohi).length < 0.003


def b06_shells_one_hull_for_a_convex_item():
    import shellgen
    bl.reset()
    ob = S.box_lh("cube", (0, 0, 0), (0.2, 0.2, 0.2))
    shells = shellgen.decompose(ob, "cube_Shell")
    assert len(shells) == 1 and shells[0].name == "cube_Shell", [s.name for s in shells]


def b07_allocation_spreads_pieces_by_volume():
    import build_all
    counts = build_all.allocate([0.6, 0.3, 0.1, 0.0001], (8, 12), seed=1)
    assert counts[3] == 0, counts                         # dust-sized part: attached, not its own chunk
    assert all(c >= 1 for c in counts[:3]), counts
    assert 8 <= sum(counts) <= 12, counts
    assert counts[0] >= counts[1] >= counts[2], counts
    glass = build_all.allocate([0.9, 0.002, 0.098], (12, 16), seed=1, keep=[False, True, False])
    assert glass[1] >= 1, glass                          # a part with its own material (screen glass) is never dust
    many = build_all.allocate([1.0] * 15, (6, 10), seed=1)
    assert sum(1 for c in many if c > 0) <= 10, many     # more parts than pieces: smallest merge into neighbours


def b08_weapon_blunt_orientation_grip_and_mass_parts():
    import weaponize
    bl.reset()
    handle = S.cylinder("hammer", 0.015, 0.33, (0, 0, 0), "Z", None, segs=16)
    S.union(handle, S.box_lh("head", (-0.07, -0.02, 0.29), (0.05, 0.02, 0.34)))
    w = weaponize.prepare(handle, blade=None, parts=(("Steel", "head"), ("Oak", "handle")))
    lo, hi = bl.bounds(handle)
    assert (hi.y - lo.y) > 0.1 and (hi.x - lo.x) < 0.05, "head turned to lie along Y"
    assert w["grip"][2] < 0.12, w["grip"]
    assert 0.28 <= w["sweet"][2] <= 0.35, w["sweet"]
    assert w["sweet"][1] < 0, "bulkier face toward -Y"
    names = [p.name for p in w["mass_parts"]]
    assert len(names) == 2, names
    head, hnd = w["mass_parts"]
    assert bl.centre(head).z > bl.centre(hnd).z
    assert all(bl.open_edges(p) == 0 for p in w["mass_parts"])
    assert w["edge"] is None


def b09_weapon_blade_edge_faces_minus_y():
    import weaponize
    bl.reset()
    handle = S.cylinder("knife", 0.012, 0.12, (0, 0, 0), "Z", None, segs=16)
    bm = bmesh.new()
    # blade in the X-Z plane: spine at -X (3 mm thick), edge at +X (0.4 mm), from z 0.12 to 0.32
    prof = [(-0.015, 0.12), (0.025, 0.12), (0.02, 0.30), (-0.015, 0.32)]
    face = bm.faces.new([bm.verts.new((x, 0, z)) for x, z in prof])
    ext = bmesh.ops.extrude_face_region(bm, geom=[face])
    top = {v for v in ext["geom"] if isinstance(v, bmesh.types.BMVert)}
    for v in bm.verts:
        t = 0.003 - 0.0026 * (v.co.x + 0.015) / 0.04
        v.co.y = t / 2 if v in top else -t / 2
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    blade = S.obj_from_bm("blade", bm, [])
    S.union(handle, blade)
    w = weaponize.prepare(handle, blade="long", parts=(("Steel", "head"), ("Oak", "handle")))
    e = w["edge"]
    assert e is not None
    assert e["from"][2] < e["to"][2], e
    assert e["from"][2] >= 0.11 and e["to"][2] >= 0.28, e
    lo, hi = bl.bounds(handle)
    assert e["from"][1] < lo.y + 0.004 and e["to"][1] < lo.y + 0.006, "edge is the -Y side"
    assert tuple(round(c, 3) for c in e["direction"]) == (0, -1, 0)


def b10_end_to_end_breakable_from_gltf():
    import build_all, catalogue, qa_model
    toy_table()
    entry = catalogue.item("toy_table", "Toy Table", "polyhaven:toy_table", "breakable", "Wood_Heavy", "Oak", 14,
                           pieces=(8, 12), zone="D")
    out = os.path.join(TMP, "out")
    rep = build_all.build_item(entry, os.path.join(TMP, "dl"), out, listed={"toy_table": [800, 500, 500]})
    assert rep["status"] == "pass", rep
    d = os.path.join(out, "PolyHaven", "toy_table")
    for f in ("toy_table.fbx", "toy_table_Fractured.fbx", "toy_table.break.json", "toy_table.model.json"):
        assert os.path.exists(os.path.join(d, f)), f
    assert qa_model.check(d) == [], qa_model.check(d)
    g = json.load(open(os.path.join(d, "toy_table.break.json")))
    m = json.load(open(os.path.join(d, "toy_table.model.json")))
    assert 8 <= len(g["pieces"]) <= 12, len(g["pieces"])
    assert len({p["chunk"] for p in g["pieces"]}) == 5, "top and four legs are the chunks"
    assert any(b["between"] for b in g["bonds"]), "legs glued to the top"
    assert m["realMaterial"] == "Oak" and m["material"] == "Wood_Heavy" and m["kind"] == "breakable"
    assert m["massRange"][0] <= m["massKg"] <= m["massRange"][1]
    assert m["source"] == "polyhaven:toy_table" and m["licence"] == "CC0"
    assert abs(m["boundsMax"]["y"] - 0.5) < 0.01, "pivot at the bottom (Unity y up)"


def b11_end_to_end_weapon_from_gltf():
    import build_all, catalogue, qa_model
    toy_hammer()
    entry = catalogue.item("toy_hammer", "Toy Hammer", "polyhaven:toy_hammer", "weapon", "Metal", "Steel", 0.7,
                           weapon=dict(group="blunt", kind="blunt, small heavy head"),
                           mass_parts=(("Steel", "head"), ("Oak", "handle")))
    out = os.path.join(TMP, "out")
    rep = build_all.build_item(entry, os.path.join(TMP, "dl"), out, listed={})
    assert rep["status"] == "pass", rep
    d = os.path.join(out, "PolyHaven", "toy_hammer")
    assert qa_model.check(d) == [], qa_model.check(d)
    m = json.load(open(os.path.join(d, "toy_hammer.model.json")))
    w = m["weapon"]
    assert w["group"] == "blunt" and w["edgeFrom"] is None
    assert w["grip"]["y"] < w["sweetSpot"]["y"], "grip below the head (Unity y up)"
    assert [p["material"] for p in m["massParts"]] == ["Steel", "Oak"]
    thumb = os.path.join(d, w["thumbnail"])
    img = bpy.data.images.load(thumb)
    assert tuple(img.size) == (256, 256), tuple(img.size)


def b12_set_split_keeps_only_the_selected_object():
    import build_all, catalogue
    toy_set()
    entry = catalogue.item("toy_b", "Toy B", "polyhaven:toy_set", "breakable", "Glass", "Glass", 0.4, pieces=(6, 8),
                           select=["set_b"])
    out = os.path.join(TMP, "out")
    rep = build_all.build_item(entry, os.path.join(TMP, "dl"), out, listed={})
    assert rep["status"] == "pass", rep
    m = json.load(open(os.path.join(out, "PolyHaven", "toy_b", "toy_b.model.json")))
    assert abs((m["boundsMax"]["y"] - m["boundsMin"]["y"]) - 0.3) < 0.003, m["boundsMax"]
    assert abs(m["boundsMax"]["x"] + m["boundsMin"]["x"]) < 0.002, "centred"


def b13_a_failing_item_is_dropped_with_its_reason():
    import build_all, catalogue
    toy_set()
    entry = catalogue.item("toy_bad", "Toy Bad", "polyhaven:toy_set", "breakable", "Glass", "Glass", 0.4,
                           pieces=(6, 8), select=["set_a"])
    out = os.path.join(TMP, "out")
    rep = build_all.build_item(entry, os.path.join(TMP, "dl"), out, listed={"toy_set": [999, 999, 999]},
                               expect_size_override=(1.0, 1.0, 1.0))
    assert rep["status"] == "dropped", rep
    assert any("size" in p for p in rep["problems"]), rep["problems"]
    assert not os.path.exists(os.path.join(out, "PolyHaven", "toy_bad")), "a dropped item leaves no files"


def b14_credits_list_poly_haven_and_modelled_items():
    import build_all
    ph = [{"id": "toy_table", "name": "Toy Table", "authors": ["A"], "licence": "CC0", "url": "u"},
          {"id": "unused", "name": "Unused", "authors": ["B"], "licence": "CC0", "url": "v"}]
    reports = [{"id": "toy_table", "status": "pass", "source": "polyhaven:toy_table"},
               {"id": "bowl", "status": "pass", "source": "modelled:bowl", "textures": ["oak_veneer_01"]},
               {"id": "gone", "status": "dropped", "source": "modelled:gone"}]
    c = build_all.merge_credits(ph, reports)
    ids = [e["id"] for e in c["polyhaven"]]
    assert ids == ["toy_table"], ids
    mod = c["modelled"]
    assert [e["id"] for e in mod] == ["bowl"], mod
    assert "made for the kit, using CC0 Poly Haven textures" in mod[0]["note"]


def b15_rind_first_chunk_seeds_lie_on_the_surface():
    import fracture2
    from mathutils.bvhtree import BVHTree
    bl.reset()
    ob = S.sphere("melon", 0, (0, 0, 0.1), None, segs=24, rings=12, semi=(0.15, 0.1, 0.1))
    res = fracture2.fracture(ob, "Test", (12, 14), chunks_range=(4, 5), per_chunk=(2, 4), chunk_from="surface")
    bvh = BVHTree.FromObject(ob, bpy.context.evaluated_depsgraph_get())
    for p, _ in res:
        seed = Vector(p["rr_chunk_seed"])
        assert bvh.find_nearest(seed)[3] < 0.001, seed


def b16_catalogue_covers_appendix_a_with_known_presets():
    import catalogue, manifest
    presets = {"Glass", "Ceramic", "Porcelain_Heavy", "Wood_Light", "Wood_Heavy", "Electronics", "Terracotta",
               "Laminated_Glass", "Metal", "Rubber_Mat", "Steel",                       # DefaultContent today
               "Stone", "Food", "Plastic", "Cardboard", "Polycarbonate"}                # added by Task 6.2
    items = catalogue.all_items()
    ids = [e["id"] for e in items]
    assert len(ids) == len(set(ids)), "ids are unique"
    for e in items:
        assert e["preset"] in presets, (e["id"], e["preset"])
        assert e["real"] in manifest.REAL_MATERIALS, (e["id"], e["real"])
        assert e["kind"] in manifest.KINDS, (e["id"], e["kind"])
        if e["kind"] == "breakable":
            assert e["pieces"] and e["pieces"][0] <= e["pieces"][1], e["id"]
    appendix = ["dinner_plate", "dinner_plate_rim", "side_plate", "bowl", "tumbler", "wine_glass", "pint_glass",
                "coffee_mug", "coupe", "dishwasher", "electric_stove", "vintage_electric_kettle", "pot_enamel_01",
                "wooden_cutting_board", "brass_pan_01", "tea_set_01_teapot", "tea_set_01_teacup", "tea_set_01_saucer",
                "tea_set_01_sugar_bowl", "wine_bottle_a", "wine_bottle_b", "wine_bottle_c", "kitchen_counter",
                "kitchen_shelves", "hook_rail", "wooden_table_02", "dining_chair_02", "painted_wooden_chair_01",
                "modern_ceiling_lamp_01", "antique_ceramic_vase_01", "ceramic_vase_01", "ceramic_vase_02",
                "ceramic_vase_03", "Television_01_CRT", "boombox", "vintage_radio_transceiver", "classic_laptop",
                "coffee_table_round_01", "aquarium", "aquarium_stand", "aquarium_castle", "aquarium_plant",
                "metal_office_desk", "monitor", "keyboard", "mouse", "phone", "phone_base", "vintage_stapler",
                "desk_lamp_arm_01", "printer", "printer_stand", "paper_sheet", "water_cooler", "cooler_bottle",
                "WetFloorSign_01", "wall_clock", "round_wooden_table_01", "marble_bust_01", "concrete_cat_statue",
                "horse_statue_01", "ornate_mirror_01", "plinth", "weapon_rack", "fruit_table", "food_apple_01",
                "food_pears_asian_01", "food_pomegranate_01", "bananas", "carrot_cake", "strawberry_chocolate_cake",
                "watermelon", "pumpkin", "wooden_crate_01", "cardboard_box_01", "plastic_bottle_gallon",
                "metal_trash_can", "metal_trash_can_rust"]
    missing = [a for a in appendix if a not in ids]
    assert not missing, missing
    assert sum(1 for i in ids if i.startswith("stationery_supplies_")) == 9
    weapons = [e for e in items if e["kind"] == "weapon"]
    groups = {e["weapon"]["group"] for e in weapons}
    assert groups == {"blunt", "blade", "thrown", "rolled", "spray"}, groups
    # 18 arsenal slots: 14 melee + stones (3 variants) + balls (2) + bowling ball + extinguisher
    assert len([e for e in weapons if e["weapon"]["group"] in ("blunt", "blade")]) == 14
    assert len(weapons) == 14 + 3 + 2 + 1 + 1, len(weapons)


def b17_repair_solidifies_a_curved_label_instead_of_filling_it():
    import repair
    bl.reset()
    fx = json.load(open(os.path.join(HERE, "fixtures", "wine_label.json")))   # one open boundary loop of 36 edges
    bm = bmesh.new()
    vs = [bm.verts.new(v) for v in fx["v"]]
    for f in fx["f"]:
        bm.faces.new([vs[i] for i in f])
    label = S.obj_from_bm("label", bm, [])
    area = sum(p.area for p in label.data.polygons)
    rep = repair.make_closed(label)
    ob = rep["object"]
    assert rep["solidified"] == 1 and rep["filled"] == 0, rep
    assert bl.open_edges(ob) == 0
    assert bl.volume(ob) < area * 0.0025, (bl.volume(ob), area)   # a 2 mm skin, not a filled D-shaped solid


def b18_hulls_survive_repeated_and_interior_points():
    import breaklib
    bl.reset()
    rng = np.random.default_rng(3)
    cube = np.array([[x, y, z] for x in (0, 0.1) for y in (0, 0.1) for z in (0, 0.1)], dtype=float)
    pts = np.vstack([cube, cube, rng.random((40, 3)) * 0.1])     # every corner twice, plus interior points
    sh = S.hull_shell("dup_hull", pts)
    assert bl.open_edges(sh) == 0 and abs(bl.volume(sh) - 0.001) < 1e-6, bl.volume(sh)
    ob = breaklib.hull_object([tuple(p) for p in pts], None)
    assert bl.open_edges(ob) == 0 and abs(bl.volume(ob) - 0.001) < 1e-6, bl.volume(ob)


def b19_blunt_weapon_without_mass_parts():
    import weaponize
    bl.reset()
    handle = S.cylinder("bat", 0.015, 0.33, (0, 0, 0), "Z", None, segs=16)
    S.union(handle, S.box_lh("head", (-0.07, -0.02, 0.29), (0.05, 0.02, 0.34)))
    w = weaponize.prepare(handle, blade=None, parts=None)
    assert w["mass_parts"] == [], w["mass_parts"]
    assert 0.28 <= w["sweet"][2] <= 0.35, w["sweet"]


def b20_contact_sheet_tiles_are_private_to_each_sheet():
    import qa_model
    a = qa_model.tile_path("/x/rows/bowl.png")
    b = qa_model.tile_path("/x/rows/vase.png")
    assert a != b and os.path.dirname(a) == "/x/rows", (a, b)


def b21_cells_keep_their_volume_when_a_scan_has_overlapping_shells():
    import bonds
    import fracture2
    bl.reset()
    a = S.box_lh("a", (0, 0, 0), (0.2, 0.2, 0.1))
    b = S.cylinder("b", 0.03, 0.08, (0.11, 0.1, 0.06), "Z", None, segs=12)      # pokes through a's top face
    c = S.cylinder("c", 0.025, 0.08, (0.15, 0.11, 0.06), "Z", None, segs=10)
    ob = bl.join([a, b, c], "cake")                                             # one object, three shells that overlap
    whole = bonds.volume_centroid(ob)[0]
    rng = np.random.default_rng(3)
    seeds = bl.spaced(bl.volume_samples(ob, 600, rng), 8, rng, (1, 1, 1))
    got = fracture2.cut_cells(ob, seeds, "Chocolate")
    assert all(bl.open_edges(p) == 0 for p, _ in got)
    assert {k for _, k in got} == set(range(8)), sorted({k for _, k in got})     # no cell comes back empty
    for p, _ in got:                    # whichever boolean mode cut it, its cut faces show the inside material
        inner = {k for k, m in enumerate(p.data.materials) if bl.is_interior(m)}
        assert any(f.material_index in inner for f in p.data.polygons), p.name
    total = sum(bonds.volume_centroid(p)[0] for p, _ in got)
    # the shells overlap by ~4.4% of the summed volume: a cut counts that once, the sum of the shells twice
    assert 0.94 * whole <= total <= 1.0 * whole, (total / whole)


def b22_grain_cuts_lose_under_two_percent_of_a_slim_rod():
    import bonds
    import fracture2
    bl.reset()
    rod = S.cylinder("pencil", 0.0035, 0.17, (0, 0, 0), "Z", None, segs=6)      # a hexagonal pencil, grain along Z
    whole = bonds.volume_centroid(rod)[0]
    got = fracture2.fracture(rod, "Pine", (8, 8), grain_axis="Z", seed=1)
    total = sum(bonds.volume_centroid(p)[0] for p, _ in got)
    assert abs(total - whole) <= 0.02 * whole, (total / whole)


def b23_a_catalogue_size_overrides_a_wrong_listing():
    import build_all
    bl.reset()
    lamp = S.box_lh("lamp", (0, 0, 0), (0.202, 0.614, 0.893))
    listed = {"desk_lamp_arm_01": (617.3, 408.0, 879.0)}                      # Poly Haven's width is off
    entry = {"id": "desk_lamp_arm_01", "model": "desk_lamp_arm_01", "size": (0.202, 0.614, 0.893)}
    rep = {"problems": [], "notes": []}
    build_all._size_check(entry, [lamp], listed, None, rep)
    assert rep["problems"] == [], rep["problems"]
    entry["size"] = (0.30, 0.614, 0.893)
    build_all._size_check(entry, [lamp], listed, None, rep)
    assert len(rep["problems"]) == 1, rep["problems"]


def b24_a_cut_far_from_its_cells_expected_volume_is_not_kept():
    import fracture2
    pick = fracture2.choose_cut
    assert pick([(True, 7.5), (True, 1.7), (False, 0.0)], (1.6, 0.15)) == 1      # bloated closed cut rejected
    assert pick([(True, 1.62), (True, 1.60)], (1.6, 0.15)) == 0                   # first in band wins
    assert pick([(False, 0.0), (True, 0.2), (True, 2.6)], (1.6, 0.15)) == 1      # short beats swollen: the part's
    assert pick([(True, 7.5), (True, 2.6)], (1.6, 0.15)) is None                   # shortfall triggers the proxy
    assert pick([(False, 0.0), (False, 0.0)], (1.6, 0.15)) is None
    assert pick([(True, 9.0)], None) == 0                                          # nothing expected: first closed


def b25_union_volume_counts_overlapping_shells_once():
    import qa_model
    bl.reset()
    a = S.box_lh("a", (0, 0, 0), (0.2, 0.2, 0.1))
    b = S.box_lh("b", (0.05, 0.05, 0.05), (0.1, 0.1, 0.15))        # half inside a: 125 cm3 of overlap
    ob = bl.join([a, b], "two")
    u = qa_model.union_volume([ob])
    assert abs(u - 0.004125) <= 0.005 * 0.004125, u * 1e6          # 4000 + 250 - 125 cm3
    bl.reset()
    c = S.cylinder("c", 0.03, 0.1, (0, 0, 0), "Z", None, segs=24)
    assert abs(qa_model.union_volume([c]) - bl.volume(c)) <= 0.005 * bl.volume(c)


def b26_piece_volume_band_allows_gaps_and_overlaps():
    import qa_model
    ok = qa_model.pieces_volume_ok
    assert ok(total=0.98, signed=1.0, union=1.0, gap=0.0)
    assert not ok(total=0.97, signed=1.0, union=1.0, gap=0.0)          # a lost chunk
    assert ok(total=0.965, signed=1.0, union=1.0, gap=0.02)            # thin item: 2% of it is the designed gaps
    assert ok(total=0.85, signed=1.0, union=0.86, gap=0.0)             # overlapping shells counted once
    assert not ok(total=1.05, signed=1.0, union=0.9, gap=0.0)          # more than every shell holds: duplicated
    assert ok(total=0.98, signed=1.0, union=1.035, gap=0.0)            # inside-out shells: union above the signed sum


def b27_repair_treats_a_doubled_face_pillow_as_a_sheet():
    import repair
    bl.reset()
    box = S.box_lh("part", (0, 0, 0), (0.1, 0.1, 0.1))
    me = bpy.data.meshes.new("pillow")
    tri = [(0.3, 0, 0), (0.32, 0, 0), (0.3, 0.02, 0)]
    me.from_pydata(tri, [], [(0, 1, 2), (2, 1, 0)])                 # one triangle stored twice, opposite windings
    pil = bpy.data.objects.new("pillow", me)
    bpy.context.scene.collection.objects.link(pil)
    ob = bl.join([box, pil], "part")
    assert bl.open_edges(ob) == 0                                    # Blender calls it closed; FBX import will not
    repair.make_closed(ob)
    assert bl.open_edges(ob) == 0
    sets = [frozenset(p.vertices) for p in ob.data.polygons]
    assert len(sets) == len(set(sets)), "no two faces on the same corners"
    for isl in bl.islands(bl.dup(ob)):
        assert bl.volume(isl) > 1e-12, "no zero-volume island"


def b28_a_part_every_boolean_mode_fails_on_is_cut_from_a_voxel_proxy():
    import bonds
    import build_all
    bl.reset()
    fx = json.load(open(os.path.join(HERE, "fixtures", "stapler_top.json")))   # CC0 vintage_stapler's lever
    me = bpy.data.meshes.new("stapler_top")
    me.from_pydata([tuple(v) for v in fx["verts"]], [], fx["faces"])
    ob = bpy.data.objects.new("stapler_top", me)
    bpy.context.scene.collection.objects.link(ob)
    whole = bonds.volume_centroid(ob)[0]
    rep = {"notes": []}
    got = build_all.cut_part(ob, [tuple(s) for s in fx["seeds"]], "ABS", (1, 1, 1), rep)
    assert all(bl.open_edges(p) == 0 for p, _ in got)
    total = sum(bonds.volume_centroid(p)[0] for p, _ in got)
    assert total >= 0.95 * whole, (total / whole)
    assert any("voxel proxy" in n for n in rep["notes"]), rep["notes"]


def b29_fast_solver_cuts_still_get_the_inside_material():
    import fracture2
    bl.reset()
    M = S.Materials(None, os.path.join(TMP, "tex"))
    box = S.box_lh("block", (0, 0, 0), (0.1, 0.1, 0.1), M.make("outside", (0.2, 0.3, 0.9)))
    seeds = [(0.02, 0.05, 0.05), (0.08, 0.05, 0.05)]
    saved = fracture2.CUT_MODES
    fracture2.CUT_MODES = (("FAST", False),)
    try:
        got = fracture2.cut_cells(box, seeds, "Plastic")
    finally:
        fracture2.CUT_MODES = saved
    assert len(got) == 2
    for p, _ in got:
        inner = {k for k, m in enumerate(p.data.materials) if bl.is_interior(m)}
        cut = [f for f in p.data.polygons if f.material_index in inner]
        assert cut and all(abs(abs(f.normal.x) - 1) < 1e-4 for f in cut), p.name     # exactly the x = 0.05 face
        assert sum(f.area for f in cut) > 0.0099, sum(f.area for f in cut)


def b30_interior_moved_to_the_last_slot_keeps_its_faces():
    import build_all
    bl.reset()
    inner = bpy.data.materials.new("Interior_Electronics")
    skin = bpy.data.materials.new("Plastic_Black")
    ob = S.box_lh("piece", (0, 0, 0), (0.1, 0.1, 0.1))
    ob.data.materials.clear()
    ob.data.materials.append(inner)
    ob.data.materials.append(skin)
    for k, f in enumerate(ob.data.polygons):
        f.material_index = 0 if k < 2 else 1                  # two cut faces, four skin faces
    build_all._interior_last(ob, inner)
    assert [m.name for m in ob.data.materials] == ["Plastic_Black", "Interior_Electronics"]
    got = [ob.data.materials[f.material_index].name for f in ob.data.polygons]
    assert got == ["Interior_Electronics"] * 2 + ["Plastic_Black"] * 4, got


def b31_dropping_an_unused_slot_keeps_every_face_on_its_material():
    bl.reset()
    ob = S.box_lh("piece", (0, 0, 0), (0.1, 0.1, 0.1))
    ob.data.materials.clear()
    for n in ("Unused", "Skin", "Interior_Wood"):
        ob.data.materials.append(bpy.data.materials.new(n))
    for k, f in enumerate(ob.data.polygons):
        f.material_index = 2 if k < 2 else 1
    bl.clean_materials([ob])
    assert [m.name for m in ob.data.materials] == ["Skin", "Interior_Wood"]
    got = [ob.data.materials[f.material_index].name for f in ob.data.polygons]
    assert got == ["Interior_Wood"] * 2 + ["Skin"] * 4, got


def b32_a_shortfall_qa_would_reject_triggers_the_proxy_recut():
    import bonds
    import build_all
    import fracture2
    bl.reset()
    ob = S.box_lh("slab", (0, 0, 0), (0.3, 0.1, 0.1))
    many = [((i + 0.5) * 0.01, 0.05, 0.05) for i in range(30)]        # 29 cuts: the 0.2 mm gaps are 1.9% of it
    rep = {"notes": []}
    got = build_all._with_proxy(ob, lambda o: fracture2.cut_cells(o, many, "Wood"), rep)
    assert not rep["notes"], rep["notes"]                              # designed gaps are no reason to re-cut
    for q, _ in got:
        bl.remove(q)
    few = [(x, 0.05, 0.05) for x in (0.004, 0.014, 0.05, 0.11, 0.17, 0.23, 0.29)]   # cell 0 is 3% of the slab

    def cut(o):
        got = fracture2.cut_cells(o, few, "Wood")
        if o.name == "slab":                                             # the boolean path loses cell 0
            lost = next(g for g in got if g[1] == 0)
            got.remove(lost)
            bl.remove(lost[0])
        return got
    got = build_all._with_proxy(ob, cut, rep)
    assert any("voxel proxy" in n for n in rep["notes"]), rep["notes"]
    total = sum(bonds.volume_centroid(q)[0] for q, _ in got)
    assert total >= 0.97 * 0.003, total

def b33_shell_volume_ignores_inside_out_shells():
    import bonds
    import qa_model
    bl.reset()
    a = S.box_lh("a", (0, 0, 0), (0.1, 0.1, 0.1))
    b = S.box_lh("b", (0.2, 0, 0), (0.3, 0.1, 0.1))
    b.data.flip_normals()                                            # a scanned shell that is inside out
    ob = bl.join([a, b], "two")
    assert bonds.volume_centroid(ob)[0] < 1e-9                       # signed volumes cancel
    assert abs(qa_model.shell_volume([ob]) - 0.002) < 1e-9, qa_model.shell_volume([ob])


def b34_repair_turns_inside_out_shells_outward():
    import bonds
    import repair
    bl.reset()
    a = S.box_lh("a", (0, 0, 0), (0.1, 0.1, 0.1))
    b = S.box_lh("b", (0.2, 0, 0), (0.3, 0.1, 0.1))
    b.data.flip_normals()                                            # a chair leg scanned inside out
    ob = bl.join([a, b], "chair")
    repair.make_closed(ob)
    assert abs(bonds.volume_centroid(ob)[0] - 0.002) < 1e-9, bonds.volume_centroid(ob)[0]


def b35_a_single_chunk_item_still_breaks_into_its_pieces():
    import fracture2
    bl.reset()
    mouse = S.box_lh("mouse", (0, 0, 0), (0.06, 0.11, 0.034))
    got = fracture2.fracture(mouse, "Plastic", (6, 6), seed=2)        # 6 pieces make one chunk
    assert len(got) == 6, len(got)
    assert {c for _, c in got} == {0}


def b36_a_partial_rebuild_still_reports_on_every_item():
    import build_all, catalogue
    seen = []
    real = build_all.finish_all
    build_all.finish_all = lambda entries, *a: seen.append(len(entries)) or []
    try:
        build_all.run_all(os.path.join(TMP, "dl"), os.path.join(TMP, "out36"), os.path.join(TMP, "qa36"),
                          only={"no_such_item"})
    finally:
        build_all.finish_all = real
    assert seen == [len(catalogue.all_items())], seen


BED_PANEL_VERTS = [(-0.6056206, 1.0134938, 0.2416261),
             (0.6093179, 1.0134939, 0.3976839),
             (-0.6056222, 1.0134941, 0.9184926),
             (0.6891080, 1.0134938, 0.2416259),
             (-0.6056213, 1.0067474, 0.2416265),
             (0.6891634, 1.0067474, 0.2416263),
             (0.6891633, 1.0067474, 0.0829270),
             (-0.6056214, 1.0067474, 0.0829272),
             (0.6892359, 1.0134941, 0.9184924),
             (0.6398621, 1.0134939, 0.3362761)]
BED_PANEL_FACES = [[2, 1, 0], [3, 0, 1], [4, 0, 3], [4, 3, 5], [4, 5, 6], [4, 6, 7], [9, 8, 3], [3, 1, 9], [1, 8, 9], [8, 1, 2]]


def b37_repair_never_grows_a_part_past_its_own_size():
    # GothicBed_01: a folded panel with a sliver face; solidifying it pushed corners out 3 km, and that slab then
    # took every cut and sent the voxel proxy out of memory
    import repair
    bl.reset()
    me = bpy.data.meshes.new("panel")
    me.from_pydata(BED_PANEL_VERTS, [], BED_PANEL_FACES)
    ob = bpy.data.objects.new("panel", me)
    bpy.context.scene.collection.objects.link(ob)
    before = max(bl.size(ob))
    repair.make_closed(ob)
    after = max(bl.size(ob))
    assert after <= before + 0.02, (before, after)


def b38_a_part_neither_cut_keeps_stays_whole():
    # GothicBed_01's slat base: booleans kept 58%, the voxel proxy (slats thinner than a voxel) 1%
    import bonds
    import build_all
    import fracture2
    bl.reset()
    slab = S.box_lh("slab", (0, 0, 0), (0.6, 0.2, 0.1))
    real = fracture2.cut_cells

    def lossy(ob, seeds, *a):
        got = real(ob, seeds, *a)
        lost = max(got, key=lambda g: bonds.volume_centroid(g[0])[0])
        got.remove(lost)
        bl.remove(lost[0])
        return got
    fracture2.cut_cells = lossy
    rep = {"notes": []}
    try:
        got = build_all.cut_part(slab, [(0.1, 0.1, 0.05), (0.3, 0.1, 0.05), (0.5, 0.1, 0.05)], "Wood", (1, 1, 1), rep)
    finally:
        fracture2.cut_cells = real
    assert len(got) == 1, len(got)
    assert abs(bonds.volume_centroid(got[0][0])[0] - 0.012) < 1e-6
    assert any("kept whole" in n for n in rep["notes"]), rep["notes"]


def b39_a_machine_says_how_its_parts_move_and_turn():
    """Gears roll, sheets flutter, meshing teeth are not glued, and a wheel names the one before it that drives it."""
    import build_all
    import manifest
    bl.reset()
    cube = S.box_lh("p", (0, 0, 0), (0.1, 0.1, 0.1))
    rec = lambda **moves: manifest._moves(0, moves)
    assert rec() == {} and rec(rollRadius=0.03) == {"rollRadius": 0.03}          # an ordinary piece gets no field at all
    sheet_ = rec(dragCd=1.2, dragArea=0.01, sheetNormal=(0, -1, 0), sheetChord=(0, 0, 0.2))
    assert near(sheet_["sheetNormal"]["z"], 1, 1e-6) and near(sheet_["sheetChord"]["y"], 0.2, 1e-6), sheet_  # Unity's axes
    wheel = dict(part="x_g", piece=0, centre=dict(x=0, y=0, z=0), axis=dict(x=0, y=0, z=1), teeth=16, drivenBy=-1, sameShaft=False, onFloor=False)
    swing = dict(part="x_leg", pieces=[2], centre=dict(x=0, y=0, z=0), axis=dict(x=1, y=0, z=0), drivenBy=1, carriedBy=-1, angles=[0.0, 5.0])
    machine = dict(joltSpin=400.0, slowing=100.0, roadWheelRadius=0.0, walkSpeed=0.3, wheels=[wheel, dict(wheel, piece=1, drivenBy=0)],
                   swings=[swing, dict(swing, carriedBy=0)])
    manifest._check_machine(machine, "breakable")
    bad = [lambda: rec(spin=1), lambda: rec(rollRadius=-1), lambda: rec(sheetNormal=(0, 1, 0)),
           lambda: rec(dragCd=1, dragArea=0.01, sheetNormal=(0, 1, 0), sheetChord=(0, 0.2, 0)),
           lambda: manifest._check_machine(machine, "fixture"),
           lambda: manifest._check_machine(dict(machine, swings=[dict(swing, drivenBy=2)]), "breakable"),
           lambda: manifest._check_machine(dict(machine, swings=[dict(swing, carriedBy=0)]), "breakable"),
           lambda: manifest._check_machine(dict(machine, slowing=-1), "breakable"),
           lambda: manifest._check_machine(dict(machine, wheels=[wheel, dict(wheel, drivenBy=1)]), "breakable"),
           lambda: manifest._check_machine(dict(machine, wheels=[wheel, dict(wheel, drivenBy=0, teeth=0)]), "breakable")]
    for k, f in enumerate(bad):
        try:
            f()
        except ValueError:
            continue
        raise AssertionError(f"case {k} should be refused")
    part = lambda name, **w: build_all.Part(name, cube, wheel=w or None)
    a, b, c = part("a", driven_by=None), part("b", driven_by="a", same_shaft=False), part("c", driven_by="b", same_shaft=True)
    assert build_all._only_meshing(a, b) and not build_all._only_meshing(b, c), "a shaft joins its wheels, teeth do not"
    assert not build_all._only_meshing(a, part("board"))


TESTS = [b01_repair_fills_an_open_box, b02_repair_solidifies_a_sheet_and_keeps_solids,
         b03_contact_bonds_glue_stacked_parts, b04_contact_bonds_ignore_parts_apart_and_same_part,
         b05_shells_split_an_l_shape, b06_shells_one_hull_for_a_convex_item, b07_allocation_spreads_pieces_by_volume,
         b08_weapon_blunt_orientation_grip_and_mass_parts, b09_weapon_blade_edge_faces_minus_y,
         b10_end_to_end_breakable_from_gltf, b11_end_to_end_weapon_from_gltf,
         b12_set_split_keeps_only_the_selected_object, b13_a_failing_item_is_dropped_with_its_reason,
         b14_credits_list_poly_haven_and_modelled_items, b15_rind_first_chunk_seeds_lie_on_the_surface,
         b16_catalogue_covers_appendix_a_with_known_presets,
         b17_repair_solidifies_a_curved_label_instead_of_filling_it,
         b18_hulls_survive_repeated_and_interior_points, b19_blunt_weapon_without_mass_parts,
         b20_contact_sheet_tiles_are_private_to_each_sheet,
         b21_cells_keep_their_volume_when_a_scan_has_overlapping_shells,
         b22_grain_cuts_lose_under_two_percent_of_a_slim_rod,
         b23_a_catalogue_size_overrides_a_wrong_listing,
         b24_a_cut_far_from_its_cells_expected_volume_is_not_kept,
         b25_union_volume_counts_overlapping_shells_once, b26_piece_volume_band_allows_gaps_and_overlaps,
         b27_repair_treats_a_doubled_face_pillow_as_a_sheet,
         b28_a_part_every_boolean_mode_fails_on_is_cut_from_a_voxel_proxy,
         b29_fast_solver_cuts_still_get_the_inside_material,
         b30_interior_moved_to_the_last_slot_keeps_its_faces,
         b31_dropping_an_unused_slot_keeps_every_face_on_its_material,
         b32_a_shortfall_qa_would_reject_triggers_the_proxy_recut,
         b33_shell_volume_ignores_inside_out_shells,
         b34_repair_turns_inside_out_shells_outward,
         b35_a_single_chunk_item_still_breaks_into_its_pieces,
         b36_a_partial_rebuild_still_reports_on_every_item,
         b37_repair_never_grows_a_part_past_its_own_size,
         b38_a_part_neither_cut_keeps_stays_whole,
         b39_a_machine_says_how_its_parts_move_and_turn]

if __name__ == "__main__":
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    ok = fail = 0
    for t in TESTS:
        if argv and not any(a in t.__name__ for a in argv):
            continue
        try:
            t()
            ok += 1
            print("PASS", t.__name__)
        except Exception:
            fail += 1
            print("FAIL", t.__name__)
            traceback.print_exc()
    if not os.environ.get("RR_KEEP_BUILD"):
        shutil.rmtree(TMP, ignore_errors=True)
    print("%d passed, %d failed" % (ok, fail))
    sys.exit(1 if fail else 0)
