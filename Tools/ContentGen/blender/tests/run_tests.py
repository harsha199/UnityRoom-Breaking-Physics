# Tests for the 4.0 content pipeline (fracture2, bonds, units, manifest, qa_model).
# Run: blender -b --factory-startup --python Tools/ContentGen/blender/tests/run_tests.py [-- <name filter>]
# Prints one line per test and "<n> passed, <m> failed"; exits non-zero on any failure.
import os, sys, json, math, shutil, tempfile, traceback

HERE = os.path.dirname(os.path.abspath(__file__))
LIB = os.path.dirname(HERE)
KIT = os.path.abspath(os.path.join(LIB, "..", "..", ".."))
FIXTURES = os.path.join(KIT, "Tools", "Verification", "Tests", "Fixtures")
sys.path.insert(0, LIB)
sys.dont_write_bytecode = True   # no stale .pyc next to the pipeline scripts

import bpy, bmesh  # noqa: E402
import numpy as np  # noqa: E402
from mathutils import Vector, Matrix  # noqa: E402

OUT = tempfile.mkdtemp(prefix="rr_pipeline_tests_")
TESTS = []


def test(fn):
    TESTS.append(fn)
    return fn


class Fail(Exception):
    pass


def check(cond, what):
    if not cond:
        raise Fail(what)


# ------------------------------------------------------------------------------------------------ fixtures

