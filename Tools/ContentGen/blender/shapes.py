# shapes.py - closed-mesh building blocks for the modelled items (model_items.py): lathes, boxes, cylinders,
# spheres, parametric surfaces, exact booleans, convex shells, UVs, materials and generated textures.
# Every function returns closed (watertight) meshes in world space with identity transforms; metres, Z up.
import math
import os

import bpy
import bmesh
import numpy as np
from mathutils import Matrix, Vector

import breaklib as bl

TAU = 2 * math.pi


# ------------------------------------------------------------------------------------------------ objects

def obj_from_bm(name, bm, mats=()):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for m in mats:
        me.materials.append(m)
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def transform(ob, m):
    ob.data.transform(m)
    if m.determinant() < 0:
        ob.data.flip_normals()
    ob.data.update()
    return ob


def move(ob, v):
    return transform(ob, Matrix.Translation(Vector(v)))


def rotate(ob, angle, axis, about=(0, 0, 0)):
    p = Vector(about)
    return transform(ob, Matrix.Translation(p) @ Matrix.Rotation(angle, 4, axis) @ Matrix.Translation(-p))


def scale(ob, s, about=(0, 0, 0)):
    p = Vector(about)
    return transform(ob, Matrix.Translation(p) @ Matrix.Diagonal((*s, 1)) @ Matrix.Translation(-p))


def set_material(ob, mat):
    ob.data.materials.clear()
    ob.data.materials.append(mat)
    for f in ob.data.polygons:
        f.material_index = 0
    return ob


# ------------------------------------------------------------------------------------------------ primitives

