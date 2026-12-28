# manifest.py - the two JSON files each item ships with:
#   <item>.break.json  the glue graph, read by BreakGraphJson (plan Task 2.1 format, version 1);
#   <item>.model.json  what the item is, read by ModelManifest (plan Task 5.1 format, version 1).
# Both are validated here, so a bad item fails in the pipeline rather than in Unity. Inputs are in Blender world
# space and converted with units.py, except model.json's vectors, which callers give in Unity axes.
# Floats are written positionally (0.0000123, never 1.23e-05) so every JSON reader takes them.
import json
import os

import numpy as np

import units

# Keep in step with Assets/_Project/Scripts/RealPhysics/RealMaterial.cs and BodyClass.cs.
REAL_MATERIALS = (
    "Concrete", "Tile", "Plywood", "Pine", "Oak", "Glass", "Porcelain", "Terracotta", "Marble", "Sandstone",
    "Steel", "CastIron", "Brass", "Aluminium", "ABS", "HDPE", "Polycarbonate", "Fruit", "Cake", "Watermelon",
    "Pumpkin", "PapierMache", "BowlingResin", "Football", "Baseball", "Cardboard", "Paper", "Leather", "Electronics",
    "Fabric", "Foam", "Sand", "Candy")
BODY_CLASSES = ("Default", "Stacked", "SmallDebris")
KINDS = ("breakable", "weapon", "fixture", "throwable")

MODEL_FIELDS = ("id", "displayName", "source", "licence", "kind", "material", "realMaterial", "massKg", "massRange",
                "boundsMin", "boundsMax", "bodyClass", "rolls", "rollRadius", "dragCd", "dragArea", "flutters",
                "shell", "pieces", "graph", "interior", "anchor", "phoneTextureMax", "weapon")
MODEL_OPTIONAL = ("massParts", "cutEffect", "soft", "strength", "crackArrest", "breaksAfterBlows", "wheeledSpeed", "machine")
# How a loose piece moves by itself: a round one rolls, a sheet flutters. Keep in step with BreakGraphJson.PieceDto.
MOVES = ("rollRadius", "dragCd", "dragArea", "sheetNormal", "sheetChord")
# A gear train. Keep in step with ModelManifest.Machine and ModelManifest.Wheel.
MACHINE_FIELDS = ("joltSpin", "slowing", "roadWheelRadius", "walkSpeed", "wheels", "swings")
CLOCK_FIELDS = ("hour", "minute", "second", "pendulum", "hourAt", "minuteAt", "secondAt", "swing")  # optional: ModelManifest.Clock
WHEEL_FIELDS = ("part", "piece", "centre", "axis", "teeth", "drivenBy", "sameShaft", "onFloor")
SWING_FIELDS = ("part", "pieces", "centre", "axis", "drivenBy", "carriedBy", "angles")
# Part 2 (4.1): the soft block. Keep in step with ModelManifest.Soft.
SOFT_FIELDS = ("kind", "size", "kgPerSquareMetre", "fabric", "stuffing", "hangPoint", "surfaceMesh")
SOFT_KINDS = ("cloth", "pillow", "rope", "surface", "hang")
SOFT_STUFFING = ("cotton", "feathers", "sand", "none")
FABRICS = ("cotton", "linen", "velvet", "satin", "terry", "leather")
WEAPON_FIELDS = ("group", "kind", "grip", "sweetSpot", "edgeFrom", "edgeTo", "edgeDirection", "thumbnail")
WEAPON_VECTORS = ("grip", "sweetSpot", "edgeFrom", "edgeTo", "edgeDirection")
WEAPON_MAY_BE_NULL = ("edgeFrom", "edgeTo", "edgeDirection")   # blunt weapons have no edge


# ------------------------------------------------------------------------------------------------ writing

def _num(x):
    if isinstance(x, (bool, np.bool_)):
        return "true" if x else "false"
    if isinstance(x, (int, np.integer)):
        return str(int(x))
    x = float(x)
    if x != x or x in (float("inf"), float("-inf")):
        raise ValueError(f"not a finite number: {x}")
    if x == 0:
        return "0"
    return np.format_float_positional(x, unique=True, trim="-")


