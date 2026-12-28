# Tests for the Part 2 soft items' manifest data (pure Python: run with pytest, no Blender needed).
# Run: python3 -m pytest Tools/ContentGen/blender/tests/test_soft_items.py
import os
import sys
import tempfile
import json

try:
    import pytest
except ImportError:   # Blender's Python: only _blender_main runs there
    pytest = None

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))
sys.dont_write_bytecode = True

import manifest  # noqa: E402


def vec(x, y, z):
    return {"x": x, "y": y, "z": z}


def pillow(**soft):
    block = {"kind": "pillow", "size": vec(0.5, 0.15, 0.7), "kgPerSquareMetre": 0.2, "fabric": "cotton",
             "stuffing": "feathers", "hangPoint": vec(0, 0, 0), "surfaceMesh": ""}
    block.update(soft)
    return dict(id="pillow_test", displayName="Pillow", source="modelled:pillow", licence="CC0", kind="throwable",
                material="Rubber_Mat", realMaterial="Fabric", massKg=0.52, massRange=[0.4, 0.7],
                boundsMin=vec(-0.25, 0, -0.35), boundsMax=vec(0.25, 0.15, 0.35), bodyClass="Default", rolls=False,
                rollRadius=0, dragCd=1.05, dragArea=0.35, flutters=False, shell=[], pieces=None, graph=None,
                interior=None, anchor="none", phoneTextureMax=1024, weapon=None, soft=block)


def test_manifest_soft_block():
    path = os.path.join(tempfile.mkdtemp(prefix="rr_soft_"), "pillow_test.model.json")
    manifest.write_model_json(path, **pillow())
    data = json.load(open(path))
    assert data["soft"]["kind"] == "pillow" and data["soft"]["stuffing"] == "feathers"
    assert data["soft"]["size"] == vec(0.5, 0.15, 0.7) and data["soft"]["fabric"] == "cotton"
    assert set(data["soft"]) == set(manifest.SOFT_FIELDS)
    for material in ("Fabric", "Foam", "Sand", "Candy"):
        assert material in manifest.REAL_MATERIALS
    with pytest.raises(ValueError, match="balloon"):
        manifest.write_model_json(path, **pillow(kind="balloon"))
    with pytest.raises(ValueError, match="jelly"):
        manifest.write_model_json(path, **pillow(stuffing="jelly"))
    with pytest.raises(ValueError, match="size"):
        manifest.write_model_json(path, **pillow(size=[1, 2, 3]))
    # a 4.0 item has no soft block, and still writes
    plain = pillow()
    del plain["soft"]
    assert "soft" not in manifest.write_model_json(path, **plain)


# ------------------------------------------------------------------------------------------------ in Blender
# blender -b --factory-startup --python Tools/ContentGen/blender/tests/test_soft_items.py [-- <item filter>]
# Builds every soft_items.py item: true size (±5%), closed, within its triangle budget (small ≤ 5k, large ≤ 12k);
# every hang item's hangPoint sits on its top surface; the piñata fractures into 8-14 closed pieces.

def _blender_main():
    import shutil
    import traceback
    import bpy  # noqa: F401
    import breaklib as bl
    import model_items
    import qa_model
    import soft_items
    import catalogue
    import build_all

    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    want = argv[0] if argv else ""
    dl = os.environ.get("RR_POLYHAVEN_DL", os.path.join(os.path.dirname(HERE), "..", "..", "..", "..", "dl_part1"))
    out = tempfile.mkdtemp(prefix="rr_soft_")
    passed = failed = 0

    def check(cond, what):
        if not cond:
            raise AssertionError(what)

    def one(name):
        meta = model_items.build(name, os.path.join(out, name), dl=dl)
        spec = soft_items.ITEMS[name]
        ob = bpy.data.objects[name]
        check(bl.open_edges(ob) == 0, f"closed ({bl.open_edges(ob)} open edges)")
        lo, hi = bl.bounds(ob)
        size = hi - lo
        for k, w in enumerate(spec["size"]):
            if w is not None:
                check(abs(size[k] - w) <= 0.05 * w + 0.0005, f"size {'xyz'[k]} {size[k]:.4f} vs {w} (5%)")
        budget = qa_model.LARGE_TRIS if max(size) >= qa_model.LARGE_SIDE else qa_model.SMALL_TRIS
        check(bl.tris(ob) <= budget, f"{bl.tris(ob)} triangles (budget {budget})")
        check(ob.data.materials and all(m is not None for m in ob.data.materials), "materials on every slot")
        soft = meta.get("soft")
        if spec.get("soft"):
            check(soft and soft["kind"] == spec["soft"]["kind"], f"meta carries the soft block ({soft})")
        if soft and soft["kind"] == "hang":
            hp = soft["hangPoint"]                    # Blender axes, from the pivot (bottom centre)
            check(abs(hp[2] - size[2]) <= 0.01 and abs(hp[0]) <= 0.02 and abs(hp[1]) <= 0.02,
                  f"hangPoint {hp} on the top surface (top at {size[2]:.3f})")

    names = [n for n in soft_items.ITEMS if want in n]
    for n in names:
        try:
            one(n)
            passed += 1
            print(f"PASS {n}")
        except Exception as e:
            failed += 1
            print(f"FAIL {n}: {e}")
            traceback.print_exc()

    if "pinata" in want or not want:
        try:
            entry = next(e for e in catalogue.all_items() if e["id"] == "pinata")
            bpy.ops.wm.read_factory_settings(use_empty=True)   # build_all runs each item in a fresh Blender
            rep = build_all.build_item(entry, dl, out)
            check(rep["status"] == "pass", f"the piñata builds ({rep['problems']})")
            check(8 <= rep["pieces"] <= 14, f"{rep['pieces']} pieces (8-14)")
            passed += 1
            print("PASS pinata fracture")
        except Exception as e:
            failed += 1
            print(f"FAIL pinata fracture: {e}")
            traceback.print_exc()

    print(f"{passed} passed, {failed} failed")
    shutil.rmtree(out, ignore_errors=True)
    sys.stdout.flush()
    os._exit(1 if failed else 0)


if __name__ == "__main__":
    _blender_main()