def box(name, size, centre=(0, 0, 0), mat=None, bevel=0.0, segments=2):
    """A box of `size`, its centre at `centre`. bevel rounds every edge (keeps it closed)."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co = Vector((v.co.x * size[0] + centre[0], v.co.y * size[1] + centre[1], v.co.z * size[2] + centre[2]))
    if bevel > 0:
        bmesh.ops.bevel(bm, geom=list(bm.edges) + list(bm.verts), offset=bevel, offset_type="OFFSET",
                        segments=segments, profile=0.5, affect="EDGES", clamp_overlap=True)
    return obj_from_bm(name, bm, [mat] if mat else [])


def span(lo, hi):
    """(size, centre) of the box from corner lo to corner hi."""
    return tuple(h - l for l, h in zip(lo, hi)), tuple((l + h) / 2 for l, h in zip(lo, hi))


def box_lh(name, lo, hi, mat=None, bevel=0.0, segments=2):
    s, c = span(lo, hi)
    return box(name, s, c, mat, bevel, segments)


def cylinder(name, r, h, base=(0, 0, 0), axis="Z", mat=None, segs=32, r2=None):
    """A capped cylinder (or cone frustum with r2) of height h standing on `base` along +axis."""
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r,
                          radius2=r if r2 is None else r2, depth=h)
    bmesh.ops.translate(bm, verts=bm.verts, vec=(0, 0, h / 2))
    ob = obj_from_bm(name, bm, [mat] if mat else [])
    if axis == "X":
        rotate(ob, math.pi / 2, "Y")
    elif axis == "Y":
        rotate(ob, -math.pi / 2, "X")
    elif axis == "-Y":
        rotate(ob, math.pi / 2, "X")
    return move(ob, base)


def sphere(name, r, centre=(0, 0, 0), mat=None, segs=48, rings=24, semi=None):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=rings, radius=1.0)
    sx, sy, sz = semi if semi else (r, r, r)
    for v in bm.verts:
        v.co = Vector((v.co.x * sx + centre[0], v.co.y * sy + centre[1], v.co.z * sz + centre[2]))
    return obj_from_bm(name, bm, [mat] if mat else [])


def torus(name, R, r, centre=(0, 0, 0), mat=None, segs=32, rsegs=10, plane="XZ"):
    bm = bmesh.new()
    rings = []
    for i in range(segs):
        a = TAU * i / segs
        ring = []
        for j in range(rsegs):
            b = TAU * j / rsegs
            d = R + r * math.cos(b)
            p = (d * math.cos(a), d * math.sin(a), r * math.sin(b))   # in XY, tube around Z
            ring.append(bm.verts.new(p))
        rings.append(ring)
    for i in range(segs):
        for j in range(rsegs):
            a, b = rings[i], rings[(i + 1) % segs]
            bm.faces.new((a[j], b[j], b[(j + 1) % rsegs], a[(j + 1) % rsegs]))
    ob = obj_from_bm(name, bm, [mat] if mat else [])
    if plane == "XZ":
        rotate(ob, math.pi / 2, "X")
    elif plane == "YZ":
        rotate(ob, math.pi / 2, "Y")
    return move(ob, centre)


LATHE_MIN_SEGS = 64   # 4.3: round things read round up close (48 sides showed facets on a plate's rim)
LATHE_TRIS = 4000     # one revolved part stays inside a small prop's 5,000-triangle budget (qa_model.SMALL_TRIS)
FILLET = 0.0012       # m: no real rim or foot is a knife edge; a small round catches the light


def fillet(profile, r=FILLET):
    """Rounds each corner of an (r, z) profile with a three-point arc, at most 0.4 of either neighbouring segment.
    Points on the axis and nearly straight joins stay as they are. Returns the new profile and, for each new
    segment, the index of the original segment it belongs to (so per-segment materials still line up)."""
    out, owner = [tuple(profile[0])], []
    for i in range(1, len(profile) - 1):
        p, a, b = Vector(profile[i]), Vector(profile[i - 1]), Vector(profile[i + 1])
        da, db = a - p, b - p
        if p.x <= 1e-9 or da.length < 1e-9 or db.length < 1e-9 or da.angle(db) > math.radians(165):
            out.append(tuple(p)); owner.append(i - 1); continue
        d = min(r, 0.4 * da.length, 0.4 * db.length)
        if d < 2e-4:
            out.append(tuple(p)); owner.append(i - 1); continue
        p0, p2 = p + da.normalized() * d, p + db.normalized() * d
        mid = p0 * 0.25 + p * 0.5 + p2 * 0.25
        out += [tuple(p0), tuple(mid), tuple(p2)]; owner += [i - 1, i - 1, i]
    out.append(tuple(profile[-1])); owner.append(len(profile) - 2)
    return out, owner


def lathe(name, profile, mats, segment_mats=None, segs=64):
    """Revolves an open (r, z) polyline from the axis to the axis around Z: a closed solid.
    segment_mats[k] is the material index of the faces made by profile segment k."""
    profile, owner = fillet(profile)
    if segment_mats:
        segment_mats = [segment_mats[k] for k in owner]
    segs = max(segs, min(LATHE_MIN_SEGS, LATHE_TRIS // (2 * (len(profile) - 1))))  # never fewer sides than asked
    bm = bmesh.new()
    vs = [bm.verts.new((r, 0.0, z)) for r, z in profile]
    es = [bm.edges.new((vs[i], vs[i + 1])) for i in range(len(vs) - 1)]
    bmesh.ops.spin(bm, geom=vs + es, cent=(0, 0, 0), axis=(0, 0, 1), angle=TAU, steps=segs, use_merge=True)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-7)
    bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=1e-8)
    if segment_mats:
        segs2d = [(Vector(profile[k]), Vector(profile[k + 1])) for k in range(len(profile) - 1)]
        for f in bm.faces:
            c = f.calc_center_median()
            p = Vector((math.hypot(c.x, c.y), c.z))
            best = min(range(len(segs2d)), key=lambda k: _seg_dist(p, *segs2d[k]))
            f.material_index = segment_mats[best]
    return obj_from_bm(name, bm, mats)


def _seg_dist(p, a, b):
    ab = b - a
    t = 0.0 if ab.length_squared == 0 else max(0.0, min(1.0, (p - a).dot(ab) / ab.length_squared))
    return (a + ab * t - p).length


def vessel(outer, wall, base, rim_flat=True):
    """A lathe profile for an open vessel: outer (r, z) points from the axis at the bottom up to the rim; the inside
    follows the outer wall `wall` thick, down to a floor `base` thick."""
    inner = []
    rim_r, rim_z = outer[-1]
    for k in range(len(outer) - 1, 0, -1):
        r, z = outer[k]
        if z <= base + 1e-9:
            break
        inner.append((max(r - wall, 0.0), z))
    if inner:
        inner[-1] = (inner[-1][0], max(inner[-1][1], base + wall))
    return list(outer) + ([(rim_r - wall, rim_z)] if rim_flat else []) + inner[1:] + [(0.0, base)]


def param_closed(name, f, nu, nv, mats=()):
    """A closed sphere-like surface from f(u, v) -> (x, y, z), u in [0, 1) around, v in [0, 1] bottom to top
    (v = 0 and 1 are single pole points)."""
    bm = bmesh.new()
    bottom = bm.verts.new(f(0.0, 0.0))
    top = bm.verts.new(f(0.0, 1.0))
    rings = [[bm.verts.new(f(i / nu, j / nv)) for i in range(nu)] for j in range(1, nv)]
    for i in range(nu):
        i2 = (i + 1) % nu
        bm.faces.new((bottom, rings[0][i2], rings[0][i]))
        bm.faces.new((top, rings[-1][i], rings[-1][i2]))
        for j in range(nv - 2):
            bm.faces.new((rings[j][i], rings[j][i2], rings[j + 1][i2], rings[j + 1][i]))
    return obj_from_bm(name, bm, mats)


# ------------------------------------------------------------------------------------------------ booleans

def _bool(target, cutter, op):
    mod = target.modifiers.new("b", "BOOLEAN")
    mod.operation = op
    mod.solver = "EXACT"
    mod.object = cutter
    mod.material_mode = "TRANSFER"
    mod.use_self = False
    bl.apply_modifiers(target)
    bl.remove(cutter)
    return target


def union(target, *others):
    for o in others:
        _bool(target, o, "UNION")
    return target


def cut(target, *cutters):
    for o in cutters:
        _bool(target, o, "DIFFERENCE")
    return target


def keep(target, cutter):
    return _bool(target, cutter, "INTERSECT")


def join(name, objs):
    return bl.join(list(objs), name)


def tag_part(ob, part):
    """Puts every vertex of ob in vertex group part_<part> (survives joining)."""
    vg = ob.vertex_groups.new(name="part_" + part)
    vg.add(range(len(ob.data.vertices)), 1.0, "REPLACE")
    return ob


def tag_group(ob, group):
    vg = ob.vertex_groups.new(name=group)
    vg.add(range(len(ob.data.vertices)), 1.0, "REPLACE")
    return ob


# ------------------------------------------------------------------------------------------------ shells

def _fib_dirs(n):
    i = np.arange(n) + 0.5
    phi = np.arccos(1 - 2 * i / n)
    th = math.pi * (1 + 5 ** 0.5) * i
    return np.stack([np.cos(th) * np.sin(phi), np.sin(th) * np.sin(phi), np.cos(phi)], axis=1)


def hull_shell(name, points, max_polys=250):
    """A convex hull of at most max_polys polygons, from the points' extremes in many directions (it hugs the true
    hull; a few millimetres of rounding are lost on curved items, never added)."""
    pts = np.asarray(points, dtype=np.float64)
    for n in (400, 260, 180, 120, 80, 60):
        dirs = _fib_dirs(n)
        idx = np.unique(np.argmax(pts @ dirs.T, axis=0))
        bm = bmesh.new()
        vs = [bm.verts.new(tuple(p)) for p in pts[idx]]
        res = bmesh.ops.convex_hull(bm, input=vs, use_existing_faces=False)
        junk = list({g for g in res["geom_interior"] + res["geom_unused"] if isinstance(g, bmesh.types.BMVert)})  # a vert can be in both lists
        if junk:
            bmesh.ops.delete(bm, geom=junk, context="VERTS")
        bmesh.ops.dissolve_limit(bm, angle_limit=0.0005, verts=bm.verts, edges=bm.edges)
        bmesh.ops.triangulate(bm, faces=bm.faces)
        if len(bm.faces) <= max_polys:
            return obj_from_bm(name, bm)
        bm.free()
    raise ValueError(f"{name}: could not make a hull under {max_polys} polygons")


def shell_of(name, *objs, where=None):
    """hull_shell over the objects' vertices (optionally only those where(p) is true)."""
    pts = np.vstack([bl.coords(o) for o in objs])
    if where is not None:
        pts = pts[np.array([bool(where(p)) for p in pts])]
    return hull_shell(name, pts)


