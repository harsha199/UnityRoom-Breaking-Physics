"""The right hand's skeleton as data (pure Python, no Blender): bone names, rest positions, joint limits, forward kinematics.
Everything is in the hand's own frame in Unity axes: the wrist is the origin, the fingers point +Z, the back of the hand faces +Y
and the thumb is on the -X side. Rotations follow Unity's Quaternion.AngleAxis (left-handed): a positive angle about +X turns
+Z toward -Y (a finger closing onto the palm)."""
import math

FINGERS = ["index", "middle", "ring", "pinky"]
KNUCKLE_X = {"index": -0.0285, "middle": -0.0095, "ring": 0.0095, "pinky": 0.0275}
KNUCKLE_Z = {"index": 0.092, "middle": 0.095, "ring": 0.089, "pinky": 0.079}
PHALANX = {"index": (0.040, 0.024, 0.020), "middle": (0.044, 0.027, 0.021),
           "ring": (0.041, 0.025, 0.020), "pinky": (0.032, 0.019, 0.018)}
RADIUS = {"index": 0.0100, "middle": 0.0105, "ring": 0.0097, "pinky": 0.0083}   # at the knuckle; tapers to 70% at the tip
THUMB_BASE = (-0.022, -0.006, 0.020)
THUMB_LENGTHS = (0.052, 0.044)
THUMB_DIR = (-0.55, -0.15, 0.82)
FOREARM_LENGTH = 0.19
PALM_END = 0.090

# joint limits in degrees: (flex_min, flex_max, spread_min, spread_max)
LIMITS = {
    "wrist": (-60.0, 60.0, -20.0, 20.0),
    "finger_1": (0.0, 90.0, -20.0, 20.0),
    "finger_2": (0.0, 100.0, 0.0, 0.0),
    "finger_3": (0.0, 80.0, 0.0, 0.0),
    "thumb_1": (0.0, 60.0, -20.0, 20.0),
    "thumb_2": (0.0, 80.0, 0.0, 0.0),
}


def sub(a, b): return (a[0] - b[0], a[1] - b[1], a[2] - b[2])
def add(a, b): return (a[0] + b[0], a[1] + b[1], a[2] + b[2])
def mul(a, s): return (a[0] * s, a[1] * s, a[2] * s)
def dot(a, b): return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]
def cross(a, b): return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])
def length(a): return math.sqrt(dot(a, a))
def norm(a):
    n = length(a)
    return (a[0] / n, a[1] / n, a[2] / n)


def rotate(v, axis, degrees):
    """Unity's AngleAxis: +90 about +X takes +Z to -Y."""
    a = norm(axis)
    t = math.radians(degrees)
    c, s = math.cos(t), math.sin(t)
    # Rodrigues: the same component formula as a right-handed system (the handedness is only in how it looks)
    return add(add(mul(v, c), mul(cross(a, v), s)), mul(a, dot(a, v) * (1 - c)))


def limit_key(name):
    if name == "wrist": return "wrist"
    if "_" not in name: return "none"
    if name.startswith("thumb"): return name
    return "finger_" + name.split("_")[1]


def build():
    """Returns an ordered list of bones: dicts with name, parent, head, tail, flexAxis, spreadAxis, limits, radius."""
    bones = []
    z = (0.0, 0.0, 1.0)
    bones.append(dict(name="forearm", parent=None, head=(0, 0, -FOREARM_LENGTH), tail=(0, 0, 0), radius=0.030))
    bones.append(dict(name="wrist", parent="forearm", head=(0, 0, 0), tail=(0, 0, 0.012), radius=0.032))
    bones.append(dict(name="palm", parent="wrist", head=(0, 0, 0.012), tail=(0, 0, PALM_END), radius=0.040))
    for f in FINGERS:
        head = (KNUCKLE_X[f], 0.0, KNUCKLE_Z[f])
        parent = "palm"
        for k, ln in enumerate(PHALANX[f], start=1):
            tail = add(head, (0, 0, ln))
            r = RADIUS[f] * (1.0 - 0.3 * (k - 1) / 2.0)
            bones.append(dict(name="%s_%d" % (f, k), parent=parent, head=head, tail=tail, radius=r))
            parent, head = "%s_%d" % (f, k), tail
    d = norm(THUMB_DIR)
    head, parent = THUMB_BASE, "palm"
    for k, ln in enumerate(THUMB_LENGTHS, start=1):
        tail = add(head, mul(d, ln))
        bones.append(dict(name="thumb_%d" % k, parent=parent, head=head, tail=tail, radius=0.0105 - 0.0015 * k))
        parent, head = "thumb_%d" % k, tail
    thumb_flex = norm(cross(d, norm((0.6, -0.8, 0.0))))
    thumb_spread = norm(cross(thumb_flex, d))
    for b in bones:
        n = b["name"]
        if n.startswith("thumb"):
            b["flexAxis"], b["spreadAxis"] = thumb_flex, thumb_spread
        else:
            b["flexAxis"], b["spreadAxis"] = (1.0, 0.0, 0.0), (0.0, 1.0, 0.0)
        b["limits"] = LIMITS.get(limit_key(n), (0.0, 0.0, 0.0, 0.0))
    return bones


def chain_pose(chain, flex, spread=0.0):
    """Forward kinematics of a bone chain (a finger or the thumb): flex[i] degrees about bone i's flex axis, and the first bone
    also spreads. Returns a list of (head, tail, back) per bone, where back is the unit vector the back of the hand faces
    (the palm side of a pad is -back). Each rotation turns everything beyond its joint, axes included."""
    heads = [tuple(b["head"]) for b in chain]
    tails = [tuple(b["tail"]) for b in chain]
    flexes = [tuple(b["flexAxis"]) for b in chain]
    spreads = [tuple(b["spreadAxis"]) for b in chain]
    backs = [(0.0, 1.0, 0.0)] * len(chain)
    for i in range(len(chain)):
        ops = []
        if i == 0 and spread: ops.append((spreads[0], spread))
        ops.append((flexes[i], flex[i]))
        pivot = heads[i]
        for axis, ang in ops:
            for j in range(i, len(chain)):
                if j > i: heads[j] = add(pivot, rotate(sub(heads[j], pivot), axis, ang))
                tails[j] = add(pivot, rotate(sub(tails[j], pivot), axis, ang))
                if j > i:
                    flexes[j] = rotate(flexes[j], axis, ang)
                    spreads[j] = rotate(spreads[j], axis, ang)
                backs[j] = rotate(backs[j], axis, ang)
    return list(zip(heads, tails, backs))


def pads(chain, flex, spread=0.0):
    """The fingertip's contact points: the palm side of the middle and the end of the last phalanx (and for a finger the middle
    phalanx's middle), each with its radius. Returns [(point, radius)]."""
    pose = chain_pose(chain, flex, spread)
    out = []
    for idx in (len(chain) - 1, len(chain) - 2):
        if idx < 0: continue
        head, tail, back = pose[idx]
        r = chain[idx]["radius"] * (0.8 if idx == len(chain) - 1 else 1.0)
        for t in ((0.5, 1.0) if idx == len(chain) - 1 else (0.5,)):
            c = add(head, mul(sub(tail, head), t))
            out.append((sub(c, mul(back, r)), r))
    return out
