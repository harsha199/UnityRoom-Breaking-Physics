# Tests for qa_render.py: one QA image per modelled item (whole | cut open) and a grid of them all.
# Run: blender -b --factory-startup --python Tools/ContentGen/blender/tests/test_qa_render.py
import os, sys, json, tempfile, traceback

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))
sys.dont_write_bytecode = True

import bpy  # noqa: E402
import numpy as np  # noqa: E402

OUT = tempfile.mkdtemp(prefix="rr_qa_render_")
TILE = (160, 120)


def make_item(folder, name, hollow):
    """A closed cube (or a box with a 2 cm cavity) saved the way model_items saves an item."""
    import breaklib as bl, shapes as S
    bl.reset()
    os.makedirs(folder, exist_ok=True)
    M = S.Materials(None, os.path.join(folder, "textures"))
    ob = S.box_lh(name, (-0.1, -0.1, 0), (0.1, 0.1, 0.2), M.make("Paint_White", (0.8, 0.8, 0.8)))
    if hollow:
        S.cut(ob, S.box_lh("cavity", (-0.08, -0.08, 0.02), (0.08, 0.08, 0.18)))
    S.box_shell(name + "_Shell", (-0.1, -0.1, 0), (0.1, 0.1, 0.2))
    json.dump({"id": name}, open(os.path.join(folder, name + ".meta.json"), "w"))
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(folder, name + ".blend"))


def load(path):
    img = bpy.data.images.load(path)
    w, h = img.size
    px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)[:, :, :3]
    bpy.data.images.remove(img)
    return px


def red(px):
    return (px[:, :, 0] > 0.35) & (px[:, :, 1] < 0.6 * px[:, :, 0]) & (px[:, :, 2] < 0.6 * px[:, :, 0])


def q1_one_image_per_item_whole_beside_cut():
    import qa_render
    make_item(os.path.join(OUT, "solid"), "solid", hollow=False)
    png = os.path.join(OUT, "solid", "solid.qa.png")
    qa_render.render_item(os.path.join(OUT, "solid", "solid.blend"), png, tile=TILE, samples=4)
    px = load(png)
    assert px.shape[:2] == (TILE[1], TILE[0] * 2), px.shape
    left, right = px[:, :TILE[0]], px[:, TILE[0]:]
    assert red(left).mean() < 0.01, "whole view shows no cut cap"
    assert red(right).mean() > 0.05, "cut view shows the red cap (%.3f)" % red(right).mean()
    # the shell is hidden: the whole view keeps plenty of background round a 0.2 m cube
    bg = np.abs(left - left[0, 0]).sum(axis=2) < 0.02
    assert bg.mean() > 0.3, "background %.2f" % bg.mean()


def q2_cut_shows_a_hollow():
    import qa_render
    make_item(os.path.join(OUT, "hollow"), "hollow", hollow=True)
    png = os.path.join(OUT, "hollow", "hollow.qa.png")
    qa_render.render_item(os.path.join(OUT, "hollow", "hollow.blend"), png, tile=TILE, samples=4)
    solid = red(load(os.path.join(OUT, "solid", "solid.qa.png"))[:, TILE[0]:]).mean()
    hollow = red(load(png)[:, TILE[0]:]).mean()
    assert hollow < 0.6 * solid, "a hollow item's cap is a ring (%.3f vs %.3f)" % (hollow, solid)
    # the cavity shows the lit inside walls, not a black lid over the hole (holes_fill fills inner loops too)
    cut = load(png)[:, TILE[0]:]
    dark = (cut.max(axis=2) < 0.06).mean()
    assert dark < 0.01, "cavity is covered by a dark lid (%.3f of the tile is black)" % dark


def q3_grid_of_all_items():
    import qa_render
    grid = os.path.join(OUT, "grid.png")
    n = qa_render.grid(OUT, grid, cols=2, tile=TILE, samples=4)
    assert n == 2, n
    px = load(grid)
    assert px.shape[:2] == (TILE[1], TILE[0] * 2 * 2), px.shape
    assert os.path.exists(os.path.join(OUT, "hollow", "hollow.qa.png"))


TESTS = [q1_one_image_per_item_whole_beside_cut, q2_cut_shows_a_hollow, q3_grid_of_all_items]
ok = 0
for t in TESTS:
    try:
        t()
        ok += 1
        print("PASS", t.__name__)
    except Exception:
        print("FAIL", t.__name__)
        traceback.print_exc()
print("%d passed, %d failed" % (ok, len(TESTS) - ok))
sys.exit(0 if ok == len(TESTS) else 1)