def box_shell(name, lo, hi):
    return box_lh(name, lo, hi)


# ------------------------------------------------------------------------------------------------ UVs

def _uv_layer(me):
    return me.uv_layers[0] if me.uv_layers else me.uv_layers.new(name="UVMap")


def uv_box(ob, tile=0.25):
    """Box projection: each face takes the two axes its normal is not along. tile = metres per texture repeat."""
    me = ob.data
    uv = _uv_layer(me)
    for f in me.polygons:
        n = f.normal
        ax = max(range(3), key=lambda i: abs(n[i]))
        a, b = ((1, 2), (0, 2), (0, 1))[ax]
        for li in f.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            uv.data[li].uv = (co[a] / tile, co[b] / tile)
    return ob


def uv_cylinder(ob, axis=2, centre=(0, 0, 0), v_len=1.0, u_repeat=1.0):
    """Cylindrical projection around `axis`: u = angle (u_repeat times round), v = position / v_len."""
    me = ob.data
    uv = _uv_layer(me)
    a, b = [k for k in range(3) if k != axis]
    c = Vector(centre)
    for f in me.polygons:
        us = []
        for li in f.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co - c
            us.append((math.atan2(co[b], co[a]) / TAU + 0.5, co[axis] / v_len))
        if max(u for u, _ in us) - min(u for u, _ in us) > 0.5:      # a face across the seam
            us = [(u + 1.0 if u < 0.5 else u, v) for u, v in us]
        for li, (u, v) in zip(f.loop_indices, us):
            uv.data[li].uv = (u * u_repeat, v)
    return ob


