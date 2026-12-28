# fracture2.py - two-level Voronoi fracture for the 4.0 glue model (spec 6.2 "Fracture").
#
# First the item is cut into 5-10 big chunks, then each chunk into 4-8 pieces. Cells are Cell Fracture's own maths,
# cut out of the mesh with breaklib's EXACT boolean, so hollow and thick shapes break correctly and every piece lies
# inside its own convex cell. Each piece remembers its seed, its chunk's seed and the stretch (as custom properties),
# so bonds.find_bonds can find the glued faces exactly: bond_inputs(results) gives its arguments.
#
# Wood: grain_axis makes the cells 3x longer along the grain, by doing the Voronoi maths in a space squashed 3x
# along that axis.
import math
import bpy
import numpy as np
from mathutils import Vector

import breaklib as bl
from object_fracture_cell.fracture_cell_calc import points_as_bmesh_cells  # breaklib enables the add-on

MARGIN = 0.0001          # each cell shrinks 0.1 mm from its bisector planes...
GAP = 2 * MARGIN         # ...so neighbouring pieces sit 0.2 mm apart and convex colliders never overlap
GRAIN_STRETCH = 3.0
AXES = {"X": 0, "Y": 1, "Z": 2}


def stretch_for(grain_axis):
    """The per-axis scale the cell maths works in: 1/3 along the grain (cells come out 3x longer), else 1."""
    if grain_axis is None:
        return (1.0, 1.0, 1.0)
    k = AXES[grain_axis.upper()] if isinstance(grain_axis, str) else int(grain_axis)
    s = [1.0, 1.0, 1.0]
    s[k] = 1.0 / GRAIN_STRETCH
    return tuple(s)


def interior(material):
    """The cut-face material: a bpy Material as given, or 'Interior_<name>' for a name."""
    if isinstance(material, bpy.types.Material):
        return material
    name = bl.INTERIOR_PREFIX + str(material)
    return bpy.data.materials.get(name) or bpy.data.materials.new(name)


