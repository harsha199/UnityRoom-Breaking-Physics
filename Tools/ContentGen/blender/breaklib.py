# breaklib.py - turn a Poly Haven FBX into an intact + fractured FBX pair for the Rage Room kit
# (Tools > Rage Room > 3. Build Breakable From Selection). Blender 4.0, run headless.
#
# Fracture = Voronoi cells (Cell Fracture's own cell maths) cut out of the mesh with the EXACT boolean, so hollow
# shapes (vases, globes) and thick shells break correctly. Each piece lies inside its own convex cell, so the convex
# colliders Unity builds for the pieces never overlap at spawn. Cut faces get an interior material with box-projected UVs.
import bpy, bmesh, math, os, sys
import numpy as np
from mathutils import Vector, Matrix
import addon_utils

addon_utils.enable("object_fracture_cell", default_set=False)
from object_fracture_cell.fracture_cell_calc import points_as_bmesh_cells  # noqa: E402

C = bpy.context
INTERIOR_PREFIX = "Interior_"


# ------------------------------------------------------------------------------------------------ scene helpers

def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def link(ob):
    C.scene.collection.objects.link(ob)
    return ob


def remove(*objs):
    for ob in objs:
        if ob is None:
            continue
        me = ob.data if ob.type == "MESH" else None
        bpy.data.objects.remove(ob, do_unlink=True)
        if me is not None and me.users == 0:
            bpy.data.meshes.remove(me)


def select_only(*objs):
    for ob in C.scene.objects:
        ob.select_set(False)
    for ob in objs:
        ob.select_set(True)
    if objs:
        C.view_layer.objects.active = objs[0]


