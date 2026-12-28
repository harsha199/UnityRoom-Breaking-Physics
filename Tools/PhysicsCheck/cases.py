# cases.py - the §6.13 calibration cases, run in Bullet with the game's own numbers (data/materials.json, data/items.json).
#
# Axes: the data files are in Unity axes (left-handed, Y up). Bullet is right-handed, Z up. A Unity point (x, y, z) is
# Bullet's (x, z, y); swapping two axes is a reflection, so a rotation's axis also flips sign: quaternion (x, y, z, w)
# becomes (-x, -z, -y, w). The same maps take Bullet back to Unity.
#
# Materials: Bullet multiplies the two bodies' friction and restitution. The floor is given 1 for both, so a body
# standing on it gets exactly the game's pair value; a thrown thing gets the pair value divided by its target's own.
import json
import math
import os

import numpy as np
import pybullet as p

HERE = os.path.dirname(os.path.abspath(__file__))
DT = 1.0 / 240.0
G = 9.81
IMPACT_WINDOW = 0.02   # s: an impact's impulse is what the contact carries in its first 20 ms (resting weight is noise)
TILT_FELL = 45.0       # degrees from upright: knocked over


# ------------------------------------------------------------------------------------------------ axes and data

def u2b(v):
    return [float(v[0]), float(v[2]), float(v[1])]


def b2u(v):
    return [float(v[0]), float(v[2]), float(v[1])]


def qu2b(q):
    return [-float(q[0]), -float(q[2]), -float(q[1]), float(q[3])]


qb2u = qu2b


class Data:
    def __init__(self, folder=os.path.join(HERE, "data")):
        with open(os.path.join(folder, "materials.json"), encoding="utf-8") as f:
            mats = json.load(f)
        with open(os.path.join(folder, "items.json"), encoding="utf-8") as f:
            items = json.load(f)
        self.folder = folder
        self.density = {m["name"]: m["density"] for m in mats["materials"]}
        self.pairs = {(q["a"], q["b"]): q for q in mats["pairs"]}
        self.items = {i["id"]: i for i in items["items"]}
        for it in self.items.values():   # bounds by axis name, as in the manifests
            for k in ("boundsMin", "boundsMax"):
                it[k] = dict(zip("xyz", it[k]))
        self._objs = {}

    def pair(self, a, b):
        return self.pairs[(a, b)]

    def meshes(self, item_id):
        """The objects of data/meshes/<id>.obj: name -> (vertex array in Unity axes, triangles as local indices)."""
        if item_id not in self._objs:
            path = os.path.join(self.folder, self.items[item_id]["mesh"])
            points, faces, out, name = [], [], {}, None

            def flush():
                if name is None:
                    return
                used = sorted({i for f in faces for i in f})
                local = {g: k for k, g in enumerate(used)}
                out[name] = (np.array([points[i] for i in used]), [[local[i] for i in f] for f in faces])

            with open(path, encoding="utf-8") as f:
                for line in f:
                    if line.startswith("o "):
                        flush()
                        name, faces = line[2:].strip(), []
                    elif line.startswith("v "):
                        points.append([float(x) for x in line.split()[1:4]])
                    elif line.startswith("f "):
                        faces.append([int(t.split("/")[0]) - 1 for t in line.split()[1:]])
            flush()
            self._objs[item_id] = out
        return self._objs[item_id]

    def objects(self, item_id):
        """name -> vertex array (Unity axes)."""
        return {k: v[0] for k, v in self.meshes(item_id).items()}


# ------------------------------------------------------------------------------------------------ the world

