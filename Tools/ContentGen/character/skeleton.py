"""The character's skeleton: names, parents, and which MakeHuman bones feed each one. Plain numpy.
The hand bones are exactly those of Data/Hands/hand_spec.json (same names plus _L or _R), so HandRig, GripPose and grips.json
work on this hand unchanged. Body frame: Blender axes (Z up, facing -Y, left on +X), metres."""
import json
import os
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "blender"))
import handspec as H  # noqa: E402  (the game's hand skeleton, shared with make_hand.py)

SPINE = [("Hips", None, ["root", "spine05", "pelvis.L", "pelvis.R"]), ("Spine", "Hips", ["spine04", "spine03"]),
         ("Chest", "Spine", ["spine02", "breast.L", "breast.R"]), ("UpperChest", "Chest", ["spine01"]),
         ("Neck", "UpperChest", ["neck01", "neck02"]), ("Head", "Neck", ["neck03", "head"]), ("Jaw", "Head", ["jaw"])]
LIMBS = [("Shoulder", "UpperChest", ["clavicle", "shoulder01"]), ("UpperArm", "Shoulder", ["upperarm01"]),
         ("UpperArmTwist", "UpperArm", ["upperarm02"]), ("LowerArm", "UpperArm", ["lowerarm01"]),
         ("LowerArmTwist", "LowerArm", ["lowerarm02"]),
         ("UpperLeg", "Hips", ["upperleg01"]), ("UpperLegTwist", "UpperLeg", ["upperleg02"]),
         ("LowerLeg", "UpperLeg", ["lowerleg01", "lowerleg02"]), ("Foot", "LowerLeg", ["foot"]), ("Toes", "Foot", None)]
FINGER = {"thumb": 1, "index": 2, "middle": 3, "ring": 4, "pinky": 5}


def unit(v):
    return v / np.linalg.norm(v)


def frame(origin, z, up):
    """A 4x4 with the given Z axis and Y as near 'up' as it can be (right-handed)."""
    z = unit(z)
    y = unit(up - z * (up @ z))
    m = np.eye(4)
    m[:3, 0], m[:3, 1], m[:3, 2], m[:3, 3] = np.cross(y, z), y, z, origin
    return m


def turn(a, b):
    """The shortest rotation taking direction a to b."""
    a, b = unit(a), unit(b)
    v, c = np.cross(a, b), a @ b
    k = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]])
    return np.eye(3) + k + k @ k / (1 + c)


def about(point, r):
    m = np.eye(4)
    m[:3, :3] = r
    m[:3, 3] = point - r @ point
    return m


def spec_bones():
    """hand_spec.json's own build, with vectors as arrays (Unity axes, right hand)."""
    out = []
    for b in H.build():
        d = dict(b)
        for k in ("head", "tail", "flexAxis", "spreadAxis"):
            d[k] = np.array(b[k], float)
        out.append(d)
    return out


def spec_to_blender(p, side):
    """A point in the hand's frame (Unity axes, right hand) to Blender axes; the left hand is its mirror image."""
    p = np.asarray(p, float)
    s = 1.0 if side == "L" else -1.0
    return np.stack([s * p[..., 0], -p[..., 2], p[..., 1]], axis=-1)


# ---- posing (linear blend skinning), used by the cloth simulation and the preview pictures ----

def rot(axis, degrees):
    a = unit(np.asarray(axis, float))
    t = np.radians(degrees)
    k = np.array([[0, -a[2], a[1]], [a[2], 0, -a[0]], [-a[1], a[0], 0]])
    return np.eye(3) + np.sin(t) * k + (1 - np.cos(t)) * k @ k


def pose_matrices(names, heads, parents, turns, shift=None):
    """World matrices that carry the bind pose to a pose: turns = {bone: 3x3 rotation about its own joint, in bind-pose axes},
    applied from the root outwards. 'shift' moves the root."""
    done = {}

    def of(n):
        if n in done:
            return done[n]
        m = of(parents[n]) if parents[n] else np.eye(4)
        if not parents[n] and shift is not None:
            m = m.copy()
            m[:3, 3] += shift
        if n in turns:
            m = m @ about(heads[n], turns[n])
        done[n] = m
        return m
    return np.stack([of(n) for n in names])


def skin(v, w, mats):
    out = np.zeros_like(v)
    h = np.c_[v, np.ones(len(v))]
    for b in np.where(w.max(0) > 1e-4)[0]:
        out += w[:, b:b + 1] * (h @ mats[b].T)[:, :3]
    return out


class Rig:
    """The saved body stage, ready to pose."""

    def __init__(self, path):
        d = np.load(path, allow_pickle=False)
        self.v, self.w, self.straight = d["v"], d["w"], d["straight"]
        self.names = [str(n) for n in d["bones"]]
        self.i = {n: i for i, n in enumerate(self.names)}
        self.head = {n: d["head"][i] for n, i in self.i.items()}
        self.tail = {n: d["tail"][i] for n, i in self.i.items()}
        self.parent = {n: str(d["parent"][i]) or None for n, i in self.i.items()}
        self.hand = {"L": d["hand_L"], "R": d["hand_R"]}

    def mats(self, turns, shift=None):
        return pose_matrices(self.names, self.head, self.parent, turns, shift)

    def arm_turns(self, lift=0.0, forward=0.0, elbow=0.0):
        """Both arms lifted sideways by 'lift' degrees (down when negative) from the bind pose, brought forward, elbows bent."""
        out = {}
        for side, s in (("L", 1.0), ("R", -1.0)):
            r = rot([1, 0, 0], -forward) @ rot([0, 1, 0], -s * lift)
            out[f"UpperArm_{side}"] = r
            if elbow:
                a = unit(self.tail[f"UpperArm_{side}"] - self.head[f"UpperArm_{side}"])
                f = unit(self.tail[f"LowerArm_{side}"] - self.head[f"LowerArm_{side}"])
                out[f"LowerArm_{side}"] = rot(np.cross(a, f), elbow)
        return out
