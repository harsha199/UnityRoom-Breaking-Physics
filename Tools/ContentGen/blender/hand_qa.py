"""Renders the hand in three poses (palm up, fist, open) for a look. Run: blender -b --factory-startup --python hand_qa.py -- OUTDIR"""
import os, sys, math
sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402
import make_hand, handpose, handspec as H  # noqa: E402

out = sys.argv[sys.argv.index("--") + 1]
obj, arm, spec = make_hand.build(out)
bones = H.build()


def fist():
    pose = {}
    for f in H.FINGERS:
        pose[f + "_1"], pose[f + "_2"], pose[f + "_3"] = (85, 0), (95, 0), (70, 0)
    pose["thumb_1"], pose["thumb_2"] = (45, 0), (60, 0)
    return pose


scene = bpy.context.scene
scene.render.engine = "CYCLES"  # no GPU/GL in the build container: CPU path tracing
scene.cycles.device = "CPU"
scene.cycles.samples = 24
scene.cycles.use_denoising = False
scene.render.resolution_x, scene.render.resolution_y = 700, 600
scene.world = bpy.data.worlds.new("w")
scene.world.use_nodes = True
scene.world.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.55, 0.6, 1)
scene.world.node_tree.nodes["Background"].inputs[1].default_value = 1.0
sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
sun.data.energy = 3.0
sun.rotation_euler = (0.9, 0.3, 0.6)
scene.collection.objects.link(sun)
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
bpy.context.scene.collection.objects.link(cam)
scene.camera = cam
cam.data.type = "ORTHO"
cam.data.ortho_scale = 0.42
for name, pose, eye in (("palm_up", {}, Vector((0, 0.1, -1.0))), ("fist", fist(), Vector((0.35, 0.35, 0.6))), ("open", {}, Vector((0, -0.1, 1.0)))):
    handpose.apply_pose(arm, bones, pose)
    target = Vector((0, -0.08, 0.0))
    cam.location = target + eye.normalized() * 1.0
    # Blender -Y is the fingers; palm faces -Z in Blender (Unity -Y)
    direction = target - cam.location
    cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    scene.render.filepath = os.path.join(out, "hand_%s.png" % name)
    bpy.ops.render.render(write_still=True)
print("rendered")
