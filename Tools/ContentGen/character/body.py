"""Stage 1: the body in its bind pose, with skin weights on our skeleton.
MakeHuman's shape (recipe.py) -> arms straightened into an A-pose -> hands fitted onto the game's hand bones.
Run: python body.py -- MPFB_DATA OUT.npz      (numpy only)"""
import json
import os
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np  # noqa: E402

import mhbase  # noqa: E402
import recipe  # noqa: E402
import skeleton as S  # noqa: E402

BODY = 13380            # the base mesh's own skin; helpers follow it
ARM_DOWN = 52.0         # degrees below level, bind pose
ARM_FORWARD = 6.0
ELBOW_BEND = 12.0
PALM_Y = -0.0125        # the palm's surface in the hand's frame (grip_fit.py used -11 mm for the hollow of the palm)


def bone_heads(base, raw):
    """{MakeHuman bone: (head, tail)} on the shaped mesh, in Blender axes."""
    v = base.to_blender(raw)
    out = {}
    for name, b in base.rig("default").items():
        ends = []
        for end in ("head", "tail"):
            e = b[end]
            if e["strategy"] == "CUBE":
                ends.append(v[base.vgroups[e["cube_name"]]].mean(axis=0))
            elif e["strategy"] == "VERTEX":
                ends.append(v[e["vertex_index"]])
            elif e["strategy"] == "MEAN":
                ends.append(v[e["vertex_indices"]].mean(axis=0))
            else:
                ends.append(np.array(e["default_position"], float))
        out[name] = ends
    return out


