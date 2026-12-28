# qa_model.py - checks an exported item the way Unity will see it, and renders the QA contact sheet.
#
#   check(item_dir, expect=None) -> list of problems (empty = pass), for every <item>.model.json in item_dir.
#       expect (optional): {"size": (x, y, z) Unity metres, "density": kg/m^3} for the real-size and mass checks.
#   contact_sheet(items, out_png): one row per item - whole, exploded pieces, a test cut.
# Both re-import the exported FBX files, so they clear the current Blender scene.
import glob
import json
import math
import os

import bpy
import bmesh
import numpy as np
from mathutils import Vector

import breaklib as bl
import bonds
import units

SMALL_TRIS, LARGE_TRIS, WEAPON_TRIS = 5000, 12000, 5000
LARGE_SIDE = 0.6        # m: an item whose longest side reaches this gets the large triangle budget
CUT_TRIS = 2000         # triangles one blade cut may slice (spec 6.3: 2 ms on an iPhone 12)
CUT_PRESETS = ("Food", "Plastic", "Cardboard")  # small things a blade cuts cleanly (spec 6.5): a middle cut must fit
SHELL_POLYS, SHELL_PARTS = 255, 6
SIZE_TOLERANCE = 0.02
VOLUME_TOLERANCE = 0.02
AXIS_TOLERANCE = 0.002  # m
UNION_RAYS = 160          # scanline grid per side for union_volume


def _fresh():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def _import(path):
    before = set(bpy.context.scene.objects)
    bpy.ops.import_scene.fbx(filepath=path, axis_forward="-Z", axis_up="Y")
    bpy.context.view_layer.update()
    return {o.name: o for o in bpy.context.scene.objects if o not in before and o.type == "MESH"}


def _convex(ob):
    """True when the mesh is its own convex hull (within 1% of volume)."""
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bm.transform(ob.matrix_world)
    own = abs(bm.calc_volume(signed=False))
    hull = bmesh.new()
    vs = [hull.verts.new(v.co) for v in bm.verts]
    bmesh.ops.convex_hull(hull, input=vs, use_existing_faces=False)
    hv = abs(hull.calc_volume(signed=False))
    bm.free()
    hull.free()
    return hv > 0 and abs(hv - own) <= 0.01 * hv


def _unity_size(objs):
    lo, hi = bl.bounds(*objs)
    a, b = units.unity_bounds(lo, hi)
    return a, b