# ------------------------------------------------------------------------------------------------ materials

class Materials:
    """Creates each named material once. dl: the Poly Haven download (fetch_polyhaven.py --out);
    tex_dir: where generated textures are written."""

    def __init__(self, dl, tex_dir):
        self.dl = dl
        self.tex_dir = tex_dir
        os.makedirs(tex_dir, exist_ok=True)

    def ph(self, tex_id, kind):
        if not self.dl:
            return None
        p = os.path.join(self.dl, "textures", tex_id, f"{tex_id}_{kind}_2k.jpg")
        return p if os.path.exists(p) else None

    def make(self, name, color=(0.8, 0.8, 0.8), metallic=0.0, roughness=0.5, alpha=1.0, image=None, normal=None):
        m = bpy.data.materials.get(name)
        if m is not None:
            return m
        if image is None and normal is None and alpha >= 1.0 and self.tex_dir:  # 4.3: no flat plastic look
            image, normal = surface_detail(self.tex_dir, name, color, metallic)
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        nt = m.node_tree
        p = nt.nodes["Principled BSDF"]
        p.inputs["Base Color"].default_value = (*color, 1.0)
        p.inputs["Metallic"].default_value = metallic
        p.inputs["Roughness"].default_value = roughness
        m.diffuse_color = (*color, alpha)
        m.metallic, m.roughness = metallic, roughness
        if alpha < 1.0:
            p.inputs["Alpha"].default_value = alpha
            m.blend_method = "BLEND"
        if image and os.path.exists(image):
            t = nt.nodes.new("ShaderNodeTexImage")
            t.image = bpy.data.images.load(image, check_existing=True)
            nt.links.new(t.outputs["Color"], p.inputs["Base Color"])
        if normal and os.path.exists(normal):
            t = nt.nodes.new("ShaderNodeTexImage")
            t.image = bpy.data.images.load(normal, check_existing=True)
            t.image.colorspace_settings.name = "Non-Color"
            nm = nt.nodes.new("ShaderNodeNormalMap")
            nt.links.new(t.outputs["Color"], nm.inputs["Color"])
            nt.links.new(nm.outputs["Normal"], p.inputs["Normal"])
        return m

    def textured(self, name, tex_id, color=(0.6, 0.6, 0.6), roughness=0.6, metallic=0.0):
        return self.make(name, color, metallic, roughness, image=self.ph(tex_id, "diff"),
                         normal=self.ph(tex_id, "nor_gl"))

    def generated(self, name, file, fn, size=(512, 512), roughness=0.5, metallic=0.0, alpha=1.0):
        """A material whose colour texture is fn(u, v) -> rgb arrays (u, v in [0, 1]), written to tex_dir/file."""
        path = os.path.join(self.tex_dir, file)
        if not os.path.exists(path):
            w, h = size
            u, v = np.meshgrid((np.arange(w) + 0.5) / w, (np.arange(h) + 0.5) / h)
            rgb = np.clip(fn(u, v), 0, 1)
            write_png(path, rgb)
        mean = tuple(float(x) for x in rgb_mean(path))
        normal = None
        if alpha >= 1.0:  # 4.3: the painted pattern also gets relief, from its own brightness
            normal = os.path.join(self.tex_dir, os.path.splitext(file)[0] + "_normal.png")
            if not os.path.exists(normal):
                write_png(normal, height_to_normal(half(read_luma(path)), 0.75))
        return self.make(name, mean, metallic, roughness, alpha, image=path, normal=normal)


