# units.py - Blender world axes <-> Unity axes, for everything the pipeline writes into JSON.
#
# breaklib.export_fbx writes FBX with axis_forward=-Z, axis_up=Y and bake_space_transform, so a Blender point
# (x, y, z) lands in the FBX as (x, z, -y); Unity's importer then flips X (left-handed). Net: (-x, z, -y).
# Sizes are magnitudes, so they only swap: (x, z, y). Plain Python; usable outside Blender.


def _xyz(v):
    if isinstance(v, dict):
        return float(v["x"]), float(v["y"]), float(v["z"])
    return float(v[0]), float(v[1]), float(v[2])


def _clean(t):
    # -0.0 prints as "-0.0" in JSON; keep files tidy.
    return tuple(0.0 if c == 0 else c for c in t)


def to_unity(v):
    """A Blender point or direction in Unity axes: (-x, z, -y)."""
    x, y, z = _xyz(v)
    return _clean((-x, z, -y))


def from_unity(v):
    """The inverse of to_unity."""
    x, y, z = _xyz(v)
    return _clean((-x, -z, y))


def size_to_unity(s):
    """A Blender size (x, y, z), as magnitudes in Unity axes: (x, z, y)."""
    x, y, z = _xyz(s)
    return abs(x), abs(z), abs(y)


def vec(t):
    """A Unity-axes tuple as a JSON {"x","y","z"} object."""
    x, y, z = _xyz(t)
    return {"x": x, "y": y, "z": z}


def unity_vec(v):
    """A Blender point as a JSON {"x","y","z"} object in Unity axes."""
    return vec(to_unity(v))


def unity_bounds(lo, hi):
    """Blender bounds (min corner, max corner) as Unity bounds dicts. Flipped axes swap min and max."""
    a, b = to_unity(lo), to_unity(hi)
    return vec(tuple(min(a[k], b[k]) for k in range(3))), vec(tuple(max(a[k], b[k]) for k in range(3)))