class World:
    def __init__(self, data, tmp):
        self.data = data
        self.tmp = tmp
        os.makedirs(tmp, exist_ok=True)
        self.cid = p.connect(p.DIRECT)
        p.setGravity(0, 0, -G, physicsClientId=self.cid)
        p.setTimeStep(DT, physicsClientId=self.cid)
        # §6.13: small bounces still bounce (0.5 m/s), extra solver iterations for stacks.
        p.setPhysicsEngineParameter(numSolverIterations=80, restitutionVelocityThreshold=0.5,
                                    physicsClientId=self.cid)
        self.bodies = {}   # body id -> (item, com_local_unity, inertial_rotation_unity)
        self.t = 0.0

    def close(self):
        p.disconnect(self.cid)

    def floor(self, z=0.0):
        """A static plane at height z (Bullet), friction and restitution 1: the pair value lives on the other body."""
        shape = p.createCollisionShape(p.GEOM_PLANE, physicsClientId=self.cid)
        body = p.createMultiBody(0, shape, basePosition=[0, 0, z], physicsClientId=self.cid)
        p.changeDynamics(body, -1, lateralFriction=1.0, restitution=1.0, rollingFriction=0.0, physicsClientId=self.cid)
        return body

    def box(self, size_unity, centre_unity, mass=0.0, friction=1.0, restitution=1.0):
        """A box (Unity size and centre); static when mass is 0."""
        half = [s * 0.5 for s in u2b(size_unity)]
        shape = p.createCollisionShape(p.GEOM_BOX, halfExtents=half, physicsClientId=self.cid)
        body = p.createMultiBody(mass, shape, basePosition=u2b(centre_unity), physicsClientId=self.cid)
        p.changeDynamics(body, -1, lateralFriction=friction, restitution=restitution, physicsClientId=self.cid)
        return body

    def capsule(self, radius, length, centre_unity, axis="x", mass=1.0):
        """A capsule along a Unity axis, its cylinder `length` long."""
        shape = p.createCollisionShape(p.GEOM_CAPSULE, radius=radius, height=length, physicsClientId=self.cid)
        # Bullet's capsule runs along its local Z. Turn it onto the wanted Bullet axis.
        turn = {"x": p.getQuaternionFromEuler([0, math.pi / 2, 0]), "y": [0, 0, 0, 1],
                "z": p.getQuaternionFromEuler([math.pi / 2, 0, 0])}[axis]
        body = p.createMultiBody(mass, shape, basePosition=u2b(centre_unity), baseOrientation=turn,
                                 physicsClientId=self.cid)
        return body

    def item(self, item_id, mass=None, static=False):
        """The item as the game builds it: its convex hulls, mass, centre of mass and inertia (optionally re-massed)."""
        it = self.data.items[item_id]
        meshes = self.data.meshes(item_id)
        files = []
        for k, name in enumerate(it["hulls"]):
            # pybullet's OBJ loader takes only the vertices its faces use, so each hull is written with all its faces.
            path = os.path.join(self.tmp, f"{item_id}_hull{k}.obj")
            if not os.path.exists(path):
                verts, faces = meshes[name]
                with open(path, "w", encoding="utf-8") as f:
                    for v in verts:
                        f.write("v %.6f %.6f %.6f\n" % tuple(u2b(v)))
                    for t in faces:
                        f.write("f " + " ".join(str(i + 1) for i in t) + "\n")
            files.append(path)
        if it["shape"] == "sphere":   # the game's own sphere collider (round things that roll)
            shape = p.createCollisionShape(p.GEOM_SPHERE, radius=it["radius"], collisionFramePosition=u2b(it["centre"]),
                                           physicsClientId=self.cid)
        else:
            shape = p.createCollisionShapeArray([p.GEOM_MESH] * len(files), fileNames=files, physicsClientId=self.cid)
        kg = 0.0 if static else float(mass if mass is not None else it["mass"])
        scale = kg / it["mass"] if it["mass"] > 0 else 1.0
        com = u2b(it["centerOfMass"])
        rot = qu2b(it["inertiaTensorRotation"])
        body = p.createMultiBody(kg, shape, baseInertialFramePosition=com, baseInertialFrameOrientation=rot,
                                 physicsClientId=self.cid)
        if not static:
            inertia = u2b(it["inertiaTensor"])
            p.changeDynamics(body, -1, localInertiaDiagonal=[i * scale for i in inertia], physicsClientId=self.cid)
        p.changeDynamics(body, -1, linearDamping=0.0, angularDamping=0.0, maxJointVelocity=100.0,
                         physicsClientId=self.cid)
        self.bodies[body] = it
        return body

    # --- poses in the item's own frame (the prefab root), in Unity axes

    def place(self, body, position_unity, rotation_unity=(0, 0, 0, 1)):
        """Puts the item's root (not its centre of mass) at a Unity pose."""
        it = self.bodies[body]
        pos_b, rot_b = u2b(position_unity), qu2b(rotation_unity)
        com_w, in_w = p.multiplyTransforms(pos_b, rot_b, u2b(it["centerOfMass"]), qu2b(it["inertiaTensorRotation"]))
        p.resetBasePositionAndOrientation(body, com_w, in_w, physicsClientId=self.cid)

    def root_pose(self, body):
        """The item root's world pose (Bullet axes)."""
        it = self.bodies[body]
        com_w, in_w = p.getBasePositionAndOrientation(body, physicsClientId=self.cid)
        inv_pos, inv_rot = p.invertTransform(u2b(it["centerOfMass"]), qu2b(it["inertiaTensorRotation"]))
        return p.multiplyTransforms(com_w, in_w, inv_pos, inv_rot)

    def hull_points(self, body):
        """Every hull vertex of an item, in its root frame (Bullet axes)."""
        it = self.bodies[body]
        objs = self.data.objects(it["id"])
        return np.array([u2b(v) for name in it["hulls"] for v in objs[name]])

    def lowest_point(self, body):
        """The lowest hull point (Bullet z). Bullet's AABB of a compound of hulls is unreliable, so it's computed here."""
        if body not in self.bodies:
            return p.getAABB(body, physicsClientId=self.cid)[0][2]
        it = self.bodies[body]
        if it["shape"] == "sphere":
            pos, rot = self.root_pose(body)
            centre, _ = p.multiplyTransforms(pos, rot, u2b(it["centre"]), [0, 0, 0, 1])
            return centre[2] - it["radius"]
        if not hasattr(self, "_hull_cache"):
            self._hull_cache = {}
        if body not in self._hull_cache:
            self._hull_cache[body] = self.hull_points(body)
        pos, rot = self.root_pose(body)
        m = np.array(p.getMatrixFromQuaternion(rot)).reshape(3, 3)
        return float((self._hull_cache[body] @ m.T)[:, 2].min() + pos[2])

    def drop_to(self, body, height):
        """Moves the item so its lowest point is `height` above z=0, keeping its orientation."""
        com, orn = p.getBasePositionAndOrientation(body, physicsClientId=self.cid)
        low = self.lowest_point(body)
        p.resetBasePositionAndOrientation(body, [com[0], com[1], com[2] + height - low], orn, physicsClientId=self.cid)

    def contact(self, body, friction, restitution, rolling=0.0):
        p.changeDynamics(body, -1, lateralFriction=friction, restitution=restitution, rollingFriction=rolling,
                         physicsClientId=self.cid)

    def velocity(self, body, linear_unity, angular_unity=(0, 0, 0)):
        # Angular velocity is a pseudo-vector: the reflection flips its sign.
        p.resetBaseVelocity(body, u2b(linear_unity), [-w for w in u2b(angular_unity)], physicsClientId=self.cid)

    def step(self, n=1, before=None):
        for _ in range(n):
            if before:
                before()
            p.stepSimulation(physicsClientId=self.cid)
            self.t += DT


