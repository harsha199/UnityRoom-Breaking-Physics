# build_all.py - builds every Part 1 item (plan Task 5.4, spec 6.1) into the kit:
#   Assets/Models/PolyHaven/<id>/ and Assets/Models/Modelled/<id>/:
#     <id>.fbx (visual + collision shell + weapon mass parts), <id>_Fractured.fbx (pieces), <id>.break.json,
#     <id>.model.json, textures/, and <id>_thumb.png for weapons;
#   Assets/_Project/Data/credits.json; <qa>/qa_report.json; <qa>/contact_sheet_4.0.jpg.
#
# Per item: import (or model) -> select the set's object -> real scale and pivot -> closed solids (repair.py) ->
# triangle budget -> collision shell (shellgen.py) -> fracture by natural parts (fracture2.py) -> glue bonds
# (bonds.py) -> anchors -> export -> qa_model.check. An item that still fails is dropped and reported, never shipped.
#
# Every item builds in its own Blender process (a crash or a leak in one item cannot touch another), --workers at
# a time, and a finished item's report lets a re-run skip it (--rebuild forces it).
#
# Run: blender -b --factory-startup --python build_all.py -- --dl <download> --out <kit>/Assets/Models
#      [--qa <dir>] [--workers 4] [--only id,id] [--rebuild]
import argparse
import glob
import json
import math
import os
import re
import shutil
import subprocess
import sys
import tempfile
import time
import traceback

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)
sys.dont_write_bytecode = True

import bpy  # noqa: E402
import bmesh  # noqa: E402
import numpy as np  # noqa: E402
from mathutils import Euler, Matrix, Vector  # noqa: E402
from mathutils.kdtree import KDTree  # noqa: E402

import breaklib as bl  # noqa: E402
import shapes as S  # noqa: E402
import bonds  # noqa: E402
import catalogue  # noqa: E402
import fracture2  # noqa: E402
import interiors  # noqa: E402
import manifest  # noqa: E402
import model_items  # noqa: E402
import qa_model  # noqa: E402
import repair  # noqa: E402
import shellgen  # noqa: E402
import units  # noqa: E402
import weaponize  # noqa: E402

KIT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
MATERIAL_TABLE = os.path.join(KIT, "Assets", "_Project", "Scripts", "RealPhysics", "MaterialTable.cs")
CREDITS_OUT = os.path.join(KIT, "Assets", "_Project", "Data", "credits.json")

DUST = 0.01                  # a part under 1% of the item's volume is attached to a neighbour, not its own chunk
KEEP_SHARE = 0.1            # a part with its own material weighs in as at least 10% of the item when sharing pieces
RANGE_FACTOR = {"weapon": 1.14}   # a weapon weighs within 15% of its real mass, with a margin for rounding (spec §6.6, test Q01)
RANGE_DEFAULT = 1.5          # massRange = [kg / f, kg * f] around the real-world mass
CATALOGUE_TOLERANCE = 0.02   # mass_from_catalogue items (a full water bottle) pin the mass within 2%
SIZE_TOLERANCE = 0.02
BRIDGE_AREA = 1e-4           # m^2 of glue for parts that sit apart in the scan (a drawer on its runners)
SMALL_DEBRIS_KG = 0.06
TIMEOUT = 2400               # seconds per item
WOODS = ("Oak", "Pine", "Plywood")
NOTE_MODELLED = "Modelled in Blender: made for the kit, using CC0 Poly Haven textures"


class BuildError(Exception):
    pass


# ------------------------------------------------------------------------------------------------ data

_DENSITY = None


def density(real):
    """kg/m^3 from MaterialTable.cs, the same numbers Unity uses."""
    global _DENSITY
    if _DENSITY is None:
        text = open(MATERIAL_TABLE, encoding="utf-8").read()
        _DENSITY = {m: float(v) for m, v in re.findall(r"new Row\(RealMaterial\.(\w+),\s*([\d.]+)f", text)}
    return _DENSITY[real]


def allocate(vols, pieces_range, seed=0, keep=None):
    """Pieces per natural part, adding up to a count drawn from pieces_range. A part under DUST of the volume gets
    0 (it is attached to a neighbour); the rest get >= 1 each and the remainder in proportion to volume, so a bigger
    part never gets fewer pieces. With more parts than pieces, the smallest parts get 0. keep[i] marks a part with
    its own material (screen glass): it counts as at least KEEP_SHARE of the item, so it always breaks on its own."""
    rng = np.random.default_rng(seed)
    lo, hi = pieces_range
    n = int(rng.integers(lo, hi + 1))
    v = np.asarray(vols, dtype=np.float64)
    if keep is not None and any(keep):
        v = np.where(np.asarray(keep, dtype=bool), np.maximum(v, KEEP_SHARE * v.sum()), v)
    total = v.sum()
    counts = [0] * len(v)
    order = [int(i) for i in np.argsort(-v, kind="stable")]
    live = [i for i in order if v[i] >= DUST * total][:max(1, n)] or order[:1]
    quota = v[live] / v[live].sum() * n
    c = np.maximum(1, np.floor(quota)).astype(int)
    while c.sum() < n:
        c[int(np.argmax(quota - c))] += 1
    while c.sum() > n and (c > 1).any():
        k = max((i for i in range(len(c)) if c[i] > 1), key=lambda i: c[i] - quota[i])
        c[k] -= 1
    for i, k in zip(live, sorted(c.tolist(), reverse=True)):
        counts[i] = int(k)
    return counts


def merge_credits(ph_list, reports, keep=()):
    """credits.json: the Poly Haven assets the shipped items use (models and textures), and the modelled items.
    keep: entries to carry over whatever the items use (the fabric sets fetch/fabrics.py adds, role "fabric:...")."""
    used = set()
    for r in reports:
        if r.get("status") != "pass":
            continue
        if r.get("source", "").startswith("polyhaven:"):
            used.add(r["source"].split(":", 1)[1])
        used.update(r.get("textures", []))
    polyhaven = [e for e in ph_list if e["id"] in used]
    listed = {e["id"] for e in polyhaven}
    polyhaven += [e for e in keep if e.get("id") not in listed]
    modelled = []
    for r in reports:
        if r.get("status") == "pass" and r.get("source", "").startswith("modelled:"):
            tex = r.get("textures", [])
            modelled.append({"id": r["id"], "licence": "CC0",
                             "note": NOTE_MODELLED + (f" ({', '.join(sorted(tex))})" if tex else "")})
    return {"polyhaven": polyhaven, "modelled": modelled}


# ------------------------------------------------------------------------------------------------ mesh helpers

def _base(name):
    return name.split(".")[0]


def _match(name, patterns):
    n = _base(name)
    return any(n == p or (p.endswith("*") and n.startswith(p[:-1])) for p in patterns or ())


def _keep_faces(ob, keep):
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bm.faces.ensure_lookup_table()
    dead = [f for f in bm.faces if f.index not in keep]
    if dead:
        bmesh.ops.delete(bm, geom=dead, context="FACES")
    loose = [v for v in bm.verts if not v.link_faces]
    if loose:
        bmesh.ops.delete(bm, geom=loose, context="VERTS")
    bm.to_mesh(ob.data)
    bm.free()