def dumps(o, indent=0):
    """JSON text, laid out like json.dumps(indent=2), with positional floats."""
    pad, end = "  " * (indent + 1), "  " * indent
    if isinstance(o, dict):
        if not o:
            return "{}"
        return "{\n" + ",\n".join(f"{pad}{json.dumps(str(k))}: {dumps(v, indent + 1)}" for k, v in o.items()) \
            + f"\n{end}}}"
    if isinstance(o, (list, tuple)):
        if not o:
            return "[]"
        return "[\n" + ",\n".join(pad + dumps(v, indent + 1) for v in o) + f"\n{end}]"
    if o is None:
        return "null"
    if isinstance(o, str):
        return json.dumps(o)
    return _num(o)


def _write(path, data):
    d = os.path.dirname(path)
    if d:
        os.makedirs(d, exist_ok=True)
    with open(path, "w", newline="\n") as f:
        f.write(dumps(data) + "\n")


# ------------------------------------------------------------------------------------------------ break.json

def piece_records(results, anchors=(), materials=None, moves=None):
    """Piece records for write_break_json from fracture2 results [(piece, chunk)], in that order. Blender space.
    anchors: piece names fixed to the world (a mirror's back); materials: {piece name: RealMaterial name};
    moves: {piece name: {rollRadius} or {dragCd, dragArea, sheetNormal, sheetChord}}, for pieces that roll or flutter."""
    import bonds
    materials, moves = materials or {}, moves or {}
    out = []
    for p, c in results:
        vol, cen = bonds.volume_centroid(p)
        out.append({"name": p.name, "centroid": cen, "volume": vol, "chunk": int(c), "anchor": p.name in anchors,
                    "material": materials.get(p.name, ""), "moves": moves.get(p.name, {})})
    return out


def _moves(k, moves):
    """The optional fields of piece k that say how it moves, checked and in Unity axes ({} for an ordinary piece)."""
    for f in moves:
        if f not in MOVES:
            raise ValueError(f"piece {k}: unknown field '{f}'")
    for f in ("rollRadius", "dragCd", "dragArea"):
        if moves.get(f, 0) < 0:
            raise ValueError(f"piece {k}: {f} must not be negative")
    normal, chord = moves.get("sheetNormal"), moves.get("sheetChord")
    if (normal is None) != (chord is None) or (normal is not None and not moves.get("dragArea", 0) > 0):
        raise ValueError(f"piece {k}: a sheet needs its normal, its chord and its face area")
    if normal is not None:
        n, c = np.array(normal, float), np.array(chord, float)
        if abs(n @ c) > 0.05 * np.linalg.norm(n) * np.linalg.norm(c):
            raise ValueError(f"piece {k}: a sheet's chord must lie in its face")
    return {f: units.unity_vec(moves[f]) if f.startswith("sheet") else float(moves[f]) for f in MOVES if f in moves}


def write_break_json(path, name, material, size, pieces, bonds):
    """Writes <item>.break.json. material: the item's RealMaterial name; size: the item's Blender size;
    pieces: piece_records(...); bonds: bonds.find_bonds(...). Raises ValueError on anything BreakGraphJson refuses."""
    if material not in REAL_MATERIALS:
        raise ValueError(f"item material '{material}' is not a RealMaterial")
    if not pieces:
        raise ValueError("no pieces")
    names = set()
    for k, p in enumerate(pieces):
        if p.get("material", "") not in ("",) + REAL_MATERIALS:
            raise ValueError(f"piece {k}: material '{p['material']}' is not a RealMaterial")
        if not p["volume"] > 0:
            raise ValueError(f"piece {k}: volume {p['volume']} must be > 0")
        if p["name"] in names:
            raise ValueError(f"piece {k}: name '{p['name']}' twice")
        names.add(p["name"])
    pairs = set()
    for k, b in enumerate(bonds):
        for end in ("a", "b"):
            if not 0 <= b[end] < len(pieces):
                raise ValueError(f"bond {k}: piece {b[end]} out of range")
        if b["a"] == b["b"]:
            raise ValueError(f"bond {k}: glues piece {b['a']} to itself")
        pair = (min(b["a"], b["b"]), max(b["a"], b["b"]))
        if pair in pairs:
            raise ValueError(f"bond {k}: pair {pair} appears twice")
        pairs.add(pair)
        if not b["area"] > 0:
            raise ValueError(f"bond {k}: area {b['area']} must be > 0")
    data = {
        "version": 1, "name": name, "material": material, "size": units.vec(units.size_to_unity(size)),
        "pieces": [{"name": p["name"], "centroid": units.unity_vec(p["centroid"]), "volume": float(p["volume"]),
                    "chunk": int(p.get("chunk", 0)), "anchor": bool(p.get("anchor", False)),
                    "material": p.get("material", ""), **_moves(k, p.get("moves", {}))} for k, p in enumerate(pieces)],
        "bonds": [{"a": int(b["a"]), "b": int(b["b"]), "area": float(b["area"]),
                   "centroid": units.unity_vec(b["centroid"]), "normal": units.unity_vec(b["normal"]),
                   "between": bool(b["between"])} for b in bonds],
    }
    _write(path, data)
    return data