def tilt_degrees(world, body):
    """The angle between the item's up axis (Unity +Y) and world up."""
    _, rot = world.root_pose(body)
    m = p.getMatrixFromQuaternion(rot)
    up = [m[2], m[5], m[8]]
    return math.degrees(math.acos(max(-1.0, min(1.0, up[2]))))


class Recorder:
    """Watches one target body's contacts with others: impacts (impulse over the first 20 ms), point, speed."""

    def __init__(self, world, target, others=None):
        self.w, self.target, self.others = world, target, others
        self.events = []        # [impulse, weighted point sum (world), weight, start speed]
        self.active = False
        self.start_t = 0.0
        self.last_speed = 0.0
        com, _ = p.getBasePositionAndOrientation(target, physicsClientId=world.cid)
        self.start = np.array(com)
        self.max_disp = 0.0
        self.pose_before = self._pose()   # Bullet finds a step's contacts at the poses the step started from

    def after_step(self, speed_of=None):
        w = self.w
        cps = [c for c in p.getContactPoints(bodyA=self.target, physicsClientId=w.cid)
               if self.others is None or c[2] in self.others]
        force = sum(c[9] for c in cps)
        if force > 0:
            if not self.active:
                self.active, self.start_t = True, w.t
                self.events.append([0.0, np.zeros(3), 0.0, self.last_speed])
            ev = self.events[-1]
            if w.t - self.start_t <= IMPACT_WINDOW + 1e-9:
                ev[0] += force * DT
                # Into the target's own frame as it was when struck (a light target moves centimetres in this step).
                inv_pos, inv_rot = p.invertTransform(*self.pose_before)
                for c in cps:
                    local, _ = p.multiplyTransforms(inv_pos, inv_rot, c[5], [0, 0, 0, 1], physicsClientId=w.cid)
                    ev[1] += np.array(local) * c[9]
                    ev[2] += c[9]
        else:
            self.active = False
        body = speed_of if speed_of is not None else self.target
        lin, _ = p.getBaseVelocity(body, physicsClientId=w.cid)
        self.last_speed = float(np.linalg.norm(lin))
        com, _ = p.getBasePositionAndOrientation(self.target, physicsClientId=w.cid)
        self.max_disp = max(self.max_disp, float(np.linalg.norm(np.array(com) - self.start)))
        self.pose_before = self._pose()

    def peak(self):
        """(impulse N·s, contact point in the target's own frame in Unity axes, speed just before) of the biggest impact."""
        if not self.events:
            return 0.0, [0.0, 0.0, 0.0], 0.0
        ev = max(self.events, key=lambda e: e[0])
        local = ev[1] / ev[2] if ev[2] > 0 else np.zeros(3)
        return float(ev[0]), b2u(local.tolist()), float(ev[3])

    def _pose(self):
        if self.target in self.w.bodies:
            return self.w.root_pose(self.target)
        return p.getBasePositionAndOrientation(self.target, physicsClientId=self.w.cid)


def run(world, seconds, rec, speed_of=None, before=None, until=None):
    for _ in range(int(round(seconds / DT))):
        world.step(1, before)
        rec.after_step(speed_of)
        if until and until():
            break


