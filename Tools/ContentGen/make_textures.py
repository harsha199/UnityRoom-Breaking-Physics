#!/usr/bin/env python3
"""
Generates the kit's textures, all drawn from maths (no photos, no third-party art, no fonts), so the output is
yours to use anywhere. Deterministic: the same files every run.

Particle textures (white shapes in the alpha channel; particles tint them):

    Assets/_Project/Art/FX/FX_SoftDot.png   soft round dot: sparks, sawdust, powder
    Assets/_Project/Art/FX/FX_Glint.png     four-point star: glass glints, the hit star
    Assets/_Project/Art/FX/FX_Smoke.png     noisy soft puff: dust and smoke
    Assets/_Project/Art/FX/FX_Chip.png      faceted irregular shard: ceramic chips, plastic bits, splinters
    Assets/_Project/Art/FX/FX_Trail.png     soft streaky band: weapon swing trails

Room textures (Assets/_Project/Art/Room). Surfaces tile seamlessly and are mapped by world position (Tools > Rage
Room > 2 builds the room from them), so one texture repeat is a real size:

    Room_Wall_Albedo/_Normal          Poly Haven black painted planks (1.6 m), a photo, CC0: see Art/Room/PHOTO_TEXTURES.txt
    Room_Concrete_Albedo/_Normal      Poly Haven worn concrete floor (3 m), a photo, CC0
    Room_Shelf_Albedo/_Normal         Poly Haven coated pine (0.74 m), a photo, CC0 (the rack's pegboard)
    Room_Rubber_Albedo/_Normal        4 x 4 m of black rubber gym mats (sixteen 1 m mats) with standing water
    Room_Steel_Albedo/_MetalGloss/_Normal   2 x 2 m of battered steel plate: welds, bolts, dents, scrapes, rust
    Room_Graffiti_Here/_Smash/_Break  spray-painted words with drips and overspray (white; the material colours them)
    Room_Target                       a spray-painted bullseye for the steel wall
    Room_Shaft, Room_Glow             soft light-shaft and neon-glow cards

Albedo maps carry smoothness in alpha (URP Lit: Smoothness Source = Albedo Alpha); the steel's MetalGloss map has
metallic in red and smoothness in alpha (URP Lit's Metallic Map). Normal maps are tangent space, Y up (OpenGL), as
Unity expects.

    pip install numpy pillow
    python Tools/ContentGen/make_textures.py

Safety-visor textures (Assets/_Project/Art/Visor): an alpha mask and a tangent-space normal map for each of five shapes,
which the visor's drops and shards are drawn with (spec §6.14). The normal map says which way the glass tilts, so the
RageRoom/VisorDrop shader can bend the view behind it:

    Visor_Drop_Mask/_Normal     a round droplet: a smooth dome (juice, water, seeds)
    Visor_Shard_Mask/_Normal    an irregular faceted shard: glass, ceramic chips, splinters
    Visor_Star_Mask/_Normal     a star-shaped scratch: radiating hairline cracks
    Visor_Smudge_Mask/_Normal   a soft noisy smear: dust, powder
    Visor_Spark_Mask/_Normal    a four-point flash (flat: it only glows)

Unity re-imports the files when it next gets focus. Tools > Rage Room > 1. Setup Project sets the particle
textures' import settings (Alpha Is Transparency, Clamp) and builds the effect materials and prefabs from them;
Tools > Rage Room > 2. Create Test Room Scene sets the room textures' import settings (normal maps as Normal Map,
the steel's MetalGloss as linear data, Repeat for surfaces, Alpha Is Transparency and Clamp for the paint and glow
cards) and builds the room's materials from them.
"""
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
FX = ROOT / "Assets" / "_Project" / "Art" / "FX"
VISOR = ROOT / "Assets" / "_Project" / "Art" / "Visor"


# ---- helpers -------------------------------------------------------------------------------------------

def grid(w, h):
    """Pixel-centre coordinates in -1..1 (y up)."""
    x = (np.arange(w) + 0.5) / w * 2.0 - 1.0
    y = 1.0 - (np.arange(h) + 0.5) / h * 2.0
    return np.meshgrid(x, y)


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def value_noise(w, h, cells, rng):
    """Smooth value noise with `cells` lattice cells across the image (bicubic-smoothed)."""
    lattice = rng.random((cells + 3, cells + 3))
    xs = np.linspace(0, cells, w, endpoint=False)
    ys = np.linspace(0, cells, h, endpoint=False)
    xi, yi = np.floor(xs).astype(int), np.floor(ys).astype(int)
    xf, yf = xs - xi, ys - yi
    sx, sy = xf * xf * (3 - 2 * xf), yf * yf * (3 - 2 * yf)
    a = lattice[np.ix_(yi, xi)]
    b = lattice[np.ix_(yi, xi + 1)]
    c = lattice[np.ix_(yi + 1, xi)]
    d = lattice[np.ix_(yi + 1, xi + 1)]
    top = a + (b - a) * sx[None, :]
    bottom = c + (d - c) * sx[None, :]
    return top + (bottom - top) * sy[:, None]


def fbm(w, h, base_cells, octaves, rng, gain=0.5):
    total, amp, norm = np.zeros((h, w)), 1.0, 0.0
    for o in range(octaves):
        total += amp * value_noise(w, h, base_cells * 2 ** o, rng)
        norm += amp
        amp *= gain
    return total / norm


def save(name, rgb, alpha):
    """rgb: HxWx3 or HxW (grey) in 0..1, alpha HxW in 0..1. Writes an 8-bit RGBA PNG."""
    if rgb.ndim == 2:
        rgb = np.repeat(rgb[:, :, None], 3, axis=2)
    alpha = np.clip(alpha, 0.0, 1.0)
    # The outermost pixels are fully transparent so clamped sampling never smears an edge across the quad.
    alpha[0, :] = alpha[-1, :] = 0.0
    alpha[:, 0] = alpha[:, -1] = 0.0
    rgba = np.concatenate([np.clip(rgb, 0, 1), alpha[:, :, None]], axis=2)
    FX.mkdir(parents=True, exist_ok=True)
    path = FX / f"{name}.png"
    Image.fromarray((rgba * 255.0 + 0.5).astype(np.uint8), "RGBA").save(path, optimize=True)
    print(f"  {path.relative_to(ROOT)}  {rgba.shape[1]}x{rgba.shape[0]}")