# ------------------------------------------------------------------------------------------------ model.json

def _is_vec(v):
    return isinstance(v, dict) and set(v) == {"x", "y", "z"} and all(isinstance(v[k], (int, float)) for k in v)


def _check_model(f):
    for k in f:
        if k not in MODEL_FIELDS and k not in MODEL_OPTIONAL:
            raise ValueError(f"unknown field '{k}'")
    for k in MODEL_FIELDS:
        if k not in f:
            raise ValueError(f"missing field '{k}'")
    if f["kind"] not in KINDS:
        raise ValueError(f"kind '{f['kind']}' is not one of {KINDS}")
    if f["realMaterial"] not in REAL_MATERIALS:
        raise ValueError(f"realMaterial '{f['realMaterial']}' is not a RealMaterial")
    if f["bodyClass"] not in BODY_CLASSES:
        raise ValueError(f"bodyClass '{f['bodyClass']}' is not one of {BODY_CLASSES}")
    lo, hi = f["massRange"]
    if not 0 < lo <= hi:
        raise ValueError(f"massRange {f['massRange']} must be 0 < low <= high")
    if not lo <= f["massKg"] <= hi:
        raise ValueError(f"massKg {f['massKg']} is outside massRange {f['massRange']}")
    for k in ("boundsMin", "boundsMax"):
        if not _is_vec(f[k]):
            raise ValueError(f"{k} must be {{x, y, z}}")
    if any(f["boundsMin"][a] > f["boundsMax"][a] for a in "xyz"):
        raise ValueError("boundsMin is above boundsMax")
    if not isinstance(f["shell"], list) or not all(isinstance(s, str) for s in f["shell"]):
        raise ValueError("shell must be a list of mesh names")
    w = f["weapon"]
    if f["kind"] == "weapon":
        if not isinstance(w, dict):
            raise ValueError("kind 'weapon' needs a weapon block")
        for k in WEAPON_FIELDS:
            if k not in w:
                raise ValueError(f"weapon block lacks '{k}'")
        for k in w:
            if k not in WEAPON_FIELDS:
                raise ValueError(f"weapon block has unknown field '{k}'")
        for k in WEAPON_VECTORS:
            if not (_is_vec(w[k]) or (w[k] is None and k in WEAPON_MAY_BE_NULL)):
                raise ValueError(f"weapon {k} must be {{x, y, z}}")
    elif w is not None:
        raise ValueError("a weapon block belongs only on kind 'weapon'")
    for k, part in enumerate(f.get("massParts", [])):
        if not isinstance(part, dict) or set(part) != {"name", "material", "boundsMin", "boundsMax"}:
            raise ValueError(f"massParts[{k}] needs exactly name, material, boundsMin, boundsMax")
        if part["material"] not in REAL_MATERIALS:
            raise ValueError(f"massParts[{k}] material '{part['material']}' is not a RealMaterial")
        if not (_is_vec(part["boundsMin"]) and _is_vec(part["boundsMax"])):
            raise ValueError(f"massParts[{k}] bounds must be {{x, y, z}}")
    if "cutEffect" in f and not isinstance(f["cutEffect"], str):
        raise ValueError("cutEffect must be an effect name")
    if "soft" in f:
        _check_soft(f["soft"])
    if f.get("wheeledSpeed", 0) < 0:
        raise ValueError("wheeledSpeed must not be negative")
    if "machine" in f:
        _check_machine(f["machine"], f["kind"])


