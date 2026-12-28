"""The bones that move by themselves: the long hair in chains, and the loose hem of the shirt. The game swings them on springs
(Character/SpringChains.cs) and keeps them out of the solid shapes listed here. Body frame: Blender axes, metres, without the sole."""
import numpy as np
from scipy.spatial import cKDTree

HAIR_X = (-0.092, -0.046, 0.0, 0.046, 0.092)        # five chains side by side down the back
HAIR_Z = (1.525, 1.440, 1.355, 1.270, 1.185)        # their joints; the last is the free end
LOW = (0, 2, 4)                                     # the lightest hair hangs on three of them
HEM_TOP, HEM_END = 0.955, 0.830
HEM = {"Front": (0.0, -0.160), "Back": (0.0, 0.106), "Left": (0.185, -0.030), "Right": (-0.185, -0.030)}
# solid: bone, one end, other end, radius
SOLID = [
    ("Head", (0.0, -0.035, 1.660), (0.0, -0.028, 1.625), 0.088),
    ("Neck", (0.0, 0.000, 1.460), (0.0, -0.020, 1.560), 0.052),
    ("UpperChest", (-0.080, -0.022, 1.350), (-0.066, -0.024, 1.420), 0.092),
    ("UpperChest", (0.080, -0.022, 1.350), (0.066, -0.024, 1.420), 0.092),
    ("Chest", (-0.075, -0.026, 1.180), (-0.080, -0.022, 1.350), 0.092),
    ("Chest", (0.075, -0.026, 1.180), (0.080, -0.022, 1.350), 0.092),
    ("Shoulder_L", (0.040, -0.012, 1.420), (0.165, -0.018, 1.392), 0.062),
    ("Shoulder_R", (-0.040, -0.012, 1.420), (-0.165, -0.018, 1.392), 0.062),
    ("UpperArm_L", (0.170, -0.022, 1.392), (0.300, -0.044, 1.228), 0.060),
    ("UpperArm_R", (-0.170, -0.022, 1.392), (-0.300, -0.044, 1.228), 0.060),
]
THIGH = [("UpperLeg_L", (0.096, -0.016, 0.900), (0.130, -0.040, 0.600), 0.088),
         ("UpperLeg_R", (-0.096, -0.016, 0.900), (-0.130, -0.040, 0.600), 0.088)]


def hair_name(c, j):
    return f"Hair_{'ABCDE'[c]}{j + 1}"


def add_bones(rig, hair):
    """The rig with the extra bones; nothing that is already there changes."""
    v = hair.v
    chains = []
    names, heads, tails, parents = list(rig.names), dict(rig.head), dict(rig.tail), dict(rig.parent)
    for c, x in enumerate(HAIR_X):
        p = []
        for z in HAIR_Z:
            near = (np.abs(v[:, 0] - x) < 0.030) & (np.abs(v[:, 2] - z) < 0.028)
            if near.sum() < 8:
                near = np.argsort(np.linalg.norm(v[:, [0, 2]] - [x, z], axis=1))[:20]
            p.append([x, float(np.median(v[near, 1])), z])
        p = np.array(p)
        for j in range(len(HAIR_Z) - 1):
            n = hair_name(c, j)
            names.append(n)
            heads[n], tails[n], parents[n] = p[j], p[j + 1], "Head" if j == 0 else hair_name(c, j - 1)
        chains.append({"name": f"Hair_{'ABCDE'[c]}", "kind": "hair", "bones": [hair_name(c, j) for j in range(len(HAIR_Z) - 1)],
                       "end": p[-1], "low": c in LOW})
    for side, (x, y) in HEM.items():
        n = f"Hem_{side}"
        names.append(n)
        heads[n], tails[n], parents[n] = np.array([x, y, HEM_TOP]), np.array([x, y, HEM_END]), "Hips"
        chains.append({"name": n, "kind": "hem", "bones": [n], "end": tails[n], "low": True})
    rig.names, rig.head, rig.tail, rig.parent = names, heads, tails, parents
    rig.i = {n: i for i, n in enumerate(names)}
    return chains