def plan_counts(total, chunks_range=(5, 10), per_chunk=(4, 8)):
    """How many pieces each chunk gets, adding up to `total`. Chunk count stays inside chunks_range unless the
    total is too small for it (food: 8-16 pieces make 2-4 chunks of 4) or too big (then chunks fill to per_chunk)."""
    lo_c, hi_c = chunks_range
    lo_p, hi_p = per_chunk
    n = round(total / ((lo_p + hi_p) / 2))
    n = min(max(n, lo_c), hi_c)
    n = max(n, math.ceil(total / hi_p))
    n = max(1, min(n, total // max(1, lo_p)))
    base, extra = divmod(total, n)
    return [base + 1 if i < extra else base for i in range(n)]


def _cells(ob, seeds, stretch):
    """[(seed index, cell corners in world space)] for the seeds' Voronoi cells over ob's bounds, each cell shrunk
    at most MARGIN from its bisector planes in world space (the margin is MARGIN x the smallest stretch in the
    stretched space, so wood's cells, 3x longer along the grain, do not open 3x wider gaps across it)."""
    s = Vector(stretch)
    verts = [Vector((v[0] * s.x, v[1] * s.y, v[2] * s.z)) for v in bl.coords(ob)]
    pts = [Vector((p[0] * s.x, p[1] * s.y, p[2] * s.z)) for p in seeds]
    out = []
    for c, cv in points_as_bmesh_cells(verts, pts, margin_bounds=0.02, margin_cell=MARGIN * min(stretch)):
        k = min(range(len(pts)), key=lambda i: (pts[i] - c).length_squared)
        out.append((k, [Vector(((v.x + c.x) / s.x, (v.y + c.y) / s.y, (v.z + c.z) / s.z)) for v in cv]))
    return out


def _tag(piece, seed, stretch, chunk=None, chunk_seed=None):
    piece["rr_seed"] = [float(x) for x in seed]
    piece["rr_stretch"] = [float(x) for x in stretch]
    if chunk is not None:
        piece["rr_chunk"] = int(chunk)
        piece["rr_chunk_seed"] = [float(x) for x in chunk_seed]


CUT_MODES = (("EXACT", False), ("FAST", False), ("EXACT", True))
CUT_TOLERANCE = 0.15     # a cut is trusted within 15% of its cell's expected volume (or 3 sigma of the sampling)


def expected_volumes(ob, seeds, stretch=(1.0, 1.0, 1.0)):
    """[(volume, relative tolerance)] per seed: the part of ob's enclosed space (overlapping shells counted once, as
    a cut sees them) nearest that seed in the stretched space, i.e. inside its Voronoi cell, from unbiased random
    inside points; the tolerance widens for cells few of the random rays cross."""
    pts, vol, ray = bl.inside_samples([ob], np.random.default_rng(0))
    if len(pts) == 0:
        return [None] * len(seeds)
    s = np.array(stretch)
    sd = np.asarray(seeds, dtype=np.float64) * s
    near = np.empty(len(pts), dtype=np.int64)
    for a in range(0, len(pts), 20000):
        q = pts[a:a + 20000] * s
        near[a:a + 20000] = np.argmin(((q[:, None, :] - sd[None, :, :]) ** 2).sum(-1), axis=1)
    out = []
    for k in range(len(seeds)):
        m = near == k
        n_rays = len(np.unique(ray[m]))
        out.append((float(vol[m].sum()), max(CUT_TOLERANCE, 3 / math.sqrt(n_rays)) if n_rays else math.inf))
    return out


def choose_cut(results, expect):
    """results: [(closed, volume)] in the order tried; expect: (volume, relative tolerance) or None. The first
    closed result within tolerance, else the largest closed one that is not swollen past it, else None: a short
    cut shows up as the part's shortfall (and the part is re-cut from a voxel proxy); a swollen one would not."""
    closed = [i for i, (c, _) in enumerate(results) if c]
    if not closed:
        return None
    if expect is None:
        return closed[0]
    e, tol = expect
    for i in closed:
        if abs(results[i][1] - e) <= tol * e:
            return i
    short = [i for i in closed if results[i][1] <= (1 + tol) * e]
    return max(short, key=lambda i: results[i][1]) if short else None


def _cut(ob, cell, mat, expect=None):
    """ob inside one cell. Blender's exact boolean can return nothing, an open shell, or (resolving
    self-intersections) a swollen solid for a scan whose shells overlap or repeat (cream round a cake, a crate's
    doubled planks); each mode in CUT_MODES is tried until one is closed and near the cell's expected volume."""
    if len(cell) < 4:
        return None
    cutter = bl.hull_object(cell, mat)
    tried = []
    for solver, self_ in CUT_MODES:
        piece = bl.boolean(ob, cutter, "INTERSECT", solver=solver, use_self=self_)
        closed = piece is not None and bl.open_edges(piece) == 0
        tried.append((piece, closed, bl.volume(piece) if closed else 0.0))
        if closed and (expect is None or abs(tried[-1][2] - expect[0]) <= expect[1] * expect[0]):
            break
    k = choose_cut([t[1:] for t in tried], expect)
    keep = tried[k][0] if k is not None else None
    for piece, _, _ in tried:
        if piece is not None and piece is not keep:
            bl.remove(piece)
    if keep is not None and mat is not None:
        _mark_cut_faces(keep, cutter, mat)
    bl.remove(cutter)
    return keep


def _mark_cut_faces(piece, cutter, mat, dist=1e-5):
    """Gives every face lying on one of the cutter's planes, facing the same way, the inside material (the exact
    solver does this itself; the fast one leaves the cut faces with the item's own skin)."""
    mw = cutter.matrix_world
    planes = []
    for f in cutter.data.polygons:
        n = (mw.to_3x3() @ f.normal).normalized()
        planes.append((n, n.dot(mw @ f.center)))
    me = piece.data
    if mat.name not in [m.name for m in me.materials if m]:
        me.materials.append(mat)
    slot = [m.name if m else None for m in me.materials].index(mat.name)
    pw = piece.matrix_world
    for f in me.polygons:
        n = (pw.to_3x3() @ f.normal).normalized()
        c = pw @ f.center
        if any(n.dot(pn) >= 0.999 and abs(pn.dot(c) - d) <= dist for pn, d in planes):
            f.material_index = slot


def _solid_islands(piece):
    """Loose parts of a cut piece, dropping numerical dust (under 1 mm^3)."""
    out = []
    for isl in bl.islands(piece):
        if bl.volume(isl) < 1e-9:
            bl.remove(isl)
        else:
            out.append(isl)
    return out


def cut_cells(ob, seeds, material, stretch=(1.0, 1.0, 1.0)):
    """One level of Voronoi: ob cut into a piece per seed's cell (loose parts become separate pieces with the same
    seed). Returns [(piece, seed index)]; ob is kept."""
    mat = interior(material)
    out = []
    expect = expected_volumes(ob, seeds, stretch)
    for k, cell in _cells(ob, seeds, stretch):
        piece = _cut(ob, cell, mat, expect[k])
        if piece is None:
            continue
        for isl in _solid_islands(piece):
            _tag(isl, seeds[k], stretch)
            out.append((isl, k))
    return out


def fracture(ob, material, pieces_range, chunks_range=(5, 10), per_chunk=(4, 8), grain_axis=None, seed=0,
             chunk_from="volume"):
    """Two-level Voronoi fracture of a closed mesh. Returns [(piece, chunk id)], chunk ids 0..n-1; ob is kept.
    chunk_from="surface" puts the chunk seeds on the skin (melons, pumpkins: the rind splits into curved wedges
    first, then each wedge into pieces); "volume" spreads them through the inside."""
    rng = np.random.default_rng(seed)
    stretch = stretch_for(grain_axis)
    mat = interior(material)
    total = int(rng.integers(pieces_range[0], pieces_range[1] + 1))
    counts = plan_counts(total, chunks_range, per_chunk)
    if chunk_from == "surface":
        candidates = bl.surface_samples(ob, max(400, 80 * len(counts)), rng)
    else:
        candidates = bl.volume_samples(ob, max(400, 80 * len(counts)), rng)
    chunk_seeds = bl.spaced(candidates, len(counts), rng, stretch)
    results = []
    cid = 0
    if len(chunk_seeds) == 1:     # one chunk is the whole item (a Voronoi of one seed has no cell to cut with)
        cells = [(0, None)]
    else:
        expect = expected_volumes(ob, chunk_seeds, stretch)
        cells = _cells(ob, chunk_seeds, stretch)
    for k, cell in cells:
        chunk = bl.dup(ob) if cell is None else _cut(ob, cell, mat, expect[k])
        if chunk is None:
            continue
        m = counts[k] if k < len(counts) else counts[-1]
        parts = []
        if m > 1:
            inside = bl.volume_samples(chunk, max(200, 60 * m), rng)
            if len(inside) >= m:
                seeds = bl.spaced(inside, m, rng, stretch)
                parts = [(p, seeds[i]) for p, i in cut_cells(chunk, seeds, mat, stretch)]
        if parts:
            bl.remove(chunk)
        else:  # a chunk too small to split stays one piece (or one per loose part)
            parts = [(isl, chunk_seeds[k]) for isl in _solid_islands(chunk)]
        if not parts:
            continue
        for piece, s in parts:
            _tag(piece, s, stretch, cid, chunk_seeds[k])
            results.append((piece, cid))
        cid += 1
    return results


def bond_inputs(results):
    """Keyword arguments for bonds.find_bonds(pieces, **bond_inputs(results))."""
    chunks = [int(c) for _, c in results]
    chunk_seeds = [None] * (max(chunks) + 1)
    for p, c in results:
        if "rr_chunk_seed" in p:
            chunk_seeds[c] = tuple(p["rr_chunk_seed"])
    return dict(seeds=[tuple(p["rr_seed"]) for p, _ in results], margin=GAP, chunks=chunks,
                chunk_seeds=chunk_seeds, stretch=tuple(results[0][0]["rr_stretch"]))


def name_pieces(results, base):
    """Orders the pieces (chunk, then top to bottom, then x, y), names them <base>_piece_<000>, flat-shades the cut
    faces and puts each origin at its centre of volume. Returns the results in that order: the JSON's piece index."""
    def key(r):
        c = bl.centre(r[0])
        return (r[1], -round(c.z, 4), round(c.x, 4), round(c.y, 4))
    ordered = sorted(results, key=key)
    for p, _ in ordered:  # free the names first so no rename collides
        p.name = p.data.name = "rr_tmp_" + p.name
    for i, (p, _) in enumerate(ordered):
        name = f"{base}_piece_{i:03d}"
        p.name = p.data.name = name
        me = p.data
        inner = {k for k, m in enumerate(me.materials) if m is not None and bl.is_interior(m)}
        for f in me.polygons:
            if f.material_index in inner:
                f.use_smooth = False
        bl.select_only(p)
        bpy.ops.object.origin_set(type="ORIGIN_CENTER_OF_VOLUME" if bl.open_edges(p) == 0 else "ORIGIN_GEOMETRY",
                                  center="BOUNDS")
    return ordered
