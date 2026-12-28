"""Renders every fitted grip from three sides (QA for Task 6.2). Run in Blender:
    blender -b --factory-startup --python Tools/ContentGen/blender/grip_render.py -- OUTDIR [id,id,...]
Writes OUTDIR/<id>_{side,front,top}.png; join them with join_grips() outside Blender (Pillow)."""
import glob
import json
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.dont_write_bytecode = True

import bpy  # noqa: E402
from mathutils import Matrix, Quaternion, Vector  # noqa: E402

import grip_fit as G  # noqa: E402
import handpose  # noqa: E402
import handspec as H  # noqa: E402
import make_hand  # noqa: E402

F3 = Matrix(((-1, 0, 0), (0, 0, -1), (0, 1, 0)))   # a Unity point to Blender
FM = F3.to_4x4()
FINV = FM.inverted()


def pose_dict(curl, spread):
    pose = {}
    for i, name in enumerate(G.HAND_FINGERS):
        n = 2 if name == "thumb" else 3
        for k in range(n):
            pose["%s_%d" % (name, k + 1)] = (curl[i][k], spread[i] if k == 0 else 0.0)
    return pose


def hand_matrix(rec):
    r = Quaternion((rec["rotation"][3], rec["rotation"][0], rec["rotation"][1], rec["rotation"][2])).to_matrix().to_4x4()
    t = Matrix.Translation(Vector(rec["position"]))
    s = Matrix.Diagonal((-1.0 if rec["mirrored"] else 1.0, 1.0, 1.0, 1.0))
    return FM @ t @ r @ s @ FINV


def copy_hand(obj, arm, name):
    arm2 = arm.copy()
    arm2.data = arm.data.copy()
    arm2.name = name + "_arm"
    obj2 = obj.copy()
    obj2.data = obj.data.copy()
    obj2.name = name
    bpy.context.scene.collection.objects.link(arm2)
    bpy.context.scene.collection.objects.link(obj2)
    obj2.parent = arm2
    for m in obj2.modifiers:
        if m.type == "ARMATURE":
            m.object = arm2
    return obj2, arm2


def setup_scene():
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.device = "CPU"
    sc.cycles.samples = 20
    sc.cycles.use_denoising = False
    sc.render.resolution_x = sc.render.resolution_y = 420
    sc.view_settings.view_transform = "Standard"
    sc.world = bpy.data.worlds.new("w")
    sc.world.use_nodes = True
    bg = sc.world.node_tree.nodes["Background"]
    bg.inputs[0].default_value = (0.5, 0.5, 0.56, 1)
    bg.inputs[1].default_value = 1.0
    for name, rot, e in (("key", (0.8, 0.2, 0.7), 3.0), ("fill", (1.2, 0.0, 3.8), 1.2)):
        li = bpy.data.objects.new(name, bpy.data.lights.new(name, "SUN"))
        li.data.energy = e
        li.rotation_euler = rot
        sc.collection.objects.link(li)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.data.type = "ORTHO"
    cam.data.clip_end = 100
    sc.collection.objects.link(cam)
    sc.camera = cam
    return cam


def render_views(wid, hands, out):
    cam = bpy.context.scene.camera
    pts = [Vector(h["position"]) for h in hands]
    centre_u = sum(pts, Vector()) / len(pts) + Vector((0, 0.05, 0))
    centre = FM @ centre_u
    span = 0.36 + 0.5 * (max(p.y for p in pts) - min(p.y for p in pts))
    cam.data.ortho_scale = span
    # views in Unity directions (from where the camera looks at the hand): +X side, +Z (front), +Y (top)
    for name, d_u, up_u in (("side", (1, 0.15, 0.1), (0, 1, 0)), ("front", (0.15, 0.2, 1), (0, 1, 0)),
                            ("top", (0.2, 1, 0.3), (0, 0, 1))):
        d = FM @ Vector(d_u).normalized()
        up = FM @ Vector(up_u)
        cam.location = centre + d * 1.5
        cam.rotation_euler = (-d).to_track_quat("-Z", "Y").to_euler()
        bpy.context.view_layer.update()
        # keep the requested up vector: roll the camera to it
        fwd = (-d).normalized()
        right = fwd.cross(up).normalized()
        cu = right.cross(fwd).normalized()
        cam.matrix_world = Matrix((right.to_4d(), cu.to_4d(), (-fwd).to_4d(), (cam.location).to_4d())).transposed()
        cam.matrix_world.translation = centre + d * 1.5
        bpy.context.scene.render.filepath = os.path.join(out, "%s_%s.png" % (wid, name))
        bpy.ops.render.render(write_still=True)


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    out = args[0]
    only = args[1].split(",") if len(args) > 1 else None
    os.makedirs(out, exist_ok=True)
    grips = G.load_grips(args[2] if len(args) > 2 else os.path.join(G.DATA, "grips.json"))
    for wid, g in grips.items():
        if only and wid not in only:
            continue
        obj, arm, _spec = make_hand.build(os.path.join(out, "_tmp"))
        if wid == "pickup":
            r = G._uv_sphere
            me = bpy.data.meshes.new("pickup_sphere")
            verts, polys = r(0.045, (0, 0, 0))
            me.from_pydata(verts, [], polys)
            so = bpy.data.objects.new("pickup_sphere", me)
            bpy.context.scene.collection.objects.link(so)
            so.data.materials.append(_grey())
        else:
            path = glob.glob(os.path.join(G.MODELS, "*", wid, wid + ".fbx"))[0]
            bpy.ops.import_scene.fbx(filepath=path)
            for o in bpy.data.objects:
                if o.type == "MESH" and o.name != wid and o not in (obj,) and not o.name.startswith("Hand"):
                    o.hide_render = True
        hands = [g["main"]]
        objs = [(obj, arm, g["main"])]
        if g["off"]:
            hands.append(g["off"])
            o2, a2 = copy_hand(obj, arm, "Hand_L")
            objs.append((o2, a2, g["off"]))
        bones = H.build()
        for o, a, rec in objs:
            handpose.apply_pose(a, bones, pose_dict(rec["curl"], rec["spread"]))
            m = hand_matrix(rec)
            a.matrix_world = m
        setup_scene()
        render_views(wid, hands, out)
        print("RENDERED", wid)
        sys.stdout.flush()


def _grey():
    m = bpy.data.materials.new("grey")
    m.use_nodes = True
    m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.3, 0.3, 0.32, 1)
    return m


if __name__ == "__main__":
    main()