def import_fbx(path):
    before = set(C.scene.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    return [o for o in C.scene.objects if o not in before]


def bake(objs, keep=None):
    """World-space copies of the mesh objects (parents, armature poses and modifiers applied), at identity transforms.
    Everything in objs is removed afterwards (armatures, curves, empties too)."""
    C.view_layer.update()
    dg = C.evaluated_depsgraph_get()
    out = []
    for ob in objs:
        if ob.type != "MESH" or (keep is not None and not keep(ob)):
            continue
        me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
        if len(me.polygons) == 0:
            bpy.data.meshes.remove(me)
            continue
        m = ob.matrix_world.copy()
        me.transform(m)
        if m.determinant() < 0:
            me.flip_normals()
        new = link(bpy.data.objects.new(ob.name, me))
        out.append(new)
    for ob in objs:
        bpy.data.objects.remove(ob, do_unlink=True)
    for ob in out:  # names freed by the removal
        ob.name = ob.data.name = ob.name.split(".")[0]
    return out


def dup(ob, name=None):
    new = ob.copy()
    new.data = ob.data.copy()
    new.modifiers.clear()
    link(new)
    if name:
        new.name = new.data.name = name
    return new


def join(objs, name):
    objs = [o for o in objs if o is not None]
    if len(objs) == 1:
        objs[0].name = objs[0].data.name = name
        return objs[0]
    select_only(*objs)
    bpy.ops.object.join()
    ob = C.view_layer.objects.active
    ob.name = ob.data.name = name
    return ob


def apply_matrix(ob, m):
    ob.data.transform(m)
    if m.determinant() < 0:
        ob.data.flip_normals()


def islands(ob):
    """Splits a mesh object into one object per loose part."""
    select_only(ob)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.separate(type="LOOSE")
    bpy.ops.object.mode_set(mode="OBJECT")
    return list(C.selected_objects)


def coords(ob):
    me = ob.data
    co = np.empty(len(me.vertices) * 3, dtype=np.float64)
    me.vertices.foreach_get("co", co)
    co = co.reshape(-1, 3)
    if ob.matrix_world != Matrix():
        mw = np.array(ob.matrix_world)
        co = co @ mw[:3, :3].T + mw[:3, 3]
    return co


def bounds(*objs):
    co = np.vstack([coords(o) for o in objs])
    return Vector(co.min(0)), Vector(co.max(0))


def centre(*objs):
    lo, hi = bounds(*objs)
    return (lo + hi) / 2


def size(*objs):
    lo, hi = bounds(*objs)
    return hi - lo


def tris(ob):
    return sum(len(p.vertices) - 2 for p in ob.data.polygons)


def volume(ob):
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bm.transform(ob.matrix_world)
    v = abs(bm.calc_volume(signed=False))
    bm.free()
    return v


def open_edges(ob):
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    n = sum(1 for e in bm.edges if len(e.link_faces) != 2)
    bm.free()
    return n


def close_holes(ob, max_sides=64):
    """Caps open boundary loops (e.g. table legs modelled without end faces) so pieces are closed solids."""
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.holes_fill(bm, edges=bm.edges, sides=max_sides)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(ob.data)
    bm.free()


def bridge_rims(ob):
    """Closes a thick shell whose inner and outer surfaces end in two separate rim loops (a glass globe's neck):
    bridges the two loops. Returns True if the mesh is closed afterwards."""
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    rim = [e for e in bm.edges if len(e.link_faces) == 1]
    if rim:
        try:
            bmesh.ops.bridge_loops(bm, edges=rim)
        except Exception as ex:  # not two matching loops
            print("bridge_rims:", ex)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(ob.data)
    bm.free()
    return open_edges(ob) == 0


def solidify(ob, thickness, offset=-1.0, material_offset=0):
    """Gives a surface thickness. material_offset > 0 puts the new inner faces (and rims) on a later material slot."""
    mod = ob.modifiers.new("solid", "SOLIDIFY")
    mod.thickness = thickness
    mod.offset = offset
    mod.use_even_offset = True
    mod.use_quality_normals = True
    mod.material_offset = material_offset
    mod.material_offset_rim = material_offset
    apply_modifiers(ob)


def apply_modifiers(ob):
    C.view_layer.update()
    dg = C.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
    ob.modifiers.clear()
    old = ob.data
    ob.data = me
    me.name = ob.name
    if old.users == 0:
        bpy.data.meshes.remove(old)


# ------------------------------------------------------------------------------------------------ materials

def interior_material(kind, tex_dir, roughness=0.8):
    name = INTERIOR_PREFIX + kind
    mat = bpy.data.materials.get(name)
    if mat is not None:
        return mat
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = bpy.data.images.load(os.path.join(tex_dir, name + ".png"), check_existing=True)
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = roughness
    return mat


def is_interior(mat):
    return mat is not None and mat.name.startswith(INTERIOR_PREFIX)


# ------------------------------------------------------------------------------------------------ points

def surface_samples(ob, count, rng):
    """Area-weighted random points on the surface."""
    me = ob.data
    me.calc_loop_triangles()
    co = coords(ob)
    tri = np.array([t.vertices[:] for t in me.loop_triangles], dtype=np.int64)
    a, b, c = co[tri[:, 0]], co[tri[:, 1]], co[tri[:, 2]]
    area = 0.5 * np.linalg.norm(np.cross(b - a, c - a), axis=1)
    pick = rng.choice(len(tri), size=count, p=area / area.sum())
    u, v = rng.random(count), rng.random(count)
    flip = u + v > 1
    u[flip], v[flip] = 1 - u[flip], 1 - v[flip]
    return a[pick] + (b[pick] - a[pick]) * u[:, None] + (c[pick] - a[pick]) * v[:, None]


def _spans(objs, yz):
    """For rays along +X through each (y, z): [(ray index, x0, x1)] where the meshes enclose space, overlaps counted
    once (the winding number goes up entering a face and down leaving one; inside where it is >= 1)."""
    from mathutils.bvhtree import BVHTree
    verts, polys = [], []
    for ob in objs:
        base = len(verts)
        mw = ob.matrix_world
        verts += [mw @ v.co for v in ob.data.vertices]
        polys += [[base + i for i in p.vertices] for p in ob.data.polygons]
    if not polys:
        return []
    tree = BVHTree.FromPolygons(verts, polys)
    x_start = bounds(*objs)[0].x - 0.01
    d = Vector((1.0, 0.0, 0.0))
    out = []
    for r, (y, z) in enumerate(yz):
        o = Vector((x_start, y, z))
        w, start = 0, None
        while True:
            loc, nor, _, _ = tree.ray_cast(o, d)
            if loc is None:
                break
            w2 = w + (1 if nor.dot(d) < 0 else -1)
            if w < 1 <= w2:
                start = loc.x
            elif w2 < 1 <= w and start is not None:
                out.append((r, start, loc.x))
            w = w2
            # mathutils vectors are 32-bit: past ~0.84 m from the origin a 1e-7 step rounds to nothing and the ray
            # would hit the same face forever (a 2 m bed). Step on until x really moves.
            step = 1e-7
            nxt = loc + d * step
            while nxt.x <= loc.x:
                step *= 2.0
                nxt = loc + d * step
            o = nxt
    return out


def inside_intervals(objs, rays):
    """Inside spans on a rays x rays grid of X rays over Y-Z: ([(y, z, x0, x1)], dy, dz)."""
    lo, hi = bounds(*objs)
    dy, dz = (hi.y - lo.y) / rays, (hi.z - lo.z) / rays
    yz = [(lo.y + (j + 0.5) * dy, lo.z + (k + 0.5) * dz) for j in range(rays) for k in range(rays)]
    return [(yz[r][0], yz[r][1], x0, x1) for r, x0, x1 in _spans(objs, yz)], dy, dz


def inside_samples(objs, rng, rays=2500, per_ray=24):
    """Random points filling the enclosed space (overlaps once), unbiased: X rays at random Y-Z positions, and along
    each inside span points at jittered even steps. Returns (points, volume each stands for, ray index of each)."""
    lo, hi = bounds(*objs)
    yz = np.column_stack([lo.y + (hi.y - lo.y) * rng.random(rays), lo.z + (hi.z - lo.z) * rng.random(rays)])
    area = (hi.y - lo.y) * (hi.z - lo.z) / rays
    step = max(hi.x - lo.x, 1e-9) / per_ray
    pts, vol, ray = [], [], []
    for r, x0, x1 in _spans(objs, yz):
        n = max(1, int(math.ceil((x1 - x0) / step)))
        dx = (x1 - x0) / n
        xs = x0 + (np.arange(n) + rng.random(n)) * dx
        pts += [(x, yz[r][0], yz[r][1]) for x in xs]
        vol += [dx * area] * n
        ray += [r] * n
    return (np.array(pts, dtype=np.float64).reshape(-1, 3), np.array(vol, dtype=np.float64),
            np.array(ray, dtype=np.int64))


def volume_samples(ob, count, rng):
    """Random points inside a closed mesh (rejection sampling in its bounding box)."""
    lo, hi = bounds(ob)
    lo, hi = np.array(lo), np.array(hi)
    out = []
    inv = ob.matrix_world.inverted()
    tries = 0
    while len(out) < count and tries < count * 200:
        tries += 1
        p = Vector(lo + (hi - lo) * rng.random(3))
        ok, loc, nor, _ = ob.closest_point_on_mesh(inv @ p)
        if ok and (loc - inv @ p).dot(nor) > 0:
            out.append(np.array(p))
    return np.array(out)


def spaced(candidates, count, rng, stretch=(1.0, 1.0, 1.0), min_dist=None):
    """Picks up to `count` points at least min_dist apart (Poisson-disk dart throwing), measured after `stretch`.
    Without min_dist, it searches for the largest spacing that still yields `count` points."""
    s = np.array(stretch)
    pts = candidates * s
    order = rng.permutation(len(pts))

    def pick(d):
        chosen = []
        d2 = d * d
        for i in order:
            p = pts[i]
            if all(((q - p) ** 2).sum() >= d2 for q in chosen):
                chosen.append(p)
                if len(chosen) == count:
                    break
        return chosen

    if min_dist is not None:
        chosen = pick(min_dist)
    else:
        span = np.linalg.norm(pts.max(0) - pts.min(0))
        d = span
        chosen = pick(d)
        while len(chosen) < count and d > span * 0.005:
            d *= 0.9
            chosen = pick(d)
    return np.array(chosen) / s


# ------------------------------------------------------------------------------------------------ fracture

def cell_hulls(ob, points, stretch=(1.0, 1.0, 1.0), margin=0.0007):
    """Voronoi cells around the points, clipped to the object's bounds. `stretch` > 1 on an axis makes the cells
    SHORTER along it; < 1 makes them longer (0.25 along the grain gives wood splinters 4x as long as they are wide)."""
    s = Vector(stretch)
    verts = [Vector(v) * 1 for v in coords(ob)]
    verts = [Vector((v.x * s.x, v.y * s.y, v.z * s.z)) for v in verts]
    pts = [Vector((p[0] * s.x, p[1] * s.y, p[2] * s.z)) for p in points]
    cells = points_as_bmesh_cells(verts, pts, margin_bounds=0.02, margin_cell=margin)
    # The cell corners come back relative to their point (the add-on places each cell object at its point).
    return [[Vector(((v.x + c.x) / s.x, (v.y + c.y) / s.y, (v.z + c.z) / s.z)) for v in cv] for c, cv in cells]


def hull_object(points, mat, tile=0.25, name="cell"):
    bm = bmesh.new()
    vs = [bm.verts.new(p) for p in points]
    res = bmesh.ops.convex_hull(bm, input=vs, use_existing_faces=False)
    junk = list({g for g in res["geom_interior"] + res["geom_unused"] if isinstance(g, bmesh.types.BMVert)})  # a vert can be in both lists
    if junk:
        bmesh.ops.delete(bm, geom=junk, context="VERTS")
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    uv = bm.loops.layers.uv.new("UVMap")
    for f in bm.faces:
        n = f.normal
        ax = max(range(3), key=lambda i: abs(n[i]))
        a, b = ((1, 2), (0, 2), (0, 1))[ax]
        for loop in f.loops:
            loop[uv].uv = (loop.vert.co[a] / tile, loop.vert.co[b] / tile)
        f.smooth = False
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    me.materials.append(mat)
    return link(bpy.data.objects.new(name, me))


def boolean(target, cutter, operation="INTERSECT", hole_tolerant=False, solver="EXACT", use_self=False):
    """A new object: target (op) cutter (exact solver unless solver="FAST"), cut faces take the cutter's material and UVs. None if empty."""
    piece = dup(target)
    mod = piece.modifiers.new("cut", "BOOLEAN")
    mod.operation = operation
    mod.solver = solver
    mod.object = cutter
    mod.material_mode = "TRANSFER"
    if solver == "EXACT":
        mod.use_hole_tolerant = hole_tolerant
        mod.use_self = use_self
    apply_modifiers(piece)
    if len(piece.data.polygons) == 0:
        remove(piece)
        return None
    return piece


def shatter(ob, points, mat, stretch=(1.0, 1.0, 1.0), margin=0.0007, hole_tolerant=False, tile=0.25):
    """Cuts ob into one piece per Voronoi cell. Returns the pieces (ob itself is kept)."""
    pieces = []
    for cell in cell_hulls(ob, points, stretch, margin):
        if len(cell) < 4:
            continue
        cutter = hull_object(cell, mat, tile)
        piece = boolean(ob, cutter, "INTERSECT", hole_tolerant)
        remove(cutter)
        if piece is not None:
            pieces.append(piece)
    return pieces


def _box_uvs(bm, tile):
    uv = bm.loops.layers.uv.get("UVMap") or bm.loops.layers.uv.new("UVMap")
    for f in bm.faces:
        nn = f.normal
        ax = max(range(3), key=lambda i: abs(nn[i]))
        a, c = ((1, 2), (0, 2), (0, 1))[ax]
        for loop in f.loops:
            loop[uv].uv = (loop.vert.co[a] / tile, loop.vert.co[c] / tile)
        f.smooth = False


def cut_surface(point, normal, extent, jag=0.0, cell=0.012, rng=None):
    """A square grid in the plane (point, normal), extent metres from the centre each way. With jag > 0 each inner
    vertex moves up to +-jag along the normal: a snapped, splintery break instead of a saw cut."""
    n = Vector(normal).normalized()
    t = n.orthogonal().normalized()
    b = n.cross(t).normalized()
    k = 1 if jag <= 0 else max(2, min(60, int(2 * extent / cell)))
    grid = []
    for i in range(k + 1):
        row = []
        for j in range(k + 1):
            u = (i / k - 0.5) * 2 * extent
            v = (j / k - 0.5) * 2 * extent
            off = (rng.random() - 0.5) * 2 * jag if (jag > 0 and 0 < i < k and 0 < j < k) else 0.0
            row.append(Vector(point) + t * u + b * v + n * off)
        grid.append(row)
    return grid, n


def slab_from_surface(grid, direction, depth, mat, shift, tile=0.25):
    """A closed solid: the grid surface moved by `shift`, extruded `depth` along `direction`."""
    bm = bmesh.new()
    k = len(grid) - 1
    vs = [[bm.verts.new(p + shift) for p in row] for row in grid]
    for i in range(k):
        for j in range(k):
            bm.faces.new((vs[i][j], vs[i + 1][j], vs[i + 1][j + 1], vs[i][j + 1]))
    geom = bmesh.ops.extrude_face_region(bm, geom=list(bm.faces))
    top = [g for g in geom["geom"] if isinstance(g, bmesh.types.BMVert)]
    bmesh.ops.translate(bm, verts=top, vec=direction * depth)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    _box_uvs(bm, tile)
    me = bpy.data.meshes.new("half")
    bm.to_mesh(me)
    bm.free()
    me.materials.append(mat)
    return link(bpy.data.objects.new("half", me))


def split(ob, point, normal, mat, jag=0.0, rng=None, gap=0.0014, cell=0.012):
    """Cuts ob in two along a (jagged) plane. Both halves share the same jagged surface, gap apart.
    Returns (part on the normal side, the other part); either may be None."""
    extent = max(size(ob)) * 0.75 + 0.05
    grid, n = cut_surface(point, normal, extent, jag, cell, rng)
    a_cut = slab_from_surface(grid, n, extent * 2, mat, n * gap / 2)
    b_cut = slab_from_surface(grid, -n, extent * 2, mat, -n * gap / 2)
    a = boolean(ob, a_cut, "INTERSECT")
    b = boolean(ob, b_cut, "INTERSECT")
    remove(a_cut, b_cut)
    return a, b


def avg_normal(ob):
    n = Vector()
    for p in ob.data.polygons:
        n += p.normal * p.area
    return n.normalized() if n.length > 0 else Vector((0, 0, 1))


def box_uv_material(ob, material_names, tile=0.25):
    """Box-projected UVs for the faces using the given materials (e.g. the inside of a solidified shell)."""
    idx = {k for k, m in enumerate(ob.data.materials) if m and m.name in material_names}
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    uv = bm.loops.layers.uv.get("UVMap") or bm.loops.layers.uv.active
    for f in bm.faces:
        if f.material_index not in idx:
            continue
        nn = f.normal
        ax = max(range(3), key=lambda i: abs(nn[i]))
        a, c = ((1, 2), (0, 2), (0, 1))[ax]
        for loop in f.loops:
            loop[uv].uv = (loop.vert.co[a] / tile, loop.vert.co[c] / tile)
        f.smooth = False
    bm.to_mesh(ob.data)
    bm.free()


def hollow(ob, thickness, inner_mat, tile=0.25):
    """A new object: ob minus a copy of itself shrunk by `thickness` on every side (fine for box-like shells such as
    a TV cabinet). Unlike Solidify, this can't fold small bevels into themselves. The inside takes inner_mat."""
    c, s = centre(ob), size(ob)
    inner = dup(ob)
    f = [max(0.05, 1 - 2 * thickness / max(x, 1e-6)) for x in s]
    m = Matrix.Translation(c) @ Matrix.Diagonal(Vector(f)).to_4x4() @ Matrix.Translation(-c)
    apply_matrix(inner, m)
    inner.data.materials.clear()
    inner.data.materials.append(inner_mat)
    for poly in inner.data.polygons:
        poly.material_index = 0
    box_uv_material(inner, {inner_mat.name}, tile)
    shell = boolean(ob, inner, "DIFFERENCE")
    remove(inner)
    return shell


def translate(objs, v):
    for ob in objs:
        apply_matrix(ob, Matrix.Translation(v))


def scale_about_origin(objs, f):
    for ob in objs:
        apply_matrix(ob, Matrix.Scale(f, 4))


# ------------------------------------------------------------------------------------------------ tidy pieces

def piece_volume(p):
    """Exactly what the Unity builder measures (BreakableBuilder.MeasureVolume): the signed-tetrahedra volume about
    the bounding-box centre; if that is ~0 or bigger than the box, half the box instead."""
    me = p.data
    me.calc_loop_triangles()
    co = coords(p)
    lo, hi = co.min(0), co.max(0)
    o = (lo + hi) / 2
    tri = np.array([t.vertices[:] for t in me.loop_triangles], dtype=np.int64)
    a, b, c = co[tri[:, 0]] - o, co[tri[:, 1]] - o, co[tri[:, 2]] - o
    v = abs(np.einsum("ij,ij->i", a, np.cross(b, c)).sum()) / 6.0
    box = float(np.prod(hi - lo))
    if v <= 1e-12 or v > box * 1.01:
        return max(box * 0.5, 1e-9)
    return float(v)


def separate_loose(pieces):
    out = []
    for p in pieces:
        out.extend(islands(p))
    return out


def merge_small(pieces, min_fraction):
    """Merges every piece below min_fraction of the total (as the builder measures it) into its nearest neighbour,
    so nothing that should stay a physics body turns into particles (the kit's 'Small Fragment Fraction')."""
    pieces = list(pieces)
    while len(pieces) > 2:
        vols = {p.name: piece_volume(p) for p in pieces}
        total = sum(vols.values())
        small = [p for p in pieces if vols[p.name] < min_fraction * total]
        if not small:
            break
        s = min(small, key=lambda p: vols[p.name])
        cs = centre(s)
        others = [p for p in pieces if p is not s]
        target = min(others, key=lambda p: (centre(p) - cs).length)
        merged = join([target, s], target.name)
        pieces = [p for p in others if p is not target] + [merged]
    return pieces


def attach(parts, pieces):
    """Joins each small part (a knob, a foot, a rivet) to the piece whose bounding-box centre is nearest to it."""
    pieces = list(pieces)
    for part in parts:
        cp = centre(part)
        target = min(pieces, key=lambda p: (centre(p) - cp).length)
        merged = join([target, part], target.name)
        pieces = [merged if p is target else p for p in pieces]
    return pieces


def finish(pieces, base_name):
    """Flat-shades the cut faces, marks the edges around them sharp, centres each piece's origin and names them."""
    out = []
    for i, p in enumerate(sorted(pieces, key=lambda o: (-centre(o).z, centre(o).x, centre(o).y))):
        me = p.data
        inner = {k for k, m in enumerate(me.materials) if is_interior(m)}
        if inner:
            bm = bmesh.new()
            bm.from_mesh(me)
            for f in bm.faces:
                if f.material_index in inner:
                    f.smooth = False
            for e in bm.edges:
                fs = e.link_faces
                if len(fs) == 2 and ((fs[0].material_index in inner) != (fs[1].material_index in inner)):
                    e.smooth = False
            bm.to_mesh(me)
            bm.free()
        me.use_auto_smooth = True
        name = f"{base_name}_piece_{i:02d}"
        p.name = me.name = name
        select_only(p)
        bpy.ops.object.origin_set(type="ORIGIN_CENTER_OF_VOLUME" if open_edges(p) == 0 else "ORIGIN_GEOMETRY", center="BOUNDS")
        out.append(p)
    return out


def clean_materials(objs):
    """Drops material slots no face uses (keeps the FBX tidy)."""
    for ob in objs:
        me = ob.data
        if len(me.materials) < 2:
            continue
        used = {p.material_index for p in me.polygons}
        keep = [k for k in range(len(me.materials)) if k in used] or [0]
        if len(keep) == len(me.materials):
            continue
        # rebuilt by name: Mesh.materials.pop() shifts the faces' indices itself, so shifting them here as well
        # moved faces onto the wrong material
        slots = list(me.materials)
        face_mat = [p.material_index for p in me.polygons]
        new_index = {old: new for new, old in enumerate(keep)}
        me.materials.clear()
        for k in keep:
            me.materials.append(slots[k])
        for p, old in zip(me.polygons, face_mat):
            p.material_index = new_index.get(old, 0)


# ------------------------------------------------------------------------------------------------ export

def export_fbx(objs, path):
    clean_materials(objs)
    select_only(*objs)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH"},
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
        axis_forward="-Z", axis_up="Y", use_mesh_modifiers=True, mesh_smooth_type="OFF",
        use_tspace=False, use_custom_props=False, add_leaf_bones=False, bake_anim=False,
        path_mode="RELATIVE", embed_textures=False, use_triangles=False, use_mesh_edges=False,
        colors_type="NONE")


def report(intact, pieces):
    vt = volume(intact)
    vs = [volume(p) for p in pieces]
    closed = sum(1 for p in pieces if open_edges(p) == 0)
    lo_i, hi_i = bounds(intact)
    lo_f, hi_f = bounds(*pieces)
    print(f"REPORT intact tris={tris(intact)} vol={vt:.5f} size={tuple(round(x, 3) for x in hi_i - lo_i)}")
    print(f"REPORT pieces={len(pieces)} closed={closed} tris={sum(tris(p) for p in pieces)} "
          f"vol={sum(vs):.5f} smallest={min(vs):.6f} largest={max(vs):.6f}")
    pv = [piece_volume(p) for p in pieces]
    fr = sorted(v / sum(pv) for v in pv)
    print(f"REPORT builder_fractions min={fr[0]:.4f} below0.004={sum(1 for f in fr if f < 0.004)} below0.002={sum(1 for f in fr if f < 0.002)}")
    print(f"REPORT bounds_delta lo={tuple(round(x, 4) for x in lo_f - lo_i)} hi={tuple(round(x, 4) for x in hi_f - hi_i)}")