def _material_names(ob):
    return [_base(m.name) if m else "" for m in ob.data.materials]


def _split_faces(ob, face_pred, name):
    """Moves the faces where face_pred(polygon) is true into a new object. Returns it, ob itself if every face
    matches, or None if none does."""
    idx = {p.index for p in ob.data.polygons if face_pred(p)}
    if not idx:
        return None
    if len(idx) == len(ob.data.polygons):
        return ob
    new = bl.dup(ob, name)
    _keep_faces(new, idx)
    _keep_faces(ob, {p.index for p in ob.data.polygons} - idx)
    return new


def _material_pred(ob, fragment):
    names = _material_names(ob)
    exact = fragment in names
    want = {k for k, n in enumerate(names) if (n == fragment if exact else fragment in n)}
    return lambda p: p.material_index in want


def _import_gltf(path):
    if not os.path.exists(path):
        raise BuildError(f"download missing: {path}")
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=path)
    return bl.bake([o for o in bpy.data.objects if o not in before])


def _transform(objs, m):
    for o in objs:
        S.transform(o, m)


def _bounds(objs):
    return bl.bounds(*objs)


def _pivot_shift(objs):
    lo, hi = _bounds(objs)
    return Vector((-(lo.x + hi.x) / 2, -(lo.y + hi.y) / 2, -lo.z))


def _volume(objs):
    return sum(bonds.volume_centroid(o)[0] for o in objs)


def _clear_custom_normals(ob):
    if ob.data.has_custom_normals:
        bl.select_only(ob)
        bpy.ops.mesh.customdata_custom_splitnormals_clear()
    S.smooth_by_angle(ob)


def _interior_last(ob, mat):
    """The interior material is a piece's LAST slot (Unity caps runtime cuts with the last submesh)."""
    mats = ob.data.materials
    names = [m.name if m else "" for m in mats]
    if mat.name not in names:
        mats.append(mat)
        return
    k = names.index(mat.name)
    if k == len(mats) - 1:
        return
    # rebuilt by name: Mesh.materials.pop() shifts the faces' indices itself, so shifting them here too would
    # leave the cut faces pointing at the item's skin
    slots = list(mats)
    face_mat = [p.material_index for p in ob.data.polygons]
    order = [i for i in range(len(slots)) if i != k] + [k]
    new_index = {old: new for new, old in enumerate(order)}
    mats.clear()
    for i in order:
        mats.append(slots[i])
    for p, old in zip(ob.data.polygons, face_mat):
        p.material_index = new_index.get(old, 0)


# ------------------------------------------------------------------------------------------------ parts

class Part:
    def __init__(self, name, ob, real=None, whole=False, moves=None, wheel=None, swing=None):
        self.name, self.ob, self.real, self.whole = name, ob, real, whole
        self.moves = moves or {}    # how it moves once it is loose (manifest.MOVES)
        self.wheel = wheel          # a wheel of the item's machine: see _machine_block
        self.swing = swing          # the name of the machine's swing it is part of


def _ph_objects(entry, dl, rep):
    objs = _import_gltf(os.path.join(dl, "models", entry["model"], entry["model"] + "_2k.gltf"))
    keep = []
    for o in objs:
        if (entry.get("select") and not _match(o.name, entry["select"])) or _match(o.name, entry.get("drop")):
            bl.remove(o)
        else:
            keep.append(o)
    if not keep:
        raise BuildError(f"no object of {entry['model']} matches {entry.get('select')}")
    for o in keep:
        repair.weld(o)
        for frag in entry.get("drop_materials") or ():
            pred = _material_pred(o, frag)
            idx = {p.index for p in o.data.polygons if not pred(p)}
            if len(idx) < len(o.data.polygons):
                _keep_faces(o, idx)
                rep["notes"].append(f"removed faces of material *{frag}* from {_base(o.name)}")
    keep = [o for o in keep if len(o.data.polygons)]
    rule = entry.get("drop_island")
    if rule:
        out = []
        for o in keep:
            name = _base(o.name)
            isl = bl.islands(o)
            gone = [i for i in isl if rule(*bl.bounds(i))]
            for g in gone:
                bl.remove(g)
            rest = [i for i in isl if i not in gone]
            if gone:
                rep["notes"].append(f"removed {len(gone)} loose part(s) of {name} (a stand)")
            if rest:
                out.append(bl.join(rest, name))
        keep = out
    return keep


def _ph_parts(entry, objs):
    """Natural parts: material splits first (screen glass, a lamp's metal), then each object; a single object is
    split into its loose parts (a chair's legs, rails and slats)."""
    parts = []
    rest = []
    for o in objs:
        for frag, real in (entry.get("part_materials") or {}).items():
            sub = _split_faces(o, _material_pred(o, frag), f"{_base(o.name)}_{frag}")
            if sub is None:
                continue
            parts.append(Part(_base(sub.name), sub, real))
            if sub is o:
                o = None
                break
        if o is not None:
            rest.append(o)
    if len(rest) == 1:
        ilo, ihi = _bounds(rest)
        rule = entry.get("glass_island")
        for k, isl in enumerate(sorted(bl.islands(rest[0]), key=lambda i: -bl.tris(i))):
            real = "Glass" if rule and rule(*bl.bounds(isl), ilo, ihi) else None
            isl.name = isl.data.name = f"{entry['id']}_p{k:02d}"
            parts.append(Part(isl.name, isl, real))
    else:
        parts += [Part(_base(o.name), o) for o in rest]
    return parts


def _modelled_parts(entry, dl, tmp, rep):
    meta = model_items.build(entry["id"], tmp, dl)
    ob = bpy.data.objects[entry["id"]]
    shells = [bpy.data.objects[n] for n in meta["shells"]]
    for s in shells:
        s.data.materials.clear()
    parts = []
    clumps = meta.get("clumps") or []
    clumped = set(g for c in clumps for g in c)
    names = {vg.name: vg.index for vg in ob.vertex_groups}

    def in_group(group):
        gi = names[group]
        vin = np.zeros(len(ob.data.vertices), dtype=bool)
        for v in ob.data.vertices:
            for g in v.groups:
                if g.group == gi and g.weight > 0:
                    vin[v.index] = True
        return lambda p: all(vin[i] for i in p.vertices)

    for k, c in enumerate(clumps):            # keyboard keys: each clump of 3-6 keys is one piece
        preds = [in_group(g) for g in c if g in names]
        sub = _split_faces(ob, lambda p: any(f(p) for f in preds), f"{entry['id']}_clump{k:02d}")
        if sub is not None and sub is not ob:
            parts.append(Part(sub.name, sub, None, whole=True))
    for p in meta.get("parts") or ():
        g = "part_" + p["name"]
        if g not in names or p["name"] == "keys" and clumped:
            continue
        sub = _split_faces(ob, in_group(g), f"{entry['id']}_{p['name']}")
        if sub is None:
            continue
        parts.append(Part(p["name"], sub, p.get("material") if p.get("material") != entry["real"] else None,
                          bool(p.get("whole")), p.get("moves"), p.get("wheel"), p.get("swing")))
        if sub is ob:
            ob = None
            break
    if ob is not None and len(ob.data.polygons):
        parts.append(Part("body", ob))
    inner = meta["interior"][len(bl.INTERIOR_PREFIX):] if meta.get("interior") else None
    return parts, shells, meta, inner


