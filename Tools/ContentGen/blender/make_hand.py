"""Builds the right hand: a skinned mesh on an armature, exported to FBX, plus hand_spec.json (bones, joint limits) for the kit.
Run: blender -b --factory-startup --python make_hand.py -- OUTDIR     (writes hand_r.fbx and hand_spec.json into OUTDIR)
The hand is modelled in Unity axes (see handspec.py) and converted to Blender's with (X, Y, Z) -> (-X, -Z, Y), the inverse of what
the FBX export does, so it lands in Unity with fingers along +Z. The left hand is this mesh mirrored at runtime."""
import os, sys, json, math
sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import bpy
import bmesh  # noqa: E402
from mathutils import Vector  # noqa: E402
import handspec as H  # noqa: E402


def to_blender(p):
    return Vector((-p[0], -p[2], p[1]))


def segment_distance(p, a, b):
    ab = H.sub(b, a)
    t = max(0.0, min(1.0, H.dot(H.sub(p, a), ab) / max(H.dot(ab, ab), 1e-12)))
    return H.length(H.sub(p, H.add(a, H.mul(ab, t))))


def build(out_dir):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bones = H.build()
    by = {b["name"]: b for b in bones}

    # ---- the skeleton graph the Skin modifier thickens into one connected, manifold skin -----------------------------
    verts, radii, edges = [], [], []

    def vertex(p, r):
        verts.append(tuple(to_blender(p)))
        radii.append(r)
        return len(verts) - 1

    forearm = vertex((0, 0, -H.FOREARM_LENGTH), 0.027)
    cuff = vertex((0, 0, -H.FOREARM_LENGTH * 0.62), 0.029)
    wrist = vertex((0, 0, 0.0), 0.030)
    palm_mid = vertex((0, 0, 0.050), 0.037)
    edges += [(forearm, cuff), (cuff, wrist), (wrist, palm_mid)]
    for f in H.FINGERS:
        k0 = (H.KNUCKLE_X[f], 0.0, H.KNUCKLE_Z[f])
        base = vertex((k0[0], 0.0, k0[2] - 0.008), H.RADIUS[f] * 1.25)
        edges.append((palm_mid, base))
        prev, head = base, k0
        for k, ln in enumerate(H.PHALANX[f], start=1):
            r = H.RADIUS[f] * (1.0 - 0.3 * (k - 1) / 2.0)
            tail = H.add(head, (0, 0, ln))
            v = vertex(tail, r * (0.72 if k == 3 else 0.95))
            edges.append((prev, v))
            prev, head = v, tail
    t1, t2 = by["thumb_1"], by["thumb_2"]
    tb = vertex(H.add(t1["head"], (0.012, 0.0, -0.010)), 0.016)
    edges.append((wrist, tb))
    a = vertex(t1["head"], 0.0125)
    b = vertex(t2["head"], 0.0105)
    c = vertex(t2["tail"], 0.0085)
    edges += [(tb, a), (a, b), (b, c)]

    mesh = bpy.data.meshes.new("Hand_R")
    mesh.from_pydata(verts, edges, [])
    obj = bpy.data.objects.new("Hand_R", mesh)
    bpy.context.scene.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    obj.modifiers.new("skin", "SKIN")
    for i, r in enumerate(radii):
        sv = mesh.skin_vertices[0].data[i]
        sv.radius = (r, r)
        sv.use_root = (i == forearm)
    sub = obj.modifiers.new("smooth", "SUBSURF")
    sub.levels = 2
    sub.render_levels = 2
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    for m in ("skin", "smooth"):
        bpy.ops.object.modifier_apply(modifier=m)

    # the Skin modifier leaves a hole where the thumb joins the palm: close every boundary so the hand is watertight
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    loose = [e for e in bm.edges if not e.link_faces]
    bmesh.ops.delete(bm, geom=loose, context="EDGES")
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_edges], context="VERTS")
    bmesh.ops.holes_fill(bm, edges=[e for e in bm.edges if len(e.link_faces) != 2], sides=64)
    bm.to_mesh(obj.data)
    bm.free()

    # a flatter palm: the skin tube is round; squash the back-to-palm direction over the palm
    me = obj.data
    for v in me.vertices:
        z_unity = v.co.y * -1.0           # Unity Z = -Blender Y
        if 0.0 < z_unity < H.PALM_END - 0.01:
            fade = min(1.0, min(z_unity, H.PALM_END - 0.012 - z_unity) / 0.02)
            v.co.z *= 1.0 - 0.38 * fade
    me.update()

    # ---- armature ------------------------------------------------------------------------------------------------
    arm_data = bpy.data.armatures.new("Hand_R")
    arm = bpy.data.objects.new("Hand_R_Rig", arm_data)
    bpy.context.scene.collection.objects.link(arm)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="EDIT")
    made = {}
    for bd in bones:
        eb = arm_data.edit_bones.new(bd["name"])
        eb.head = to_blender(bd["head"])
        eb.tail = to_blender(bd["tail"])
        made[bd["name"]] = eb
    for bd in bones:
        if bd["parent"]:
            made[bd["name"]].parent = made[bd["parent"]]
    bpy.ops.object.mode_set(mode="OBJECT")

    # ---- skin weights: each vertex follows its nearest bones, blended near the joints ---------------------------------------
    for bd in bones:
        obj.vertex_groups.new(name=bd["name"])
    for v in me.vertices:
        p = (-v.co.x, v.co.z, -v.co.y)   # back to Unity axes
        ds = sorted((segment_distance(p, bd["head"], bd["tail"]) - bd["radius"] * 0.0, bd["name"]) for bd in bones)
        near = [(d, n) for d, n in ds if d <= ds[0][0] + 0.007][:3]
        ws = [1.0 / (d + 0.003) ** 3 for d, n in near]
        total = sum(ws)
        for w, (d, n) in zip(ws, near):
            obj.vertex_groups[n].add([v.index], w / total, "REPLACE")

    # ---- materials and UVs ---------------------------------------------------------------------------------------------------
    skin_mat = bpy.data.materials.new("Skin")
    skin_mat.use_nodes = True
    bsdf = skin_mat.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = (0.66, 0.46, 0.34, 1.0)
    bsdf.inputs["Roughness"].default_value = 0.55
    cuff_mat = bpy.data.materials.new("Cuff")
    cuff_mat.use_nodes = True
    cuff_mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.03, 0.03, 0.04, 1.0)
    for poly in me.polygons:
        poly.use_smooth = True
    me.materials.append(skin_mat)
    me.materials.append(cuff_mat)
    for poly in me.polygons:
        z_unity = -sum(me.vertices[i].co.y for i in poly.vertices) / len(poly.vertices)
        poly.material_index = 1 if z_unity < -H.FOREARM_LENGTH * 0.55 else 0
    bpy.ops.object.mode_set(mode="OBJECT")
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.02)
    bpy.ops.object.mode_set(mode="OBJECT")

    mod = obj.modifiers.new("Armature", "ARMATURE")
    mod.object = arm
    obj.parent = arm

    # ---- export ----------------------------------------------------------------------------------------------------------------
    os.makedirs(out_dir, exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    arm.select_set(True)
    obj.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=os.path.join(out_dir, "hand_r.fbx"), use_selection=True, object_types={"MESH", "ARMATURE"},
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
        axis_forward="-Z", axis_up="Y", use_mesh_modifiers=False, mesh_smooth_type="FACE",
        add_leaf_bones=False, bake_anim=False, path_mode="RELATIVE", embed_textures=False)
    spec = {
        "version": 1, "handedness": "right", "frame": "unity: wrist at origin, fingers +Z, back of hand +Y, thumb -X",
        "bones": [{"name": b["name"], "parent": b["parent"], "head": list(b["head"]), "tail": list(b["tail"]),
                   "flexAxis": list(b["flexAxis"]), "spreadAxis": list(b["spreadAxis"]), "radius": b["radius"],
                   "flexMin": b["limits"][0], "flexMax": b["limits"][1], "spreadMin": b["limits"][2], "spreadMax": b["limits"][3]}
                  for b in bones],
    }
    with open(os.path.join(out_dir, "hand_spec.json"), "w") as f:
        json.dump(spec, f, indent=1)
    return obj, arm, spec


if __name__ == "__main__":
    out = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else os.path.join(HERE, "out")
    build(out)
    print("wrote", out)
