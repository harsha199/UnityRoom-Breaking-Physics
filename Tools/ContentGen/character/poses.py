"""Standing poses for the pictures (phase 1 has no animation): relaxed, hands shown open, and holding the bat with both hands.
A pose is {bone: 3x3 turn about its own joint, in the axes of the bind pose}, applied from the hips outwards."""
import json
import os

import numpy as np

import skeleton as S

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", ".."))
FINGERS = ("thumb", "index", "middle", "ring", "pinky")
# Blender axes (z up, facing -y) to Unity axes (y up, facing +z); a mirror, like the hand's own frame
TO_UNITY = np.array([[-1.0, 0, 0], [0, 0, 1], [0, -1, 0]])
REST_CURL = [6, 14, 0, 16, 24, 12, 20, 28, 14, 24, 31, 15, 28, 34, 16]


def grips(weapon="baseball_bat"):
    d = json.load(open(os.path.join(ROOT, "Assets", "_Project", "Data", "Hands", "grips.json")))
    return next(g for g in d["grips"] if g["id"] == weapon)


def quat(q):
    x, y, z, w = np.array(q, float) / np.linalg.norm(q)
    return np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                     [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                     [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])


def to_quat(m):
    """Rotation matrix to (x, y, z, w)."""
    k = np.array([[m[0, 0] - m[1, 1] - m[2, 2], 0, 0, 0], [m[0, 1] + m[1, 0], m[1, 1] - m[0, 0] - m[2, 2], 0, 0],
                  [m[0, 2] + m[2, 0], m[1, 2] + m[2, 1], m[2, 2] - m[0, 0] - m[1, 1], 0],
                  [m[2, 1] - m[1, 2], m[0, 2] - m[2, 0], m[1, 0] - m[0, 1], m[0, 0] + m[1, 1] + m[2, 2]]]) / 3
    w, v = np.linalg.eigh(k)
    q = v[:, -1]
    return q if q[3] >= 0 else -q


def fingers(rig, side, curl, spread=(0, 0, 0, 0, 0)):
    """The game's own finger angles (15 curls, 5 spreads, as in grips.json) for one hand; same limits, same order of turning."""
    h = rig.hand[side][:3, :3]
    back = np.linalg.inv(h)
    out = {}
    spec = {b["name"]: b for b in S.spec_bones()}
    for f, name in enumerate(FINGERS):
        for k in range(2 if name == "thumb" else 3):
            b = spec[f"{name}_{k + 1}"]
            lo, hi, slo, shi = b["limits"]
            r = S.rot(b["flexAxis"], np.clip(curl[f * 3 + k], lo, hi))
            if k == 0 and spread[f]:
                r = r @ S.rot(b["spreadAxis"], np.clip(spread[f], slo, shi))
            out[f"{name}_{k + 1}_{side}"] = h @ r @ back
    return out


def stand(rig, inward=4.0, bend=5.0):
    """Feet under the hips instead of the bind pose's wide stance, with the knees just off straight."""
    out = {}
    for side, s in (("L", 1), ("R", -1)):
        out[f"UpperLeg_{side}"] = S.rot([0, 1, 0], s * inward) @ S.rot([1, 0, 0], -bend * 0.5)
        out[f"LowerLeg_{side}"] = S.rot([1, 0, 0], bend)
        out[f"Foot_{side}"] = S.rot([1, 0, 0], -bend * 0.5) @ S.rot([0, 1, 0], -s * inward)
    return out


def relaxed(rig):
    t = {**stand(rig), **rig.arm_turns(lift=-27, forward=7, elbow=16)}
    for side in "LR":
        t.update(fingers(rig, side, REST_CURL))
    return t