def _graph_problems(g):
    n = len(g.get("pieces", []))
    out = []
    parent = list(range(n))

    def find(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i
    for k, b in enumerate(g.get("bonds", [])):
        if not (0 <= b["a"] < n and 0 <= b["b"] < n) or b["a"] == b["b"]:
            out.append(f"graph bond {k}: bad pieces {b['a']}-{b['b']}")
            continue
        parent[find(b["a"])] = find(b["b"])
    groups = len({find(i) for i in range(n)})
    if n and groups != 1:
        out.append(f"graph is not connected ({groups} separate groups)")
    return out


def check(item_dir, expect=None):
    models = sorted(glob.glob(os.path.join(item_dir, "*.model.json")))
    if not models:
        return [f"{item_dir}: no .model.json"]
    errors = []
    for mp in models:
        errors += _check_one(item_dir, mp, expect or {})
    return errors


def _check_one(item_dir, model_path, expect):
    try:
        m = json.load(open(model_path))
    except (OSError, ValueError) as e:
        return [f"{os.path.basename(model_path)}: unreadable ({e})"]
    iid = m.get("id", os.path.basename(model_path).split(".")[0])
    err = []

    def bad(msg):
        err.append(f"{iid}: {msg}")

    whole_file = iid + ".fbx"
    files = [whole_file]
    breakable = m.get("kind") == "breakable"
    if breakable:
        files += [m.get("pieces") or "", m.get("graph") or ""]
    for f in files:
        if not f or not os.path.exists(os.path.join(item_dir, f)):
            bad(f"{f or 'a listed file'} is missing")
    if err:
        return err

    # The whole item: visual meshes, shell and mass parts.
    _fresh()
    meshes = _import(os.path.join(item_dir, whole_file))
    shell_names = m.get("shell", [])
    part_names = [p["name"] for p in m.get("massParts", [])]
    for n in shell_names + part_names:
        if n not in meshes:
            bad(f"mesh '{n}' named in model.json is not in {whole_file}")
    if not 1 <= len(shell_names) <= SHELL_PARTS:
        bad(f"{len(shell_names)} shell parts (1-{SHELL_PARTS})")
    for n in shell_names:
        if n in meshes:
            polys = len(meshes[n].data.polygons)
            if polys > SHELL_POLYS:
                bad(f"shell '{n}' has {polys} polygons (<= {SHELL_POLYS})")
            if not _convex(meshes[n]):
                bad(f"shell '{n}' is not convex")
    for n in part_names:
        if n in meshes and bl.open_edges(meshes[n]):
            bad(f"mass part '{n}' is not closed")
    visual = [o for n, o in meshes.items() if n not in shell_names and n not in part_names]
    if not visual:
        bad(f"no visual mesh in {whole_file}")
        return err
    lo, hi = _unity_size(visual)
    size = [hi[a] - lo[a] for a in "xyz"]
    tris = sum(bl.tris(o) for o in visual)
    budget = WEAPON_TRIS if m.get("kind") == "weapon" else (LARGE_TRIS if max(size) >= LARGE_SIDE else SMALL_TRIS)
    if tris > budget:
        bad(f"{tris} triangles (budget {budget})")
    for a in "xyz":
        for key, got in (("boundsMin", lo[a]), ("boundsMax", hi[a])):
            if abs(m[key][a] - got) > SIZE_TOLERANCE * max(size) + 0.001:
                bad(f"{key}.{a} {m[key][a]:.4f} but the mesh reaches {got:.4f}")
    if "size" in expect:
        for k, a in enumerate("xyz"):
            want = expect["size"][k]
            if abs(size[k] - want) > SIZE_TOLERANCE * want:
                bad(f"size {a} {size[k]:.3f} m vs expected {want:.3f} m (over 2%)")
    whole_closed = all(bl.open_edges(o) == 0 for o in visual)
    whole_volume = shell_volume(visual) if whole_closed else None

    volume = whole_volume
    if breakable:
        union = union_volume(visual) if whole_volume else None
        volume = _check_pieces(item_dir, m, whole_volume, union, bad)
    if "density" in expect and volume:
        mass = volume * expect["density"]
        lo_m, hi_m = m["massRange"]
        if not lo_m <= mass <= hi_m:
            bad(f"mass {mass:.3f} kg (volume x {expect['density']} kg/m3) outside massRange {m['massRange']}")
    return err


def cut_triangles(pieces):
    """The most triangles a straight cut through the middle would slice, as the game counts them: of the three planes
    through the pieces' centre, square to the axes, the one whose crossed pieces (bounds straddling it) have the most."""
    lo, hi = bl.bounds(*pieces)
    mid = (lo + hi) / 2
    worst = 0
    for a in range(3):
        n = 0
        for ob in pieces:
            plo, phi = bl.bounds(ob)
            if plo[a] < mid[a] < phi[a]:
                n += bl.tris(ob)
        worst = max(worst, n)
    return worst


def shell_volume(objs):
    """Every closed shell's own volume, summed: |signed volume| per connected shell, so a scan's inside-out shell
    adds its volume instead of cancelling another's (the most the pieces can hold: overlaps counted twice)."""
    total = 0.0
    for ob in objs:
        me = ob.data
        me.calc_loop_triangles()
        co = np.array([ob.matrix_world @ v.co for v in me.vertices], dtype=np.float64).reshape(-1, 3)
        tri = np.array([t.vertices[:] for t in me.loop_triangles], dtype=np.int64).reshape(-1, 3)
        if len(tri) == 0:
            continue
        parent = list(range(len(co)))

        def find(i):
            while parent[i] != i:
                parent[i] = parent[parent[i]]
                i = parent[i]
            return i
        for e in me.edges:
            a, b = find(e.vertices[0]), find(e.vertices[1])
            if a != b:
                parent[a] = b
        comp = np.array([find(t[0]) for t in tri])
        o = co.mean(0)
        a, b, c = co[tri[:, 0]] - o, co[tri[:, 1]] - o, co[tri[:, 2]] - o
        v6 = np.einsum("ij,ij->i", a, np.cross(b, c))
        for k in np.unique(comp):
            total += abs(v6[comp == k].sum()) / 6.0
    return total


def union_volume(objs, rays=UNION_RAYS):
    """The volume the meshes enclose with overlaps counted once (a scan's cream round its cake, a solidified sheet
    folding through itself): see breaklib.inside_intervals."""
    spans, dy, dz = bl.inside_intervals(objs, rays)
    return sum(x1 - x0 for _, _, x0, x1 in spans) * dy * dz


def _area(mw, me, poly):
    co = [mw @ me.vertices[i].co for i in poly.vertices]
    return sum(((co[i] - co[0]).cross(co[i + 1] - co[0])).length / 2 for i in range(1, len(co) - 1))


def pieces_volume_ok(total, signed, union, gap, tol=VOLUME_TOLERANCE):
    """The pieces hold at least the union (overlaps counted once) less the designed gaps, and at most every shell
    summed; a scan with inside-out shells can have its union above the signed sum, so the band runs between the
    smaller and the larger of the two."""
    lo, hi = min(union, signed), max(union, signed)
    return lo * (1 - tol) - gap <= total <= hi * (1 + tol)


def _check_pieces(item_dir, m, whole_volume, union, bad):
    import fracture2     # each cut face sits fracture2.MARGIN inside its cell: that sliver is missing by design
    try:
        g = json.load(open(os.path.join(item_dir, m["graph"])))
    except (OSError, ValueError) as e:
        bad(f"{m['graph']} unreadable ({e})")
        return None
    for p in _graph_problems(g):
        bad(p)
    _fresh()
    meshes = _import(os.path.join(item_dir, m["pieces"]))
    names = [p["name"] for p in g["pieces"]]
    for n in names:
        if n not in meshes:
            bad(f"piece '{n}' is in {m['graph']} but not in {m['pieces']}")
    for n in meshes:
        if n not in names:
            bad(f"mesh '{n}' in {m['pieces']} is not in {m['graph']}")
    total = 0.0
    worst = 0.0
    cut_area = 0.0
    for p in g["pieces"]:
        ob = meshes.get(p["name"])
        if ob is None:
            continue
        if bl.open_edges(ob):
            bad(f"piece '{p['name']}' is not closed")
        vol, cen = bonds.volume_centroid(ob)
        total += vol
        inner = {k for k, mat in enumerate(ob.data.materials) if bl.is_interior(mat)}
        mw = ob.matrix_world
        cut_area += sum(_area(mw, ob.data, poly) for poly in ob.data.polygons if poly.material_index in inner)
        u = units.to_unity(cen)
        worst = max(worst, math.dist(u, (p["centroid"]["x"], p["centroid"]["y"], p["centroid"]["z"])))
    if m.get("material") in CUT_PRESETS:
        n = cut_triangles([meshes[x] for x in names if x in meshes])
        if n > CUT_TRIS:
            bad(f"a cut through the middle slices {n} triangles (a blade slices at most {CUT_TRIS}: decimate it)")
    if worst > AXIS_TOLERANCE:
        bad(f"piece centroids differ from {m['graph']} by up to {worst * 1000:.1f} mm (axis check, <= 2 mm)")
    if whole_volume and not pieces_volume_ok(total, whole_volume, union, cut_area * fracture2.MARGIN):
        bad(f"pieces' volume {total * 1e6:.2f} cm3 vs whole {whole_volume * 1e6:.2f} cm3 (overlaps once: "
            f"{union * 1e6:.2f} cm3; cut gaps {cut_area * fracture2.MARGIN * 1e6:.2f} cm3; 2% tolerance)")
    return total


# ------------------------------------------------------------------------------------------------ contact sheet

def _scene_for(objs, tile, samples):
    sc = bpy.context.scene
    lo, hi = bl.bounds(*objs)
    mid, size = (lo + hi) / 2, hi - lo
    cam_d = bpy.data.cameras.new("cam")
    cam_d.type = "ORTHO"
    # Ortho scale spans the wider image side; the bounds' diagonal must fit the shorter one too.
    aspect = tile[0] / tile[1]
    cam_d.ortho_scale = max(size.length * 1.1 * max(1.0, aspect), 0.05)
    cam_d.clip_end = 1000
    cam = bpy.data.objects.new("cam", cam_d)
    sc.collection.objects.link(cam)
    sc.camera = cam
    d = Vector((0.35, -1.0, 0.42)).normalized()
    cam.location = mid + d * (size.length * 3 + 2)
    cam.rotation_euler = (-d).to_track_quat("-Z", "Y").to_euler()
    for name, energy, rot in (("key", 3.2, (0.75, 0.15, 0.6)), ("fill", 1.0, (1.2, 0.0, 3.6))):
        light = bpy.data.objects.new(name, bpy.data.lights.new(name, "SUN"))
        light.data.energy = energy
        light.rotation_euler = rot
        sc.collection.objects.link(light)
    w = bpy.data.worlds.new("w")
    sc.world = w
    w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = (0.32, 0.32, 0.35, 1)
    sc.render.engine = "CYCLES"
    sc.cycles.device = "CPU"
    sc.cycles.samples = samples
    sc.cycles.use_denoising = False
    sc.render.resolution_x, sc.render.resolution_y = tile
    sc.render.resolution_percentage = 100
    sc.view_settings.view_transform = "Standard"


def tile_path(out_png):
    """The scratch render beside out_png. Private to that sheet: parallel builds write rows into one folder."""
    out = os.path.abspath(out_png)
    return os.path.join(os.path.dirname(out), "." + os.path.splitext(os.path.basename(out))[0] + "_tile.png")


def _render(objs, tile, samples, path):
    """Renders only objs (every other object in the scene is hidden from the render)."""
    keep = set(objs)
    for o in bpy.context.scene.objects:
        o.hide_render = o.type == "MESH" and o not in keep
    _scene_for(objs, tile, samples)
    sc = bpy.context.scene
    sc.render.image_settings.file_format = "PNG"
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    img = bpy.data.images.load(path)
    px = np.array(img.pixels[:], dtype=np.float32).reshape(tile[1], tile[0], 4)
    bpy.data.images.remove(img)
    return px


def _cut_open(objs):
    """Copies of the meshes with the half nearest the camera removed and the cut capped in red."""
    cap = bpy.data.materials.new("QA_Cut")
    cap.diffuse_color = (0.8, 0.15, 0.1, 1)
    cap.use_nodes = True
    cap.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.8, 0.15, 0.1, 1)
    lo, hi = bl.bounds(*objs)
    mid = (lo + hi) / 2
    mid.y += 0.000371          # off the exact middle: a plane through a ring of vertices leaves the cap open
    out = []
    for o in objs:
        c = bl.dup(o)
        bm = bmesh.new()
        bm.from_mesh(c.data)
        bm.transform(c.matrix_world)
        res = bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=mid,
                                     plane_no=(0, 1, 0), clear_inner=True)
        edges = [e for e in res["geom_cut"] if isinstance(e, bmesh.types.BMEdge)]
        # triangle_fill (scanfill) leaves nested loops open, so a hollow's cavity stays a hole in the cap;
        # holes_fill would lid every loop, inner ones too
        filled = [f for f in bmesh.ops.triangle_fill(bm, use_beauty=True, use_dissolve=False, edges=edges,
                                                     normal=(0, 1, 0))["geom"]
                  if isinstance(f, bmesh.types.BMFace)] if edges else []
        for f in filled:
            f.normal_update()
            if f.normal.y > 0:                      # the cap faces the camera (-Y), the side that was removed
                f.normal_flip()
        c.data.materials.append(cap)
        for f in filled:
            f.material_index = len(c.data.materials) - 1
        bm.transform(c.matrix_world.inverted())
        bm.to_mesh(c.data)
        bm.free()
        out.append(c)
    return out


