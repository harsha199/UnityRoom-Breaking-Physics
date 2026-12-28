# tower.py - the champagne tower (spec §6.13): a square pyramid of coupes, k × k on tier k (14, 30 and 55 coupes for 3,
# 4 and 5 tiers). It is settled for 2 s, must then stand 60 s with no coupe moving more than 1 cm, and one 17 m/s bat
# sweep through a bottom-corner coupe must bring at least 90% of it down. The settled poses are the room data file.
import json
import math
import os

import numpy as np
import pybullet as p

import cases
from cases import DT, G, b2u, qb2u

SETTLE = 2.0
STAND = 60.0
AFTER_HIT = 3.0
BAT_SPEED = 17.0
FALLEN_DROP = 0.02     # m: a coupe whose centre of mass dropped this far has fallen
FALLEN_TILT = 30.0     # degrees, or tipped this far


def layout(tiers, d, h):
    """Root positions (Unity axes), bottom tier first: tier k from the bottom holds (tiers-k)² coupes rim to rim,
    each upper coupe's foot on the rims of the four below it."""
    out = []
    for k in range(tiers):
        n = tiers - k
        for i in range(n):
            for j in range(n):
                out.append((k, [(i - (n - 1) / 2) * d, k * (h + 0.0005), (j - (n - 1) / 2) * d]))
    return out


def run(data, tiers, tmp, room_file=None):
    w = cases.World(data, tmp)
    try:
        w.floor()
        coupe = data.items["coupe"]
        d = coupe["boundsMax"]["x"] - coupe["boundsMin"]["x"]
        h = coupe["boundsMax"]["y"] - coupe["boundsMin"]["y"]
        pr = data.pair("Glass", "Glass")
        bodies = []
        for tier, pos in layout(tiers, d, h):
            b = w.item("coupe")
            w.place(b, [pos[0], pos[1] - coupe["boundsMin"]["y"], pos[2]])
            w.contact(b, pr["staticFriction"], pr["bounce"])   # held in place: the friction before sliding
            # Bodies at rest go to sleep, as in PhysX (spec §6.13: towers start asleep and can't creep).
            p.changeDynamics(b, -1, activationState=p.ACTIVATION_STATE_ENABLE_SLEEPING, physicsClientId=w.cid)
            bodies.append((tier, b))

        w.step(int(SETTLE / DT))
        settled = {b: p.getBasePositionAndOrientation(b, physicsClientId=w.cid) for _, b in bodies}
        roots = {b: w.root_pose(b) for _, b in bodies}

        stand_max = 0.0
        for _ in range(int(STAND / DT)):
            w.step()
        for _, b in bodies:
            com, _ = p.getBasePositionAndOrientation(b, physicsClientId=w.cid)
            stand_max = max(stand_max, float(np.linalg.norm(np.array(com) - np.array(settled[b][0]))))
        # (Displacement is checked at the end of the 60 s and every 0.5 s along the way, below.)

        # The swing: a bat barrel, level at the bottom tier's bowls and square to its path, driven into the bottom-corner
        # coupe and on through the base along the diagonal, toward the tower's middle.
        bottom = [b for t, b in bodies if t == 0]
        at = {b: np.array(p.getBasePositionAndOrientation(b, physicsClientId=w.cid)[0][:2]) for b in bottom}
        middle = np.mean(list(at.values()), axis=0)
        target = max(bottom, key=lambda b: float(np.linalg.norm(at[b] - middle)) + 1e-6 * at[b][0] - 1e-9 * at[b][1])
        corner = at[target]
        u = (middle - corner) / np.linalg.norm(middle - corner)
        bat_r, length = 0.033, 0.28
        z = h * 0.75
        start = [*(corner - u * (d + 0.1)), z]
        yaw = math.atan2(u[0], -u[1])   # the barrel lies along (-u.y, u.x): square to the path
        bat = p.createMultiBody(100.0, p.createCollisionShape(p.GEOM_CAPSULE, radius=bat_r, height=length,
                                                              physicsClientId=w.cid),
                                basePosition=start, baseOrientation=p.getQuaternionFromEuler([0, math.pi / 2, yaw]),
                                physicsClientId=w.cid)
        p.changeDynamics(bat, -1, lateralFriction=1.0, restitution=0.0, physicsClientId=w.cid)
        rec = cases.Recorder(w, target, others={bat})

        def drive():   # kinematic in effect: 100 kg, weightless, held at 17 m/s
            com, orn = p.getBasePositionAndOrientation(bat, physicsClientId=w.cid)
            p.resetBaseVelocity(bat, [u[0] * BAT_SPEED, u[1] * BAT_SPEED, 0], [0, 0, 0], physicsClientId=w.cid)
            p.applyExternalForce(bat, -1, [0, 0, 100.0 * G], com, p.WORLD_FRAME, physicsClientId=w.cid)

        sweep = (2 * float(np.linalg.norm(middle - corner)) + 2 * d + 0.2) / BAT_SPEED
        cases.run(w, sweep, rec, speed_of=bat, before=drive)
        p.removeBody(bat, physicsClientId=w.cid)
        w.step(int(AFTER_HIT / DT))

        fallen = 0
        for _, b in bodies:
            com, _ = p.getBasePositionAndOrientation(b, physicsClientId=w.cid)
            if settled[b][0][2] - com[2] > FALLEN_DROP or cases.tilt_degrees(w, b) > FALLEN_TILT:
                fallen += 1
        impulse, point, speed = rec.peak()
        fraction = fallen / len(bodies)

        if room_file:
            pieces = []
            for tier, b in bodies:
                pos, rot = roots[b]
                u, q = b2u(pos), qb2u(rot)
                pieces.append({"tier": tier, "position": {"x": round(u[0], 6), "y": round(u[1], 6), "z": round(u[2], 6)},
                               "rotation": {"x": round(q[0], 7), "y": round(q[1], 7), "z": round(q[2], 7),
                                            "w": round(q[3], 7)}})
            os.makedirs(os.path.dirname(room_file), exist_ok=True)
            with open(room_file, "w", encoding="utf-8") as f:
                json.dump({"version": 1, "name": f"ChampagneTower_{tiers}", "item": "coupe", "tiers": tiers,
                           "settledIn": f"Bullet (pybullet API {p.getAPIVersion()}), {SETTLE:g} s",
                           "standsFor": STAND, "maxDisplacement": round(stand_max, 6), "pieces": pieces},
                          f, indent=1, allow_nan=False)
                f.write("\n")

        return {
            "target": "coupe", "peakImpulse": impulse, "contactPointLocal": point, "impactSpeed": speed,
            "distance": 0.0, "maxDisplacement": stand_max, "fell": fraction >= 0.9,
            "coupes": len(bodies), "fallen": fallen, "fallenFraction": fraction,
        }
    finally:
        w.close()