def build(data):
    base = mhbase.Base(data)
    raw = base.shape(recipe.full())
    v = base.to_blender(raw)
    scale = recipe.HEIGHT / np.ptp(v[:BODY, 2])
    floor = v[:BODY, 2].min() * scale
    v = v * scale - [0, 0, floor]
    bones = {n: [e * scale - [0, 0, floor] for e in ends] for n, ends in bone_heads(base, raw).items()}
    parents = {n: b["parent"] for n, b in base.rig("default").items()}

    # ---- skin weights gathered onto our bones ----
    names = [n for n, _, _ in S.SPINE]
    source = {}                                     # MakeHuman bone -> ours
    for n, _, mh in S.SPINE:
        for m in mh:
            source[m] = n
    for side in "LR":
        for n, _, mh in S.LIMBS:
            names.append(f"{n}_{side}")
            for m in mh or []:
                source[f"{m}.{side}"] = f"{n}_{side}"
        names += [f"wrist_{side}", f"palm_{side}"]
        source[f"wrist.{side}"] = f"wrist_{side}"
        for f, k in S.FINGER.items():
            for j in range(1, 4):
                names.append(f"{f}_{j}_{side}")
                source[f"finger{k}-{j}.{side}"] = f"{f}_{j}_{side}"
        for k in range(1, 5):
            source[f"metacarpal{k}.{side}"] = f"meta{k}_{side}"      # folded into the palm once the hand is fitted
            names.append(f"meta{k}_{side}")
    for m in parents:                               # face muscles, toes, tongue: the nearest mapped ancestor
        if m in source:
            continue
        if m.startswith("toe"):
            source[m] = "Toes_" + m[-1]
            continue
        p = m
        while p not in source:
            p = parents[p] or "root"
        source[m] = "Head" if source[p] in ("Head", "Neck") else source[p]
    index = {n: i for i, n in enumerate(names)}
    w = np.zeros((len(v), len(names)))
    for m, pairs in base.weights("default").items():
        if m in source:
            for i, x in pairs:
                w[i, index[source[m]]] += x
    # helpers (eyes, lashes, teeth) and strays follow the head or their nearest skin vertex
    for g in ("helper-l-eye", "helper-r-eye", "helper-l-eyelashes-1", "helper-l-eyelashes-2", "helper-r-eyelashes-1", "helper-r-eyelashes-2"):
        w[base.vgroups[g]] = 0
        w[base.vgroups[g], index["Head"]] = 1
    empty = np.where(w[:BODY].sum(1) < 1e-6)[0]
    full = np.where(w[:BODY].sum(1) >= 1e-6)[0]
    for i in empty:
        w[i] = w[full[np.argmin(((v[full] - v[i]) ** 2).sum(1))]]
    w /= np.maximum(w.sum(1, keepdims=True), 1e-9)

    move = {n: np.eye(4) for n in names}
    rest = {}                                       # our bones in the bind pose: name -> (head, tail)
    hands = {}
    for side, sx in (("L", 1.0), ("R", -1.0)):
        shoulder, elbow = bones[f"upperarm01.{side}"][0], bones[f"lowerarm01.{side}"][0]
        wrist = bones[f"wrist.{side}"][0]
        a, fw = np.radians(ARM_DOWN), np.radians(ARM_FORWARD)
        upper = S.unit(np.array([sx * np.cos(a), -np.sin(fw), -np.sin(a)]))
        r1 = S.turn(elbow - shoulder, upper)
        m1 = S.about(shoulder, r1)
        e1 = (m1 @ np.append(elbow, 1))[:3]
        bend = np.radians(ELBOW_BEND)
        lower = S.unit(upper * np.cos(bend) + S.unit(np.array([0, -1.0, 0]) - upper * -upper[1]) * np.sin(bend))
        r2 = S.turn(r1 @ (wrist - elbow), lower)
        m2 = S.about(e1, r2) @ m1
        for n in ("UpperArm", "UpperArmTwist"):
            move[f"{n}_{side}"] = m1
        for n in ("LowerArm", "LowerArmTwist"):
            move[f"{n}_{side}"] = m2
        half = np.eye(4)                            # the collarbone takes a small share of the change
        rest[f"UpperArm_{side}"] = (shoulder, e1)
        w1 = (m2 @ np.append(wrist, 1))[:3]
        rest[f"LowerArm_{side}"] = (e1, w1)

        # ---- the hand: straight on the forearm, back of the hand as MakeHuman left it after straightening the arm ----
        J = {(f, k): bones[f"finger{n}-{k}.{side}"][0] if k < 4 else bones[f"finger{n}-3.{side}"][1]
             for f, n in S.FINGER.items() for k in (1, 2, 3, 4)}
        J2 = {k: (m2 @ np.append(p, 1))[:3] for k, p in J.items()}
        across = J2[("index", 1)] - J2[("pinky", 1)]
        out = J2[("middle", 1)] - w1
        back = np.cross(across, out) * sx           # out of the back of the hand
        z = lower
        hand = S.frame(w1, z, back)                 # columns: x = back x fingers, y = back of the hand, z = fingers
        # spec points (thumb at -X in Unity's right hand): both sides use the same numbers, mirrored through the frame's x
        flip = -1.0 if np.dot(hand[:3, 0], across) > 0 else 1.0

        def to_body(p):
            q = np.asarray(p, float)
            return hand[:3, 3] + q[..., 0:1] * flip * hand[:3, 0] + q[..., 1:2] * hand[:3, 1] + q[..., 2:3] * hand[:3, 2]

        # straightened-arm mesh in the hand's own frame, right-hand numbering
        v1 = v @ m2[:3, :3].T + m2[:3, 3]
        rel = v1 - hand[:3, 3]
        local = np.stack([rel @ hand[:3, 0] * flip, rel @ hand[:3, 1], rel @ hand[:3, 2]], axis=1)
        JL = {}
        for k, p in J2.items():
            q = p - hand[:3, 3]
            JL[k] = np.array([q @ hand[:3, 0] * flip, q @ hand[:3, 1], q @ hand[:3, 2]])
        fit = fit_hand(local, JL, w, index, side)
        to = np.eye(4)
        to[:3, 0], to[:3, 1], to[:3, 2], to[:3, 3] = hand[:3, 0] * flip, hand[:3, 1], hand[:3, 2], hand[:3, 3]
        back_in = np.linalg.inv(to) @ m2
        for n, m in fit.items():
            move[f"{n}_{side}"] = to @ m @ back_in
        for b in S.spec_bones():
            if b["name"] != "forearm":
                rest[f"{b['name']}_{side}"] = (to_body(b["head"]), to_body(b["tail"]))
        hands[side] = to

    mats = np.stack([move[n] for n in names])
    blend = np.einsum("vb,bij->vij", w, mats)
    new = np.einsum("vij,vj->vi", blend, np.c_[v, np.ones(len(v))])[:, :3]

    # ---- the rest of the skeleton stands where MakeHuman's joints are ----
    J = lambda n, e=0: bones[n][e]  # noqa: E731
    rest["Hips"] = (np.array([0, J("spine05")[1], J("upperleg01.L")[2] + 0.06]), J("spine04"))
    rest["Spine"] = (J("spine04"), J("spine02"))
    rest["Chest"] = (J("spine02"), J("spine01"))
    rest["UpperChest"] = (J("spine01"), J("neck01"))
    rest["Neck"] = (J("neck01"), J("neck03"))
    rest["Head"] = (J("neck03"), np.array([0, J("head")[1], recipe.HEIGHT]))
    rest["Jaw"] = tuple(bones["jaw"])
    for side in "LR":
        rest[f"Shoulder_{side}"] = (J(f"clavicle.{side}"), rest[f"UpperArm_{side}"][0])
        for part, a, b in (("UpperArmTwist", "UpperArm", 0.5), ("LowerArmTwist", "LowerArm", 0.5)):
            h, t = rest[f"{a}_{side}"]
            rest[f"{part}_{side}"] = (h + (t - h) * b, t)
        rest[f"UpperLeg_{side}"] = (J(f"upperleg01.{side}"), J(f"lowerleg01.{side}"))
        h, t = rest[f"UpperLeg_{side}"]
        rest[f"UpperLegTwist_{side}"] = (h + (t - h) * 0.5, t)
        rest[f"LowerLeg_{side}"] = (J(f"lowerleg01.{side}"), J(f"foot.{side}"))
        rest[f"Foot_{side}"] = (J(f"foot.{side}"), J(f"toe2-1.{side}"))
        rest[f"Toes_{side}"] = (J(f"toe2-1.{side}"), J(f"toe2-3.{side}", 1))

    # the metacarpal helpers join the palm, and the thumb's third share its second (the spec's thumb has two bones)
    keep = [n for n in names if not n.startswith("meta") and not n.startswith("thumb_3")]
    out_w = np.zeros((len(v), len(keep)))
    k_index = {n: i for i, n in enumerate(keep)}
    for n, i in index.items():
        side = n[-1]
        to = f"palm_{side}" if n.startswith("meta") else f"thumb_2_{side}" if n.startswith("thumb_3") else n
        out_w[:, k_index[to]] += w[:, i]
    parent = {n: p for n, p, _ in S.SPINE}
    for side in "LR":
        for n, p, _ in S.LIMBS:
            parent[f"{n}_{side}"] = p if p in parent and not p.endswith(("_L", "_R")) and p in ("UpperChest", "Hips") else f"{p}_{side}"
        for b in S.spec_bones():
            if b["name"] == "forearm":
                continue
            parent[f"{b['name']}_{side}"] = f"LowerArm_{side}" if b["name"] == "wrist" else f"{b['parent']}_{side}"
    return dict(base=base, v=new, w=out_w, bones=keep, rest=rest, parent=parent, hands=hands, straight=v)