def widen(w, rig):
    """Room for the new bones in weights made before there were any."""
    return np.pad(w, ((0, 0), (0, len(rig.names) - w.shape[1])))


def between(x, places):
    """Which two places x lies between, and how far: indices a, b and the share of b."""
    places = np.asarray(places)
    b = np.clip(np.searchsorted(places, x), 1, len(places) - 1)
    a = b - 1
    return a, b, np.clip((x - places[a]) / (places[b] - places[a]), 0, 1)


def weigh_hair(m, rig, low):
    """Hangs the hair on the head and, below the ears, on the chains: never more than four bones to a point."""
    w = np.zeros((len(m.v), len(rig.names)))
    use = LOW if low else range(len(HAIR_X))
    a, b, t = between(m.v[:, 0], [HAIR_X[c] for c in use])
    joints = len(HAIR_Z) - 1
    # along: 0 is the first joint; a point half way down a bone is all that bone's
    s = np.interp(-m.v[:, 2], [-z for z in HAIR_Z], np.arange(joints + 1.0)) - 0.5
    over = np.clip((HAIR_Z[0] + 0.045 - m.v[:, 2]) / 0.090, 0, 1)
    over = over * over * (3 - 2 * over)                              # the head lets go over 9 cm round the first joint
    k0 = np.clip(np.floor(s), 0, joints - 1).astype(int)
    k1 = np.minimum(k0 + 1, joints - 1)
    f = np.clip(s - k0, 0, 1)
    rows = np.arange(len(m.v))
    for c, share in ((np.array(use)[a], 1 - t), (np.array(use)[b], t)):
        for k, part in ((k0, 1 - f), (k1, f)):
            col = np.array([[rig.i[hair_name(i, j)] for j in range(joints)] for i in range(len(HAIR_X))])[c, k]
            np.add.at(w, (rows, col), share * part * over)
    w[:, rig.i["Head"]] += 1 - over
    m.w = w
    return m


def weigh_hem(m, rig, trousers):
    """The lowest part of the shirt is taken along by the thighs as much as the trousers under it are (a raised knee lifts it, it
    is not run through), and follows its four hem bones a little."""
    v = m.v
    w = widen(m.w, rig)
    around = np.arctan2(v[:, 0], -v[:, 1] - 0.03)                    # 0 in front, +90 degrees on her left
    centres = {n: np.arctan2(x, -y - 0.03) for n, (x, y) in HEM.items()}
    share = {}
    for n, a in centres.items():
        d = np.abs((around - a + np.pi) % (2 * np.pi) - np.pi)
        share[n] = np.clip(1 - d / (np.pi / 2), 0, 1)
    total = sum(share.values())
    leg = [rig.i[f"{b}_{s}"] for b in ("UpperLeg", "UpperLegTwist") for s in "LR"]
    d, i = cKDTree(trousers.v).query(v, k=10)
    near = 1 / (d + 0.004)
    legs = (trousers.w[:, leg].sum(1)[i] * near).sum(1) / near.sum(1)  # so much the cloth below goes with the thighs
    over = np.clip((1.05 - v[:, 2]) / 0.09, 0, 1)
    over = over * over * (3 - 2 * over)
    was = w[:, leg].sum(1)
    legs = was * (1 - over) + legs * over
    w[:, leg] = 0
    w /= np.maximum(w.sum(1, keepdims=True), 1e-9)
    left = np.clip(v[:, 0] / 0.16 + 0.5, 0, 1)
    left = left * left * (3 - 2 * left)
    w *= (1 - legs)[:, None]
    w[:, rig.i["UpperLeg_L"]] += legs * left
    w[:, rig.i["UpperLeg_R"]] += legs * (1 - left)
    down = np.clip((HEM_TOP - v[:, 2]) / (HEM_TOP - HEM_END), 0, 1) ** 1.3 * 0.25
    w *= (1 - down)[:, None]
    for n in HEM:
        w[:, rig.i[f"Hem_{n}"]] += down * share[n] / np.maximum(total, 1e-6)
    m.w = w
    return m
