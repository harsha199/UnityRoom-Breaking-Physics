# weaponize.py - turns an upright weapon mesh (grip down, along +Z) into the kit's weapon convention (spec 6.6):
#
#   * the head (or blade) lies along Y, with the striking side at -Y (Unity +Z, "forward");
#   * grip = a point on the handle axis about 9 cm above the bottom (where a hand closes);
#   * sweet spot = the head's centre of volume (no head: 80% of the length along the axis);
#   * edge (blades only) = the line along the -Y extreme of the blade, with direction (0, -1, 0);
#   * mass parts = closed meshes split where the head starts, one per (material, role) the catalogue lists,
#     so Unity can place the centre of mass and inertia where the steel actually is.
#
# Everything is measured on exact plane sections of the mesh (triangles cut by z = c), so a profile does not depend
# on how densely a model happens to be tessellated.
import math

import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils import geometry as mgeo

import breaklib as bl
import shapes as S

SLICES = 80
GRIP_HEIGHT = 0.09          # metres above the bottom; capped at 30% of the handle for short weapons
HEAD_AREA_RATIO = 3.0       # a section this many times the handle's area belongs to the head
BLADE_THIN_RATIO = 0.5      # a section thinner than half the handle belongs to the blade
EDGE_TOLERANCE = 0.002      # metres off the fitted edge line (or 5% of the blade width) before the edge stops


# ------------------------------------------------------------------------------------------------ sections

def _triangles(ob):
    me = ob.data
    me.calc_loop_triangles()
    co = bl.coords(ob)
    idx = np.array([t.vertices[:] for t in me.loop_triangles], dtype=np.int64)
    return co[idx]


def section(T, z):
    """2D points (x, y) where the plane at height z cuts the triangles T (n, 3, 3)."""
    out = []
    for i, j in ((0, 1), (1, 2), (2, 0)):
        a, b = T[:, i], T[:, j]
        da, db = a[:, 2] - z, b[:, 2] - z
        m = (da * db) < 0
        if m.any():
            t = (da[m] / (da[m] - db[m]))[:, None]
            out.append((a[m] + t * (b[m] - a[m]))[:, :2])
    return np.vstack(out) if out else np.zeros((0, 2))


def _hull(pts):
    if len(pts) < 3:
        return pts
    idx = mgeo.convex_hull_2d([Vector(p) for p in pts])
    return pts[idx]


def _area(hull):
    if len(hull) < 3:
        return 0.0
    x, y = hull[:, 0], hull[:, 1]
    return 0.5 * abs(np.dot(x, np.roll(y, -1)) - np.dot(y, np.roll(x, -1)))


def _min_width(hull):
    if len(hull) < 2:
        return 0.0
    angles = np.linspace(0, math.pi, 72, endpoint=False)
    dirs = np.stack([np.cos(angles), np.sin(angles)], 1)
    proj = hull @ dirs.T
    return float((proj.max(0) - proj.min(0)).min())


def profile(ob, n=SLICES):
    """[(z, points, hull, area, thickness)] for n planes between the bottom and the top."""
    T = _triangles(ob)
    lo, hi = bl.bounds(ob)
    out = []
    for k in range(n):
        z = lo.z + (hi.z - lo.z) * (k + 0.5) / n
        pts = section(T, z)
        h = _hull(pts)
        out.append((z, pts, h, _area(h), _min_width(h)))
    return out


# ------------------------------------------------------------------------------------------------ head

def _reference(prof):
    """The handle's typical section: median area and thickness of the sections 10-50% of the way up."""
    n = len(prof)
    band = [p for p in prof[int(0.1 * n):int(0.5 * n) + 1] if p[3] > 0]
    if not band:
        band = [p for p in prof if p[3] > 0]
    return float(np.median([p[3] for p in band])), float(np.median([p[4] for p in band]))