def result(world, rec, target, **extra):
    impulse, point, speed = rec.peak()
    com, _ = p.getBasePositionAndOrientation(target, physicsClientId=world.cid)
    out = {
        "target": world.bodies[target]["id"] if target in world.bodies else None,
        "peakImpulse": impulse,
        "contactPointLocal": point,
        "impactSpeed": speed,
        "distance": float(np.linalg.norm((np.array(com) - rec.start)[:2])),
        "maxDisplacement": rec.max_disp,
        "fell": bool(target in world.bodies and tilt_degrees(world, target) > TILT_FELL),
    }
    out.update(extra)
    return out


def on_floor(world, item_body, item_material, floor_material):
    pr = world.data.pair(item_material, floor_material)
    world.contact(item_body, pr["dynamicFriction"], pr["bounce"])


def against(world, mover, mover_material, target, target_material):
    """Gives `mover` values so that, multiplied by the target's own, they make the pair's friction and bounce."""
    pr = world.data.pair(mover_material, target_material)
    tf = p.getDynamicsInfo(target, -1, physicsClientId=world.cid)
    t_fric, t_rest = tf[1], tf[5]
    world.contact(mover, pr["dynamicFriction"] / max(t_fric, 1e-6), min(pr["bounce"] / max(t_rest, 1e-6), 1.0))


# ------------------------------------------------------------------------------------------------ the cases

def _quat_axis(axis, degrees):
    a = math.radians(degrees) * 0.5
    n = np.array(axis, dtype=float) / np.linalg.norm(axis)
    return [*(n * math.sin(a)), math.cos(a)]


def _mul(q1, q2):
    x1, y1, z1, w1 = q1
    x2, y2, z2, w2 = q2
    return [w1 * x2 + x1 * w2 + y1 * z2 - z1 * y2, w1 * y2 - x1 * z2 + y1 * w2 + z1 * x2,
            w1 * z2 + x1 * y2 - y1 * x2 + z1 * w2, w1 * w2 - x1 * x2 - y1 * y2 - z1 * z2]


def drop(world, item_id, height, floor_material, rotation=(0, 0, 0, 1), seconds=1.5, **v):
    world.floor()
    it = world.data.items[item_id]
    body = world.item(item_id)
    world.place(body, [0, 0, 0], rotation)
    world.drop_to(body, height)
    on_floor(world, body, it["realMaterial"], floor_material)
    if v:
        world.velocity(body, v.get("linear", (0, 0, 0)), v.get("angular", (0, 0, 0)))
    rec = Recorder(world, body)
    rec.start = np.array(p.getBasePositionAndOrientation(body, physicsClientId=world.cid)[0])
    run(world, seconds, rec)
    return result(world, rec, body, dropHeight=height)


def throw_at_pane(world, item_id, speed, mass=None):
    """The real window pane, fixed like a window in its frame (centre 1 m up), and the item thrown square at its centre."""
    data = world.data
    pane = world.item("window_pane", static=True)
    pv = data.items["window_pane"]
    world.place(pane, [0, 1.0 - (pv["boundsMin"]["y"] + pv["boundsMax"]["y"]) * 0.5, 0])
    p.changeDynamics(pane, -1, lateralFriction=1.0, restitution=1.0, physicsClientId=world.cid)
    thrower = world.item(item_id, mass=mass)
    it = data.items[item_id]
    mid = [(it["boundsMin"][k] + it["boundsMax"][k]) * 0.5 for k in "xyz"]
    depth = (it["boundsMax"]["z"] - it["boundsMin"]["z"]) * 0.5
    world.place(thrower, [-mid[0], 1.0 - mid[1], pv["boundsMin"]["z"] - depth - 0.05 - mid[2]])
    against(world, thrower, it["realMaterial"], pane, "Glass")
    world.velocity(thrower, [0, 0, speed])
    rec = Recorder(world, pane, others={thrower})
    run(world, 0.25, rec, speed_of=thrower)
    impulse, point, before = rec.peak()
    return {
        "target": "window_pane", "peakImpulse": impulse, "contactPointLocal": point, "impactSpeed": before,
        "distance": 0.0, "maxDisplacement": 0.0, "fell": False,
        "throwerMass": float(mass if mass is not None else it["mass"]), "paneMass": pv["mass"],
    }


def standing_on_table(world, item_id, table_material="Oak"):
    """A static table top at 75 cm (Unity Y) and the item standing on it, settled."""
    world.floor()
    top = world.box([1.2, 0.04, 0.8], [0, 0.73, 0])
    it = world.data.items[item_id]
    body = world.item(item_id)
    world.place(body, [0, 0, 0])
    world.drop_to(body, 0.7505)
    on_floor(world, body, it["realMaterial"], table_material)
    world.step(int(0.5 / DT))
    return top, body


