# qa_render.py - one QA image per modelled item: the whole item from the front three-quarter view beside a cut
# through its middle (capped in red), so wall thickness, hollows and parts show. Plus a grid of every item.
#
#   blender -b --factory-startup --python qa_render.py -- <items dir> --out <grid.png> [--cols 4] [--tile 360x300]
#
# Writes <item dir>/<item>.qa.png for each item folder (as model_items.py writes them) and the grid.
import glob
import os
import sys

import bpy
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import qa_model as qa  # noqa: E402
import shapes as S  # noqa: E402


def _clear_rig():
    for o in list(bpy.context.scene.objects):
        if o.type in ("CAMERA", "LIGHT"):
            bpy.data.objects.remove(o, do_unlink=True)


def render_item(blend, out_png, tile=(360, 300), samples=24):
    """Renders <item>.blend as whole | cut open into out_png (2 tiles wide). Returns the (h, w, 3) image."""
    bpy.ops.wm.open_mainfile(filepath=blend)
    name = os.path.splitext(os.path.basename(blend))[0]
    ob = bpy.data.objects[name]
    tmp = out_png + ".tile.png"
    whole = qa._render([ob], tile, samples, tmp)
    _clear_rig()
    cut = qa._render(qa._cut_open([ob]), tile, samples, tmp)
    os.remove(tmp)
    px = np.concatenate([whole, cut], axis=1)[:, :, :3]
    S.write_png(out_png, px)
    return px


def grid(items_root, out_png, cols=4, tile=(360, 300), samples=24):
    """Renders every <items_root>/<item>/<item>.blend and tiles the QA images, cols items per row, in name order.
    Returns the number of items."""
    blends = sorted(b for b in glob.glob(os.path.join(items_root, "*", "*.blend"))
                    if os.path.basename(os.path.dirname(b)) == os.path.splitext(os.path.basename(b))[0])
    tw, th = tile[0] * 2, tile[1]
    rows = -(-len(blends) // cols)
    sheet = np.full((th * rows, tw * min(cols, len(blends)), 3), 0.1, dtype=np.float32)
    for i, b in enumerate(blends):
        px = render_item(b, os.path.splitext(b)[0] + ".qa.png", tile, samples)
        r, c = i // cols, i % cols
        y0 = th * (rows - 1 - r)                    # row 0 of the pixel array is the bottom of the image
        sheet[y0:y0 + th, c * tw:(c + 1) * tw] = px
    S.write_png(out_png, sheet)
    return len(blends)


def main(argv):
    import argparse
    ap = argparse.ArgumentParser()
    ap.add_argument("items")
    ap.add_argument("--out", required=True)
    ap.add_argument("--cols", type=int, default=4)
    ap.add_argument("--tile", default="360x300")
    ap.add_argument("--samples", type=int, default=24)
    a = ap.parse_args(argv)
    w, h = (int(v) for v in a.tile.split("x"))
    print("RENDERED", grid(a.items, a.out, a.cols, (w, h), a.samples))


if __name__ == "__main__" and "--" in sys.argv:
    main(sys.argv[sys.argv.index("--") + 1:])