def smooth_by_angle(ob, angle_deg=35.0):
    """Smooth-shades every face and marks edges whose faces meet at more than angle_deg as sharp, so curved
    surfaces render smooth and creases stay crisp (the FBX carries these as split normals)."""
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    lim = math.radians(angle_deg)
    for f in bm.faces:
        f.smooth = True
    for e in bm.edges:
        e.smooth = len(e.link_faces) == 2 and e.calc_face_angle(math.pi) <= lim
    bm.to_mesh(ob.data)
    bm.free()
    if hasattr(ob.data, "use_auto_smooth"):        # Blender < 4.1: sharp marks count only with auto smooth on
        ob.data.use_auto_smooth = True
        ob.data.auto_smooth_angle = math.pi
    ob.data.update()


def write_png(path, rgb):
    """rgb: (h, w, 3) floats, row 0 = v 0 (the bottom of the image, as Blender stores it)."""
    h, w, _ = rgb.shape
    img = bpy.data.images.new(os.path.basename(path), w, h, alpha=False)
    px = np.concatenate([rgb, np.ones((h, w, 1))], axis=2).astype(np.float32)
    img.pixels[:] = px.ravel()
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def rgb_mean(path):
    img = bpy.data.images.load(path, check_existing=True)
    px = np.array(img.pixels[:], dtype=np.float32).reshape(-1, 4)[:, :3]
    return px.mean(0)


def noise(u, v, scale=8, seed=0, octaves=4):
    """Cheap smooth value noise in [0, 1], tileable in u and v."""
    rng = np.random.default_rng(seed)
    out = np.zeros_like(u)
    amp, total = 1.0, 0.0
    for o in range(octaves):
        n = int(scale * 2 ** o)
        grid = rng.random((n + 1, n + 1))
        grid[-1, :] = grid[0, :]
        grid[:, -1] = grid[:, 0]
        x, y = u * n, v * n
        x0, y0 = np.floor(x).astype(int) % n, np.floor(y).astype(int) % n
        fx, fy = x - np.floor(x), y - np.floor(y)
        fx, fy = fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy)
        a = grid[y0, x0] * (1 - fx) + grid[y0, x0 + 1] * fx
        b = grid[y0 + 1, x0] * (1 - fx) + grid[y0 + 1, x0 + 1] * fx
        out += amp * (a * (1 - fy) + b * fy)
        total += amp
        amp *= 0.5
    return out / total


def mix(a, b, t):
    t = t[..., None]
    return np.asarray(a) * (1 - t) + np.asarray(b) * t


# ------------------------------------------------------------------------------------------------ 4.3 surface detail

DETAIL_SIZE = 1024


