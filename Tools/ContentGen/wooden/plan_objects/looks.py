# looks.py - colours, light and camera for the plan's pictures. The wood pictures are the project's own (Poly Haven, CC0).
import math, os
import bpy
from mathutils import Vector
HERE = os.path.dirname(os.path.abspath(__file__)); KIT = os.path.normpath(os.path.join(HERE, "../../../.."))
OAK = os.path.join(KIT, "Assets/Models/Modelled/wd_books/textures/oak_veneer_01_diff_2k.jpg")
# the plan's colours, as seen in the pictures (sRGB)
GREEN, OXBLOOD, TAN, CREAM = "#1c4d48", "#6b2420", "#a9743c", "#d8c49a"


def clear(): bpy.ops.wm.read_factory_settings(use_empty=True); bpy.context.scene.render.engine = "CYCLES"


def rgb(h): return tuple(((c / 12.92) if c <= .04045 else ((c + .055) / 1.055) ** 2.4) for c in (int(h[i:i + 2], 16) / 255 for i in (1, 3, 5)))


def plain(name, col, rough=.5, metal=0.0, coat=0.0, bump=0.0):
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree; b = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    b.inputs["Base Color"].default_value = (*(rgb(col) if isinstance(col, str) else col), 1); b.inputs["Roughness"].default_value = rough; b.inputs["Metallic"].default_value = metal
    if coat: b.inputs["Coat Weight" if "Coat Weight" in b.inputs else "Coat"].default_value = coat
    if bump:
        n = nt.nodes.new("ShaderNodeTexNoise"); n.inputs["Scale"].default_value = 420; bp = nt.nodes.new("ShaderNodeBump"); bp.inputs["Strength"].default_value = bump
        nt.links.new(n.outputs[0], bp.inputs["Height"]); nt.links.new(bp.outputs[0], b.inputs["Normal"])
    return m


def wood(name, tint, value=1.0, sat=1.0, scale=1.6, rough=.42, coat=.15, contrast=1.0, turn=0.0):
    """The project's oak grain, box-projected, in another tone."""
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree; b = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"); L = nt.links.new
    co = nt.nodes.new("ShaderNodeTexCoord"); mp = nt.nodes.new("ShaderNodeMapping"); mp.inputs["Scale"].default_value = (scale,) * 3; mp.inputs["Rotation"].default_value = (0, turn, 0)
    info = nt.nodes.new("ShaderNodeObjectInfo"); mv = nt.nodes.new("ShaderNodeVectorMath"); mv.operation = "ADD"
    L(co.outputs["Object"], mv.inputs[0]); L(info.outputs["Random"], mv.inputs[1]); L(mv.outputs[0], mp.inputs[0])
    t = nt.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(OAK, check_existing=True); t.projection = "BOX"; t.projection_blend = .15; L(mp.outputs[0], t.inputs[0])
    hs = nt.nodes.new("ShaderNodeHueSaturation"); hs.inputs["Saturation"].default_value = sat; hs.inputs["Value"].default_value = value; L(t.outputs[0], hs.inputs["Color"])
    bc = nt.nodes.new("ShaderNodeBrightContrast"); bc.inputs["Contrast"].default_value = (contrast - 1); L(hs.outputs[0], bc.inputs[0])
    mx = nt.nodes.new("ShaderNodeMix"); mx.data_type = "RGBA"; mx.blend_type = "MULTIPLY"; mx.inputs[0].default_value = 1; L(bc.outputs[0], mx.inputs[6]); mx.inputs[7].default_value = (*rgb(tint), 1)
    L(mx.outputs[2], b.inputs["Base Color"]); b.inputs["Roughness"].default_value = rough
    b.inputs["Coat Weight" if "Coat Weight" in b.inputs else "Coat"].default_value = coat
    return m


def unicorn_mats():
    return dict(light=wood("birch", "#f2dcb6", 1.7, .6), dark=wood("walnut", "#7a4a2c", 1.25, .9), feather=wood("maple", "#fbeccd", 2.15, .42, 2.4, turn=.5),
                green=wood("green stain", "#2f7f69", 1.55, .25, 2.2, .38), horn=wood("horn wood", "#fff3da", 2.3, .35, 3), brass=plain("brass", (.80, .52, .17), .24, 1.0), steel=plain("steel", (.46, .45, .43), .3, 1.0))


def backdrop(z):
    bpy.ops.mesh.primitive_plane_add(size=40, location=(0, 0, z)); f = bpy.context.object; f.data.materials.append(plain("floor", "#b9ada0", .75))
    w = bpy.data.worlds.new("w"); bpy.context.scene.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (.80, .76, .70, 1); w.node_tree.nodes["Background"].inputs[1].default_value = .55


def light(kind, loc, energy, col, aim=None, size=None):
    L = bpy.data.lights.new("l", kind); L.energy = energy; L.color = col; o = bpy.data.objects.new("l", L); bpy.context.scene.collection.objects.link(o); o.location = loc
    if aim is not None: o.rotation_mode = "QUATERNION"; o.rotation_quaternion = Vector(aim).to_track_quat("-Z", "Y")
    if size is not None:
        if kind == "AREA": L.size = size
        elif kind == "SUN": L.angle = size
        else: L.shadow_soft_size = size
    return o


def studio_light():
    light("SUN", (0, 0, 5), 3.2, (1, .90, .76), (.35, .75, -.75), .06); light("AREA", (3.2, -3.2, 2.8), 130, (1, .95, .88), (-3, 3.2, -2.1), 2.2); light("AREA", (-3, -2, 1.6), 45, (.85, .92, 1), (3, 2, -.9), 2.0)


def camera(loc, at, lens):
    c = bpy.data.cameras.new("c"); c.lens = lens; c.sensor_width = 36; o = bpy.data.objects.new("c", c); bpy.context.scene.collection.objects.link(o); bpy.context.scene.camera = o
    o.location = loc; o.rotation_euler = (Vector(at) - Vector(loc)).to_track_quat("-Z", "Y").to_euler(); return o


def render(path, w, h, pct=100, spp=128, exposure=0.0, look="AgX - Medium High Contrast"):
    sc = bpy.context.scene; sc.render.engine = "CYCLES"; sc.cycles.samples = spp; sc.cycles.use_adaptive_sampling = True; sc.cycles.adaptive_threshold = .02
    sc.cycles.sample_clamp_indirect = 5; sc.cycles.max_bounces = 8; sc.cycles.caustics_reflective = sc.cycles.caustics_refractive = False
    try: sc.cycles.use_denoising = True; sc.cycles.denoiser = "OPENIMAGEDENOISE"
    except TypeError: sc.cycles.use_denoising = False          # the packaged Blender has no noise filter: use more samples
    sc.render.resolution_x, sc.render.resolution_y, sc.render.resolution_percentage = w, h, pct
    sc.view_settings.view_transform = "AgX"; sc.view_settings.look = look; sc.view_settings.exposure = exposure
    sc.render.filepath = path; sc.render.image_settings.file_format = "PNG"; bpy.ops.render.render(write_still=True); print("SHOT", path)