def _close(parts, rep):
    out = []
    for p in parts:
        r = repair.make_closed(p.ob)
        for k in ("filled", "solidified", "proxied", "dropped", "failed"):
            if r.get(k):
                rep["repair"][k] = rep["repair"].get(k, 0) + r[k]
        if r.get("failed"):
            rep["problems"].append(f"part {p.name}: {r['failed']} loose part(s) could not be closed")
        p.ob = r.get("object", p.ob)
        if p.ob is not None and len(p.ob.data.polygons):
            out.append(p)
    return out


def _budget(entry, objs):
    lo, hi = _bounds(objs)
    if entry["kind"] == "weapon":
        return qa_model.WEAPON_TRIS
    return qa_model.LARGE_TRIS if max(hi - lo) >= qa_model.LARGE_SIDE else qa_model.SMALL_TRIS


def _fit_budget(entry, parts, rep, scale=1.0):
    budget = int(_budget(entry, [p.ob for p in parts]) * 0.92)
    if scale < 1.0:   # rebuilding a cuttable item lighter: from what it has now, even when that's under the budget
        budget = int(min(budget, sum(bl.tris(p.ob) for p in parts)) * scale)
    for _ in range(3):
        total = sum(bl.tris(p.ob) for p in parts)
        if total <= budget:
            return parts
        ratio = budget / total
        for p in parts:
            if bl.tris(p.ob) > 24:
                mod = p.ob.modifiers.new("dec", "DECIMATE")
                mod.ratio = ratio
                bl.apply_modifiers(p.ob)
                _clear_custom_normals(p.ob)
        rep["notes"].append(f"decimated {total} -> {sum(bl.tris(p.ob) for p in parts)} triangles")
        parts = _close([p for p in parts], rep)
    return parts


# ------------------------------------------------------------------------------------------------ fracture

PROXY_MIN_TRIS = 1000
UNION_RAYS_PART = 80


def _cut_area(pieces):
    area = 0.0
    for p in pieces:
        inner = {k for k, m in enumerate(p.data.materials) if bl.is_interior(m)}
        mw = p.matrix_world
        area += sum(qa_model._area(mw, p.data, f) for f in p.data.polygons if f.material_index in inner)
    return area


def _band_miss(ob, pieces, signed, union):
    """How far the pieces' volume falls outside QA's band for ob (0 inside it): qa_model.pieces_volume_ok."""
    total = sum(bonds.volume_centroid(p)[0] for p in pieces)
    gap = _cut_area(pieces) * fracture2.MARGIN
    if qa_model.pieces_volume_ok(total, signed, union, gap):
        return 0.0
    lo, hi = min(union, signed), max(union, signed)
    return max(lo * (1 - qa_model.VOLUME_TOLERANCE) - gap - total, total - hi * (1 + qa_model.VOLUME_TOLERANCE))


PROXY_MAX_CELLS = 300   # voxels along the longest side: a 2 m bed at 4 mm ran OpenVDB out of memory


def _with_proxy(ob, cut, rep, fallback=None):
    """cut(ob) -> [(piece, tag)]. If the pieces fail QA's volume rule for ob (every boolean mode failed on some
    cells of a scan that folds through itself), the cut is done again on a closed voxel remesh of ob carrying its
    UVs and materials, decimated to a sensible size, and the result nearer QA's band is kept. If neither is inside
    the band and a fallback is given, fallback() is returned instead (cut_part: the part kept whole)."""
    signed = qa_model.shell_volume([ob])
    union = qa_model.union_volume([ob], UNION_RAYS_PART)
    got = cut(ob)
    miss = _band_miss(ob, [p for p, _ in got], signed, union)
    if signed <= 0 or miss == 0.0:
        return got
    proxy = bl.dup(ob, ob.name + "_proxy")
    voxel = max(0.0005, min(0.004, max(bl.size(ob)) / 250), max(bl.size(ob)) / PROXY_MAX_CELLS)
    if not repair.voxel_proxy(proxy, voxel):
        bl.remove(proxy)
        return _or_whole(ob, got, fallback, rep)
    target = max(2 * bl.tris(ob), PROXY_MIN_TRIS)
    if bl.tris(proxy) > target:
        keep = proxy.data.copy()
        mod = proxy.modifiers.new("dec", "DECIMATE")
        mod.ratio = target / bl.tris(proxy)
        bl.apply_modifiers(proxy)
        if bl.open_edges(proxy):
            proxy.data = keep
    again = cut(proxy)
    bl.remove(proxy)
    miss2 = _band_miss(ob, [p for p, _ in again], signed, union)
    total = sum(bonds.volume_centroid(p)[0] for p, _ in got)
    total2 = sum(bonds.volume_centroid(p)[0] for p, _ in again)
    if miss2 < miss:
        for p, _ in got:
            bl.remove(p)
        rep["notes"].append(f"{ob.name}: cut from a voxel proxy (boolean cuts kept {total / signed:.0%}, "
                            f"the proxy's {total2 / signed:.0%})")
        return again if miss2 == 0.0 else _or_whole(ob, again, fallback, rep)
    for p, _ in again:
        bl.remove(p)
    return _or_whole(ob, got, fallback, rep)


def _or_whole(ob, got, fallback, rep):
    """got, unless a fallback is given: then the cut that QA would reject is thrown away for fallback()."""
    if fallback is None:
        return got
    for p, _ in got:
        bl.remove(p)
    rep["notes"].append(f"{ob.name}: kept whole (neither the boolean cut nor the voxel proxy kept its volume)")
    return fallback()


def cut_part(ob, seeds, material, stretch, rep):
    """One level of Voronoi cells over one part: [(piece, seed index)], with the voxel-proxy retry."""
    def whole():
        c = bl.centre(ob)
        i = min(range(len(seeds)), key=lambda k: (Vector(seeds[k]) - c).length)
        return [(bl.dup(ob, ob.name + "_whole"), i)]
    return _with_proxy(ob, lambda o: fracture2.cut_cells(o, seeds, material, stretch), rep, fallback=whole)

def _grain(ob, real):
    if real not in WOODS:
        return None
    s = bl.size(ob)
    return "XYZ"[int(np.argmax([s.x, s.y, s.z]))]


def _tag(piece, part_index, seed, stretch, local_chunk=None, two_level=False):
    piece["rr_part"] = int(part_index)
    piece["rr_seed"] = [float(x) for x in seed]
    piece["rr_stretch"] = [float(x) for x in stretch]
    piece["rr_two_level"] = bool(two_level)
    if local_chunk is not None:
        piece["rr_local"] = int(local_chunk)