def _noise(size, scale, rng):
    """Tileable noise: white noise filtered in frequency space, features about `scale` of the image wide."""
    f = np.fft.fftfreq(size)
    fx, fy = np.meshgrid(f, f)
    k = np.sqrt(fx ** 2 + fy ** 2)
    spectrum = np.fft.fft2(rng.standard_normal((size, size))) * np.exp(-(k * scale * size / 2.0) ** 2)
    n = np.real(np.fft.ifft2(spectrum))
    return (n - n.mean()) / (n.std() + 1e-9)


def _kind(name):
    n = name.lower()
    for kind, words in (("glaze", ("porcelain", "ceramic", "glaze", "enamel")),
                        ("metal", ("steel", "metal", "chrome", "brass", "alu", "iron", "copper", "tin")),
                        ("plastic", ("plastic", "key", "rubber", "resin", "screen", "bezel")),
                        ("paper", ("paper", "card")),
                        ("organic", ("flesh", "rind", "skin", "pulp", "leaf", "plant", "fruit"))):
        if any(w in n for w in words):
            return kind
    return "matte"


def height_to_normal(h, strength):
    """OpenGL-style normal map (green up, as Unity reads it) from a tileable height field."""
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * strength
    dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * strength
    n = np.stack([-dx, -dy, np.ones_like(h)], -1)
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    return n * 0.5 + 0.5


def read_luma(path):
    img = bpy.data.images.load(path, check_existing=True)
    w, h = img.size
    px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, img.channels)
    return px[..., :3] @ np.array([0.299, 0.587, 0.114], dtype=np.float32)


def surface_detail(tex_dir, name, color, metallic):
    """A 1K colour + normal pair for a plain material, by what it is made of: a glaze ripples softly and shows
    specks, metal is brushed one way, plastic has a fine grain, paper a fibre, organic skins a mottle, the rest a
    light matte wear. Seeded by the name, so a rebuild writes the same files."""
    slug = "".join(c if c.isalnum() else "_" for c in name).lower()
    albedo, normal = os.path.join(tex_dir, slug + "_albedo.png"), os.path.join(tex_dir, slug + "_normal.png")
    if os.path.exists(albedo) and os.path.exists(normal):
        return albedo, normal
    rng = np.random.default_rng(abs(hash_name(name)))
    n = DETAIL_SIZE // 4 if name.startswith("Interior_") else DETAIL_SIZE  # a cut face shows for moments
    kind = _kind(name)
    low, fine = _noise(n, 0.25, rng), _noise(n, 0.004, rng)
    if kind == "glaze":
        height, tint, strength = _noise(n, 0.08, rng) * 0.6 + fine * 0.05, low * 0.012 + (fine > 3.2) * -0.18, 2.0
    elif kind == "metal":
        streak = _noise(n, 0.002, rng)
        streak = (streak + np.roll(streak, 3, 1) + np.roll(streak, 7, 1) + np.roll(streak, -5, 1)) / 4  # brushed along u
        height, tint, strength = streak * 0.5, low * 0.03 + streak * 0.02, 1.2
    elif kind == "plastic":
        height, tint, strength = fine * 0.35, low * 0.02, 1.0
    elif kind == "paper":
        height, tint, strength = _noise(n, 0.01, rng) * 0.5 + fine * 0.2, low * 0.02, 1.5
    elif kind == "organic":
        height, tint, strength = _noise(n, 0.03, rng) * 0.8 + fine * 0.2, low * 0.08 + _noise(n, 0.03, rng) * 0.04, 3.0
    else:
        height, tint, strength = _noise(n, 0.02, rng) * 0.4 + fine * 0.2, low * 0.04, 1.2
    rgb = np.clip(np.array(color, dtype=np.float32)[None, None, :] * (1.0 + tint[..., None]), 0, 1)
    write_png(albedo, rgb)
    write_png(normal, height_to_normal(half(height.astype(np.float32)), strength * 0.025))
    return albedo, normal


def half(h):
    """2x2 block average: normal maps carry only micro-relief, so they ship at half the colour map's size."""
    return (h[0::2, 0::2] + h[1::2, 0::2] + h[0::2, 1::2] + h[1::2, 1::2]) / 4


def hash_name(name):
    h = 2166136261
    for c in name.encode():
        h = ((h ^ c) * 16777619) & 0xFFFFFFFF
    return h
