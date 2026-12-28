# studio.py - the unicorn on a plain floor: whole, and taken apart.   python studio.py <out dir> whole|apart|side [percent] [samples]
import math, os, sys
import bpy
from mathutils import Matrix, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
import looks, unicorn as U
out, what = sys.argv[1], sys.argv[2]; pct, spp = int((sys.argv + ["100"] * 5)[3]), int((sys.argv[4:] + ["160"])[0])
looks.clear(); mats = looks.unicorn_mats()
k = U.build(mats, turn=float(os.environ.get("TURN", "1.0")), apart=1.0 if what == "apart" else 0.0)
print("PARTS", len(k.parts), U.count(k)); print("STRIDE", U.STRIDE * U.SCALE)
bpy.context.view_layer.update()
pts = [p["o"].matrix_world @ Vector(c) for p in k.parts for c in p["o"].bound_box]
lo, hi = [min(p[i] for p in pts) for i in range(3)], [max(p[i] for p in pts) for i in range(3)]
print("SIZE", [round(b - a, 3) for a, b in zip(lo, hi)], "z", round(lo[2], 3))
print("TRIS", sum(sum(len(f.vertices) - 2 for f in p["o"].data.polygons) for p in k.parts))
looks.backdrop(lo[2] - (0.10 if what == "apart" else 0.0))
if what == "whole": cam, at, lens = (1.95, -2.75, 1.25), (0.02, 0, .63), 52
elif what == "side": cam, at, lens = (0.05, -3.6, .80), (0.02, 0, .64), 58
else: cam, at, lens = (2.7, -4.3, 2.35), (0.0, -.05, .66), 60
looks.camera(cam, at, lens); looks.studio_light()
looks.render(os.path.join(out, "unicorn_%s.png" % what), 1600, 1100 if what != "apart" else 1200, pct, spp)