def football_at_wine_glass(world, speed):
    data = world.data
    _, glass = standing_on_table(world, "wine_glass")
    ball = world.item("football")
    g, b = data.items["wine_glass"], data.items["football"]
    bowl_y = 0.75 + g["boundsMin"]["y"] + (g["boundsMax"]["y"] - g["boundsMin"]["y"]) * 0.75
    r = (b["boundsMax"]["x"] - b["boundsMin"]["x"]) * 0.5
    mid = [(b["boundsMin"][k] + b["boundsMax"][k]) * 0.5 for k in "xyz"]
    world.place(ball, [-mid[0], bowl_y - mid[1], -0.15 - r - mid[2]])
    against(world, ball, "Football", glass, "Glass")
    world.velocity(ball, [0, 0, speed])
    rec = Recorder(world, glass, others={ball})
    run(world, 2.0, rec, speed_of=ball)
    return result(world, rec, glass)


def bounce(world, item_id, height=1.0):
    world.floor()
    it = world.data.items[item_id]
    body = world.item(item_id)
    world.place(body, [0, 0, 0])
    world.drop_to(body, height)
    on_floor(world, body, it["realMaterial"], "Concrete")
    rec = Recorder(world, body)
    rest_low = 0.0
    top = {"h": 0.0, "hit": False}

    def watch():
        low = world.lowest_point(body)
        if rec.events:
            top["hit"] = True
        if top["hit"] and not rec.active:
            top["h"] = max(top["h"], low - rest_low)

    for _ in range(int(2.0 / DT)):
        world.step()
        rec.after_step()
        watch()
        if top["hit"] and len(rec.events) >= 2:
            break
    return result(world, rec, body, dropHeight=height, reboundHeight=top["h"])


def roll(world, item_id, speed, floor_material, metres=None, seconds=12.0, axis_unity=(0, 0, 1), lying=None):
    """Rolls the item along +X (Unity) at `speed`, spinning to match (pure rolling about `axis_unity`)."""
    world.floor()
    it = world.data.items[item_id]
    body = world.item(item_id)
    world.place(body, [0, 0, 0], lying or (0, 0, 0, 1))
    world.drop_to(body, 0.0005)
    pr = world.data.pair(it["realMaterial"], floor_material)
    world.contact(body, pr["dynamicFriction"], pr["bounce"], pr["rollingResistance"] * it["rollRadius"])
    world.step(int(0.2 / DT))
    r = it["rollRadius"]
    # Rolling along +X (Unity) about the Unity axis -Z... a left-handed frame: v = ω × r with Unity's own rule.
    world.velocity(body, [speed, 0, 0], [0, 0, -speed / r])
    rec = Recorder(world, body)
    rec.start = np.array(p.getBasePositionAndOrientation(body, physicsClientId=world.cid)[0])
    kept = {"v": None}

    def gone():
        com, _ = p.getBasePositionAndOrientation(body, physicsClientId=world.cid)
        d = float(np.linalg.norm((np.array(com) - rec.start)[:2]))
        lin, _ = p.getBaseVelocity(body, physicsClientId=world.cid)
        v = float(np.linalg.norm(lin))
        if metres is not None and d >= metres:
            kept["v"] = v
            return True
        return v < 0.01

    run(world, seconds, rec, until=gone)
    extra = {"startSpeed": speed}
    if metres is not None:
        extra["speedKept"] = (kept["v"] / speed) if kept["v"] is not None else 0.0
    return result(world, rec, body, **extra)


def bat_effective_mass(data):
    """The bat's mass as felt at its sweet spot when swung from the grip: I_grip / r² (spec §6.6)."""
    bat = data.items["baseball_bat"]
    grip, sweet, com = (np.array(bat[k]) for k in ("grip", "sweetSpot", "centerOfMass"))
    r = float(np.linalg.norm(sweet - grip))
    d = float(np.linalg.norm(com - grip))
    i_perp = max(bat["inertiaTensor"][0], bat["inertiaTensor"][2])   # the long axis is Unity Y
    return (i_perp + bat["mass"] * d * d) / (r * r), r


def swing_at_vase(world, vase_id, speed=17.0):
    data = world.data
    _, vase = standing_on_table(world, vase_id)
    v = data.items[vase_id]
    m_eff, _ = bat_effective_mass(data)
    bat_r = (data.items["baseball_bat"]["boundsMax"]["x"] - data.items["baseball_bat"]["boundsMin"]["x"]) * 0.5
    widest_y = 0.75 + v["boundsMin"]["y"] + (v["boundsMax"]["y"] - v["boundsMin"]["y"]) * 0.4
    depth = (v["boundsMax"]["z"] - v["boundsMin"]["z"]) * 0.5
    bat = world.capsule(bat_r, 0.3, [0, widest_y, -depth - bat_r - 0.02], axis="x", mass=m_eff)
    against(world, bat, "Oak", vase, v["realMaterial"])
    world.velocity(bat, [0, 0, speed])

    def hold_up():   # the swing carries the bat level: cancel its weight
        com, _ = p.getBasePositionAndOrientation(bat, physicsClientId=world.cid)
        p.applyExternalForce(bat, -1, [0, 0, m_eff * G], com, p.WORLD_FRAME, physicsClientId=world.cid)

    rec = Recorder(world, vase, others={bat})
    run(world, 0.3, rec, speed_of=bat, before=hold_up)
    return result(world, rec, vase, batEffectiveMass=m_eff)