def downsample(img, factor):
    h, w = img.shape[:2]
    return img.reshape(h // factor, factor, w // factor, factor, *img.shape[2:]).mean(axis=(1, 3))


# ---- textures ------------------------------------------------------------------------------------------

def soft_dot():
    x, y = grid(64, 64)
    r = np.sqrt(x * x + y * y)
    core = np.exp(-(r / 0.28) ** 2)            # hot centre
    halo = np.clip(1.0 - r, 0.0, 1.0) ** 2.2   # soft skirt that reaches zero at the edge
    save("FX_SoftDot", np.ones_like(r), np.clip(0.65 * core + 0.6 * halo, 0, 1))


def glint():
    n = 128
    x, y = grid(n, n)
    r = np.sqrt(x * x + y * y)
    core = np.exp(-(r / 0.12) ** 2) + 0.35 * np.exp(-(r / 0.3) ** 2)

    def spike(u, v, width, length):
        # thin along v, tapering to nothing along u
        return np.exp(-np.abs(v) / width) * np.clip(1.0 - np.abs(u) / length, 0, 1) ** 2.5

    d = np.sqrt(0.5)
    spikes = spike(x, y, 0.018, 0.98) + spike(y, x, 0.018, 0.98)
    diag = spike((x + y) * d, (x - y) * d, 0.012, 0.55) + spike((x - y) * d, (x + y) * d, 0.012, 0.55)
    alpha = core + 0.9 * spikes + 0.45 * diag
    alpha *= smoothstep(1.0, 0.85, r)          # nothing in the corners
    save("FX_Glint", np.ones_like(r), np.clip(alpha, 0, 1))


def smoke(rng):
    n = 128
    x, y = grid(n, n)
    r = np.sqrt(x * x + y * y)
    noise = fbm(n, n, 3, 4, rng)
    # Warp the radius with the noise so the puff has a lumpy, billowing outline.
    edge = 0.62 + 0.3 * (noise - 0.5)
    body = smoothstep(edge + 0.25, edge - 0.25, r)
    detail = 0.55 + 0.45 * fbm(n, n, 6, 3, rng)
    alpha = body * detail
    alpha *= smoothstep(1.0, 0.8, r)
    alpha = np.clip(alpha * 1.15, 0, 1) ** 1.2
    shade = 0.82 + 0.18 * fbm(n, n, 4, 3, rng)  # slightly lighter and darker patches
    save("FX_Smoke", shade, alpha)


def chip(rng):
    """An irregular shard with three facets, drawn at 4x and averaged down for clean edges."""
    big, out = 256, 64
    x, y = grid(big, big)
    # An irregular convex polygon: angles sorted, radii jittered.
    count = 7
    angles = np.sort(rng.uniform(0, 2 * np.pi, count))
    angles += np.linspace(0, 0.3, count)       # avoid near-duplicates
    radii = rng.uniform(0.55, 0.88, count)
    px, py = radii * np.cos(angles), radii * np.sin(angles)
    inside = np.ones_like(x, dtype=bool)
    for i in range(count):
        x0, y0, x1, y1 = px[i], py[i], px[(i + 1) % count], py[(i + 1) % count]
        inside &= (x1 - x0) * (y - y0) - (y1 - y0) * (x - x0) >= 0
    # Facets: split by two lines through an off-centre point, each part with its own brightness.
    cx, cy = 0.12, -0.08
    a1 = np.arctan2(y - cy, x - cx)
    facet = np.where(a1 < -0.9, 0.62, np.where(a1 < 1.4, 1.0, 0.8))
    # A bright rim on the lit side (top-left) and a darker one opposite.
    dist_edge = np.full_like(x, 9.0)
    for i in range(count):
        x0, y0, x1, y1 = px[i], py[i], px[(i + 1) % count], py[(i + 1) % count]
        ex, ey = x1 - x0, y1 - y0
        length = np.hypot(ex, ey)
        d = ((x - x0) * ey - (y - y0) * ex) / length
        dist_edge = np.minimum(dist_edge, np.abs(d))
    rim = np.exp(-dist_edge / 0.05)
    light = np.clip((-x + y) * 0.7, -1, 1)
    shade = np.clip(facet + rim * 0.35 * light, 0.35, 1.0)
    shade = downsample(shade * inside, big // out)
    coverage = downsample(inside.astype(float), big // out)
    shade = np.where(coverage > 0, shade / np.maximum(coverage, 1e-6), 1.0)  # un-premultiply
    save("FX_Chip", shade, coverage)


def trail(rng):
    w, h = 256, 64
    v = (np.arange(h) + 0.5) / h
    across = np.sin(np.pi * v) ** 1.5                    # soft edges, bright middle
    streak_noise = fbm(w, h, 2, 3, rng)                  # slow drift along the length
    fine = np.repeat(rng.random((h, 1)), w, axis=1)      # thin streaks along the swing
    fine = 0.75 + 0.25 * (np.roll(fine, 1, axis=0) + fine + np.roll(fine, -1, axis=0)) / 3.0
    alpha = across[:, None] * fine * (0.8 + 0.2 * streak_noise)
    save("FX_Trail", np.ones((h, w)), np.clip(alpha, 0, 1))


# ---- safety visor -------------------------------------------------------------------------------------

def save_visor(name, mask, normal):
    """mask: HxW 0..1 (the alpha, white colour). normal: HxWx3 unit vectors (tangent space, Y up)."""
    mask = np.clip(mask, 0.0, 1.0)
    mask[0, :] = mask[-1, :] = 0.0
    mask[:, 0] = mask[:, -1] = 0.0
    VISOR.mkdir(parents=True, exist_ok=True)
    white = np.ones(mask.shape + (3,))
    Image.fromarray((np.concatenate([white, mask[:, :, None]], axis=2) * 255.0 + 0.5).astype(np.uint8), "RGBA").save(
        VISOR / f"{name}_Mask.png", optimize=True)
    enc = encode_normal(normal)
    Image.fromarray((np.clip(enc, 0, 1) * 255.0 + 0.5).astype(np.uint8), "RGB").save(VISOR / f"{name}_Normal.png", optimize=True)
    print(f"  Assets/_Project/Art/Visor/{name}_Mask.png, _Normal.png  {mask.shape[1]}x{mask.shape[0]}")


VISOR_SIZE = 128


def visor_drop():
    n = VISOR_SIZE
    x, y = grid(n, n)
    # a droplet a little taller than wide, fuller at the bottom where it has run
    ry = np.where(y < 0, 0.95, 0.85)
    r = np.sqrt((x / 0.82) ** 2 + (y / ry) ** 2)
    mask = smoothstep(1.0, 0.9, r)
    height = 0.5 * np.sqrt(np.clip(1.0 - r * r, 0.0, 1.0))
    save_visor("Visor_Drop", mask, normal_map(height, 2.0 / n, 1.0))


def visor_shard(rng):
    n, big = VISOR_SIZE, VISOR_SIZE * 4
    x, y = grid(big, big)
    count = 6
    angles = np.sort(rng.uniform(0, 2 * np.pi, count)) + np.linspace(0, 0.35, count)
    radii = rng.uniform(0.55, 0.88, count)
    px, py = radii * np.cos(angles), radii * np.sin(angles)
    inside = np.ones_like(x, dtype=bool)
    for i in range(count):
        x0, y0, x1, y1 = px[i], py[i], px[(i + 1) % count], py[(i + 1) % count]
        inside &= (x1 - x0) * (y - y0) - (y1 - y0) * (x - x0) >= 0
    # three flat facets, each tilted its own way: the normal map is piecewise constant
    cx, cy = 0.1, -0.05
    a = np.arctan2(y - cy, x - cx)
    tilt = np.zeros(x.shape + (2,))
    for lo, hi, tx, ty in [(-np.pi, -0.9, 0.55, -0.25), (-0.9, 1.4, -0.15, 0.45), (1.4, np.pi + 1e-6, -0.5, -0.3)]:
        sel = (a >= lo) & (a < hi)
        tilt[sel, 0], tilt[sel, 1] = tx, ty
    normal = np.dstack([tilt[:, :, 0], tilt[:, :, 1], np.ones_like(x)])
    normal /= np.linalg.norm(normal, axis=2, keepdims=True)
    factor = big // n
    cover = downsample(inside.astype(float), factor)
    out = np.stack([downsample(normal[:, :, k] * inside, factor) for k in range(3)], axis=2)
    out = np.where(cover[:, :, None] > 0, out / np.maximum(cover[:, :, None], 1e-6), np.array([0.0, 0.0, 1.0]))
    out /= np.maximum(np.linalg.norm(out, axis=2, keepdims=True), 1e-6)
    save_visor("Visor_Shard", cover, out)


def visor_star(rng):
    n = VISOR_SIZE
    x, y = grid(n, n)
    dist = np.full(x.shape, 9.0)
    along = np.zeros(x.shape)
    count = 7
    for k in range(count):
        a = 2 * np.pi * k / count + rng.uniform(-0.25, 0.25)
        length = rng.uniform(0.55, 0.95)
        d, t = segment_distance(x, y, 0.0, 0.0, np.cos(a) * length, np.sin(a) * length)
        better = d < dist
        dist = np.where(better, d, dist)
        along = np.where(better, t, along)
    mask = np.exp(-dist / 0.022) * (1.0 - 0.6 * along)   # a hairline that thins towards its tip
    mask = np.maximum(mask, np.exp(-(np.hypot(x, y) / 0.07) ** 2))   # where the blow landed
    height = -0.03 * mask                                  # a groove
    save_visor("Visor_Star", mask, normal_map(height, 2.0 / n, 1.0))


def visor_smudge(rng):
    n = VISOR_SIZE
    x, y = grid(n, n)
    r = np.hypot(x, y)
    noise = fbm(n, n, 3, 4, rng)
    mask = smoothstep(0.35, 0.7, noise) * smoothstep(1.0, 0.35, r) * 0.9
    save_visor("Visor_Smudge", mask, normal_map(noise * 0.03, 2.0 / n, 0.6))


def visor_spark():
    n = VISOR_SIZE
    x, y = grid(n, n)
    r = np.hypot(x, y)
    core = np.exp(-(r / 0.13) ** 2) + 0.3 * np.exp(-(r / 0.3) ** 2)
    spikes = np.exp(-np.abs(y) / 0.02) * np.clip(1.0 - np.abs(x) / 0.95, 0, 1) ** 2.5
    spikes += np.exp(-np.abs(x) / 0.02) * np.clip(1.0 - np.abs(y) / 0.95, 0, 1) ** 2.5
    mask = (core + 0.9 * spikes) * smoothstep(1.0, 0.85, r)
    flat = np.dstack([np.zeros_like(x), np.zeros_like(x), np.ones_like(x)])
    save_visor("Visor_Spark", mask, flat)


# ---- room textures ------------------------------------------------------------------------------------

ROOM = ROOT / "Assets" / "_Project" / "Art" / "Room"


def to_srgb(linear):
    """Linear 0..1 to sRGB 0..1 (colour maps are stored sRGB; data maps stay linear)."""
    c = np.clip(linear, 0.0, 1.0)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(c, 1.0 / 2.4) - 0.055)


def save_room(name, channels):
    """channels: HxWx3 or HxWx4 in 0..1. Room textures tile, so nothing is cleared at the edges."""
    ROOM.mkdir(parents=True, exist_ok=True)
    mode = "RGBA" if channels.shape[2] == 4 else "RGB"
    path = ROOM / f"{name}.png"
    Image.fromarray((np.clip(channels, 0, 1) * 255.0 + 0.5).astype(np.uint8), mode).save(path, optimize=True)
    print(f"  {path.relative_to(ROOT)}  {channels.shape[1]}x{channels.shape[0]}")


def tile_noise(w, h, cx, cy, rng):
    """Smooth value noise that repeats exactly across the image: cx x cy lattice cells, wrapped at the edges."""
    lattice = rng.random((cy, cx))
    xs = np.arange(w) * (cx / w)
    ys = np.arange(h) * (cy / h)
    xi, yi = np.floor(xs).astype(int), np.floor(ys).astype(int)
    xf, yf = xs - xi, ys - yi
    sx, sy = xf * xf * (3 - 2 * xf), yf * yf * (3 - 2 * yf)
    x0, x1, y0, y1 = xi % cx, (xi + 1) % cx, yi % cy, (yi + 1) % cy
    a, b = lattice[np.ix_(y0, x0)], lattice[np.ix_(y0, x1)]
    c, d = lattice[np.ix_(y1, x0)], lattice[np.ix_(y1, x1)]
    top = a + (b - a) * sx[None, :]
    bottom = c + (d - c) * sx[None, :]
    return top + (bottom - top) * sy[:, None]


def tile_fbm(w, h, cx, cy, octaves, rng, gain=0.5):
    total, amp, norm = np.zeros((h, w)), 1.0, 0.0
    for o in range(octaves):
        total += amp * tile_noise(w, h, min(cx * 2 ** o, w), min(cy * 2 ** o, h), rng)
        norm += amp
        amp *= gain
    return total / norm


def blur(a, passes=1):
    """A small wrap-around blur (3x3 box, repeated)."""
    for _ in range(passes):
        a = (a + np.roll(a, 1, 0) + np.roll(a, -1, 0)) / 3.0
        a = (a + np.roll(a, 1, 1) + np.roll(a, -1, 1)) / 3.0
    return a


def window(shape, cx, cy, r):
    """Index of a (2r)-wide square around (cx, cy) in pixels, wrapping at the edges, plus pixel offsets from the centre."""
    h, w = shape
    xs = np.arange(int(np.floor(cx - r)), int(np.ceil(cx + r)) + 1)
    ys = np.arange(int(np.floor(cy - r)), int(np.ceil(cy + r)) + 1)
    dx, dy = np.meshgrid(xs + 0.5 - cx, ys + 0.5 - cy)
    return np.ix_(ys % h, xs % w), dx, dy


def segment_distance(px, py, ax, ay, bx, by):
    """Distance from points (px, py) to the segment a-b, and where along it (0..1) the closest point is."""
    vx, vy = bx - ax, by - ay
    t = np.clip(((px - ax) * vx + (py - ay) * vy) / (vx * vx + vy * vy + 1e-12), 0.0, 1.0)
    return np.hypot(px - ax - t * vx, py - ay - t * vy), t


def normal_map(height, pixel, strength=1.0):
    """Tangent-space normal map (Y up) from a height field in metres; pixel = size of one pixel in metres."""
    dx = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) / (2.0 * pixel)
    dy = (np.roll(height, 1, 0) - np.roll(height, -1, 0)) / (2.0 * pixel)   # rows run downwards, v runs up
    n = np.stack([-dx * strength, -dy * strength, np.ones_like(dx)], axis=2)
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    return n


def encode_normal(n):
    return n * 0.5 + 0.5


def mix(a, b, t):
    """Lerp that broadcasts a mask over colour channels."""
    if np.ndim(t) == 2 and (np.ndim(a) == 3 or np.ndim(b) == 3):
        t = t[:, :, None]
    return a + (b - a) * t


def rubber(rng):
    """4 x 4 m of black recycled-rubber gym mats (sixteen 1 m mats, each a slightly different black) with grey
    flecks, gaps between mats and standing water. The albedo/smoothness map is 2048 px (2 mm a pixel) so puddle
    edges stay crisp in reflections; bumps are fine at half that."""
    n, size = 2048, 4.0
    px = size / n
    xx, yy = np.meshgrid((np.arange(n) + 0.5) * px, (np.arange(n) + 0.5) * px)
    mx, my = np.mod(xx, 1.0), np.mod(yy, 1.0)
    to_seam = np.minimum(np.minimum(mx, 1 - mx), np.minimum(my, 1 - my))
    mat = (np.floor(xx) + 4 * np.floor(yy)).astype(int)
    tone = rng.uniform(0.9, 1.1, 16)[mat]

    granules = blur(rng.random((n, n)), 1)
    granules = (granules - granules.mean()) / granules.std()
    flecks = rng.random((n, n))
    grey = flecks < 0.02
    blue = (flecks >= 0.02) & (flecks < 0.028)
    broad = tile_fbm(n, n, 8, 8, 4, rng)

    albedo = 0.021 * tone * (0.92 + 0.16 * broad) * (1.0 + 0.12 * granules)
    albedo = np.repeat(albedo[:, :, None], 3, axis=2)
    albedo[grey] = np.array([0.09, 0.09, 0.09]) * rng.uniform(0.7, 1.2, (grey.sum(), 1))
    albedo[blue] = np.array([0.04, 0.06, 0.1])

    seam = smoothstep(0.0045, 0.0012, to_seam)
    albedo = mix(albedo, albedo * 0.4, seam)

    # Standing water (it runs across the gaps between mats, as water does), a damp sheen around it, and a few
    # drier, dustier patches.
    water = tile_fbm(n, n, 10, 10, 5, rng)
    level = np.quantile(water, 0.75)                  # about a quarter of the floor is standing water
    puddle = smoothstep(level - 0.008, level + 0.012, water)
    damp = smoothstep(level - 0.12, level - 0.005, water)
    dust = smoothstep(0.62, 0.76, tile_fbm(n, n, 6, 6, 4, rng)) * (1 - damp)

    smooth = 0.42 + 0.06 * broad
    smooth = mix(smooth, 0.3, dust)
    smooth = mix(smooth, 0.18, seam)
    smooth = mix(smooth, 0.66, damp)
    smooth = mix(smooth, 0.965, puddle)
    albedo = albedo * (1 + 0.35 * dust)[:, :, None] * (1 - 0.35 * damp)[:, :, None]

    height = 0.0003 * granules / 3.0 - 0.003 * seam
    half = lambda a: downsample(a, 2)
    normals = normal_map(half(height), px * 2, 1.0)
    flat = np.zeros_like(normals)
    flat[:, :, 2] = 1.0
    normals = mix(normals, flat, half(puddle))        # standing water is flat
    normals /= np.linalg.norm(normals, axis=2, keepdims=True)

    save_room("Room_Rubber_Albedo", np.dstack([to_srgb(albedo), smooth]))
    save_room("Room_Rubber_Normal", encode_normal(normals))


def steel(rng):
    """2 x 2 m of the steel throwing wall: two 2 x 1 m hot-rolled plates welded together and bolted on, dented and
    scraped bright by everything thrown at it, with rust running down from the bolts."""
    n, size = 1024, 2.0
    px = size / n
    xx, yy = np.meshgrid((np.arange(n) + 0.5) * px, (np.arange(n) + 0.5) * px)
    mottle = tile_fbm(n, n, 4, 4, 5, rng)
    scale = tile_fbm(n, n, 14, 14, 4, rng)
    fine = tile_fbm(n, n, 96, 96, 2, rng)
    flake = smoothstep(0.47, 0.68, scale) * 0.6       # patches of blue-black mill scale still on the plate

    grey = 0.15 + 0.11 * mottle + 0.03 * fine
    albedo = grey[:, :, None] * np.array([0.95, 0.97, 1.0])
    albedo = mix(albedo, np.array([0.065, 0.07, 0.085]), flake * 0.85)
    metal = 0.95 - 0.25 * flake
    smooth = 0.42 + 0.12 * mottle + 0.1 * flake + 0.04 * fine
    height = 0.00008 * (fine - 0.5) + 0.00004 * flake
    bright = np.array([0.56, 0.56, 0.58])

    # Dents from thrown objects, each scraped bright along the direction it was hit.
    for _ in range(24):
        cx, cy, radius = rng.uniform(0, n), rng.uniform(0, n), rng.uniform(12, 46)
        depth = radius * px * rng.uniform(0.05, 0.12)
        idx, dx, dy = window((n, n), cx, cy, radius * 1.5)
        r = np.hypot(dx, dy) / radius
        bowl = np.clip(1 - r * r, 0, 1) ** 2
        rim = np.exp(-((r - 1.05) / 0.12) ** 2) * 0.15
        height[idx] += depth * (rim - bowl)
        angle = rng.uniform(0, np.pi)
        u = (dx * np.cos(angle) + dy * np.sin(angle)) / radius
        v = (-dx * np.sin(angle) + dy * np.cos(angle)) / radius
        streak = 0.5 + 0.5 * np.sin(v * rng.uniform(25, 45) + 6 * fine[idx])
        polish = np.exp(-(u / 0.7) ** 2 - (v / 0.28) ** 2) * streak * rng.uniform(0.3, 0.75)
        albedo[idx] = mix(albedo[idx], bright, polish)
        smooth[idx] = mix(smooth[idx], 0.7, polish)
        metal[idx] = mix(metal[idx], 1.0, polish)

    # Scrapes and scratches: bright bare metal.
    for _ in range(220):
        ax, ay = rng.uniform(0, n), rng.uniform(0, n)
        angle, length = rng.uniform(0, 2 * np.pi), rng.exponential(30) + 4
        bx, by = ax + np.cos(angle) * length, ay + np.sin(angle) * length
        mx, my = (ax + bx) / 2, (ay + by) / 2
        idx, dx, dy = window((n, n), mx, my, length / 2 + 3)
        d, t = segment_distance(dx, dy, ax - mx, ay - my, bx - mx, by - my)
        line = np.exp(-(d / rng.uniform(0.4, 1.0)) ** 2) * np.sin(np.pi * t) ** 0.4 * rng.uniform(0.25, 0.85)
        albedo[idx] = mix(albedo[idx], bright * 1.1, line)
        smooth[idx] = mix(smooth[idx], 0.78, line)
        metal[idx] = mix(metal[idx], 1.0, line)
        height[idx] -= 0.00006 * line

    # Plate seams (left edge and the top and middle rows) with a rippled weld bead and heat tint.
    vertical = np.minimum(xx, size - xx)
    horizontal = np.minimum(np.minimum(yy, size - yy), np.abs(yy - 1.0))
    for dist, along in ((vertical, yy), (horizontal, xx)):
        bead = np.clip(1 - (dist / 0.0055) ** 2, 0, 1)
        ripple = 0.75 + 0.25 * np.sin(along / 0.004 * 2 * np.pi + 3 * fine)
        tint = np.exp(-(dist / 0.022) ** 2) * (1 - bead)
        height += 0.0024 * np.sqrt(bead) * ripple
        albedo = mix(albedo, np.array([0.17, 0.15, 0.2]), tint * 0.7)
        albedo = mix(albedo, np.array([0.3, 0.3, 0.31]), bead)
        smooth = mix(smooth, 0.32, np.maximum(bead, tint * 0.5))

    # Bolts along the seams; rust streaks run down from some of them and from the welds.
    rust = np.zeros((n, n))
    streaks = tile_fbm(n, n, 64, 4, 3, rng)
    bolt_rows = [0.07, 0.93, 1.07, 1.93]
    bolts = [(x, y) for x in (0.06, 1.0, 1.94) for y in bolt_rows]
    for bx_m, by_m in bolts:
        cx, cy = bx_m / px, by_m / px
        idx, dx, dy = window((n, n), cx, cy, 9)
        r = np.hypot(dx, dy) * px
        head = np.sqrt(np.clip(1 - (r / 0.013) ** 2, 0, 1))
        height[idx] += 0.006 * head
        albedo[idx] = mix(albedo[idx], np.array([0.26, 0.26, 0.27]), smoothstep(0.0135, 0.0125, r))
        smooth[idx] = mix(smooth[idx], 0.5, smoothstep(0.0135, 0.0125, r))
        if rng.random() < 0.7:
            length = rng.uniform(0.12, 0.45) / px
            width = rng.uniform(5, 11)
            idx, dx, dy = window((n, n), cx, cy + length / 2, length / 2 + width * 2)
            below = np.clip(dy + length / 2, 0, None) / length
            run = np.exp(-(dx / width) ** 2) * np.clip(1 - below, 0, 1) ** 1.5 * (dy > -length / 2 + 6)
            rust[idx] = np.maximum(rust[idx], run * (0.55 + 0.45 * streaks[idx]))
    # Rust also bleeds down from the horizontal welds (the top edge and the middle of the texture) in streaks.
    bleed = tile_fbm(n, n, 80, 3, 3, rng)
    reach = 0.03 + 0.16 * bleed
    for seam_y in (0.0, 1.0):
        below = yy - seam_y
        rust = np.maximum(rust, np.where(below > 0, np.exp(-below / reach), 0) * smoothstep(0.42, 0.7, bleed))
    rust = np.maximum(rust, smoothstep(0.74, 0.86, tile_fbm(n, n, 7, 7, 4, rng)) * 0.5)  # a few faint rust blooms
    rust = np.clip(rust * 1.2, 0, 1) * (0.6 + 0.4 * fine)
    albedo = mix(albedo, np.array([0.16, 0.065, 0.028]) * (0.8 + 0.4 * mottle)[:, :, None], rust)
    metal = mix(metal, 0.15, rust)
    smooth = mix(smooth, 0.16, rust)
    height += 0.00015 * rust * fine

    save_room("Room_Steel_Albedo", np.dstack([to_srgb(albedo), np.ones((n, n))]))
    metal_gloss = np.dstack([metal, np.zeros((n, n)), np.zeros((n, n)), smooth])
    save_room("Room_Steel_MetalGloss", metal_gloss)
    save_room("Room_Steel_Normal", encode_normal(normal_map(height, px, 1.0)))


# Spray-paint letters drawn as strokes in a 1 x 1.4 box (x right, y up). "l" = straight polyline, "c" = smooth curve
# through the points.
GLYPHS = {
    "A": [("l", [(0.0, 0.0), (0.5, 1.4), (1.0, 0.0)]), ("l", [(0.22, 0.5), (0.8, 0.53)])],
    "B": [("l", [(0.1, 0.0), (0.08, 1.38)]),
          ("c", [(0.08, 1.38), (0.58, 1.38), (0.84, 1.2), (0.8, 0.9), (0.56, 0.74), (0.1, 0.72)]),
          ("c", [(0.56, 0.74), (0.88, 0.56), (0.92, 0.22), (0.66, 0.02), (0.1, 0.0)])],
    "E": [("l", [(0.92, 1.38), (0.1, 1.38), (0.08, 0.0), (0.94, 0.0)]), ("l", [(0.08, 0.72), (0.74, 0.72)])],
    "G": [("c", [(0.9, 1.16), (0.62, 1.38), (0.26, 1.3), (0.06, 0.92), (0.07, 0.42), (0.32, 0.04), (0.72, 0.04),
                 (0.93, 0.3), (0.94, 0.6), (0.58, 0.62)])],
    "H": [("l", [(0.1, 0.0), (0.08, 1.38)]), ("l", [(0.92, 0.0), (0.9, 1.38)]), ("l", [(0.08, 0.7), (0.92, 0.73)])],
    "K": [("l", [(0.1, 0.0), (0.08, 1.38)]), ("l", [(0.92, 1.38), (0.12, 0.58)]), ("l", [(0.36, 0.8), (0.96, 0.0)])],
    "M": [("l", [(0.04, 0.0), (0.1, 1.38), (0.5, 0.55), (0.9, 1.38), (0.96, 0.0)])],
    "R": [("l", [(0.1, 0.0), (0.08, 1.38)]),
          ("c", [(0.08, 1.38), (0.6, 1.38), (0.86, 1.18), (0.8, 0.88), (0.52, 0.74), (0.1, 0.72)]),
          ("l", [(0.42, 0.73), (0.95, 0.0)])],
    "S": [("c", [(0.88, 1.18), (0.62, 1.38), (0.28, 1.33), (0.08, 1.08), (0.22, 0.82), (0.55, 0.68), (0.86, 0.5),
                 (0.95, 0.25), (0.72, 0.03), (0.35, 0.0), (0.06, 0.16)])],
}


def catmull_rom(points, steps=10):
    p = [points[0]] + list(points) + [points[-1]]
    out = []
    for i in range(1, len(p) - 2):
        p0, p1, p2, p3 = (np.array(q, float) for q in p[i - 1:i + 3])
        for s in range(steps):
            t = s / steps
            out.append(0.5 * (2 * p1 + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t
                              + (-p0 + 3 * p1 - 3 * p2 + p3) * t * t * t))
    out.append(np.array(points[-1], float))
    return out


def spray_word(word, rng, w=1024, h=512):
    """A word sprayed on a wall: hand-wobbled strokes with a darker outline, overspray mist and paint drips.
    RGB is white where the paint is (darker in the outline) so the material's colour shows through."""
    advance, slant = 1.2, 0.22
    total = advance * (len(word) - 1) + 1.0 + slant * 1.4
    scale = min((w * 0.88) / total, (h * 0.62) / 1.4)
    left = (w - total * scale) / 2
    base = h * 0.78                                   # leaves room below for drips
    segments, drip_starts = [], []
    for i, letter in enumerate(word):
        bottoms = []
        angle = rng.normal(0, 0.05)
        lift = rng.normal(0, 0.04)
        ca, sa = np.cos(angle), np.sin(angle)
        for kind, pts in GLYPHS[letter]:
            path = catmull_rom(pts) if kind == "c" else [np.array(q, float) for q in pts]
            mapped = []
            for x, y in path:
                x, y = x - 0.5, y - 0.7
                x, y = x * ca - y * sa, x * sa + y * ca
                x, y = x + 0.5 + i * advance + slant * (y + 0.7), y + 0.7 + lift
                mapped.append((left + x * scale, base - y * scale))
            segments += list(zip(mapped[:-1], mapped[1:]))
            bottoms += [q for q in mapped if q[1] > base - 0.25 * scale]
        if bottoms:
            for k in rng.choice(len(bottoms), size=min(len(bottoms), int(rng.integers(1, 3))), replace=False):
                drip_starts.append(bottoms[k])

    width = 0.12 * scale
    outline = width + 0.045 * scale
    spray = 0.11 * scale
    dist = np.full((h, w), 1e9)
    ys, xs = np.mgrid[0:h, 0:w] + 0.5
    wobble = tile_fbm(w, h, 12, 6, 3, rng)
    for (ax, ay), (bx, by) in segments:
        pad = outline + spray * 4
        x0, x1 = int(max(min(ax, bx) - pad, 0)), int(min(max(ax, bx) + pad, w))
        y0, y1 = int(max(min(ay, by) - pad, 0)), int(min(max(ay, by) + pad, h))
        if x1 <= x0 or y1 <= y0:
            continue
        d, _ = segment_distance(xs[y0:y1, x0:x1], ys[y0:y1, x0:x1], ax, ay, bx, by)
        dist[y0:y1, x0:x1] = np.minimum(dist[y0:y1, x0:x1], d)
    dist = dist - (wobble - 0.5) * 0.04 * scale        # hand-held: the stroke edge wanders

    # Paint drips: run straight down from the bottoms of the letters, thinning, with a bead at the end.
    drips = np.full((h, w), 1e9)
    for sx, sy in drip_starts:
        length = min(rng.uniform(0.1, 0.5) * scale, h - sy - width * 2)
        if length <= width:
            continue
        x0, x1 = int(max(sx - width * 2, 0)), int(min(sx + width * 2, w))
        y0, y1 = int(max(sy, 0)), int(min(sy + length + width * 2, h))
        d, t = segment_distance(xs[y0:y1, x0:x1], ys[y0:y1, x0:x1], sx, sy, sx, sy + length)
        thin = d / (0.45 - 0.15 * t)
        bead = np.hypot(xs[y0:y1, x0:x1] - sx, ys[y0:y1, x0:x1] - (sy + length)) / 0.5
        drips[y0:y1, x0:x1] = np.minimum(drips[y0:y1, x0:x1], np.minimum(thin, bead))
    drips = drips / width                              # < 1 inside a drip

    aa = 1.2
    fill = smoothstep(width + aa, width - aa, dist)
    ring = smoothstep(outline + aa, outline - aa, dist)
    drip = smoothstep(1.0 + aa / width, 1.0 - aa / width, drips)
    beyond = np.clip(dist - outline, 0, None)
    mist = np.exp(-beyond / spray)
    speckle = (rng.random((h, w)) < 0.55 * mist) * 0.5 + 0.14 * np.exp(-beyond / (spray * 0.5))
    coverage = 0.86 + 0.14 * tile_fbm(w, h, 48, 24, 2, rng)
    alpha = np.maximum(np.maximum(ring, drip), np.clip(speckle, 0, 1)) * coverage
    shade = np.where(ring - fill > 0.5, 0.28, 1.0)
    shade = np.maximum(shade, drip)
    return shade, alpha


def graffiti(rng):
    for word, name in (("HERE", "Here"), ("SMASH", "Smash"), ("BREAK", "Break")):
        shade, alpha = spray_word(word, rng)
        alpha[0, :] = alpha[-1, :] = 0
        alpha[:, 0] = alpha[:, -1] = 0
        save_room(f"Room_Graffiti_{name}", np.dstack([shade, shade, shade, alpha]))


def caustics(rng):
    """Light focused by a rippling surface onto the pool floor: a soft web of bright lines (Worley F2 - F1), drawn for
    the 3 x 2 m basin at 1 px = 4 mm, so its cells come out 12 cm across like real caustics under 18 cm of water."""
    w, h, cx, cy = 768, 512, 24, 16
    pts = rng.random((cy, cx, 2))
    y, x = np.mgrid[0:h, 0:w].astype(float)
    x = x / w * cx; y = y / h * cy
    # Bend the cells so the lines wave like real focused light.
    x = x + 0.5 * (tile_noise(w, h, 12, 8, rng) - 0.5) + 0.25 * (tile_noise(w, h, 30, 20, rng) - 0.5)
    y = y + 0.5 * (tile_noise(w, h, 12, 8, rng) - 0.5) + 0.25 * (tile_noise(w, h, 30, 20, rng) - 0.5)
    f1 = np.full((h, w), 9.0); f2 = np.full((h, w), 9.0)
    for j in range(cy):
        for i in range(cx):
            for oy in (-cy, 0, cy):
                for ox in (-cx, 0, cx):
                    d = np.hypot(x - (i + pts[j, i, 0] + ox), y - (j + pts[j, i, 1] + oy))
                    f2 = np.where(d < f1, f1, np.minimum(f2, d)); f1 = np.minimum(f1, d)
    width = 0.08 + 0.10 * tile_noise(w, h, 10, 7, rng)
    edge = np.clip(1.0 - (f2 - f1) / width, 0, 1) ** 1.8
    edge *= 0.35 + 0.4 * tile_noise(w, h, 8, 6, rng)   # uneven, never a crisp net
    save_room("Room43_Caustics", np.dstack([np.ones((h, w))] * 3 + [edge]))


def crack_spider(rng):
    """Room_Crack_Spider: the mark a hard hit leaves in glass, white on clear (the material tints it). Jagged radial
    cracks run out from a crushed spot where the blow landed, some fork, and short chords join neighbours in two
    rough rings, the way float glass fails around an impact. Hairlines thin and fade towards their tips."""
    n = 512
    x, y = grid(n, n)
    dist = np.full(x.shape, 9.0)
    fade = np.zeros(x.shape)

    def line(ax, ay, bx, by, w0, w1):
        nonlocal dist, fade
        d, t = segment_distance(x, y, ax, ay, bx, by)
        width = w0 + (w1 - w0) * t
        strength = np.exp(-d / width) * (1.0 - 0.75 * np.clip(np.hypot(ax + (bx - ax) * t, ay + (by - ay) * t) / 0.98, 0, 1))
        fade = np.maximum(fade, strength)

    count = 11
    spokes = []
    for k in range(count):
        a = 2 * np.pi * k / count + rng.uniform(-0.22, 0.22)
        length = rng.uniform(0.55, 0.97)
        pts, r = [(0.0, 0.0)], 0.0
        steps = int(rng.integers(5, 9))
        for s_ in range(steps):
            r += length / steps
            a += rng.normal(0, 0.09)
            pts.append((r * np.cos(a), r * np.sin(a)))
        spokes.append(pts)
        for (ax, ay), (bx, by) in zip(pts, pts[1:]):
            line(ax, ay, bx, by, 0.006, 0.0035)
        if rng.uniform() < 0.55:   # a fork off the outer half
            i = int(rng.integers(len(pts) // 2, len(pts) - 1))
            fa = a + rng.choice([-1, 1]) * rng.uniform(0.35, 0.7)
            fl = rng.uniform(0.12, 0.3)
            px_, py_ = pts[i]
            line(px_, py_, px_ + fl * np.cos(fa), py_ + fl * np.sin(fa), 0.004, 0.0025)
    for ring in (0.2, 0.42):   # concentric chords between neighbouring spokes, not every gap
        for k in range(count):
            if rng.uniform() < 0.3:
                continue
            p, q = spokes[k], spokes[(k + 1) % count]
            i = min(len(p) - 1, max(1, int(round(ring / (np.hypot(*p[-1]) + 1e-6) * (len(p) - 1)))))
            j = min(len(q) - 1, max(1, int(round(ring / (np.hypot(*q[-1]) + 1e-6) * (len(q) - 1)))))
            line(p[i][0], p[i][1], q[j][0], q[j][1], 0.004, 0.004)
    crush = np.exp(-(np.hypot(x, y) / 0.06) ** 2)   # the white crushed spot where it was hit
    alpha = np.clip(np.maximum(fade, 0.9 * crush), 0, 1)
    alpha[0, :] = alpha[-1, :] = alpha[:, 0] = alpha[:, -1] = 0
    shade = np.clip(0.85 + 0.15 * alpha, 0, 1)
    save_room("Room_Crack_Spider", np.dstack([shade, shade, shade, alpha]))


def marks(rng):
    """Room_Mark_Dent, _Splinter, _Scuff: what a damaging hit leaves on metal, wood and everything else."""
    n = 128
    x, y = grid(n, n)
    r = np.hypot(x, y)

    def save(name, shade, alpha):
        alpha = np.clip(alpha, 0, 1)
        alpha[0, :] = alpha[-1, :] = alpha[:, 0] = alpha[:, -1] = 0
        shade = np.clip(shade, 0, 1)
        save_room(name, np.dstack([shade, shade, shade, alpha]))

    # A dent: a shallow dish, dark on the upper side and catching the light on the lower lip.
    dish = np.exp(-(r / 0.5) ** 4)
    lip = np.exp(-((r - 0.55) / 0.08) ** 2)
    save("Room_Mark_Dent", 0.12 + 0.75 * lip * np.clip(-y / (r + 1e-6), 0, 1), 0.5 * dish + 0.55 * lip)

    # Splintered wood: a bruise, dark splits along the grain and pale fresh slivers beside them.
    dark = np.exp(-(x / 0.35) ** 2 - (y / 0.3) ** 2) * 0.55
    pale = np.zeros(x.shape)
    for k in range(16):
        cx, cy = rng.normal(0, 0.2), rng.normal(0, 0.16)
        length, lean = rng.uniform(0.15, 0.6), rng.normal(0, 0.12)
        d, t = segment_distance(x, y, cx - length / 2, cy - lean * length / 2, cx + length / 2, cy + lean * length / 2)
        sliver = np.exp(-(d / (0.028 * np.sin(np.pi * np.clip(t, 0.03, 0.97)))) ** 2)
        if k % 2:
            pale = np.maximum(pale, sliver)
        else:
            dark = np.maximum(dark, sliver)
    alpha = np.maximum(dark, 0.9 * pale)
    save("Room_Mark_Splinter", np.where(pale > dark, 0.82, 0.1), alpha)

    # A scuff: a whitened patch of short scratches round a small chip.
    alpha = 0.35 * np.exp(-(r / 0.3) ** 2)
    for _ in range(22):
        a, far = rng.uniform(0, 2 * np.pi), rng.uniform(0, 0.45)
        cx, cy, turn, length = far * np.cos(a), far * np.sin(a), rng.normal(0.6, 0.3), rng.uniform(0.1, 0.35)
        d, _t = segment_distance(x, y, cx, cy, cx + length * np.cos(turn), cy + length * np.sin(turn))
        alpha = np.maximum(alpha, 0.7 * np.exp(-(d / 0.009) ** 2))
    chip_ = np.exp(-(r / 0.09) ** 4)
    save("Room_Mark_Scuff", np.where(chip_ > 0.4, 0.15, 0.8), np.maximum(alpha, 0.8 * chip_) * np.clip(1.4 - 1.4 * r, 0, 1))


def target(rng):
    """A spray-painted bullseye: three rings, a solid centre and cross-hairs, chipped by hits and running drips."""
    n = 512
    x, y = grid(n, n)
    r = np.hypot(x, y)
    aa = 2.0 / n

    def band(inner, outer):
        return smoothstep(inner - aa, inner + aa, r) * smoothstep(outer + aa, outer - aa, r)

    shape = np.maximum.reduce([band(0.8, 0.92), band(0.5, 0.61), band(0.22, 0.32), smoothstep(0.11 + aa, 0.11 - aa, r)])
    hair = np.maximum(smoothstep(0.014, 0.008, np.abs(x)), smoothstep(0.014, 0.008, np.abs(y)))
    shape = np.maximum(shape, hair * band(0.36, 0.96))
    chips = smoothstep(0.66, 0.7, fbm(n, n, 22, 3, rng)) * smoothstep(0.2, 0.35, r)
    shape *= 1 - chips
    drips = np.zeros((n, n))
    for cx in rng.uniform(-0.75, 0.75, 7):
        top = -np.sqrt(max(0.86 ** 2 - cx * cx, 0.0)) if abs(cx) < 0.86 else -0.5
        length = rng.uniform(0.05, 0.16)
        in_x = smoothstep(0.012, 0.006, np.abs(x - cx))
        in_y = (y < top) & (y > top - length)
        drips = np.maximum(drips, in_x * in_y)
    mist = 0.12 * np.exp(-np.clip(r - 0.92, 0, None) / 0.03) * (r > 0.92)
    alpha = np.clip(np.maximum(shape, drips) + mist, 0, 1) * (0.88 + 0.12 * fbm(n, n, 30, 2, rng))
    alpha *= smoothstep(1.0, 0.97, np.maximum(np.abs(x), np.abs(y)))
    save_room("Room_Target", np.dstack([np.ones((n, n))] * 3 + [alpha]))


def shaft():
    """A soft cone of light for haze under a lamp: bright at the top (the lamp), widening and fading downwards."""
    w, h = 128, 256
    u = (np.arange(w) + 0.5) / w - 0.5
    v = 1.0 - (np.arange(h) + 0.5) / h                 # 1 at the top row
    uu, vv = np.meshgrid(u, v)
    half = 0.07 + 0.36 * (1 - vv)
    across = np.exp(-(uu / half) ** 2 * 2.2)
    along = vv ** 0.8 * smoothstep(0.0, 0.3, vv) * smoothstep(1.0, 0.94, vv)
    streaks = 0.8 + 0.2 * np.sin(uu / half * 9.0) ** 2
    alpha = across * along * streaks
    alpha[0, :] = alpha[-1, :] = 0
    alpha[:, 0] = alpha[:, -1] = 0
    save_room("Room_Shaft", np.dstack([np.ones((h, w))] * 3 + [alpha]))


def glow():
    """A soft horizontal band: the haze glowing around a neon tube on the wall behind it."""
    w, h = 256, 64
    u = (np.arange(w) + 0.5) / w
    v = (np.arange(h) + 0.5) / h - 0.5
    uu, vv = np.meshgrid(u, v)
    across = np.exp(-(vv / 0.2) ** 2)
    ends = smoothstep(0.0, 0.18, uu) * smoothstep(1.0, 0.82, uu)
    alpha = across * ends
    alpha[0, :] = alpha[-1, :] = 0
    alpha[:, 0] = alpha[:, -1] = 0
    save_room("Room_Glow", np.dstack([np.ones((h, w))] * 3 + [alpha]))



def main():
    rng = np.random.default_rng(20251210)
    print("Particle textures:")
    soft_dot()
    glint()
    smoke(rng)
    chip(rng)
    trail(rng)
    print("Safety visor textures:")
    visor_rng = np.random.default_rng(20251212)
    visor_drop()
    visor_shard(visor_rng)
    visor_star(visor_rng)
    visor_smudge(visor_rng)
    visor_spark()
    print("Room textures:")
    room_rng = np.random.default_rng(20251211)
    rubber(room_rng)
    steel(room_rng)
    graffiti(room_rng)
    target(room_rng)
    shaft()
    glow()
    crack_spider(np.random.default_rng(20261218))
    caustics(np.random.default_rng(20261219))
    marks(np.random.default_rng(20261222))


if __name__ == "__main__":
    main()
