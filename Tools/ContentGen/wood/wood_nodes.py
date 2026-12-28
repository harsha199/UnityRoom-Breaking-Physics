"""The surface of Assets/_Project/Shaders/WoodLog.shader as Blender nodes (look-dev only; keep the two alike)."""
import bpy, os


class Num:
    """A number in a node tree; arithmetic on it adds Math nodes."""
    def __init__(self, tree, socket): self.tree, self.socket = tree, socket
    def _(self, op, *others, clamp=False):
        n = self.tree.nodes.new('ShaderNodeMath'); n.operation = op; n.use_clamp = clamp
        for i, v in enumerate((self,) + others): put(self.tree, v, n.inputs[i])
        return Num(self.tree, n.outputs[0])
    def __add__(a, b): return a._('ADD', b)
    def __radd__(a, b): return a._('ADD', b)
    def __sub__(a, b): return a._('SUBTRACT', b)
    def __rsub__(a, b): return a._('MULTIPLY', -1.0)._('ADD', b)
    def __mul__(a, b): return a._('MULTIPLY', b)
    def __rmul__(a, b): return a._('MULTIPLY', b)
    def __truediv__(a, b): return a._('DIVIDE', b)
    def sat(a): return a._('ADD', 0.0, clamp=True)


def put(tree, v, socket):
    if isinstance(v, Num): tree.links.new(v.socket, socket)
    elif isinstance(v, bpy.types.NodeSocket): tree.links.new(v, socket)
    else: socket.default_value = v