def fresh():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def box(size, centre=(0.0, 0.0, 0.0), name="box"):
    """A closed box mesh with its vertices in world space (identity transform)."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co = Vector((v.co.x * size[0] + centre[0], v.co.y * size[1] + centre[1], v.co.z * size[2] + centre[2]))
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    me.materials.append(bpy.data.materials.new(name + "_Surface"))
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def octant_seeds(half=0.05):
    return [(x, y, z) for x in (-half, half) for y in (-half, half) for z in (-half, half)]


def cube8():
    """A 0.2 m cube cut into 2 x 2 x 2 cells: (pieces, seeds, bonds)."""
    import fracture2, bonds
    ob = box((0.2, 0.2, 0.2))
    res = fracture2.cut_cells(ob, octant_seeds(), "Glass")
    pieces = [p for p, _ in res]
    seeds = [octant_seeds()[k] for _, k in res]
    return ob, pieces, seeds, bonds.find_bonds(pieces, seeds, fracture2.GAP)


def connected(n, pairs):
    parent = list(range(n))

    def find(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i
    for a, b in pairs:
        parent[find(a)] = find(b)
    return len({find(i) for i in range(n)}) == 1


def make_item(item_dir, item_id="qa_box", size=(0.3, 0.2, 0.1), shell_scale=1.0):
    """A complete breakable item on disk, the way build_all writes one: whole FBX with its shell, pieces FBX,
    break.json and model.json. The pivot is the bottom centre."""
    import breaklib as bl, fracture2, bonds, manifest, units
    fresh()
    whole = box(size, (0, 0, size[2] / 2), item_id)
    shell = box(tuple(x * shell_scale for x in size), (0, 0, size[2] / 2), item_id + "_Shell")
    os.makedirs(item_dir, exist_ok=True)
    work = box(size, (0, 0, size[2] / 2), "work")
    res = fracture2.fracture(work, "Glass", (8, 8), chunks_range=(2, 2), per_chunk=(4, 4), seed=5)
    res = fracture2.name_pieces(res, item_id)
    pieces = [p for p, _ in res]
    graph = bonds.find_bonds(pieces, **fracture2.bond_inputs(res))
    manifest.write_break_json(os.path.join(item_dir, item_id + ".break.json"), item_id, "Glass", size,
                              manifest.piece_records(res), graph)
    bl.export_fbx(pieces, os.path.join(item_dir, item_id + "_Fractured.fbx"))
    bl.remove(work)
    bl.export_fbx([whole, shell], os.path.join(item_dir, item_id + ".fbx"))
    lo, hi = units.unity_bounds((-size[0] / 2, -size[1] / 2, 0), (size[0] / 2, size[1] / 2, size[2]))
    manifest.write_model_json(os.path.join(item_dir, item_id + ".model.json"), **model_fields(item_id, lo, hi))
    return item_dir


def model_fields(item_id="wine_bottle_a", lo=None, hi=None):
    return dict(
        id=item_id, displayName="Wine Bottle", source="polyhaven:wine_bottles_01", licence="CC0",
        kind="breakable", material="Glass", realMaterial="Glass", massKg=0.5, massRange=[0.45, 0.9],
        boundsMin=lo or {"x": -0.04, "y": 0, "z": -0.04}, boundsMax=hi or {"x": 0.04, "y": 0.30, "z": 0.04},
        bodyClass="Default", rolls=True, rollRadius=0.037, dragCd=0, dragArea=0, flutters=False,
        shell=[item_id + "_Shell"], pieces=item_id + "_Fractured.fbx", graph=item_id + ".break.json",
        interior="glass", anchor="none", phoneTextureMax=1024, weapon=None)


# ------------------------------------------------------------------------------------------------ tests

@test
def T1_cube_2x2x2_has_12_bonds_of_0_01_m2():
    fresh()
    _, pieces, _, graph = cube8()
    check(len(pieces) == 8, f"8 pieces, got {len(pieces)}")
    check(len(graph) == 12, f"12 bonds, got {len(graph)}")
    for b in graph:
        check(abs(b["area"] - 0.01) <= 0.0002, f"bond {b['a']}-{b['b']} area {b['area']:.6f} not 0.01 +-2%")
        n = Vector(b["normal"])
        check(abs(max(abs(n.x), abs(n.y), abs(n.z)) - 1) < 1e-6, f"bond normal {tuple(n)} is axis-aligned")
        check(b["between"] is False, "single-level cut has no between-chunk bonds")
        c = Vector(b["centroid"])
        check(sum(1 for k in range(3) if abs(c[k]) < 1e-4) == 1, f"centroid {tuple(c)} on one mid-plane")
    check(len({(b["a"], b["b"]) for b in graph}) == 12, "no pair twice")


@test
def T2_piece_volumes_add_up_to_the_cube():
    import bonds
    fresh()
    _, pieces, seeds, _ = cube8()
    vols = [bonds.volume_centroid(p) for p in pieces]
    total = sum(v for v, _ in vols)
    check(abs(total - 0.008) / 0.008 <= 0.005, f"volume {total:.7f} vs 0.008 within 0.5%")
    for (v, c), s in zip(vols, seeds):
        check((Vector(c) - Vector(s)).length < 0.001, f"piece centroid {tuple(c)} near its cell {s}")


@test
def T3_two_level_fracture_has_chunks_and_between_bonds():
    import fracture2, bonds
    fresh()
    ob = box((0.2, 0.2, 0.2))
    res = fracture2.fracture(ob, "Glass", (40, 72), seed=3)
    pieces = [p for p, _ in res]
    chunks = [c for _, c in res]
    inputs = fracture2.bond_inputs(res)
    graph = bonds.find_bonds(pieces, **inputs)
    check(40 <= len(pieces) <= 90, f"piece count {len(pieces)} near 40-72")
    check(all(isinstance(c, int) and c >= 0 for c in chunks), "every piece has a chunk id")
    n_chunks = len(set(chunks))
    check(5 <= n_chunks <= 10, f"5-10 chunks, got {n_chunks}")
    check(set(chunks) == set(range(n_chunks)), "chunk ids are 0..n-1")
    check(all(b["between"] == (chunks[b["a"]] != chunks[b["b"]]) for b in graph), "between == chunks differ")
    check(any(b["between"] for b in graph) and any(not b["between"] for b in graph), "both bond levels exist")
    check(connected(len(pieces), [(b["a"], b["b"]) for b in graph]), "the graph is connected")
    total = sum(bonds.volume_centroid(p)[0] for p in pieces)
    check(abs(total - 0.008) / 0.008 <= 0.02, f"volume {total:.7f} vs 0.008 within 2% (the QA limit)")
    # The 0.2 mm gaps between glued faces account for the rest, so the bonds cover every cut face.
    gaps = sum(b["area"] for b in graph) * fracture2.GAP
    check(abs(total + gaps - 0.008) / 0.008 <= 0.005, f"pieces {total:.7f} + gaps {gaps:.7f} vs 0.008 within 0.5%")
    # Each piece lies in its own chunk's cell: its centroid is nearest to its own chunk seed.
    cs = inputs["chunk_seeds"]
    for p, c in res:
        _, cen = bonds.volume_centroid(p)
        near = min(range(len(cs)), key=lambda k: (Vector(cs[k]) - Vector(cen)).length)
        check(near == c, f"{p.name} centroid nearest chunk {near}, tagged {c}")


def mean_aspect(res, axis):
    import breaklib as bl
    out = []
    for p, _ in res:
        d = bl.size(p)
        others = [d[k] for k in range(3) if k != axis]
        out.append(d[axis] / (sum(others) / 2))
    return sum(out) / len(out)


@test
def T4_grain_stretches_cells_along_the_grain():
    import fracture2
    fresh()
    grain = fracture2.fracture(box((0.3, 0.3, 0.3)), "Pine", (16, 32), grain_axis="Z", seed=1)
    a_grain = mean_aspect(grain, 2)
    fresh()
    plain = fracture2.fracture(box((0.3, 0.3, 0.3)), "Pine", (16, 32), seed=1)
    a_plain = mean_aspect(plain, 2)
    print(f"    aspect along Z: grain {a_grain:.2f}, no grain {a_plain:.2f}")
    check(a_grain >= 2.0, f"mean aspect along the grain {a_grain:.2f} >= 2")
    check(a_plain < 1.6, f"control without grain {a_plain:.2f} < 1.6")


@test
def T5_unity_axes_and_json_round_trip():
    import units, manifest, fracture2
    check(units.to_unity((1, 2, 3)) == (-1, 3, -2), f"to_unity((1,2,3)) = {units.to_unity((1, 2, 3))}")
    check(units.to_unity(Vector((1, 2, 3))) == (-1, 3, -2), "to_unity takes a Vector")
    check(units.from_unity(units.to_unity((0.1, 0.2, 0.3))) == (0.1, 0.2, 0.3), "from_unity inverts")
    lo, hi = units.unity_bounds((-1, -2, 0), (1, 2, 3))
    check(lo == {"x": -1, "y": 0, "z": -2} and hi == {"x": 1, "y": 3, "z": 2}, f"unity_bounds {lo} {hi}")
    # A real fracture, written in the Task 2.1 format. The C# suite reads this file (N13).
    fresh()
    ob = box((0.2, 0.2, 0.2))
    res = fracture2.name_pieces([(p, 0) for p, _ in fracture2.cut_cells(ob, octant_seeds(), "Glass")], "pipeline_cube8")
    import bonds
    graph = bonds.find_bonds([p for p, _ in res], [tuple(p["rr_seed"]) for p, _ in res], fracture2.GAP)
    recs = manifest.piece_records(res)
    path = os.path.join(FIXTURES, "pipeline_cube8.break.json")
    manifest.write_break_json(path, "pipeline_cube8", "Glass", (0.2, 0.2, 0.2), recs, graph)
    text = open(path).read()
    data = json.loads(text)
    check(manifest.dumps(data) + "\n" == text, "the JSON reads back and rewrites identically")
    check("e-" not in text and "e+" not in text, "floats are positional (no exponents)")
    check(set(data) == {"version", "name", "material", "size", "pieces", "bonds"}, f"top keys {sorted(data)}")
    check(data["version"] == 1 and data["material"] == "Glass", "version 1, RealMaterial name")
    check(set(data["pieces"][0]) == {"name", "centroid", "volume", "chunk", "anchor", "material"}, "piece keys")
    check(set(data["bonds"][0]) == {"a", "b", "area", "centroid", "normal", "between"}, "bond keys")
    check([p["name"] for p in data["pieces"]] == [f"pipeline_cube8_piece_{i:03d}" for i in range(8)], "piece names")
    for rec, p in zip(recs, data["pieces"]):
        u = units.to_unity(rec["centroid"])
        check(all(abs(p["centroid"][k] - u[i]) < 1e-9 for i, k in enumerate("xyz")), "centroids in Unity axes")
    b0, g0 = data["bonds"][0], graph[0]
    n = units.to_unity(g0["normal"])
    check(all(abs(b0["normal"][k] - n[i]) < 1e-9 for i, k in enumerate("xyz")), "bond normals in Unity axes")
    for bad, why in ((dict(material="Wood_Heavy"), "RealMaterial"), (dict(bonds=[dict(graph[0], b=9)]), "out of range")):
        args = dict(path=os.path.join(OUT, "bad.json"), name="x", material="Glass", size=(1, 1, 1), pieces=recs, bonds=graph)
        args.update(bad)
        try:
            manifest.write_break_json(**args)
            check(False, f"write_break_json refuses {bad}")
        except ValueError as e:
            check(why in str(e), f"error '{e}' names {why}")


@test
def T6_exported_fbx_matches_json_centroids():
    import breaklib as bl, units, bonds
    item = make_item(os.path.join(OUT, "axis"), "axis_box")
    data = json.load(open(os.path.join(item, "axis_box.break.json")))
    fresh()
    objs = bpy.context.scene.objects
    bpy.ops.import_scene.fbx(filepath=os.path.join(item, "axis_box_Fractured.fbx"), axis_forward="-Z", axis_up="Y")
    meshes = {o.name: o for o in objs if o.type == "MESH"}
    check(sorted(meshes) == sorted(p["name"] for p in data["pieces"]), f"FBX names {sorted(meshes)[:3]}...")
    worst = 0.0
    for p in data["pieces"]:
        _, c = bonds.volume_centroid(meshes[p["name"]])
        u = units.to_unity(c)
        d = math.dist(u, (p["centroid"]["x"], p["centroid"]["y"], p["centroid"]["z"]))
        worst = max(worst, d)
    check(worst <= 0.002, f"worst centroid mismatch {worst * 1000:.2f} mm <= 2 mm")
    # Pivot at the bottom centre: in Unity, y runs from 0 up to the height.
    ys = [p["centroid"]["y"] for p in data["pieces"]]
    check(min(ys) > 0 and max(ys) < 0.1, f"piece heights {min(ys):.3f}..{max(ys):.3f} inside 0..0.1")


@test
def T7_model_json_writer_validates():
    import manifest
    path = os.path.join(OUT, "wine_bottle_a.model.json")
    manifest.write_model_json(path, **model_fields())
    data = json.load(open(path))
    check(data["version"] == 1 and data["id"] == "wine_bottle_a" and data["weapon"] is None, "fields written")
    check(list(data)[:2] == ["version", "id"], "version first")
    weapon = dict(group="Blades", kind="Blade", grip={"x": 0, "y": 0.1, "z": 0}, sweetSpot={"x": 0, "y": 0.8, "z": 0},
                  edgeFrom={"x": 0, "y": 0.3, "z": 0}, edgeTo={"x": 0, "y": 0.95, "z": 0},
                  edgeDirection={"x": 0, "y": 0, "z": 1}, thumbnail="katana_thumb.png")
    ok = dict(model_fields("katana"), kind="weapon", weapon=weapon, realMaterial="Steel", material="Metal",
              massParts=[{"name": "katana_Mass_0", "material": "Steel", "boundsMin": {"x": 0, "y": 0, "z": 0},
                          "boundsMax": {"x": 0.01, "y": 1, "z": 0.03}}], cutEffect="FX_Sparks")
    manifest.write_model_json(path, **ok)
    check(json.load(open(path))["massParts"][0]["material"] == "Steel", "optional massParts kept")
    cases = [
        ({k: v for k, v in model_fields().items() if k != "massKg"}, "massKg"),
        (dict(model_fields(), kind="weapon"), "weapon"),
        (dict(model_fields(), weapon=weapon), "weapon"),
        (dict(model_fields(), kind="toy"), "kind"),
        (dict(model_fields(), realMaterial="Wood"), "realMaterial"),
        (dict(model_fields(), bodyClass="Heavy"), "bodyClass"),
        (dict(model_fields(), massKg=2.0), "massRange"),
        (dict(model_fields(), colour="red"), "colour"),
        (dict(ok, weapon={k: v for k, v in weapon.items() if k != "grip"}), "grip"),
        (dict(ok, massParts=[{"name": "x", "material": "Wood"}]), "massParts"),
    ]
    for fields, word in cases:
        try:
            manifest.write_model_json(path, **fields)
            check(False, f"write_model_json refuses a case about {word}")
        except ValueError as e:
            check(word in str(e), f"error '{e}' names {word}")


@test
def T8_qa_check_passes_a_good_item_and_names_faults():
    import qa_model
    good = make_item(os.path.join(OUT, "qa_good"))
    errors = qa_model.check(good)
    check(errors == [], f"a good item passes: {errors}")
    # Faults: a piece missing from the graph's FBX, a cut bond (disconnected graph), a missing file, a big shell.
    bad = os.path.join(OUT, "qa_bad")
    shutil.copytree(good, bad)
    g = json.load(open(os.path.join(bad, "qa_box.break.json")))
    g["pieces"][0]["name"] = "qa_box_piece_999"
    first = g["bonds"][0]
    g["bonds"] = [b for b in g["bonds"] if b["a"] != first["a"] and b["b"] != first["a"]]
    json.dump(g, open(os.path.join(bad, "qa_box.break.json"), "w"), indent=2)
    errors = " | ".join(qa_model.check(bad))
    check("axis check" not in errors, f"the untouched pieces still line up: {errors}")
    check("qa_box_piece_999" in errors, f"names the missing piece: {errors}")
    check("not connected" in errors, f"names the disconnected graph: {errors}")
    g["pieces"][3]["centroid"]["x"] += 0.005
    json.dump(g, open(os.path.join(bad, "qa_box.break.json"), "w"), indent=2)
    errors = " | ".join(qa_model.check(bad))
    check("axis check" in errors, f"names a centroid 5 mm off: {errors}")
    os.remove(os.path.join(bad, "qa_box_Fractured.fbx"))
    errors = " | ".join(qa_model.check(bad))
    check("qa_box_Fractured.fbx" in errors and "missing" in errors, f"names the missing file: {errors}")
    # Shells: a 320-face sphere is over the 255-polygon limit; an L of two boxes is not convex.
    import breaklib as bl
    for kind, word in (("sphere", "polygons"), ("L", "not convex")):
        d = os.path.join(OUT, "qa_shell_" + kind)
        shutil.copytree(good, d)
        fresh()
        whole = box((0.3, 0.2, 0.1), (0, 0, 0.05), "qa_box")
        if kind == "sphere":
            bm = bmesh.new()
            bmesh.ops.create_icosphere(bm, subdivisions=3, radius=0.2)
            me = bpy.data.meshes.new("qa_box_Shell")
            bm.to_mesh(me)
            bm.free()
            shell = bpy.data.objects.new("qa_box_Shell", me)
            bpy.context.scene.collection.objects.link(shell)
        else:
            shell = bl.join([box((0.3, 0.2, 0.05), (0, 0, 0.025), "s1"), box((0.05, 0.2, 0.1), (0.125, 0, 0.05), "s2")],
                            "qa_box_Shell")
        bl.export_fbx([whole, shell], os.path.join(d, "qa_box.fbx"))
        errors = " | ".join(qa_model.check(d))
        check(word in errors, f"names a {kind} shell: {errors}")
    errors = " | ".join(qa_model.check(good, expect={"size": (0.3, 0.1, 0.25), "density": 2500}))
    check("size" in errors, f"names the wrong size: {errors}")
    check("mass" in errors, f"names the mass outside massRange (0.3x0.2x0.1 glass = 15 kg): {errors}")


@test
def T10_qa_check_keeps_a_cut_through_a_cuttable_item_within_2k_triangles():
    # A blade slices at most 2,000 triangles per cut (spec 6.3). Food, plastic and cardboard are cut cleanly, so a cut
    # through their middle must fit; glass is never cut, so the same pieces are fine for it.
    import qa_model
    import breaklib as bl
    good = make_item(os.path.join(OUT, "qa_cut_good"))
    mp = os.path.join(good, "qa_box.model.json")
    m = json.load(open(mp))
    m["material"] = "Food"
    json.dump(m, open(mp, "w"), indent=2)
    errors = qa_model.check(good)
    check(errors == [], f"light pieces of food pass: {errors}")
    heavy = os.path.join(OUT, "qa_cut_heavy")
    shutil.copytree(good, heavy)
    fresh()
    bpy.ops.import_scene.fbx(filepath=os.path.join(heavy, "qa_box_Fractured.fbx"))
    pieces = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    for ob in pieces:
        bm = bmesh.new()
        bm.from_mesh(ob.data)
        bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=6, use_grid_fill=True)
        bmesh.ops.triangulate(bm, faces=bm.faces[:])
        bm.to_mesh(ob.data)
        bm.free()
    n = qa_model.cut_triangles(pieces)
    check(n > qa_model.CUT_TRIS, f"the subdivided pieces put {n} triangles in a middle cut")
    bl.export_fbx(pieces, os.path.join(heavy, "qa_box_Fractured.fbx"))
    errors = " | ".join(qa_model.check(heavy))
    check("cut through the middle" in errors, f"names the heavy cut: {errors}")
    mp = os.path.join(heavy, "qa_box.model.json")
    m = json.load(open(mp))
    m["material"] = "Glass"
    json.dump(m, open(mp, "w"), indent=2)
    errors = " | ".join(qa_model.check(heavy))
    check("cut through the middle" not in errors, f"glass is never cut, so no cut budget: {errors}")


@test
def T9_contact_sheet_renders_every_item():
    import qa_model
    a = make_item(os.path.join(OUT, "sheet_a"), "sheet_a")
    b = make_item(os.path.join(OUT, "sheet_b"), "sheet_b", size=(0.1, 0.1, 0.3), shell_scale=8.0)  # shell hidden
    out = os.path.join(OUT, "sheet.png")
    qa_model.contact_sheet([a, b], out, tile=(240, 160), samples=4)
    check(os.path.exists(out), "the sheet is written")
    img = bpy.data.images.load(out)
    w, h = img.size
    check((w, h) == (3 * 240, 2 * 160), f"3 tiles per row, a row per item: {w}x{h}")
    px = np.array(img.pixels[:]).reshape(h, w, 4)[:, :, :3]
    for row in range(2):
        for col in range(3):
            t = px[(1 - row) * 160:(2 - row) * 160, col * 240:(col + 1) * 240]
            check(t.std() > 0.02, f"tile row {row} col {col} shows something (std {t.std():.3f})")
            bg = (np.abs(t - t[0, 0]).max(axis=2) < 0.02).mean()
            print(f"    tile {row},{col} background {bg:.0%}")
            check(bg > 0.3, f"tile row {row} col {col} is framed with background around it ({bg:.0%}); "
                            "the collision shell must not render")


# ------------------------------------------------------------------------------------------------ runner

def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    want = argv[0] if argv else ""
    passed = failed = 0
    for fn in TESTS:
        if want and want not in fn.__name__:
            continue
        try:
            fn()
            passed += 1
            print(f"PASS {fn.__name__}")
        except Fail as e:
            failed += 1
            print(f"FAIL {fn.__name__}: {e}")
        except Exception:
            failed += 1
            print(f"FAIL {fn.__name__}: {traceback.format_exc().strip().splitlines()[-1]}")
            traceback.print_exc()
    print(f"{passed} passed, {failed} failed")
    shutil.rmtree(OUT, ignore_errors=True)
    sys.stdout.flush()
    os._exit(1 if failed else 0)


main()