def _check_machine(machine, kind):
    if kind != "breakable":
        raise ValueError("only a breakable can be a machine")
    if set(machine) - {"clock"} != set(MACHINE_FIELDS) or not machine["wheels"]:
        raise ValueError(f"the machine block needs exactly {', '.join(MACHINE_FIELDS)}, with at least one wheel")
    if min(machine["joltSpin"], machine["slowing"], machine["roadWheelRadius"], machine["walkSpeed"]) < 0:
        raise ValueError("the machine's values must not be negative")
    for k, w in enumerate(machine["wheels"]):
        if set(w) != set(WHEEL_FIELDS):
            raise ValueError(f"machine wheel {k} needs exactly {', '.join(WHEEL_FIELDS)}")
        if not (_is_vec(w["centre"]) and _is_vec(w["axis"])):
            raise ValueError(f"machine wheel {k}: centre and axis must be {{x, y, z}}")
        if not -1 <= w["drivenBy"] < k:
            raise ValueError(f"machine wheel {k} must be driven by one before it in the list, or -1")
        if w["drivenBy"] >= 0 and not w["sameShaft"] and not (w["teeth"] > 0 and machine["wheels"][w["drivenBy"]]["teeth"] > 0):
            raise ValueError(f"machine wheel {k} meshes with another, so both need teeth")
    for k, s in enumerate(machine["swings"]):
        if set(s) != set(SWING_FIELDS) or not (_is_vec(s["centre"]) and _is_vec(s["axis"])):
            raise ValueError(f"machine swing {k} needs exactly {', '.join(SWING_FIELDS)}")
        if not s["pieces"] or len(s["angles"]) < 2:
            raise ValueError(f"machine swing {k} needs its pieces and its angles")
        if not 0 <= s["drivenBy"] < len(machine["wheels"]) or not -1 <= s["carriedBy"] < k:
            raise ValueError(f"machine swing {k}: a wheel must swing it, and what carries it comes before it in the list")
    c = machine.get("clock")
    if c is not None and (set(c) != set(CLOCK_FIELDS) or not all(0 < c[h] < len(machine["wheels"]) for h in ("hour", "minute", "second"))
                          or not 0 <= c["pendulum"] < len(machine["swings"])):
        raise ValueError(f"the clock block needs exactly {', '.join(CLOCK_FIELDS)}: three wheels after the first, and a swinging part")


def _check_soft(soft):
    if not isinstance(soft, dict):
        raise ValueError("soft must be a block")
    for k in soft:
        if k not in SOFT_FIELDS:
            raise ValueError(f"soft block has unknown field '{k}'")
    for k in SOFT_FIELDS:
        if k not in soft:
            raise ValueError(f"soft block lacks '{k}'")
    if soft["kind"] not in SOFT_KINDS:
        raise ValueError(f"soft kind '{soft['kind']}' is not one of {', '.join(SOFT_KINDS)}")
    if soft["stuffing"] not in SOFT_STUFFING:
        raise ValueError(f"soft stuffing '{soft['stuffing']}' is not one of {', '.join(SOFT_STUFFING)}")
    if soft["fabric"] not in FABRICS + ("",):
        raise ValueError(f"soft fabric '{soft['fabric']}' is not one of {', '.join(FABRICS)}")
    for k in ("size", "hangPoint"):
        if not _is_vec(soft[k]):
            raise ValueError(f"soft {k} must be {{x, y, z}}")
    if not isinstance(soft["kgPerSquareMetre"], (int, float)) or soft["kgPerSquareMetre"] < 0:
        raise ValueError("soft kgPerSquareMetre must be a number, 0 or more")
    if not isinstance(soft["surfaceMesh"], str):
        raise ValueError("soft surfaceMesh must be a mesh name")


def write_model_json(path, **fields):
    """Writes <item>.model.json (version 1). Vectors are Unity-axes {x, y, z} dicts (units.unity_vec,
    units.unity_bounds). Raises ValueError naming the first problem."""
    _check_model(fields)
    data = {"version": 1}
    for k in MODEL_FIELDS + MODEL_OPTIONAL:
        if k in fields:
            data[k] = fields[k]
    _write(path, data)
    return data
