# Tests for the hand model (Task 6.1): bone names, limits, a closed skin, weights that sum to 1, a real hand's size.
# Run: blender -b --factory-startup --python Tools/ContentGen/blender/tests/test_hand.py
import json
import os
import sys
import tempfile
import traceback

HERE = os.path.dirname(os.path.abspath(__file__))
LIB = os.path.dirname(HERE)
sys.path.insert(0, LIB)
sys.dont_write_bytecode = True

import bpy  # noqa: E402
import bmesh  # noqa: E402

import handspec as H  # noqa: E402
import make_hand  # noqa: E402

EXPECTED = ["forearm", "wrist", "palm", "thumb_1", "thumb_2"] + ["%s_%d" % (f, k) for f in ("index", "middle", "ring", "pinky") for k in (1, 2, 3)]
RESULTS = []


def case(fn):
    try:
        fn()
        RESULTS.append((fn.__name__, None))
    except Exception:
        RESULTS.append((fn.__name__, traceback.format_exc()))
    return fn


OUT = tempfile.mkdtemp(prefix="hand_test_")
OBJ, ARM, SPEC = make_hand.build(OUT)


@case
def bone_names_and_count():
    names = [b["name"] for b in SPEC["bones"]]
    assert sorted(names) == sorted(EXPECTED), names
    assert len(ARM.data.bones) == 17, len(ARM.data.bones)


@case
def limits_table():
    by = {b["name"]: b for b in SPEC["bones"]}
    def lim(n):
        b = by[n]
        return (b["flexMin"], b["flexMax"], b["spreadMin"], b["spreadMax"])
    assert lim("index_1") == (0, 90, -20, 20), lim("index_1")
    assert lim("middle_2")[:2] == (0, 100)
    assert lim("pinky_3")[:2] == (0, 80)
    assert lim("thumb_1")[:2] == (0, 60) and lim("thumb_1")[2:] == (-20, 20)
    assert lim("thumb_2")[:2] == (0, 80)
    assert lim("wrist")[:2] == (-60, 60)


@case
def skin_is_manifold():
    bm = bmesh.new()
    bm.from_mesh(OBJ.data)
    # a watertight skin: every edge is shared by exactly two faces
    open_edges = [e for e in bm.edges if len(e.link_faces) != 2]
    bm.free()
    assert not open_edges, "%d open edges" % len(open_edges)


@case
def weights_sum_to_one():
    bad = 0
    for v in OBJ.data.vertices:
        total = sum(g.weight for g in v.groups)
        if abs(total - 1.0) > 0.02:
            bad += 1
    assert bad == 0, "%d vertices with weights not summing to 1" % bad


@case
def palm_to_tip_is_a_real_hand():
    ys = [v.co.y for v in OBJ.data.vertices]  # Blender -Y is the fingers
    length = -min(ys)
    assert 0.16 <= length <= 0.21, length


@case
def exported_spec_has_axes():
    with open(os.path.join(OUT, "hand_spec.json")) as f:
        data = json.load(f)
    for b in data["bones"]:
        assert len(b["flexAxis"]) == 3 and len(b["head"]) == 3 and len(b["tail"]) == 3, b["name"]
    assert os.path.getsize(os.path.join(OUT, "hand_r.fbx")) > 10000


failed = [r for r in RESULTS if r[1]]
for name, err in RESULTS:
    print(("FAIL " if err else "ok   ") + name)
    if err:
        print(err)
print("%d/%d passed" % (len(RESULTS) - len(failed), len(RESULTS)))
sys.exit(1 if failed else 0)