def _fracture(entry, parts, inner, seed, rep=None):
    """Pieces for parts: [piece objects] tagged with their part (and cell seeds for the bond finder)."""
    rng = np.random.default_rng(seed)
    loose = [k for k, p in enumerate(parts) if not p.whole]
    n_whole = len(parts) - len(loose)
    lo, hi = entry["pieces"]
    rng_range = (max(1, lo - n_whole), max(1, hi - n_whole))
    vols = [max(bonds.volume_centroid(parts[k].ob)[0], 1e-12) for k in loose]
    counts = dict(zip(loose, allocate(vols, rng_range, seed, keep=[bool(parts[k].real) for k in loose])))
    single = n_whole == 0 and sum(1 for k in loose if counts[k] > 0) == 1
    pieces, dust = [], []
    for k, p in enumerate(parts):
        c = 1 if p.whole else counts[k]
        if c == 0:
            dust.append(p.ob)
            continue
        real = p.real or entry["real"]
        grain = _grain(p.ob, real)
        stretch = fracture2.stretch_for(grain)
        made = []
        if c >= 2 and single:
            res = _with_proxy(p.ob, lambda o: fracture2.fracture(o, inner, (c, c), grain_axis=grain, seed=seed,
                                                                 chunk_from=entry.get("chunk_from", "volume")),
                              rep if rep is not None else {"notes": []})
            for piece, cid in res:
                _tag(piece, k, piece["rr_seed"], stretch, cid, two_level=True)
                piece["rr_chunk_seed_saved"] = list(piece["rr_chunk_seed"])
                made.append(piece)
        elif c >= 2:
            samples = bl.volume_samples(p.ob, max(200, 60 * c), rng)
            if len(samples) >= c:
                seeds = bl.spaced(samples, c, rng, stretch)
                for piece, i in cut_part(p.ob, seeds, inner, stretch, rep if rep is not None else {"notes": []}):
                    _tag(piece, k, seeds[i], stretch)
                    made.append(piece)
        if not made:
            piece = bl.dup(p.ob, f"{p.name}_whole")
            _tag(piece, k, bonds.volume_centroid(piece)[1], stretch)
            made = [piece]
        pieces += made
    for d in dust:                      # screws, knobs, a rivet: joined to the nearest piece
        cd = bl.centre(d)
        target = min(pieces, key=lambda q: (bl.centre(q) - cd).length)
        props = {k: target[k] for k in target.keys()}
        piece = bl.dup(d)
        merged = bl.join([target, piece], target.name)
        for key, v in props.items():
            merged[key] = v
        pieces = [merged if q is target else q for q in pieces]
    for q in pieces:
        _interior_last(q, inner)
    return pieces


def _only_meshing(p, q):
    """Two wheels whose teeth meet: nothing holds one to the other. A wheel and the next one on its shaft are joined."""
    if not (p.wheel and q.wheel):
        return False
    return not any(a.wheel.get("same_shaft") and a.wheel.get("driven_by") == b.name for a, b in ((p, q), (q, p)))


def _bonds(pieces, rep, parts):
    out = []
    groups = {}
    for i, p in enumerate(pieces):
        groups.setdefault(int(p["rr_part"]), []).append(i)
    for idx in groups.values():
        if len(idx) < 2:
            continue
        sub = [pieces[i] for i in idx]
        stretch = tuple(sub[0]["rr_stretch"])
        seeds = [tuple(p["rr_seed"]) for p in sub]
        if all(p["rr_two_level"] for p in sub):
            chunks = [int(p["rr_local"]) for p in sub]
            cseeds = [None] * (max(chunks) + 1)
            for p, c in zip(sub, chunks):
                cseeds[c] = tuple(p["rr_chunk_seed_saved"])
            found = bonds.find_bonds(sub, seeds, fracture2.GAP, chunks=chunks, chunk_seeds=cseeds, stretch=stretch)
        else:
            found = bonds.find_bonds(sub, seeds, fracture2.GAP, stretch=stretch)
        for b in found:
            b = dict(b)
            b["a"], b["b"] = idx[b["a"]], idx[b["b"]]
            out.append(b)
    out += [b for b in bonds.find_contact_bonds(pieces, [int(p["rr_part"]) for p in pieces])
            if not _only_meshing(parts[int(pieces[b["a"]]["rr_part"])], parts[int(pieces[b["b"]]["rr_part"])])]
    seen, uniq = set(), []
    for b in out:
        key = (min(b["a"], b["b"]), max(b["a"], b["b"]))
        if key not in seen:
            seen.add(key)
            uniq.append(b)
    bridged = _bridge(pieces, uniq)
    if bridged:
        rep["notes"].append(f"{bridged} glue bridge(s) between parts that sit apart in the model")
    return uniq


