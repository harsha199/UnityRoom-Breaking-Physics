# Tests for model_items.py: every modelled item is built at real size, closed, with convex shells, its catalogue
# data, and (for simple solids) the right weight from its geometry and the kit's own densities.
# Run: blender -b --factory-startup --python Tools/ContentGen/blender/tests/test_model_items.py [-- <item filter>]
import os, re, sys, json, shutil, tempfile, traceback

HERE = os.path.dirname(os.path.abspath(__file__))
LIB = os.path.dirname(HERE)
KIT = os.path.abspath(os.path.join(LIB, "..", "..", ".."))
sys.path.insert(0, LIB)
sys.dont_write_bytecode = True

import bpy  # noqa: E402

DL = os.environ.get("RR_POLYHAVEN_DL", os.path.join(KIT, "..", "dl_part1"))
OUT = tempfile.mkdtemp(prefix="rr_items_")


class Fail(Exception):
    pass


def check(cond, what):
    if not cond:
        raise Fail(what)


def densities():
    """kg/m3 per RealMaterial, read from the kit's MaterialTable.cs (the single source of truth)."""
    src = open(os.path.join(KIT, "Assets", "_Project", "Scripts", "RealPhysics", "MaterialTable.cs")).read()
    return {m: float(d) for m, d in re.findall(r"new Row\(RealMaterial\.(\w+),\s*([0-9.]+)f", src)}


def shading_faults(ob):
    """Curved surfaces render smooth, creases stay crisp: every face smooth-shaded, edges whose faces meet at
    under 30 degrees smooth, over 40 degrees marked sharp (Unity imports these as split normals)."""
    import bmesh, math
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    flat = sum(1 for f in bm.faces if not f.smooth)
    soft_crease = hard_curve = 0
    for e in bm.edges:
        if len(e.link_faces) != 2:
            continue
        ang = e.calc_face_angle(0.0)
        if ang > math.radians(40) and e.smooth:
            soft_crease += 1
        elif ang < math.radians(30) and not e.smooth:
            hard_curve += 1
    bm.free()
    out = []
    if flat:
        out.append(f"{flat} flat faces")
    if soft_crease:
        out.append(f"{soft_crease} creases not marked sharp")
    if hard_curve:
        out.append(f"{hard_curve} smooth-surface edges marked sharp")
    return ", ".join(out)