def fit_hand(p, J, w, index, side):
    """The matrices (in the hand's frame) that carry MakeHuman's hand onto the spec's bones. Along each bone the length becomes
    the spec's; across it the finger keeps its own natural shape, but its palm side lands where the grips were measured."""
    spec = {b["name"]: b for b in S.spec_bones()}
    up = np.array([0.0, 1.0, 0.0])
    out = {}

    def extents(ids, f):
        q = (p[ids] - f[:3, 3]) @ f[:3, :3]
        return q

    for f in S.FINGER:
        n_spec = 2 if f == "thumb" else 3
        joints = [J[(f, k)] for k in (1, 2, 3, 4)]
        if f == "thumb":
            # MakeHuman's first thumb joint sits well past the real one: start the metacarpal nearer the wrist
            joints[0] = joints[1] + S.unit(joints[0] - joints[1]) * 0.046
            fs = spec["thumb_1"]
            t_up = -np.cross(fs["flexAxis"], S.unit(fs["tail"] - fs["head"]))
            t_up = t_up if t_up @ up > 0 else -t_up
        segs = [(joints[k], joints[k + 1]) for k in range(3)]
        for k, (a, b) in enumerate(segs):
            name = f"{f}_{k + 1}"
            ids = np.where(w[:, index[f"{name}_{side}"]] > 0.55)[0]
            mh_up = up
            if f == "thumb":
                nail = S.unit(b - a)
                side_axis = S.unit(np.cross(up, nail))
                mh_up = S.unit(np.cross(nail, side_axis) + side_axis * THUMB_ROLL)
            src = S.frame(a, b - a, mh_up)
            q = extents(ids, src)
            length = np.linalg.norm(b - a)
            mid = (q[:, 2] > 0.25 * length) & (q[:, 2] < 0.8 * length)
            if mid.sum() < 6:
                mid = np.ones(len(q), bool)
            palm, dorsal = -np.percentile(q[mid, 1], 4), np.percentile(q[mid, 1], 96)
            half = np.percentile(np.abs(q[mid, 0] - np.median(q[mid, 0])), 96)
            if f == "thumb":
                sb = spec["thumb_1"] if k == 0 else spec["thumb_2"]
                h, t = sb["head"], sb["tail"]
                if k == 0:
                    dst = S.frame(h, t - h, t_up)
                    target, r = np.linalg.norm(t - h), 0.0095
                else:
                    total = np.linalg.norm(segs[1][1] - segs[1][0]) + tip_reach(p, w, index, side, segs[2], f)
                    share = np.linalg.norm(segs[1][1] - segs[1][0]) / total
                    whole = np.linalg.norm(t - h) + 0.0055
                    start = h if k == 1 else h + S.unit(t - h) * whole * share
                    along = S.unit(t - h)
                    if k == 2:                      # the base mesh's thumb tip bends back; a relaxed one doesn't
                        along = along * np.cos(np.radians(THUMB_TIP)) - t_up * np.sin(np.radians(THUMB_TIP))
                    dst = S.frame(start, along, t_up)
                    target, r = (whole * share, 0.0085) if k == 1 else (whole * (1 - share), 0.0072)
                    if k == 2:
                        length = tip_reach(p, w, index, side, segs[2], f)
                side_max = 0.0112 if k < 2 else 0.0102
            else:
                sb = spec[name]
                h, t = sb["head"], sb["tail"]
                dst = S.frame(h, t - h, up)
                target, r = np.linalg.norm(t - h), sb["radius"]
                if k == 2:
                    length = tip_reach(p, w, index, side, segs[2], f)
                    target += 0.0045
                side_max = {"index": 0.0093, "middle": 0.0095, "ring": 0.0092, "pinky": 0.0080}[f] * (1.0, 0.95, 0.86)[k]
            s_side = min(1.06, side_max / half)
            s_up = min(1.04, max(s_side * 0.98, 0.9))
            m = np.eye(4)
            m[0, 0], m[1, 1], m[2, 2] = s_side, s_up, target / length
            m[1, 3] = s_up * palm - r               # palm side at the spec's radius
            m[0, 3] = -s_side * np.median(q[mid, 0])
            # frames are both right-handed in the same hand space, so this is a plain change of frame
            out[name] = dst @ m @ np.linalg.inv(src)
        if f == "thumb":
            continue
    # the palm: each metacarpal runs from the wrist to its knuckle; palm surface at PALM_Y
    for k, f in enumerate(("index", "middle", "ring", "pinky"), start=1):
        knuckle = J[(f, 1)]
        head = np.array([knuckle[0] * 0.35, 0.0, 0.004])
        target = spec[f"{f}_1"]["head"]
        t_head = np.array([target[0] * 0.42, 0.0, 0.004])
        src, dst = S.frame(head, knuckle - head, up), S.frame(t_head, target - t_head, up)
        ids = np.where(w[:, index[f"meta{k}_{side}"]] > 0.35)[0]
        q = extents(ids, src)
        length = np.linalg.norm(knuckle - head)
        mid = (q[:, 2] > 0.35 * length) & (q[:, 2] < 0.95 * length)
        palm = -np.percentile(q[mid, 1], 8)
        m = np.eye(4)
        m[0, 0] = 1.0
        m[2, 2] = np.linalg.norm(target - t_head) / length
        m[1, 3] = palm + PALM_Y
        out[f"meta{k}"] = dst @ m @ np.linalg.inv(src)
    wrist = np.eye(4)
    out["wrist"] = wrist
    out["palm"] = wrist
    return out


THUMB_ROLL = 0.0
THUMB_TIP = 7.0


def tip_reach(p, w, index, side, seg, f):
    a, b = seg
    ids = np.where(w[:, index[f"{f}_3_{side}"]] > 0.55)[0]
    return ((p[ids] - a) @ S.unit(b - a)).max()


def save(b, path):
    names = b["bones"]
    np.savez_compressed(path, v=b["v"], w=b["w"], bones=np.array(names), straight=b["straight"],
                        head=np.array([b["rest"][n][0] for n in names]), tail=np.array([b["rest"][n][1] for n in names]),
                        parent=np.array([b["parent"][n] or "" for n in names]), hand_L=b["hands"]["L"], hand_R=b["hands"]["R"])


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:]
    save(build(args[0]), args[1])
    print("body ->", args[1])