def reach(rig, turns, side, target, elbow_to):
    """Bends one arm so its hand frame lands on 'target' (4x4 like rig.hand). elbow_to: the way the elbow should point."""
    up, low, hand = f"UpperArm_{side}", f"LowerArm_{side}", f"wrist_{side}"
    m = dict(zip(rig.names, rig.mats(turns)))
    carry = m[f"Shoulder_{side}"]
    a = (carry @ np.append(rig.head[up], 1))[:3]
    l1, l2 = np.linalg.norm(rig.head[low] - rig.head[up]), np.linalg.norm(rig.head[hand] - rig.head[low])
    to = target[:3, 3] - a
    d = min(np.linalg.norm(to), (l1 + l2) * 0.995)
    x = S.unit(to)
    c = (l1 * l1 + d * d - l2 * l2) / (2 * l1 * d)
    side_way = S.unit(np.asarray(elbow_to, float) - x * (np.asarray(elbow_to, float) @ x))
    e = a + x * l1 * c + side_way * l1 * np.sqrt(max(0, 1 - c * c))
    w = a + x * d
    # upper arm: swing it there, then roll so the elbow's hinge fits the bend
    p = carry[:3, :3]
    u0, f0 = S.unit(rig.head[low] - rig.head[up]), S.unit(rig.head[hand] - rig.head[low])

    def basis(u, f):
        n = S.unit(np.cross(u, f))
        return np.stack([u, n, np.cross(u, n)], 1)
    b0, b1 = basis(u0, f0), basis(S.unit(e - a), S.unit(w - e))
    wu = b1 @ b0.T                                              # world turn of the upper arm
    turns[up] = p.T @ wu
    fb0 = np.stack([f0, b0[:, 1], np.cross(f0, b0[:, 1])], 1)
    fw = S.unit(w - e)
    fb1 = np.stack([fw, b1[:, 1], np.cross(fw, b1[:, 1])], 1)
    wl = fb1 @ fb0.T
    # the forearm carries the hand's roll: the wrist cannot twist
    wh = target[:3, :3] @ np.linalg.inv(rig.hand[side][:3, :3])
    rel = wl.T @ wh
    axis = f0
    q = to_quat(rel)
    roll = 2 * np.degrees(np.arctan2(q[:3] @ axis, q[3]))
    roll = (roll + 180) % 360 - 180
    turns[low] = wu.T @ wl
    turns[f"LowerArmTwist_{side}"] = S.rot(axis, roll * 0.75)
    turns[hand] = wl.T @ wh
    bend = np.degrees(np.arccos(np.clip((wh @ f0) @ fw, -1, 1)))
    return dict(short=np.linalg.norm(to) - d, roll=roll, wrist=bend)


def with_bat(rig, grip_at=(-0.11, -0.35, 1.02), up=(-0.12, -0.50, 0.90), lead=(-0.98, 0.20, 0.0)):
    """Both hands on the bat, as grips.json puts them. Returns turns, the bat's 4x4 (its own Unity axes to Blender world) and notes."""
    g = grips()
    y = S.unit(np.array(up, float))
    x = np.array(lead, float)
    x = S.unit(x - y * (x @ y))
    z = -np.cross(x, y)                                         # Unity's axes are left handed
    bat = np.eye(4)
    bat[:3, 0], bat[:3, 1], bat[:3, 2] = x, y, z
    bat[:3, 3] = np.array(grip_at, float) - y * 0.09
    turns = {"Spine": S.rot([0, 0, 1], -5), "Chest": S.rot([0, 0, 1], -5), "UpperChest": S.rot([1, 0, 0], 3), "Neck": S.rot([0, 0, 1], 5), "Head": S.rot([0, 0, 1], 5)}
    notes = {}
    for rec, side, out in ((g["main"], "R", (-0.75, 0.55, -0.6)), (g["off"], "L", (0.8, 0.35, -0.7))):
        h = np.eye(4)
        h[:3, :3] = quat(rec["rotation"]) @ np.diag([-1.0 if rec["mirrored"] else 1.0, 1, 1])
        h[:3, 3] = rec["position"]
        turns[f"Shoulder_{side}"] = S.rot([0, 0, 1], -9 if side == "L" else 9)
        notes[side] = reach(rig, turns, side, bat @ h, out)
        turns.update(fingers(rig, side, rec["curl"], rec["spread"]))
    return turns, bat, notes


def shown_open(rig):
    """Forearms up in front, one palm and one back of the hand towards the viewer, fingers open."""
    turns = {}
    for side, s in (("L", 1.0), ("R", -1.0)):
        t = np.eye(4)
        z = S.unit(np.array([s * 0.10, -0.10, 1.0]))
        y = np.array([0, 1.0 if side == "L" else -1.0, 0])      # back of the hand: left one away, right one to the viewer
        y = S.unit(y - z * (y @ z))
        x = np.cross(y, z) * np.sign(np.linalg.det(rig.hand[side][:3, :3]))
        t[:3, 0], t[:3, 1], t[:3, 2], t[:3, 3] = x, y, z, (s * 0.20, -0.30, 1.36)
        reach(rig, turns, side, t, (s * 0.6, 0.1, -1))
        turns.update(fingers(rig, side, [4, 8, 0, 5, 8, 5, 5, 8, 5, 6, 9, 5, 7, 10, 6], [-10, 5, 1, -4, -9]))
    return turns


def export(rig, turns):
    """For Unity: turns as quaternions in the character's own (Unity) axes."""
    out = []
    for n in rig.names:
        if n in turns:
            r = TO_UNITY @ turns[n] @ TO_UNITY.T
            out.append({"bone": n, "turn": [round(float(x), 6) for x in to_quat(r)]})
    return out
