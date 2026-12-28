"""Look-dev: renders the game's own chopped-log meshes (Tests -- --dump-wood) in Blender with wood_nodes.py, a port of WoodLog.shader.
blender -b --factory-startup --python render_log.py -- <dump folder> <Assets/_Project/Art/Wood> <room.hdr> <floor diffuse> <out folder> [samples]"""
import bpy, struct, sys, math, os, random
from mathutils import Matrix, Vector, Euler
DUMP, TEX, HDR, FLOOR, OUT = sys.argv[sys.argv.index('--') + 1:][:5]
SAMPLES = int(sys.argv[-1]) if sys.argv[-1].isdigit() else 64
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import wood_nodes
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
sc.render.engine = 'CYCLES'
sc.cycles.samples = SAMPLES
sc.cycles.use_denoising = False
sc.cycles.sample_clamp_indirect = 4
sc.view_settings.view_transform = 'Filmic'

def load(name, mat, place):
    d = open(os.path.join(DUMP, name + '.wood'), 'rb').read()
    nv, ni = struct.unpack_from('<ii', d); v = [struct.unpack_from('<11f', d, 8 + 44 * i) for i in range(nv)]
    t = struct.unpack_from('<%dH' % ni, d, 8 + 44 * nv)
    # the game's axes (y up, left-handed) to Blender's: swap y and z, which turns the triangles round
    me = bpy.data.meshes.new(name)
    me.from_pydata([(q[0], q[2], q[1]) for q in v], [], [(t[i], t[i + 2], t[i + 1]) for i in range(0, ni, 3)]); 
    me.normals_split_custom_set_from_vertices([(q[3], q[5], q[4]) for q in v]); me.use_auto_smooth = True
    a = me.attributes.new('wood', 'FLOAT_VECTOR', 'POINT'); a.data.foreach_set('vector', [c for q in v for c in q[7:10]])
    a = me.attributes.new('depth', 'FLOAT', 'POINT'); a.data.foreach_set('value', [q[10] for q in v])
    a = me.attributes.new('sawn', 'FLOAT', 'POINT'); a.data.foreach_set('value', [q[6] for q in v])
    grain = (place.to_3x3() @ Vector((0, 0, 1))).normalized()
    a = me.attributes.new('treey', 'FLOAT_VECTOR', 'POINT'); a.data.foreach_set('vector', list(grain) * nv)
    me.materials.append(mat)
    o = bpy.data.objects.new(name, me); sc.collection.objects.link(o); o.matrix_world = place
    return o

wood = wood_nodes.wood(TEX)
turn = Matrix.Rotation(math.radians(90), 4, 'Y')
# big log: lies along x, its flat side (local +x) down, chopped side (local -x) up
place = Matrix.Translation((0, 0, 0.162)) @ Matrix.Rotation(math.radians(8), 4, 'Z') @ turn
load('big_cut', wood, place)
split = wood_nodes.wood(TEX, crack=((0, 1, 0.0, 0.004), (1, 0, -10, 0), (-0.1, 0.42, 0, 0)))
load('small_whole', split, Matrix.Translation((-0.35, 0.75, 0.226)) @ Matrix.Rotation(math.radians(200), 4, 'Z'))
random.seed(3)
for i, f in enumerate(sorted(x for x in os.listdir(DUMP) if '_chip' in x)):
    o = load(f[:-5], wood, Matrix.Translation((0, 0, 0)))
    r = Euler((random.uniform(0, 6), random.uniform(0, 6), random.uniform(0, 6))).to_matrix().to_4x4()
    low = min((r @ v.co).z for v in o.data.vertices)
    p = Matrix.Translation((random.uniform(-0.55, 0.5), random.uniform(-0.55, -0.25), 0.001 - low)) @ r
    o.matrix_world = p
    g = (r.to_3x3() @ Vector((0, 0, 1))).normalized(); o.data.attributes['treey'].data.foreach_set('vector', list(g) * len(o.data.vertices))
bpy.ops.mesh.primitive_plane_add(size=8); fl = bpy.context.object
m = bpy.data.materials.new('floor'); m.use_nodes = True; n = m.node_tree; b = n.nodes['Principled BSDF']; b.inputs['Roughness'].default_value = 0.35
t = n.nodes.new('ShaderNodeTexImage'); t.image = bpy.data.images.load(FLOOR); mp = n.nodes.new('ShaderNodeMapping'); mp.inputs['Scale'].default_value = (5, 5, 5)
tc = n.nodes.new('ShaderNodeTexCoord'); n.links.new(tc.outputs['UV'], mp.inputs[0]); n.links.new(mp.outputs[0], t.inputs[0]); n.links.new(t.outputs[0], b.inputs['Base Color'])
fl.data.materials.append(m)
w = bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True
e = w.node_tree.nodes.new('ShaderNodeTexEnvironment'); e.image = bpy.data.images.load(HDR); w.node_tree.links.new(e.outputs[0], w.node_tree.nodes['Background'].inputs[0])
w.node_tree.nodes['Background'].inputs[1].default_value = 0.8
s = bpy.data.lights.new('sun', 'SUN'); s.energy = 3.2; s.angle = 0.02; s.color = (1, 0.85, 0.66); so = bpy.data.objects.new('sun', s); so.rotation_euler = (0.9, 0.25, 0.5); sc.collection.objects.link(so)
cam = bpy.data.cameras.new('c'); co = bpy.data.objects.new('c', cam); sc.collection.objects.link(co); sc.camera = co
sc.render.resolution_x, sc.render.resolution_y = 1280, 800
sc.render.image_settings.file_format = 'JPEG'; sc.render.image_settings.quality = 92
for name, at, to, lens in (('wide', (0.9, -1.5, 1.0), (-0.05, 0.05, 0.12), 38), ('cut', (0.12, -0.55, 0.62), (0.02, 0.0, 0.22), 45), ('ends', (1.35, -0.35, 0.75), (0.35, 0.15, 0.15), 40), ('split', (0.1, 0.1, 0.95), (-0.35, 0.75, 0.33), 50)):
    co.location = at; co.rotation_euler = (Vector(to) - Vector(at)).to_track_quat('-Z', 'Y').to_euler(); cam.lens = lens
    sc.render.filepath = os.path.join(OUT, 'wood-game-' + name + '.jpg'); bpy.ops.render.render(write_still=True)