def check_item(name, dens):
    import model_items, manifest, qa_model, bonds, breaklib as bl
    meta = model_items.build(name, os.path.join(OUT, name), dl=DL)
    folder = os.path.join(OUT, name)
    check(os.path.exists(os.path.join(folder, name + ".blend")), ".blend written")
    on_disk = json.load(open(os.path.join(folder, name + ".meta.json")))
    check(on_disk == meta, "meta.json matches what build returned")

    # Catalogue data.
    for k in ("id", "display", "kind", "preset", "real_material", "kg", "pieces", "size", "interior"):
        check(k in meta, f"meta has {k}")
    check(meta["id"] == name, "meta id")
    check(meta["kind"] in manifest.KINDS, f"kind {meta['kind']}")
    check(meta["real_material"] in manifest.REAL_MATERIALS, f"real_material {meta['real_material']}")
    check(meta["kg"] > 0, "kg > 0")
    if meta["kind"] == "breakable" and not meta.get("crack_only"):
        lo, hi = meta["pieces"]
        check(1 <= lo <= hi, f"pieces range {meta['pieces']}")
    if meta["kind"] == "breakable":
        m = bpy.data.materials.get(meta["interior"])
        check(m is not None and meta["interior"].startswith("Interior_"), f"interior material {meta['interior']}")
    for part in meta.get("parts", []):
        check(part.get("material", meta["real_material"]) in manifest.REAL_MATERIALS, f"part material {part}")

    # The whole mesh.
    ob = bpy.data.objects.get(name)
    check(ob is not None and ob.type == "MESH", f"object '{name}' exists")
    check(bl.open_edges(ob) == 0, f"'{name}' is closed ({bl.open_edges(ob)} open edges)")
    bad = shading_faults(ob)
    check(not bad, f"shading: {bad}")
    lo, hi = bl.bounds(ob)
    size = hi - lo
    for k, want in enumerate(meta["size"]):
        if want is not None:
            check(abs(size[k] - want) <= max(0.02 * want, 0.001), f"size {'xyz'[k]} {size[k]:.4f} vs {want} (2%)")
    check(abs(lo.z) < 1e-4, f"pivot at the bottom (min z {lo.z:.5f})")
    for k in meta.get("centre_axes", (0, 1)):
        c = (lo[k] + hi[k]) / 2
        check(abs(c) <= 0.02 * size[k] + 1e-4, f"pivot centred on {'xyz'[k]} ({c:.4f})")
    tris = bl.tris(ob)
    budget = qa_model.WEAPON_TRIS if meta["kind"] == "weapon" else (
        qa_model.LARGE_TRIS if max(size) >= qa_model.LARGE_SIDE else qa_model.SMALL_TRIS)
    check(tris <= budget, f"{tris} triangles (budget {budget})")
    for part in meta.get("parts", []):
        vg = ob.vertex_groups.get("part_" + part["name"])
        check(vg is not None, f"vertex group part_{part['name']}")
        idx = vg.index
        check(any(any(g.group == idx for g in v.groups) for v in ob.data.vertices), f"part_{part['name']} has vertices")

    # Shells.
    shells = [o for o in bpy.data.objects if o.name == name + "_Shell" or o.name.startswith(name + "_Shell_")]
    check(1 <= len(shells) <= qa_model.SHELL_PARTS, f"{len(shells)} shells (1-6)")
    for s in shells:
        check(len(s.data.polygons) <= qa_model.SHELL_POLYS, f"{s.name}: {len(s.data.polygons)} polygons")
        check(qa_model._convex(s), f"{s.name} is convex")
    slo, shi = bl.bounds(*shells)
    for k in range(3):
        tol = 0.03 * max(size) + 0.002
        check(abs(slo[k] - lo[k]) <= tol and abs(shi[k] - hi[k]) <= tol,
              f"shells cover the item on {'xyz'[k]} (shells {slo[k]:.3f}..{shi[k]:.3f}, item {lo[k]:.3f}..{hi[k]:.3f}, tolerance {tol:.3f})")

    # Real weight from the geometry, where the item is one material.
    if meta.get("mass_from_geometry"):
        vol = bonds.volume_centroid(ob)[0]
        kg = vol * dens[meta["real_material"]]
        print(f"    {name}: {kg:.3f} kg from geometry vs {meta['kg']} kg")
        check(abs(kg - meta["kg"]) <= 0.25 * meta["kg"], f"geometry weighs {kg:.3f} kg vs {meta['kg']} (25%)")
    return meta


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    want = argv[0] if argv else ""
    dens = densities()
    passed = failed = 0
    try:
        import model_items
        names = [n for n in model_items.ITEMS if want in n]
        check(len(model_items.ITEMS) >= 37, f"the catalogue has every modelled item ({len(model_items.ITEMS)})")
        pane = model_items.ITEMS.get("window_pane")
        check(pane is not None and pane["size"] == (0.5, 0.004, 0.3) and pane["real_material"] == "Glass",
              "the §6.13 window pane: 50 x 30 cm of 4 mm glass, standing (stone and football throws, tests X08/X09)")
    except Exception:
        traceback.print_exc()
        print("FAIL import: model_items")
        print("0 passed, 1 failed")
        os._exit(1)
    for n in names:
        try:
            check_item(n, dens)
            passed += 1
            print(f"PASS {n}")
        except Fail as e:
            failed += 1
            print(f"FAIL {n}: {e}")
        except Exception:
            failed += 1
            print(f"FAIL {n}: {traceback.format_exc().strip().splitlines()[-1]}")
            traceback.print_exc()
    print(f"{passed} passed, {failed} failed")
    if os.environ.get("RR_KEEP_ITEMS"):
        print("items kept in", OUT)
    else:
        shutil.rmtree(OUT, ignore_errors=True)
    sys.stdout.flush()
    os._exit(1 if failed else 0)


main()