# ------------------------------------------------------------------------------------------------ hanging things (4.1, Part 2)
# Part 2's hanging items (spec §6.4): a load on a rope or chain from a fixed hook. The kit holds the load with a joint
# that keeps its hang point within the rope's length of the hook and leaves it free to turn (HangingRope). Here the
# taut rope is a light rod with a ball joint at each end, which is the same thing while the rope is in tension.

def _rod(world, top_unity, bottom_unity, kg, radius=0.004):
    """A thin rod (the rope or chain) from top to bottom, Unity points; returns its body and its length."""
    top, bottom = np.array(u2b(top_unity)), np.array(u2b(bottom_unity))
    length = float(np.linalg.norm(bottom - top))
    shape = p.createCollisionShape(p.GEOM_CAPSULE, radius=radius, height=length, physicsClientId=world.cid)
    body = p.createMultiBody(kg, shape, basePosition=((top + bottom) * 0.5).tolist(), physicsClientId=world.cid)
    p.setCollisionFilterGroupMask(body, -1, 0, 0, physicsClientId=world.cid)   # a rope passes things; only its ends matter
    p.changeDynamics(body, -1, linearDamping=0.0, angularDamping=0.0, physicsClientId=world.cid)
    return body, length


def _ball_joint(world, body_a, local_a_bullet, body_b, local_b_bullet):
    """A point-to-point constraint; body_b -1 is the world (local_b is then a world point)."""
    c = p.createConstraint(body_a, -1, body_b, -1, p.JOINT_POINT2POINT, [0, 0, 0], local_a_bullet, local_b_bullet,
                           physicsClientId=world.cid)
    p.changeConstraint(c, maxForce=1e7, physicsClientId=world.cid)
    return c


def hang(world, load, hang_point_world_unity, hook_unity, rope_kg):
    """Hangs `load` (already placed) from the hook by a taut rope ending at hang_point (both Unity world points)."""
    rod, length = _rod(world, hook_unity, hang_point_world_unity, rope_kg)
    half = length * 0.5
    _ball_joint(world, rod, [0, 0, half], -1, u2b(hook_unity))
    com, rot = p.getBasePositionAndOrientation(load, physicsClientId=world.cid)
    inv_pos, inv_rot = p.invertTransform(com, rot)
    local, _ = p.multiplyTransforms(inv_pos, inv_rot, u2b(hang_point_world_unity), [0, 0, 0, 1])
    _ball_joint(world, rod, [0, 0, -half], load, list(local))
    return rod, length


def swing_angle(world, hook_unity, point_body, local_bullet):
    """Degrees between straight down and hook -> a point on a body (signed by the Unity z it swung toward)."""
    com, rot = p.getBasePositionAndOrientation(point_body, physicsClientId=world.cid)
    at, _ = p.multiplyTransforms(com, rot, local_bullet, [0, 0, 0, 1])
    d = np.array(at) - np.array(u2b(hook_unity))
    angle = math.degrees(math.atan2(math.hypot(d[0], d[1]), -d[2]))
    return angle if d[1] >= 0 else -angle


def _pendulum_watch(world, hook, load, seconds, rec, before=None):
    """Steps for `seconds`; returns (peak |angle|, times the load's centre crossed back through straight below the hook)."""
    com_local = [0.0, 0.0, 0.0]
    peak, crossings, last = 0.0, [], None
    for _ in range(int(round(seconds / DT))):
        world.step(1, before)
        rec.after_step()
        a = swing_angle(world, hook, load, com_local)
        peak = max(peak, abs(a))
        if last is not None and abs(a) > 0.0 and abs(last) > 0.0 and (a > 0) != (last > 0):
            crossings.append(world.t)
        last = a
    return peak, crossings


def strike(world, target, at_unity, speed, mass, radius=0.035, toward=(0, 0, 1)):
    """A blunt head (a capsule across x, `mass` kg) arriving at `speed` m/s along +z, centred on at_unity's height."""
    start = [at_unity[0], at_unity[1], at_unity[2] - 0.25]
    head = world.capsule(radius, 0.3, start, axis="x", mass=mass)
    world.velocity(head, [0, 0, speed])
    return head