def contact_sheet(items, out_png, tile=(320, 200), samples=16):
    """Renders one row per item (whole | exploded pieces | test cut) into out_png (PNG or JPEG by extension).
    items: item directories (every model.json in each) or model.json paths."""
    models = []
    for it in items:
        models += [it] if it.endswith(".model.json") else sorted(glob.glob(os.path.join(it, "*.model.json")))
    tw, th = tile
    sheet = np.zeros((th * len(models), tw * 3, 4), dtype=np.float32)
    tmp = tile_path(out_png)
    for r, mp in enumerate(models):
        m = json.load(open(mp))
        d = os.path.dirname(mp)
        hidden = set(m.get("shell", [])) | {p["name"] for p in m.get("massParts", [])}
        tiles = []
        _fresh()
        whole = [o for n, o in _import(os.path.join(d, m["id"] + ".fbx")).items() if n not in hidden]
        tiles.append(_render(whole, tile, samples, tmp))
        if m.get("kind") == "breakable" and m.get("pieces"):
            _fresh()
            pieces = list(_import(os.path.join(d, m["pieces"])).values())
            for p in pieces:
                mw = p.matrix_world.copy()
                p.parent = None
                p.matrix_world = mw
            bpy.context.view_layer.update()
            lo, hi = bl.bounds(*pieces)
            mid = (lo + hi) / 2
            for p in pieces:
                p.location += (bl.centre(p) - mid) * 0.6
            bpy.context.view_layer.update()
            tiles.append(_render(pieces, tile, samples, tmp))
        else:
            tiles.append(tiles[0])
        _fresh()
        whole = [o for n, o in _import(os.path.join(d, m["id"] + ".fbx")).items() if n not in hidden]
        cut = _cut_open(whole)
        tiles.append(_render(cut, tile, samples, tmp))
        y0 = th * (len(models) - 1 - r)       # Blender images start at the bottom row
        for c, t in enumerate(tiles):
            sheet[y0:y0 + th, c * tw:(c + 1) * tw] = t
    if os.path.exists(tmp):
        os.remove(tmp)
    img = bpy.data.images.new("contact_sheet", tw * 3, th * len(models), alpha=False)
    img.pixels[:] = sheet.ravel()
    img.filepath_raw = out_png
    img.file_format = "JPEG" if out_png.lower().endswith((".jpg", ".jpeg")) else "PNG"
    img.save()
    return out_png