def wood(textures, bark_tint=(0.62, 0.52, 0.42), wood_tint=(0.78, 0.58, 0.36), end_tint=(0.94, 1.10, 0.84), inner_tint=(1.0, 0.50, 0.30),
         bark_bump=2.2, wood_bump=2.5, bark_depth=0.0025, inner_depth=0.0055, spacing=0.009, ring_strength=0.8, crack=None):
    m = bpy.data.materials.new('wood'); m.use_nodes = True
    t = m.node_tree; t.nodes.clear()
    new = t.nodes.new

    def attribute(name): n = new('ShaderNodeAttribute'); n.attribute_name = name; return n
    def split(v): n = new('ShaderNodeSeparateXYZ'); put(t, v, n.inputs[0]); return [Num(t, o) for o in n.outputs]
    def join(x, y, z=0.0):
        n = new('ShaderNodeCombineXYZ')
        for i, v in enumerate((x, y, z)): put(t, v, n.inputs[i])
        return n.outputs[0]
    def vec(op, *v):
        n = new('ShaderNodeVectorMath'); n.operation = op
        for i, x in enumerate(v):
            if op == 'SCALE' and i == 1: put(t, x, n.inputs['Scale'])
            else: put(t, x, n.inputs[i])
        return Num(t, n.outputs['Value']) if op in ('DOT_PRODUCT', 'LENGTH') else n.outputs[0]
    def mix(a, b, f): return vec('ADD', vec("SCALE", a, 1.0 - f), vec('SCALE', b, f))
    def lerp(a, b, f): return (1.0 - f) * a + f * b
    def image(name, u, v, data=False, edge='REPEAT'):
        n = new('ShaderNodeTexImage'); n.image = bpy.data.images.load(os.path.join(textures, name), check_existing=True); n.extension = edge
        n.image.colorspace_settings.name = 'Non-Color' if data else 'sRGB'
        put(t, join(u, v), n.inputs[0]); return n.outputs[0]
    def sin(x): return x._('SINE')
    def smooth(x, hi): q = (x / hi).sat(); return q * q * (3.0 - 2.0 * q)

    x, y, z = split(attribute('wood').outputs['Vector'])
    depth, sawn = Num(t, attribute('depth').outputs['Fac']), Num(t, attribute('sawn').outputs['Fac'])
    grain, g = attribute('treey').outputs['Vector'], new('ShaderNodeNewGeometry')
    soft, face = g.outputs['Normal'], g.outputs['True Normal']
    rho = (x * x + z * z)._('SQRT')
    end = vec('DOT_PRODUCT', face, grain)._('ABSOLUTE')._('GREATER_THAN', 0.8)
    turn = z._('ARCTAN2', x) * 0.15915494

    bu, bv = turn, y * 1.25
    bark = image('Bark_Albedo.jpg', bu, bv); high = split(bark)[1]
    bark_n = image('Bark_Normal.jpg', bu, bv, True)
    u, v = lerp(turn * 2.0 + rho * 1.7, x * 2.2, end), lerp(y * 1.67, z * 2.2, end)
    fresh = vec('MULTIPLY', image('Wood_Albedo.jpg', u, v), wood_tint)
    wood_n = image('Wood_Normal.jpg', u, v, True)

    a, b, c = x * 0.35, y * 0.35, z * 0.35
    wander = 0.5 + 0.25 * (sin(a * 41.0 + 1.3 * sin(b * 23.0)) + sin(c * 37.0 + 1.1 * sin(b * 31.0 + 2.0)))
    ring = (rho / spacing + 2.2 * wander)._('FRACT')._('POWER', 5.0)
    fresh = mix(fresh, vec('MULTIPLY', fresh, (0.62, 0.40, 0.22)), ring * ring_strength)

    edge = 0.0003
    on_bark = 1.0 - ((depth - bark_depth * (0.5 + 1.4 * high)) / edge + 0.5).sat()
    on_inner = 1.0 - ((depth - inner_depth * (0.6 + 0.9 * high)) / edge + 0.5).sat()
    albedo = mix(mix(fresh, vec('MULTIPLY', bark, inner_tint), on_inner), vec('MULTIPLY', bark, bark_tint), on_bark)
    smoothness, occlusion = lerp(0.42, 0.14, on_inner), lerp(1.0, (0.45 + 1.6 * high).sat(), on_bark)

    s = (rho + depth)._('MAXIMUM', 1e-4)._('POWER', -1.0) * 0.465
    photo = vec('MULTIPLY', image('Log_Ends.jpg', (0.5 + x * s) * 0.5 + 0.5 * y._('LESS_THAN', 0.0), 0.5 + z * s), end_tint)
    rim = 1.0 - ((depth - 0.004 * (0.6 + 0.8 * high)) / edge + 0.5).sat()
    albedo = mix(albedo, mix(photo, vec('MULTIPLY', bark, tuple(0.7 * q for q in bark_tint)), rim), sawn)
    smoothness, occlusion = lerp(smoothness, 0.3, sawn), lerp(occlusion, 1.0, sawn)

    def tilt(n, picture, bump):
        up = vec('NORMALIZE', vec('SUBTRACT', grain, vec('SCALE', n, vec('DOT_PRODUCT', grain, n)))); side = vec('CROSS_PRODUCT', up, n)
        r, gg, bb = split(picture)
        return vec('NORMALIZE', vec('ADD', vec('SCALE', n, 2.0 * bb - 1.0), vec('ADD', vec('SCALE', side, (2.0 * r - 1.0) * -bump), vec('SCALE', up, (2.0 * gg - 1.0) * bump))))
    faceted = vec('NORMALIZE', mix(soft, face, 0.8))
    normal = vec('NORMALIZE', mix(tilt(faceted, wood_n, wood_bump), tilt(soft, bark_n, bark_bump), on_inner))
    normal = vec('NORMALIZE', mix(normal, face, sawn))

    if crack:
        (nx, nz, off, width), (sx, sz, reach, _), (lo, hi, _, _) = crack
        q, along, across = ((y - lo) / (hi - lo)).sat(), x * sx + z * sz, z * nx - x * nz
        opened = smooth(q, 0.35) * smooth(1.0 - q, 0.35) * along._('GREATER_THAN', reach)
        jag = 0.0035 * sin(y * 83.0 + across * 47.0) + 0.0016 * sin(y * 271.0 + across * 190.0) + 0.0008 * sin(y * 811.0 + across * 613.0)
        d = (x * nx + z * nz - off + jag)._('ABSOLUTE'); wide = width * opened * (0.65 + 0.35 * sin(y * 157.0 + across * 71.0) + 0.2 * sin(across * 230.0))
        there = opened._('GREATER_THAN', 1e-5)
        gap = ((wide - d) / 0.0004 + 0.5).sat() * there; lips = ((2.6 * wide - d) / (wide + 0.0004)).sat() * there
        albedo = mix(mix(albedo, fresh, lips * 0.4), (0.03, 0.016, 0.009), gap)
        occlusion, smoothness = occlusion * (1.0 - 0.9 * gap), smoothness * (1.0 - gap)

    p = new('ShaderNodeBsdfPrincipled')
    put(t, vec('SCALE', albedo, occlusion), p.inputs['Base Color']); put(t, 1.0 - smoothness, p.inputs['Roughness']); put(t, normal, p.inputs['Normal'])
    t.links.new(p.outputs[0], new('ShaderNodeOutputMaterial').inputs[0])
    return m
