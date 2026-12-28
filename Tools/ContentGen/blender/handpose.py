"""Poses the Blender hand rig from the kit's pose data (QA renders and grip pictures). Pose = {bone name: (flex_deg, spread_deg)}.
The rig is modelled in Unity axes and converted with (X, Y, Z) -> (-X, -Z, Y), a mirror, so rotation angles flip sign."""
import sys, os
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402
import handspec as H  # noqa: E402


def to_blender(p):
    return Vector((-p[0], -p[2], p[1]))


def apply_pose(arm, bones, pose):
    """Pose every bone in order (parents first). `bones` is handspec.build()."""
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="POSE")
    for pb in arm.pose.bones:
        pb.matrix_basis = Matrix.Identity(4)
    bpy.context.view_layer.update()
    for bd in bones:
        pb = arm.pose.bones[bd["name"]]
        flex, spread = pose.get(bd["name"], (0.0, 0.0))
        if not flex and not spread:
            continue
        if pb.parent is not None:
            base = pb.parent.matrix @ pb.parent.bone.matrix_local.inverted() @ pb.bone.matrix_local
        else:
            base = pb.bone.matrix_local.copy()
        carry = (pb.parent.matrix @ pb.parent.bone.matrix_local.inverted()).to_3x3() if pb.parent is not None else Matrix.Identity(3)
        pivot = base.translation.copy()
        m = base
        for axis_u, ang in ((bd["spreadAxis"], spread), (bd["flexAxis"], flex)):
            if not ang:
                continue
            axis = carry @ to_blender(axis_u)
            rot = Matrix.Rotation(-__import__("math").radians(ang), 4, axis.normalized())
            m = Matrix.Translation(pivot) @ rot @ Matrix.Translation(-pivot) @ m
        pb.matrix = m
        bpy.context.view_layer.update()
    bpy.ops.object.mode_set(mode="OBJECT")
