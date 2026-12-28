#!/usr/bin/env python3
"""A polished edge and forged steel cheeks for the axe in your hands, painted onto Poly Haven's Wooden Axe (CC0). Its shape,
size and weight stay, and so does its handle.

    blender -b --factory-startup --python make_axe_textures.py -- <wooden_axe.fbx> <work dir>/axe_uv.npz
    python3 -I make_axe_textures.py <Assets/Models/PolyHaven/wooden_axe/textures> <work dir>/axe_uv.npz

The first line writes where every bit of the texture sits on the axe; the second (Pillow, numpy, scipy) writes
Assets/_Project/Art/Axe/{Axe_Albedo.jpg, Axe_Normal.jpg, Axe_Mask.png} (mask: R metallic, G occlusion, A smoothness).
"""
import os, sys
import numpy as np

KIT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", ".."))
SIZE, MASK_SIZE = 2048, 1024
HEAD_FROM = 0.4885                                        # m up the axe: the head starts here
EDGE = ((0.4924, 0.0833), (0.6028, 0.1050))               # the cutting edge: height, and how far forward
BEVEL, BLEND = 0.014, 0.0012                              # the ground band behind the edge, and how softly it ends (m)
BEVEL_COLOUR, BEVEL_GLOSS = (228, 230, 233), 0.95
CHEEK_COLOUR, CHEEK_GLOSS = (158, 160, 164), 0.80


def surface(fbx, out):
    import bpy
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=fbx)
    o = bpy.data.objects["wooden_axe"]
    me, w = o.data, o.matrix_world
    me.calc_loop_triangles()
    uv = me.uv_layers.active.data
    np.savez(out, at=np.array([[w @ me.vertices[i].co for i in t.vertices] for t in me.loop_triangles]),
             uv=np.array([[uv[k].uv for k in t.loops] for t in me.loop_triangles]))


def islands(uv):
    """A number for each triangle: the same for all that hang together in the texture."""
    root = {}

    def find(a):
        while root.setdefault(a, a) != a:
            root[a] = root[root[a]]
            a = root[a]
        return a
    keys = [[tuple(c) for c in np.round(t, 5)] for t in uv]
    for a, b, c in keys:
        root[find(a)] = root[find(b)] = find(c)
    names = {}
    return np.array([names.setdefault(find(k[0]), len(names)) for k in keys])


def paint(folder, npz):
    from PIL import Image
    from scipy.ndimage import distance_transform_edt
    data = np.load(npz)
    where, used, owner = np.zeros((SIZE, SIZE, 3)), np.zeros((SIZE, SIZE), bool), np.zeros((SIZE, SIZE), int)
    island = islands(data["uv"])
    for k, (p, u) in enumerate(zip(data["at"], data["uv"])):
        q = np.c_[u[:, 0] * SIZE, (1 - u[:, 1]) * SIZE]
        lo, hi = np.floor(q.min(0)).astype(int).clip(0, SIZE), np.ceil(q.max(0)).astype(int).clip(0, SIZE)
        edges = np.array([q[1] - q[0], q[2] - q[0]]).T
        if (hi <= lo).any() or abs(np.linalg.det(edges)) < 1e-9:
            continue
        y, x = np.mgrid[lo[1]:hi[1], lo[0]:hi[0]] + 0.5
        a, b = np.linalg.solve(edges, np.stack([x - q[0, 0], y - q[0, 1]]).reshape(2, -1)).reshape(2, *x.shape)
        m = (a >= -0.01) & (b >= -0.01) & (a + b <= 1.01)
        yy, xx = y[m].astype(int), x[m].astype(int)
        where[yy, xx] = p[0] + a[m][:, None] * (p[1] - p[0]) + b[m][:, None] * (p[2] - p[0])
        used[yy, xx] = True
        owner[yy, xx] = island[k]

    def load(name):
        return np.asarray(Image.open(os.path.join(folder, f"wooden_axe_{name}_2k.jpg")).convert("RGB").resize((SIZE, SIZE)), float)
    albedo, arm, normal = load("diff"), load("arm"), load("nor_gl")
    # steel or wood, piece of the texture by piece: what hangs below the head, or is browner than steel (the sooty top of the wood too), is handle
    steel = np.zeros_like(used)
    for i in np.unique(island):
        m = used & (owner == i)
        if m.any() and where[m][:, 2].min() > HEAD_FROM - 0.03 and albedo[m][:, 0].mean() - albedo[m][:, 2].mean() < 15:
            steel |= m
    t = ((where[..., 2] - EDGE[0][0]) / (EDGE[1][0] - EDGE[0][0])).clip(0, 1)
    behind = EDGE[0][1] + t * (EDGE[1][1] - EDGE[0][1]) + where[..., 1]  # Blender's +y is the axe's back
    ground = np.where(steel, ((BEVEL - behind) / BLEND + 0.5).clip(0, 1), 0.0)

    # outside the islands: the nearest texel again, so mipmaps don't bleed
    near = distance_transform_edt(~used, return_distances=False, return_indices=True)
    steel, ground = steel[tuple(near)].astype(float), ground[tuple(near)]
    grain = albedo.mean(-1)
    grain = (grain / max(1.0, grain[steel > 0].mean())).clip(0.55, 1.5) ** 0.45  # the forging marks, softened
    rough = arm[..., 1] / 255
    gloss = CHEEK_GLOSS - 0.35 * (rough - rough[steel > 0].mean()).clip(-0.15, 0.3)

    def mix(a, b, f): return a * (1 - f[..., None]) + b * f[..., None]
    albedo = mix(albedo, mix(np.array(CHEEK_COLOUR) * grain[..., None], np.full_like(albedo, BEVEL_COLOUR), ground), steel).clip(0, 255)
    flat = np.array([127.5, 127.5, 255.0])
    normal = mix(normal, mix(flat + (normal - flat) * 0.35, np.full_like(normal, flat), ground), steel)
    smooth = (1 - rough) * (1 - steel) + steel * (gloss * (1 - ground) + BEVEL_GLOSS * ground)
    metal = arm[..., 2] / 255 * (1 - steel) + steel
    mask = np.stack([metal * 255, arm[..., 0], np.zeros_like(metal), smooth * 255], -1).clip(0, 255)

    out = os.path.join(KIT, "Assets/_Project/Art/Axe")
    os.makedirs(out, exist_ok=True)
    Image.fromarray(albedo.round().astype(np.uint8)).save(os.path.join(out, "Axe_Albedo.jpg"), quality=92)
    Image.fromarray(normal.round().clip(0, 255).astype(np.uint8)).save(os.path.join(out, "Axe_Normal.jpg"), quality=93)
    Image.fromarray(mask.round().astype(np.uint8)).resize((MASK_SIZE, MASK_SIZE), Image.BOX).save(os.path.join(out, "Axe_Mask.png"), optimize=True)
    print(f"steel {steel.mean():.2f}, polished {ground.mean():.3f} of the texture")


if __name__ == "__main__":
    if "--" in sys.argv:
        surface(*sys.argv[sys.argv.index("--") + 1:][:2])
    else:
        paint(*sys.argv[1:3])