def find_head(prof, blade=None):
    """(first index, last index) of the head's sections, or None for a plain stick (bat, pipe)."""
    ref_area, ref_thick = _reference(prof)
    n = len(prof)
    if blade == "long":
        thin = [p[3] > 0 and p[4] < BLADE_THIN_RATIO * ref_thick for p in prof]
        runs, start = [], None
        for k, t in enumerate(thin + [False]):
            if t and start is None:
                start = k
            elif not t and start is not None:
                runs.append((start, k - 1))
                start = None
        runs = [r for r in runs if r[1] >= n // 3]
        return max(runs, key=lambda r: r[1] - r[0]) if runs else None
    big = [p[3] >= HEAD_AREA_RATIO * ref_area for p in prof]
    upper = [k for k in range(n // 2, n) if big[k]]
    if not upper:
        return None
    peak = max(upper, key=lambda k: prof[k][3])
    a = b = peak
    while a - 1 >= 0 and big[a - 1]:
        a -= 1
    while b + 1 < n and big[b + 1]:
        b += 1
    return a, b


# ------------------------------------------------------------------------------------------------ prepare

def _axis_point(prof, z):
    k = min(range(len(prof)), key=lambda i: abs(prof[i][0] - z) if len(prof[i][2]) else 1e9)
    return prof[k][2].mean(0) if len(prof[k][2]) else np.zeros(2)


def _head_points(prof, head):
    return np.vstack([prof[k][1] for k in range(head[0], head[1] + 1) if len(prof[k][1])])


def _rotate_z(ob, angle, about_xy, carry=()):
    c = Vector((about_xy[0], about_xy[1], 0.0))
    m = Matrix.Translation(c) @ Matrix.Rotation(angle, 4, "Z") @ Matrix.Translation(-c)
    for o in (ob, *carry):
        S.transform(o, m)


def _edge_side_sign(prof, head):
    """+1 when the blade's thin side is at +Y (needs a half turn), -1 when it is already at -Y."""
    thick = {+1: [], -1: []}
    for k in range(head[0], head[1] + 1):
        pts = prof[k][1]
        if len(pts) < 4:
            continue
        y0, y1 = pts[:, 1].min(), pts[:, 1].max()
        band = 0.15 * (y1 - y0)
        for sign, sel in ((-1, pts[:, 1] <= y0 + band), (+1, pts[:, 1] >= y1 - band)):
            xs = pts[sel, 0]
            if len(xs):
                thick[sign].append(xs.max() - xs.min())
    return +1 if np.mean(thick[+1] or [1]) < np.mean(thick[-1] or [1]) else -1


def _edge(prof, head):
    """The blade's -Y extreme as a straight segment: a line fitted to the middle of the blade, extended up and down
    while the section's -Y point stays within tolerance of it."""
    rows = []
    for k in range(head[0], head[1] + 1):
        pts = prof[k][1]
        if len(pts):
            i = int(np.argmin(pts[:, 1]))
            rows.append((prof[k][0], pts[i, 0], pts[i, 1]))
    if len(rows) < 3:
        return None
    rows = np.array(rows)
    n = len(rows)
    mid = rows[int(0.2 * n):max(int(0.8 * n), int(0.2 * n) + 2)]
    slope, icpt = np.polyfit(mid[:, 0], mid[:, 2], 1)
    width = max(p[1][:, 1].ptp() for p in prof[head[0]:head[1] + 1] if len(p[1]))
    tol = max(EDGE_TOLERANCE, 0.05 * width)
    ok = np.abs(rows[:, 2] - (slope * rows[:, 0] + icpt)) <= tol
    c = n // 2
    if not ok[c]:
        c = int(np.argmax(ok))
    a = b = c
    while a - 1 >= 0 and ok[a - 1]:
        a -= 1
    while b + 1 < n and ok[b + 1]:
        b += 1
    f, t = rows[a], rows[b]
    return {"from": (float(f[1]), float(f[2]), float(f[0])), "to": (float(t[1]), float(t[2]), float(t[0])),
            "direction": (0.0, -1.0, 0.0)}


def _split(ob, z, name, upper):
    lo, hi = bl.bounds(ob)
    pad = 0.05
    box = S.box_lh("_cut", (lo.x - pad, lo.y - pad, z if upper else lo.z - pad),
                   (hi.x + pad, hi.y + pad, hi.z + pad if upper else z))
    part = bl.boolean(ob, box, "INTERSECT")
    bl.remove(box)
    if part is None or bl.open_edges(part) or bl.volume(part) < 1e-9:
        if part is not None:
            bl.remove(part)
        co = bl.coords(ob)
        sel = co[:, 2] >= z if upper else co[:, 2] <= z
        T = _triangles(ob)
        cap = np.column_stack([section(T, z), np.full(len(section(T, z)), z)])
        part = S.hull_shell(name, np.vstack([co[sel], cap]))
    part.name = name
    part.data.materials.clear()
    return part


def mass_parts(ob, parts, head_z):
    out = []
    for material, role in parts:
        name = f"{ob.name}_Mass_{role}"
        if role == "whole" or head_z is None:
            p = bl.dup(ob, name)
            p.data.materials.clear()
            if bl.open_edges(p):
                bl.remove(p)
                p = S.hull_shell(name, bl.coords(ob))
        else:
            p = _split(ob, head_z, name, upper=(role == "head"))
        p["rr_mass_material"] = material
        out.append(p)
    return out


def prepare(ob, blade=None, parts=None, orient=True, carry=()):
    """Orients ob in place and measures it. blade: None (blunt), "long" (knife, sword, machete) or "axe".
    parts: ((material, "head"|"handle"|"whole"), ...) or None. orient=False keeps the model's own turn (a frying
    pan's face already looks along Y); carry: objects turned with ob (a ready-made collision shell).
    Returns dict(grip, sweet, edge, mass_parts, head_z) in Blender coordinates; mass parts are new objects in the
    listed order."""
    prof = profile(ob)
    head = find_head(prof, blade)
    if head is not None and orient:
        pts = _head_points(prof, head)
        pivot = _axis_point(prof, prof[0][0])
        c = pts - pts.mean(0)
        w, v = np.linalg.eigh(c.T @ c)
        major = v[:, int(np.argmax(w))]
        _rotate_z(ob, math.pi / 2 - math.atan2(major[1], major[0]), pivot, carry)
        prof = profile(ob)
        if blade is not None:
            flip = _edge_side_sign(prof, head) > 0
        else:
            hz = prof[head[0]][0] - 0.5 * (prof[1][0] - prof[0][0])
            samples = bl.volume_samples(ob, 4000, np.random.default_rng(0))
            sel = samples[samples[:, 2] >= hz]
            axis = _axis_point(prof, prof[0][0])
            flip = len(sel) and (sel[:, 1].mean() - axis[1]) > 0
        if flip:
            _rotate_z(ob, math.pi, _axis_point(prof, prof[0][0]), carry)
            prof = profile(ob)
    lo, hi = bl.bounds(ob)
    length = hi.z - lo.z
    dz = prof[1][0] - prof[0][0]
    head_z = prof[head[0]][0] - 0.5 * dz if head is not None else None
    grip_z = lo.z + min(GRIP_HEIGHT, 0.3 * ((head_z if head_z else hi.z) - lo.z))
    g = _axis_point(prof, grip_z)
    grip = (float(g[0]), float(g[1]), float(grip_z))
    mparts = mass_parts(ob, parts, head_z) if parts else []
    if head is not None:
        head_part = next((p for p, (_, r) in zip(mparts, parts or ()) if r == "head"), None)
        tmp = head_part if head_part is not None else _split(ob, head_z, "_head_tmp", True)
        import bonds
        sweet = tuple(float(x) for x in bonds.volume_centroid(tmp)[1])
        if head_part is None:
            bl.remove(tmp)
    else:
        z = lo.z + 0.8 * length
        a = _axis_point(prof, z)
        sweet = (float(a[0]), float(a[1]), float(z))
    edge = _edge(prof, head) if (blade is not None and head is not None) else None
    return dict(grip=grip, sweet=sweet, edge=edge, mass_parts=mparts, head_z=head_z)


# ------------------------------------------------------------------------------------------------ thumbnail

FILL = 0.86                 # share of the square the weapon's longer side fills
VIEW = Vector((0.55, -1.0, 0.45)).normalized()   # a three-quarter view from the front, a little above


def thumbnail(objs, path, size=256, samples=24):
    """A square render of the weapon for the weapon menu: transparent background (the card draws its own), a
    three-quarter view, the weapon's long axis laid along the square's diagonal, filling FILL of the square."""
    objs = list(objs)
    sc = bpy.context.scene
    keep = set(objs)
    for o in sc.objects:
        o.hide_render = o.type == "MESH" and o not in keep
    pts = []
    for o in objs:
        mw = o.matrix_world
        pts.extend(mw @ v.co for v in o.data.vertices)
    P = np.array([tuple(p) for p in pts], dtype=np.float64)
    centre = Vector(P.mean(axis=0))
    # camera axes for the view direction, then roll so the projected long axis lies on the diagonal
    fwd = -VIEW
    right = fwd.cross(Vector((0, 0, 1))).normalized()
    up = right.cross(fwd).normalized()
    uv = np.stack([(P - np.array(centre)) @ np.array(right), (P - np.array(centre)) @ np.array(up)], axis=1)
    cov = np.cov(uv.T) if len(uv) > 2 else np.eye(2)
    w, vecs = np.linalg.eigh(cov)
    major = vecs[:, int(np.argmax(w))]
    elongated = w.max() > 4.0 * max(w.min(), 1e-12)
    angle = math.atan2(major[1], major[0])
    roll = (math.pi / 4 - angle) if elongated else 0.0
    c, s_ = math.cos(roll), math.sin(roll)
    r2 = right * c - up * s_          # rotating the image by +roll is rotating the camera axes by -roll
    u2 = right * s_ + up * c
    a = (P - np.array(centre)) @ np.array(r2)
    b = (P - np.array(centre)) @ np.array(u2)
    span = max(a.max() - a.min(), b.max() - b.min(), 0.02)
    mid = centre + r2 * float((a.max() + a.min()) / 2) + u2 * float((b.max() + b.min()) / 2)
    cam_d = bpy.data.cameras.new("thumb_cam")
    cam_d.type = "ORTHO"
    cam_d.ortho_scale = span / FILL
    cam_d.clip_end = 1000
    cam = bpy.data.objects.new("thumb_cam", cam_d)
    sc.collection.objects.link(cam)
    dist = float(np.linalg.norm(P - np.array(centre), axis=1).max()) * 4 + 2
    cam.location = mid - fwd * dist
    cam.rotation_euler = Matrix((r2, u2, -fwd)).transposed().to_euler()
    sc.camera = cam
    lights = []
    for name, energy, rot in (("thumb_key", 3.5, (0.75, 0.15, 0.6)), ("thumb_fill", 1.2, (1.2, 0.0, 3.6)),
                              ("thumb_rim", 2.0, (-0.9, 0.0, 2.4))):
        light = bpy.data.objects.new(name, bpy.data.lights.new(name, "SUN"))
        light.data.energy = energy
        light.rotation_euler = rot
        sc.collection.objects.link(light)
        lights.append(light)
    if sc.world is None:
        sc.world = bpy.data.worlds.new("thumb_world")
    sc.world.use_nodes = True
    sc.world.node_tree.nodes["Background"].inputs[0].default_value = (0.35, 0.35, 0.4, 1)  # lights, never seen
    sc.render.film_transparent = True
    sc.render.engine = "CYCLES"
    sc.cycles.device = "CPU"
    sc.cycles.samples = samples
    sc.cycles.use_denoising = False
    sc.render.resolution_x = sc.render.resolution_y = size
    sc.render.resolution_percentage = 100
    sc.render.image_settings.file_format = "PNG"
    sc.render.image_settings.color_mode = "RGBA"
    sc.view_settings.view_transform = "Standard"
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    for o in lights + [cam]:
        bpy.data.objects.remove(o, do_unlink=True)
    sc.render.film_transparent = False
    return path