def _bridge(pieces, bond_list):
    """Joins graph components that touch nowhere (a drawer floating on its runners) by their nearest points."""
    parent = list(range(len(pieces)))

    def find(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    for b in bond_list:
        parent[find(b["a"])] = find(b["b"])
    trees = []
    for p in pieces:
        co = bl.coords(p)
        t = KDTree(len(co))
        for i, c in enumerate(co):
            t.insert(c, i)
        t.balance()
        trees.append((t, co))
    added = 0
    while len({find(i) for i in range(len(pieces))}) > 1:
        root = find(0)
        comp = [i for i in range(len(pieces)) if find(i) == root]
        other = [i for i in range(len(pieces)) if find(i) != root]
        best = None
        for i in comp:
            for j in other:
                co = trees[j][1]
                step = max(1, len(co) // 400)
                for c in co[::step]:
                    hit, _, d = trees[i][0].find(c)
                    if best is None or d < best[0]:
                        best = (d, i, j, Vector(hit), Vector(c))
        d, i, j, a, b = best
        n = (b - a).normalized() if d > 1e-9 else (bl.centre(pieces[j]) - bl.centre(pieces[i])).normalized()
        bond_list.append({"a": min(i, j), "b": max(i, j), "area": BRIDGE_AREA, "centroid": tuple((a + b) / 2),
                          "normal": tuple(n if i < j else -n), "between": True})
        parent[find(j)] = find(i)
        added += 1
    return added


def _anchor(entry, pieces):
    kind = entry.get("anchor")
    if not kind or kind == "none":
        return []
    lo, hi = bl.bounds(*pieces)
    c = (lo + hi) / 2
    if entry.get("anchor_at"):   # a car part: held at a named place (a door's hinge edge, a bumper's mounts)
        f = entry["anchor_at"]
        point = Vector(tuple(lo[k] + f[k] * (hi[k] - lo[k]) for k in range(3)))
        best = min(pieces, key=lambda p: min((Vector(v) - point).length for v in bl.coords(p)[::3]))
        return [best.name]
    point = Vector((c.x, hi.y, lo.z + 0.85 * (hi.z - lo.z))) if kind == "wall" else Vector((c.x, c.y, hi.z))
    best = min(pieces, key=lambda p: min((Vector(v) - point).length for v in bl.coords(p)[::7]))
    return [best.name]


# ------------------------------------------------------------------------------------------------ textures

TEX_ID = re.compile(r"^(.*?)_(diff|nor_gl|nor_dx|arm|rough|ao|disp|metal|spec|bump|alpha|mask)_\d+k", re.I)


def _localise_textures(objs, tex_dir):
    """Copies every image the objects' materials use into tex_dir and points the images there (FBX paths are
    written relative). Returns the Poly Haven texture ids used."""
    os.makedirs(tex_dir, exist_ok=True)
    ids = set()
    images = set()
    for o in objs:
        for m in o.data.materials:
            if m and m.use_nodes:
                images |= {n.image for n in m.node_tree.nodes if n.type == "TEX_IMAGE" and n.image}
    for img in images:
        src = bpy.path.abspath(img.filepath) if img.filepath else ""
        name = os.path.basename(src) if src else re.sub(r"[^\w.-]", "_", img.name) + ".png"
        dst = os.path.join(tex_dir, name)
        if src and os.path.exists(src):
            if os.path.abspath(src) != os.path.abspath(dst):
                shutil.copyfile(src, dst)
        else:
            img.filepath_raw = dst
            img.file_format = "PNG"
            img.save()
        img.filepath = dst
        m = TEX_ID.match(os.path.basename(dst))
        if m:
            ids.add(m.group(1))
    return sorted(ids)


# ------------------------------------------------------------------------------------------------ one item

def _size_check(entry, objs, listed, override, rep):
    lo, hi = _bounds(objs)
    got = sorted(hi - lo)
    if override is None:
        override = entry.get("size")     # measured by hand where Poly Haven's listed size is wrong
    if override is not None:
        want = sorted(override)
        for g, w in zip(got, want):
            if abs(g - w) > SIZE_TOLERANCE * w:
                rep["problems"].append(f"size {tuple(round(x, 3) for x in got)} m vs expected "
                                       f"{tuple(round(x, 3) for x in want)} m (over 2%)")
                return
        return
    model = entry.get("model")
    if (not model or model not in listed or entry.get("select") or entry.get("drop") or entry.get("drop_island")
            or entry.get("scale_to") or entry.get("scale_to_mass") or entry.get("rotate")):
        return
    want = sorted(x / 1000.0 for x in listed[model])
    ratios = [w / g for g, w in zip(got, want) if g > 1e-6 and w > 0]
    if all(abs(r - 1) <= SIZE_TOLERANCE for r in ratios):
        return
    if ratios and max(ratios) / min(ratios) <= 1 + SIZE_TOLERANCE:
        f = float(np.mean(ratios))
        _transform(objs, Matrix.Scale(f, 4))
        rep["notes"].append(f"scaled x{f:.3f} to Poly Haven's listed size")
    else:
        rep["problems"].append(f"size {tuple(round(x, 3) for x in got)} m does not match the listed "
                               f"{tuple(round(x, 3) for x in want)} m")


def _mass(entry, parts_or_massparts, rep):
    f = RANGE_FACTOR.get(entry["kind"], RANGE_DEFAULT)
    kg = entry["kg"]
    rng = [kg / f, kg * f]
    geom = sum(bonds.volume_centroid(ob)[0] * density(real) for ob, real in parts_or_massparts)
    rep["geomKg"] = round(geom, 4)
    if entry.get("mass_from_catalogue"):
        rng = [kg * (1 - CATALOGUE_TOLERANCE), kg * (1 + CATALOGUE_TOLERANCE)]
        rep["notes"].append(f"mass {kg} kg from the catalogue (geometry gives {geom:.3f} kg)")
        return kg, rng
    mass = min(max(geom, rng[0]), rng[1])
    if mass != geom:
        rep["notes"].append(f"volume x density = {geom:.3f} kg is outside massRange "
                            f"[{rng[0]:.3f}, {rng[1]:.3f}]; massKg set to {mass:.3f}")
    return mass, rng


def _drag(entry, lo, hi, roll_radius):
    s = hi - lo
    cd = entry.get("drag_cd", 1.05)
    if entry.get("flutters"):
        return cd, float(max(s.x * s.y, s.y * s.z, s.x * s.z))
    if entry.get("drag_cd") is not None and roll_radius > 0:
        return cd, float(math.pi * roll_radius ** 2)
    return cd, float((s.x * s.y + s.y * s.z + s.x * s.z) / 3)


def build_item(entry, dl, out_root, listed=None, expect_size_override=None, seed=0, row_png=None):
    """Builds one catalogue entry into out_root/{PolyHaven|Modelled}/<id>/ and returns its report:
    {id, source, kind, status: "pass"|"dropped", problems, notes, textures, ...}."""
    t0 = time.time()
    iid = entry["id"]
    ph_item = entry["source"].startswith("polyhaven:")
    d = os.path.join(out_root, "PolyHaven" if ph_item else "Modelled", iid)
    rep = dict(id=iid, source=entry["source"], kind=entry["kind"], display=entry["display"], zone=entry.get("zone"),
               status="pass", problems=[], notes=[], textures=[], repair={})
    tmp = tempfile.mkdtemp(prefix="rr_item_")
    if os.path.exists(d):
        shutil.rmtree(d)
    os.makedirs(d)
    try:
        scale = 1.0
        for attempt in range(8):   # a cuttable item is rebuilt lighter until a cut through its middle fits
            try:
                _build(entry, dl, d, tmp, listed or {}, expect_size_override, seed, rep, scale)
                break
            except _OverCut as e:
                if attempt == 7:
                    raise
                scale *= 0.9 * 0.9 * qa_model.CUT_TRIS / e.triangles
                rep["notes"].append(f"{e}: rebuilding at {scale:.2f} of the triangle budget")
                shutil.rmtree(d, ignore_errors=True)
                os.makedirs(d)
        if not rep["problems"]:
            rep["problems"] += qa_model.check(d)
        if not rep["problems"] and row_png:
            qa_model.contact_sheet([d], row_png, tile=(240, 150), samples=10)
    except Exception as e:  # an item that cannot be built is dropped, never shipped half-made
        rep["problems"].append(f"error: {type(e).__name__}: {e}")
        rep["notes"].append(traceback.format_exc(limit=6))
    finally:
        shutil.rmtree(tmp, ignore_errors=True)
    if rep["problems"]:
        rep["status"] = "dropped"
        shutil.rmtree(d, ignore_errors=True)
    rep["seconds"] = round(time.time() - t0, 1)
    return rep


class _OverCut(Exception):
    """A cuttable item's middle cut slices more than a blade may (qa_model.CUT_TRIS): build it again, lighter."""
    def __init__(self, triangles):
        super().__init__(f"a middle cut slices {triangles} triangles")
        self.triangles = triangles


def _build(entry, dl, d, tmp, listed, override, seed, rep, scale=1.0):
    iid = entry["id"]
    bl.reset()
    M = S.Materials(dl, os.path.join(tmp, "textures"))
    shells, meta = [], None
    if entry["source"].startswith("polyhaven:"):
        objs = _ph_objects(entry, dl, rep)
        if entry.get("rotate"):
            _transform(objs, Euler([math.radians(a) for a in entry["rotate"]], "XYZ").to_matrix().to_4x4())
        _size_check(entry, objs, listed, override, rep)
        if rep["problems"]:
            return
        parts = _ph_parts(entry, objs)
        inner_kind = interiors.kind_for(entry["real"], entry.get("interior"))
    else:
        parts, shells, meta, inner_kind = _modelled_parts(entry, dl, tmp, rep)
        inner_kind = inner_kind or interiors.kind_for(entry["real"], entry.get("interior"))
    parts = _close(parts, rep)
    if not parts:
        raise BuildError("nothing left after making the parts closed")
    if entry.get("scale_to"):
        lo, hi = _bounds([p.ob for p in parts])
        f = entry["scale_to"] / max(hi - lo)
        _transform([p.ob for p in parts] + shells, Matrix.Scale(f, 4))
        rep["notes"].append(f"scaled x{f:.3f} to {entry['scale_to']} m")
    if entry.get("scale_to_mass"):
        geom = _volume([p.ob for p in parts]) * density(entry["real"])
        f = (entry["scale_to_mass"] / geom) ** (1 / 3)
        _transform([p.ob for p in parts] + shells, Matrix.Scale(f, 4))
        rep["notes"].append(f"scaled x{f:.3f} to weigh {entry['scale_to_mass']} kg")
    if not shells or scale < 1.0:   # modelled items arrive within budget; scans are decimated to it (and both are
        parts = _fit_budget(entry, parts, rep, scale)   # made lighter when a cuttable item's middle cut was over)
    shift = _pivot_shift([p.ob for p in parts])
    _transform([p.ob for p in parts] + shells, Matrix.Translation(shift))

    visual = bl.join([bl.dup(p.ob) for p in parts if not p.wheel and not p.swing], iid)
    wheels = [bl.dup(p.ob, f"{iid}_{p.name}") for p in parts if p.wheel]   # each turns by itself in the whole item
    wheels += [bl.join([bl.dup(p.ob) for p in parts if p.swing == s], f"{iid}_{s}")   # and so does each leg or wing
               for s in dict.fromkeys(p.swing for p in parts if p.swing)]
    if not visual.data.uv_layers:
        S.uv_box(visual, 0.25)
    inner = interiors.material(M, inner_kind) if entry["kind"] == "breakable" else None
    if inner is not None and inner.name not in [m.name for m in visual.data.materials if m]:
        visual.data.materials.append(inner)

    weapon_block, mass_parts = None, []
    if entry["kind"] == "weapon":
        weapon_block, mass_parts = _weaponize(entry, visual, shells, rep)
    if not shells:
        shells = shellgen.decompose(visual, iid + "_Shell", seed=seed)
    for s in shells:
        s.data.name = s.name

    pieces_file = graph_file = machine = None
    lo, hi = bl.bounds(visual, *wheels)
    if entry["kind"] == "breakable":
        if not entry.get("pieces"):
            raise BuildError("a breakable entry needs a pieces range")
        pieces = _fracture(entry, parts, inner, seed, rep)
        pieces = bl.finish(pieces, iid)
        if entry["preset"] in qa_model.CUT_PRESETS:
            n = qa_model.cut_triangles(pieces)
            if n > 0.9 * qa_model.CUT_TRIS:
                raise _OverCut(n)
        bond_list = _bonds(pieces, rep, parts)
        part_real = {k: p.real for k, p in enumerate(parts) if p.real and p.real != entry["real"]}
        chunk_of, chunk_ids = [], {}
        for p in pieces:
            key = (int(p["rr_part"]), int(p["rr_local"]) if p["rr_two_level"] else -1)
            chunk_of.append(chunk_ids.setdefault(key, len(chunk_ids)))
        mats = {p.name: part_real[int(p["rr_part"])] for p in pieces if int(p["rr_part"]) in part_real}
        anchors = _anchor(entry, pieces)
        moves = {p.name: parts[int(p["rr_part"])].moves for p in pieces if parts[int(p["rr_part"])].moves}
        records = manifest.piece_records(list(zip(pieces, chunk_of)), anchors=anchors, materials=mats, moves=moves)
        machine = _machine_block(iid, meta, parts, pieces, shift)
        graph_file, pieces_file = iid + ".break.json", iid + "_Fractured.fbx"
        manifest.write_break_json(os.path.join(d, graph_file), iid, entry["real"], hi - lo, records, bond_list)
        rep["textures"] = _localise_textures([visual] + wheels + pieces, os.path.join(d, "textures"))
        bl.export_fbx(pieces, os.path.join(d, pieces_file))
        rep["pieces"], rep["bonds"], rep["chunks"] = len(pieces), len(bond_list), len(chunk_ids)
        if anchors:
            rep["notes"].append(f"anchored ({entry['anchor']}): {anchors[0]}")
        for p in pieces:
            bl.remove(p)
    else:
        rep["textures"] = _localise_textures([visual], os.path.join(d, "textures"))

    if mass_parts:
        mass, rng = _mass(entry, [(p, p["rr_mass_material"]) for p in mass_parts], rep)
    else:
        mass, rng = _mass(entry, [(p.ob, p.real or entry["real"]) for p in parts], rep)
    for p in parts:
        bl.remove(p.ob)
    bl.export_fbx([visual] + wheels + shells + mass_parts, os.path.join(d, iid + ".fbx"))

    size = hi - lo
    rolls = bool(entry.get("rolls"))
    two_small = sorted(size)[:2]
    roll_radius = float(sum(two_small) / 4) if rolls else 0.0
    cd, area = _drag(entry, lo, hi, roll_radius)
    bmin, bmax = units.unity_bounds(lo, hi)
    fields = dict(
        id=iid, displayName=entry["display"], source=entry["source"], licence="CC0", kind=entry["kind"],
        material=entry["preset"], realMaterial=entry["real"], massKg=round(float(mass), 5),
        massRange=[round(rng[0], 5), round(rng[1], 5)], boundsMin=bmin, boundsMax=bmax,
        bodyClass=entry.get("body_class") or ("SmallDebris" if entry["kg"] < SMALL_DEBRIS_KG else "Default"),
        rolls=rolls, rollRadius=round(roll_radius, 5), dragCd=cd, dragArea=round(area, 6),
        flutters=bool(entry.get("flutters") or (meta or {}).get("flutters")), shell=[s.name for s in shells],
        pieces=pieces_file, graph=graph_file,
        interior=interiors.field(inner_kind) if entry["kind"] == "breakable" else None,
        anchor=entry.get("anchor") or "none", phoneTextureMax=entry.get("phone_tex") or (1024 if max(size) < 0.5 else 2048),  # phone_tex: a catalogue override for scans the room budget needs smaller
        weapon=weapon_block)
    if entry.get("strength"):   # a calibrated bond strength factor (Breakable.strengthMultiplier), e.g. the glass floor
        fields["strength"] = float(entry["strength"])
    if entry.get("crack_arrest"):   # cracks stop short and grow hit by hit (Breakable.crackArrest)
        fields["crackArrest"] = float(entry["crack_arrest"])
    soft = _soft_block(entry, meta, lo, hi)
    if soft:
        fields["soft"] = soft
    if machine:
        fields["machine"] = machine
    if entry.get("wheeled_speed"):   # on wheels: how fast walking into it moves it (RealBody.wheeledSpeed)
        fields["wheeledSpeed"] = float(entry["wheeled_speed"])
    if mass_parts:
        fields["massParts"] = []
        for p in mass_parts:
            a, b = units.unity_bounds(*bl.bounds(p))
            fields["massParts"].append({"name": p.name, "material": p["rr_mass_material"], "boundsMin": a,
                                        "boundsMax": b})
    manifest.write_model_json(os.path.join(d, iid + ".model.json"), **fields)
    if weapon_block:
        weaponize.thumbnail([visual], os.path.join(d, weapon_block["thumbnail"]))
    rep["massKg"] = fields["massKg"]
    if entry.get("crack_only"):
        rep["notes"].append("crack only: the Polycarbonate preset cracks instead of shattering (Task 6.2)")
    if entry.get("notes"):
        rep["notes"].append(entry["notes"])


def _machine_block(iid, meta, parts, pieces, shift):
    """The manifest's machine block (Unity axes), or None. A modelled item gives "machine": {jolt_spin, slowing,
    road_wheel} and, on each turning part, "wheel": {centre, axis, teeth, driven_by (a part's name, or None for the
    driving shaft), same_shaft, on_floor}; the parts stand in the order they are driven. Each stays one piece.
    "swings": [{name, centre, axis, driven_by (a wheel's part), carried_by (a swing's name, or None), angles}] are what
    swings with a wheel, and each part of one says "swing": its name."""
    src = (meta or {}).get("machine")
    if not src:
        return None
    turning = [k for k, p in enumerate(parts) if p.wheel]
    order = {parts[k].name: i for i, k in enumerate(turning)}
    move = Vector(meta["moved"]) + shift
    wheels = []
    for k in turning:
        w = parts[k].wheel
        mine = [i for i, p in enumerate(pieces) if int(p["rr_part"]) == k]
        if len(mine) != 1:
            raise BuildError(f"the wheel {parts[k].name} became {len(mine)} pieces: mark the part whole")
        wheels.append(dict(part=f"{iid}_{parts[k].name}", piece=mine[0],
                           centre=units.unity_vec(tuple(Vector(w["centre"]) + move)), axis=units.unity_vec(w["axis"]),
                           teeth=int(w.get("teeth", 0)), drivenBy=order[w["driven_by"]] if w.get("driven_by") else -1,
                           sameShaft=bool(w.get("same_shaft")), onFloor=bool(w.get("on_floor"))))
    swings, named = [], {}
    for s in src.get("swings") or ():
        mine = [i for i, p in enumerate(pieces) if parts[int(p["rr_part"])].swing == s["name"]]
        named[s["name"]] = len(swings)
        swings.append(dict(part=f"{iid}_{s['name']}", pieces=mine, centre=units.unity_vec(tuple(Vector(s["centre"]) + move)),
                           axis=units.unity_vec(s["axis"]), drivenBy=order[s["driven_by"]],
                           carriedBy=named[s["carried_by"]] if s.get("carried_by") else -1,
                           angles=[round(float(a), 3) for a in s["angles"]]))
    return dict(joltSpin=float(src.get("jolt_spin", 0)), slowing=float(src.get("slowing", 0)),
                roadWheelRadius=float(src.get("road_wheel", 0)), walkSpeed=float(src.get("walk_speed", 0)),
                wheels=wheels, swings=swings)


def _soft_block(entry, meta, lo, hi):
    """The manifest's soft block (Unity axes), or None: from the modelled item's meta, or the catalogue entry's
    "soft" for a Poly Haven model (size from its bounds; a hang item hangs from its top centre)."""
    src = (meta or {}).get("soft") or entry.get("soft")
    if not src:
        return None
    size = src.get("size") or [float(hi[k] - lo[k]) for k in range(3)]
    if src["kind"] == "hang":
        hang = src.get("hangPoint") or [float((lo.x + hi.x) / 2), float((lo.y + hi.y) / 2), float(hi.z)]
    else:
        hang = [0.0, 0.0, 0.0]
    return dict(kind=src["kind"], size=units.vec(tuple(round(v, 5) for v in units.size_to_unity(size))),
                kgPerSquareMetre=float(src.get("kgPerSquareMetre", 0.0)), fabric=src.get("fabric", ""),
                stuffing=src.get("stuffing", "none"), hangPoint=units.vec(tuple(round(v, 5) for v in units.to_unity(hang))),
                surfaceMesh=src.get("surfaceMesh", ""))


def _weaponize(entry, visual, shells, rep):
    w = entry["weapon"]
    group = w["group"]
    lo, hi = bl.bounds(visual)
    c = (lo + hi) / 2
    mass_parts = []
    edge = None
    if group in ("thrown", "rolled"):
        grip = sweet = tuple(c)
    elif w.get("grip_at") == "top":
        grip, sweet = (c.x, c.y, hi.z - 0.06), tuple(c)
    else:
        res = weaponize.prepare(visual, blade=w.get("blade"), parts=entry.get("mass_parts"),
                                orient=w.get("orient", True), carry=shells)
        grip, sweet, edge, mass_parts = res["grip"], res["sweet"], res["edge"], res["mass_parts"]
        shift = _pivot_shift([visual])
        _transform([visual] + shells + mass_parts, Matrix.Translation(shift))
        grip = tuple(Vector(grip) + shift)
        sweet = tuple(Vector(sweet) + shift)
        if edge:
            edge = dict(edge, **{"from": tuple(Vector(edge["from"]) + shift), "to": tuple(Vector(edge["to"]) + shift)})
    block = dict(group=group, kind=w["kind"], grip=units.unity_vec(grip), sweetSpot=units.unity_vec(sweet),
                 edgeFrom=units.unity_vec(edge["from"]) if edge else None,
                 edgeTo=units.unity_vec(edge["to"]) if edge else None,
                 edgeDirection=units.vec(units.to_unity(edge["direction"])) if edge else None,
                 thumbnail=entry["id"] + "_thumb.png")
    return block, mass_parts


# ------------------------------------------------------------------------------------------------ everything

def _listed(path):
    if not path or not os.path.exists(path):
        return {}
    data = json.load(open(path))
    rows = data.items() if isinstance(data, dict) else ((r.get("id"), r) for r in data)
    out = {}
    for mid, r in rows:
        dims = r.get("dimensions") if isinstance(r, dict) else None
        if dims and len(dims) == 3:
            out[mid] = [float(x) for x in dims]
    return out


COMPOSE = r"""
import json, sys
from PIL import Image, ImageDraw
rows, out, cols = json.loads(sys.argv[1]), sys.argv[2], int(sys.argv[3])
tiles = [(label, Image.open(p).convert("RGB")) for label, p in rows]
w, h = tiles[0][1].size
lab = 22
per = (len(tiles) + cols - 1) // cols
sheet = Image.new("RGB", (cols * w, per * (h + lab)), (24, 24, 28))
draw = ImageDraw.Draw(sheet)
for k, (label, im) in enumerate(tiles):
    c, r = divmod(k, per)
    x, y = c * w, r * (h + lab)
    draw.text((x + 6, y + 4), label, fill=(235, 235, 235))
    sheet.paste(im, (x, y + lab))
sheet.save(out, quality=88)
"""


def run_all(dl, out, qa, workers=4, only=None, rebuild=False, listed_path=None):
    entries = catalogue.all_items()
    if only:
        entries = [e for e in entries if e["id"] in only]
    os.makedirs(os.path.join(qa, "reports"), exist_ok=True)
    os.makedirs(os.path.join(qa, "rows"), exist_ok=True)
    listed_path = listed_path or os.path.join(os.path.dirname(os.path.abspath(dl)), "ph_catalog", "models.json")
    todo = []
    for e in entries:
        rp = os.path.join(qa, "reports", e["id"] + ".json")
        if not rebuild and os.path.exists(rp):
            r = json.load(open(rp))
            group = "PolyHaven" if e["source"].startswith("polyhaven:") else "Modelled"
            if r.get("status") == "pass" and os.path.exists(os.path.join(out, group, e["id"], e["id"] + ".model.json")):
                continue
        todo.append(e)
    print(f"BUILD {len(todo)} of {len(entries)} items with {workers} workers", flush=True)
    running = []
    while todo or running:
        while todo and len(running) < workers:
            e = todo.pop(0)
            rp = os.path.join(qa, "reports", e["id"] + ".json")
            log = open(os.path.join(qa, "reports", e["id"] + ".log"), "w")
            cmd = [bpy.app.binary_path, "-b", "--factory-startup", "--python", os.path.abspath(__file__), "--",
                   "--one", e["id"], "--dl", dl, "--out", out, "--report", rp, "--listed", listed_path,
                   "--row", os.path.join(qa, "rows", e["id"] + ".png")]
            running.append((e, rp, subprocess.Popen(cmd, stdout=log, stderr=subprocess.STDOUT), time.time(), log))
        time.sleep(2)
        for item in list(running):
            e, rp, proc, t0, log = item
            if proc.poll() is None and time.time() - t0 < TIMEOUT:
                continue
            if proc.poll() is None:
                proc.kill()
                proc.wait()
            log.close()
            if not os.path.exists(rp) or os.path.getmtime(rp) < t0:
                json.dump(dict(id=e["id"], source=e["source"], kind=e["kind"], display=e["display"],
                               status="dropped", problems=[f"the build process ended without a report "
                                                           f"(exit {proc.returncode})"], notes=[], textures=[]),
                          open(rp, "w"), indent=1)
            r = json.load(open(rp))
            print(f"{r['status'].upper():8s} {e['id']:34s} {r.get('seconds', '?')}s {'; '.join(r['problems'])[:160]}",
                  flush=True)
            running.remove(item)
    return finish_all(catalogue.all_items(), out, qa, dl)   # a partial rebuild still reports on every item


def finish_all(entries, out, qa, dl):
    reports = [json.load(open(os.path.join(qa, "reports", e["id"] + ".json"))) for e in entries
               if os.path.exists(os.path.join(qa, "reports", e["id"] + ".json"))]
    passed = [r for r in reports if r["status"] == "pass"]
    dropped = [r for r in reports if r["status"] != "pass"]
    with open(os.path.join(qa, "qa_report.json"), "w") as f:
        json.dump({"version": 1, "items": len(reports), "passed": len(passed), "dropped": len(dropped),
                   "dropped_items": [{"id": r["id"], "reasons": r["problems"]} for r in dropped],
                   "reports": reports}, f, indent=1)
    dl_credits = os.path.join(dl, "credits_polyhaven.json")
    ph_list = []
    for cand in (os.environ.get("RR_PH_CREDITS"), dl_credits):
        if cand and os.path.exists(cand):
            ph_list = json.load(open(cand))
            break
    os.makedirs(os.path.dirname(CREDITS_OUT), exist_ok=True)
    keep, others = [], {}
    if os.path.exists(CREDITS_OUT):
        try:
            before = json.load(open(CREDITS_OUT))
            keep = [e for e in before.get("polyhaven", []) if str(e.get("role", "")).startswith("fabric:")]
            others = {k: v for k, v in before.items() if k not in ("polyhaven", "modelled")}  # fonts, software: not items
        except ValueError:
            pass
    floor = os.path.join(KIT, "Assets", "_Project", "Art", "Room", "credits_polyhaven_floor.json")
    if os.path.exists(floor):  # the floor atlas (ContentGen/floor) isn't an item: keep its sets credited
        keep += json.load(open(floor))
    with open(CREDITS_OUT, "w") as f:
        json.dump({**merge_credits(ph_list, reports, keep), **others}, f, indent=1)
    rows = [(f"{r['id']}  ({r['kind']}{', ' + str(r.get('pieces')) + ' pieces' if r.get('pieces') else ''})",
             os.path.join(qa, "rows", r["id"] + ".png")) for r in passed]
    rows = [r for r in rows if os.path.exists(r[1])]
    if rows:
        subprocess.run(["python3", "-I", "-c", COMPOSE, json.dumps(rows), os.path.join(qa, "contact_sheet_4.0.jpg"),
                        "3"], check=True)
    print(f"DONE passed={len(passed)} dropped={len(dropped)}", flush=True)
    return reports


def main(argv):
    ap = argparse.ArgumentParser()
    ap.add_argument("--dl", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--qa", default=None)
    ap.add_argument("--workers", type=int, default=4)
    ap.add_argument("--only", default="")
    ap.add_argument("--rebuild", action="store_true")
    ap.add_argument("--listed", default=None)
    ap.add_argument("--one", default=None)
    ap.add_argument("--report", default=None)
    ap.add_argument("--row", default=None)
    a = ap.parse_args(argv)
    if a.one:
        entry = next(e for e in catalogue.all_items() if e["id"] == a.one)
        rep = build_item(entry, a.dl, a.out, listed=_listed(a.listed), row_png=a.row)
        with open(a.report, "w") as f:
            json.dump(rep, f, indent=1)
        return
    qa = a.qa or os.path.join(os.path.dirname(KIT), "content_qa")
    run_all(a.dl, a.out, qa, a.workers, set(filter(None, a.only.split(","))), a.rebuild, a.listed)


if __name__ == "__main__" and "--" in sys.argv:
    main(sys.argv[sys.argv.index("--") + 1:])