def hang_bottle_tap(world, rope=0.6, speed=2.5, head_mass=1.5):
    """The wine bottle on a 0.6 m rope from a hook 2.2 m up, tapped on its side by a 1.5 kg head at 2.5 m/s."""
    it = world.data.items["wine_bottle_a"]
    bottle = world.item("wine_bottle_a")
    top_y = it["boundsMax"]["y"]
    hook = [0.0, 2.2, 0.0]
    root_y = hook[1] - rope - top_y
    world.place(bottle, [0, root_y, 0])
    hang(world, bottle, [0, root_y + top_y, 0], hook, 0.05 * rope)
    side = [0, root_y + top_y * 0.4, 0]
    head = strike(world, bottle, side, speed, head_mass)
    against(world, head, "Oak", bottle, it["realMaterial"])
    held = [True]

    def hold_up():   # the head is carried level through the blow, then taken away
        com, _ = p.getBasePositionAndOrientation(head, physicsClientId=world.cid)
        p.applyExternalForce(head, -1, [0, 0, head_mass * G], com, p.WORLD_FRAME, physicsClientId=world.cid)
        if held[0] and world.t > 0.15:
            p.resetBasePositionAndOrientation(head, [0, -5, 0], [0, 0, 0, 1], physicsClientId=world.cid)
            p.resetBaseVelocity(head, [0, 0, 0], [0, 0, 0], physicsClientId=world.cid)
            held[0] = False

    rec = Recorder(world, bottle, others={head})
    peak, crossings = _pendulum_watch(world, hook, bottle, 4.0, rec, before=hold_up)
    d = rope + top_y - it["centerOfMass"][1]
    out = result(world, rec, bottle, ropeLength=rope, headMass=head_mass, headSpeed=speed, peakAngle=peak,
                 backThroughRest=(crossings[0] if crossings else -1.0), pivotToCentre=d)
    return out


def hang_bag_swing(world, chain=0.3, speed=17.0):
    """The 30 kg punching bag (Ø0.35 × 1.2 m) on a 0.3 m chain, hit at its centre by a full bat swing."""
    mass, radius, height = 30.0, 0.175, 1.2
    hook = [0.0, 2.6, 0.0]
    centre_y = hook[1] - chain - height * 0.5
    shape = p.createCollisionShape(p.GEOM_CYLINDER, radius=radius, height=height, physicsClientId=world.cid)
    bag = p.createMultiBody(mass, shape, basePosition=u2b([0, centre_y, 0]), physicsClientId=world.cid)
    p.changeDynamics(bag, -1, linearDamping=0.0, angularDamping=0.0, lateralFriction=0.6, restitution=0.2,
                     physicsClientId=world.cid)
    hang(world, bag, [0, centre_y + height * 0.5, 0], hook, 0.5)
    m_eff, _ = bat_effective_mass(world.data)
    bat = strike(world, bag, [0, centre_y, -radius], speed, m_eff)
    p.changeDynamics(bat, -1, lateralFriction=0.6, restitution=0.2, physicsClientId=world.cid)
    gone = [False]

    def hold_up():
        com, _ = p.getBasePositionAndOrientation(bat, physicsClientId=world.cid)
        p.applyExternalForce(bat, -1, [0, 0, m_eff * G], com, p.WORLD_FRAME, physicsClientId=world.cid)
        if not gone[0] and world.t > 0.12:
            p.resetBasePositionAndOrientation(bat, [0, -5, 0], [0, 0, 0, 1], physicsClientId=world.cid)
            p.resetBaseVelocity(bat, [0, 0, 0], [0, 0, 0], physicsClientId=world.cid)
            gone[0] = True

    rec = Recorder(world, bag, others={bat})
    peak, crossings = _pendulum_watch(world, hook, bag, 6.0, rec, before=hold_up)
    # one period: from the first pass back through rest to the third (out, back, out the other way, back)
    period = crossings[2] - crossings[0] if len(crossings) >= 3 else -1.0
    d = chain + height * 0.5
    i_pivot = mass * (3 * radius * radius + height * height) / 12.0 + mass * d * d
    out = result(world, rec, bag, chainLength=chain, mass=mass, pivotToCentre=d, inertiaAboutPivot=i_pivot,
                 peakAngle=peak, firstBackThroughRest=(crossings[0] if crossings else -1.0), period=period)
    out["target"] = None
    return out


