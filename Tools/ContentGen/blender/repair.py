# repair.py - makes a scanned model a set of closed solids, island by island, keeping its look (spec 6.1 step 4).
#
# A Poly Haven glTF splits vertices at UV seams, and some parts are single-sided: a label, a glass pane, a pen clip.
# Fracture and mass need closed volumes, so each loose part (island) is, in order:
#   1. welded (seam splits joined), every shell turned to face outward, and a face repeated on the same corners (a sheet stored as two opposite
#      faces: Blender calls it closed, an FBX import keeps one face) is kept once, so it is treated as the sheet it is,
#   2. kept as it is if closed,
#   3. thin sheets (a pane, a label) are given thickness (solidify),
#   4. other open parts get their holes capped, if that leaves a real volume and the caps are small (a missing
#      base, not a label's whole outline),
#   5. still open: remeshed into a closed voxel proxy with the original's UVs and materials carried over,
#   6. a scrap too small to matter (under min_keep of the item's area) is dropped instead.
import math

import bpy
import bmesh
import numpy as np
from mathutils.bvhtree import BVHTree

import breaklib as bl

WELD = 1e-5


def weld(ob, dist=WELD):
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=dist)
    seen, twins = set(), []
    for f in bm.faces:
        key = frozenset(v.index for v in f.verts)
        if key in seen:
            twins.append(f)
        seen.add(key)
    if twins:
        bmesh.ops.delete(bm, geom=twins, context="FACES_ONLY")
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])   # every shell outward: a cut treats an inside-out
    bm.to_mesh(ob.data)                                     # shell as empty space and its volume goes missing
    bm.free()


def _open(bm):
    return sum(1 for e in bm.edges if len(e.link_faces) != 2)


def _area(ob):
    return sum(p.area for p in ob.data.polygons)


def _extent(ob):
    lo, hi = bl.bounds(ob)
    return hi - lo


GROW_MAX = 0.01   # metres a repair may push a part past its own bounds (a sheet's thickness is 2 mm)


def _bm_bounds(bm):
    if not bm.verts:
        return np.zeros(3), np.zeros(3)
    co = np.array([v.co[:] for v in bm.verts])
    return co.min(axis=0), co.max(axis=0)


def _try(ob, fn):
    """Runs fn(bm) on a copy of ob's mesh; keeps the result if it is closed with a real volume. Returns True if kept."""
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    lo0, hi0 = _bm_bounds(bm)
    fn(bm)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    lo1, hi1 = _bm_bounds(bm)
    grew = max(np.max(lo0 - lo1), np.max(hi1 - hi0)) > GROW_MAX   # a sliver face solidified to kilometres
    ok = not grew and _open(bm) == 0 and abs(bm.calc_volume(signed=False)) > 1e-10
    if ok:
        bm.to_mesh(ob.data)
    bm.free()
    return ok


FILL_MAX_SHARE = 0.35   # caps may add at most 35% of a part's own surface: a cup missing its base is a hole;
                        # a label or a shade whose whole outline would be capped is a sheet (solidify it instead)


def _fill(max_sides):
    def fn(bm):
        before = sum(f.calc_area() for f in bm.faces)
        res = bmesh.ops.holes_fill(bm, edges=bm.edges, sides=max_sides)
        added = sum(f.calc_area() for f in res["faces"])
        if added > FILL_MAX_SHARE * before:
            bmesh.ops.delete(bm, geom=res["faces"], context="FACES_ONLY")   # leaves it open, so _try rejects it
    return fn


def _solidify(thickness):
    def fn(bm):
        bmesh.ops.solidify(bm, geom=bm.faces[:], thickness=thickness)
    return fn


def voxel_proxy(ob, voxel):
    """Replaces ob's mesh with a closed voxel remesh of it, carrying over UVs (nearest face, interpolated) and each
    face's material. Returns True if the result is closed."""
    src = bl.dup(ob, ob.name + "_src")
    mod = ob.modifiers.new("vox", "REMESH")
    mod.mode = "VOXEL"
    mod.voxel_size = voxel
    mod.adaptivity = 0.0
    bl.apply_modifiers(ob)
    if len(ob.data.polygons) == 0:
        bl.remove(src)
        return False
    if src.data.uv_layers:
        if not ob.data.uv_layers:
            ob.data.uv_layers.new(name=src.data.uv_layers[0].name)
        dt = ob.modifiers.new("uv", "DATA_TRANSFER")
        dt.object = src
        dt.use_loop_data = True
        dt.data_types_loops = {"UV"}
        dt.loop_mapping = "POLYINTERP_NEAREST"
        bl.apply_modifiers(ob)
    for m in src.data.materials:
        ob.data.materials.append(m)
    bvh = BVHTree.FromObject(src, bpy.context.evaluated_depsgraph_get())
    src_mat = [p.material_index for p in src.data.polygons]
    for p in ob.data.polygons:
        hit = bvh.find_nearest(p.center)
        if hit[2] is not None:
            p.material_index = src_mat[hit[2]]
    bl.remove(src)
    return bl.open_edges(ob) == 0


def make_closed(ob, sheet_thickness=0.002, max_hole_sides=64, min_keep=0.01, voxel=None):
    """Closes ob in place, island by island (see the top of this file). Returns a report:
    {islands, closed, filled, solidified, proxied, dropped, failed}."""
    weld(ob)
    rep = dict(islands=0, closed=0, filled=0, solidified=0, proxied=0, dropped=0, failed=0)
    if bl.open_edges(ob) == 0:
        rep["islands"] = rep["closed"] = 1
        return rep
    name = ob.name
    total_area = _area(ob)
    size = _extent(ob)
    voxel = voxel or max(0.0008, min(0.004, max(size) / 250))
    parts = bl.islands(ob)
    keep = []
    rep["islands"] = len(parts)
    for p in parts:
        if bl.open_edges(p) == 0:
            rep["closed"] += 1
            keep.append(p)
            continue
        thin = min(_extent(p)) < 3 * sheet_thickness
        if thin and _try(p, _solidify(sheet_thickness)):
            rep["solidified"] += 1
        elif _try(p, _fill(max_hole_sides)):
            rep["filled"] += 1
        elif _try(p, _solidify(sheet_thickness)):
            rep["solidified"] += 1
        elif _area(p) < min_keep * total_area:
            rep["dropped"] += 1
            bl.remove(p)
            continue
        elif voxel_proxy(p, voxel):
            rep["proxied"] += 1
        else:
            rep["failed"] += 1
        keep.append(p)
    keep.sort(key=lambda o: o.name != name)    # join into the original object, so callers' references stay valid
    out = bl.join(keep, name) if keep else None
    if out is not None:
        bm = bmesh.new()
        bm.from_mesh(out.data)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.to_mesh(out.data)
        bm.free()
    rep["object"] = out
    return rep