def candy_spill(world, seconds=20.0):
    """The piñata's sweets (data/candy_release.json: the kit's own release, 2 m up) falling onto the party table and the floor."""
    with open(os.path.join(world.data.folder, "candy_release.json"), encoding="utf-8") as f:
        spec = json.load(f)
    pt, pf, pc = world.data.pair("Candy", "Oak"), world.data.pair("Candy", "Concrete"), world.data.pair("Candy", "Candy")
    # Bullet multiplies the two bodies' values. The sweets get the square root of the candy-candy pair, and each surface what
    # makes the product its own pair's value: so a sweet on the table, the floor or another sweet slides and bounces as the game says.
    cf, cr = math.sqrt(pc["dynamicFriction"]), math.sqrt(pc["bounce"])
    floor = world.floor()
    p.changeDynamics(floor, -1, lateralFriction=pf["dynamicFriction"] / cf, restitution=min(1.0, pf["bounce"] / cr),
                     physicsClientId=world.cid)
    top, radius = spec["table"]["top"], spec["table"]["radius"]
    shape = p.createCollisionShape(p.GEOM_CYLINDER, radius=radius, height=top, physicsClientId=world.cid)
    table = p.createMultiBody(0, shape, basePosition=u2b([0, top * 0.5, 0]), physicsClientId=world.cid)
    p.changeDynamics(table, -1, lateralFriction=pt["dynamicFriction"] / cf, restitution=min(1.0, pt["bounce"] / cr),
                     physicsClientId=world.cid)
    shapes, bodies = {}, []
    for c in spec["candies"]:
        k = spec["kinds"][c["kind"]]
        if c["kind"] not in shapes:
            half = [s * 0.5 for s in u2b(k["size"])]
            shapes[c["kind"]] = p.createCollisionShape(p.GEOM_BOX, halfExtents=half, physicsClientId=world.cid)
        rot = qu2b(c["rotation"])
        # the item's root is the middle of its base: the box's middle is half its height above it, in the item's own frame
        centre, _ = p.multiplyTransforms(u2b(c["position"]), rot, u2b([0, k["size"][1] * 0.5, 0]), [0, 0, 0, 1])
        body = p.createMultiBody(k["massKg"], shapes[c["kind"]], basePosition=centre, baseOrientation=rot,
                                 physicsClientId=world.cid)
        p.changeDynamics(body, -1, lateralFriction=cf, restitution=cr, linearDamping=0.0, angularDamping=0.05,
                         physicsClientId=world.cid)
        world.velocity(body, c["velocity"], c["angularVelocity"])
        bodies.append(body)

    still, last_moving, calm = spec["stillSpeed"], 0.0, 0.0
    for _ in range(int(round(seconds / DT))):
        world.step(1)
        fastest = max(float(np.linalg.norm(p.getBaseVelocity(b, physicsClientId=world.cid)[0])) for b in bodies)
        if fastest >= still:
            last_moving, calm = world.t, 0.0
        else:
            calm += DT
            if calm >= 2.0:   # all of them still for two seconds: it is over
                break
    spots = [p.getBasePositionAndOrientation(b, physicsClientId=world.cid)[0] for b in bodies]
    away = sorted(math.hypot(x - spec["release"][0], y - spec["release"][2]) for x, y, _z in spots)   # Bullet's x, y are Unity's x, z
    spread = away[min(len(away) - 1, int(math.ceil(0.9 * len(away))) - 1)]
    on_table = sum(1 for x, y, z in spots if math.hypot(x, y) < radius and z > top * 0.5) / len(spots)
    return {"candies": len(bodies), "spreadRadius90": spread, "settleTime": last_moving, "onTableShare": on_table,
            "furthest": away[-1]}


def all_cases():
    """Case id -> function(world) -> result. The ids match calibration.json."""
    bottle_lying = _mul(_quat_axis([0, 0, 1], 80.0), [0, 0, 0, 1])   # on its side, tipped 10° so one end lands first
    return {
        "drop_bottle_0.3m": lambda w: drop(w, "wine_bottle_a", 0.3, "Concrete", bottle_lying),
        "drop_bottle_1m": lambda w: drop(w, "wine_bottle_a", 1.0, "Concrete", bottle_lying),
        "tumbler_off_table": lambda w: drop(w, "tumbler", 0.75, "Concrete", _quat_axis([0, 0, 1], 30.0),
                                            linear=(0.5, 0, 0), angular=(0, 0, -3.0)),
        "plate_flat_1m_tile": lambda w: drop(w, "dinner_plate", 1.0, "Tile"),
        "watermelon_1m": lambda w: drop(w, "watermelon", 1.0, "Concrete"),
        "watermelon_2m": lambda w: drop(w, "watermelon", 2.0, "Concrete"),
        "stone_pane_15": lambda w: throw_at_pane(w, "stone_b", 15.0, mass=0.4),
        "stone_pane_5": lambda w: throw_at_pane(w, "stone_b", 5.0, mass=0.4),
        "football_pane_15": lambda w: throw_at_pane(w, "football", 15.0),
        "football_wine_glass_15": lambda w: football_at_wine_glass(w, 15.0),
        "bounce_football_1m": lambda w: bounce(w, "football"),
        "bounce_baseball_1m": lambda w: bounce(w, "baseball_01"),
        "roll_bowling_oak_7": lambda w: roll(w, "bowling_ball", 7.0, "Oak", metres=10.0),
        "roll_bottle_concrete": lambda w: roll(w, "wine_bottle_a", 2.0, "Concrete",
                                               lying=_quat_axis([1, 0, 0], 90.0)),
        "swing_vase_terracotta": lambda w: swing_at_vase(w, "ceramic_vase_01"),
        "swing_vase_porcelain": lambda w: swing_at_vase(w, "antique_ceramic_vase_01"),
        # Part 2 (softCases in calibration.json): read by the Z tests, not by X02's §6.13 check
        "hang_bottle_tap": lambda w: hang_bottle_tap(w),
        "hang_bag_swing": lambda w: hang_bag_swing(w),
        # 6.2: the room's bag (a 0.6 m drop) and the piñata's spill
        "punching_bag_swing": lambda w: hang_bag_swing(w, chain=0.6),
        "candy_spill": lambda w: candy_spill(w),
    }
