"""Draws the home screen's picture of the Neon Room (Pillow + numpy, deterministic): a far layer (the room) and a near layer
(haze and light, transparent), both 2800x1120 so the slow pan never shows an edge.
Usage: python3 -I make_room_still.py OUTDIR"""
import sys, os, math, random
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

OUT = sys.argv[1]
os.makedirs(OUT, exist_ok=True)
W, H = 2800, 1120
random.seed(7)
RED = (255, 40, 70); BLUE = (40, 120, 255)

def glow(layer, radius, strength=1.0):
    blurred = layer.filter(ImageFilter.GaussianBlur(radius))
    a = np.asarray(blurred).astype(np.float32)
    a[..., :3] *= strength
    return Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), "RGBA")

def add(base, top):
    """Light adds: screen the top layer's colour over the base."""
    b = np.asarray(base.convert("RGB")).astype(np.float32) / 255
    t = np.asarray(top).astype(np.float32) / 255
    rgb = 1 - (1 - b) * (1 - t[..., :3] * t[..., 3:4])
    return Image.fromarray((rgb * 255).astype(np.uint8), "RGB")

# ---- far layer: the room -------------------------------------------------------------------------------
img = Image.new("RGB", (W, H), (6, 5, 10))
d = ImageDraw.Draw(img)
horizon = 640
# back wall: black plywood in vertical sheets
for x in range(0, W, 140):
    shade = 16 + random.randint(0, 8)
    d.rectangle([x, 120, x + 138, horizon], fill=(shade, shade - 2, shade + 2))
# floor: wet black rubber, lighter toward the viewer
floor = np.zeros((H - horizon, W, 3), np.float32)
t = np.linspace(0, 1, H - horizon)[:, None]
floor[...] = (8 + 10 * t)[..., None]
img.paste(Image.fromarray(floor.astype(np.uint8), "RGB"), (0, horizon))
d = ImageDraw.Draw(img)
# the steel throwing wall, centre
d.rectangle([980, 220, 1820, horizon], fill=(44, 48, 56))
for y in range(240, horizon, 36): d.line([(980, y), (1820, y)], fill=(36, 40, 48), width=2)
# shelves with bottles and plates (silhouettes)
for sx, count in ((200, 6), (2050, 7)):
    d.rectangle([sx, 400, sx + 560, 412], fill=(30, 26, 30))
    d.rectangle([sx, 520, sx + 560, 532], fill=(30, 26, 30))
    for i in range(count):
        x = sx + 20 + i * 76
        d.rounded_rectangle([x, 330, x + 30, 400], 8, fill=(20, 24, 26))
        d.rectangle([x + 10, 296, x + 20, 332], fill=(20, 24, 26))
    for i in range(count - 1):
        x = sx + 30 + i * 80
        d.ellipse([x, 492, x + 56, 520], fill=(24, 24, 28))
# a long bench and a punching bag silhouette
d.rectangle([700, 560, 2100, 580], fill=(22, 18, 20))
d.rectangle([720, 580, 740, horizon + 120], fill=(18, 14, 16)); d.rectangle([2060, 580, 2080, horizon + 120], fill=(18, 14, 16))
d.rounded_rectangle([1340, 340, 1440, 600], 30, fill=(16, 12, 14)); d.line([(1390, 120), (1390, 340)], fill=(34, 30, 32), width=4)
# neon: a red bar along the steel wall, blue frames over the glassware
neon = Image.new("RGBA", (W, H), (0, 0, 0, 0)); nd = ImageDraw.Draw(neon)
nd.rectangle([960, 200, 1840, 210], fill=RED + (255,))
nd.rectangle([960, 200, 970, horizon], fill=RED + (255,)); nd.rectangle([1830, 200, 1840, horizon], fill=RED + (255,))
nd.rectangle([180, 270, 780, 280], fill=BLUE + (255,)); nd.rectangle([180, 270, 190, 560], fill=BLUE + (255,))
nd.rectangle([2030, 270, 2630, 280], fill=BLUE + (255,)); nd.rectangle([2620, 270, 2630, 560], fill=BLUE + (255,))
for lo in (2, 14, 50, 130):
    img = add(img, glow(neon, lo, 1.0 if lo < 20 else 0.7))
# neon light on the wet floor: soft vertical smears
refl = Image.new("RGBA", (W, H), (0, 0, 0, 0)); rd = ImageDraw.Draw(refl)
rd.rectangle([960, horizon + 12, 1840, horizon + 420], fill=RED + (70,))
rd.rectangle([180, horizon + 12, 780, horizon + 300], fill=BLUE + (60,))
rd.rectangle([2030, horizon + 12, 2630, horizon + 300], fill=BLUE + (60,))
img = add(img, glow(refl.filter(ImageFilter.GaussianBlur(3)), 40, 1.0))
# vignette
yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
v = 1 - 0.55 * (((xx - W / 2) / (W / 2)) ** 2 + ((yy - H / 2) / (H / 2)) ** 2) / 2
arr = (np.asarray(img).astype(np.float32) * v[..., None])
grain = np.random.RandomState(3).normal(0, 2.0, (H, W, 1))
img = Image.fromarray(np.clip(arr + grain, 0, 255).astype(np.uint8), "RGB")
img.save(os.path.join(OUT, "room_still.png"))

# ---- near layer: haze, floating dust and a caged light ----------------------------------------------------
near = Image.new("RGBA", (W, H), (0, 0, 0, 0)); nd = ImageDraw.Draw(near)
haze = Image.new("RGBA", (W, H), (0, 0, 0, 0)); hd = ImageDraw.Draw(haze)
for _ in range(14):
    x, y = random.randint(0, W), random.randint(150, 900)
    w, h = random.randint(500, 1100), random.randint(60, 160)
    colour = random.choice((RED, BLUE, (200, 200, 230)))
    hd.ellipse([x - w // 2, y - h // 2, x + w // 2, y + h // 2], fill=colour + (random.randint(14, 30),))
near = Image.alpha_composite(near, haze.filter(ImageFilter.GaussianBlur(70)))
dust = Image.new("RGBA", (W, H), (0, 0, 0, 0)); dd = ImageDraw.Draw(dust)
for _ in range(260):
    x, y, r = random.randint(0, W), random.randint(0, H), random.choice((1, 1, 2, 2, 3, 5))
    colour = random.choice((RED, BLUE, (230, 230, 255)))
    dd.ellipse([x - r, y - r, x + r, y + r], fill=colour + (random.randint(60, 190),))
near = Image.alpha_composite(near, dust.filter(ImageFilter.GaussianBlur(1.2)))
# the caged work light: a warm bulb at the top with a wide soft cone
lamp = Image.new("RGBA", (W, H), (0, 0, 0, 0)); ld = ImageDraw.Draw(lamp)
ld.polygon([(1320, 0), (1480, 0), (1900, H), (900, H)], fill=(255, 190, 120, 22))
near = Image.alpha_composite(near, lamp.filter(ImageFilter.GaussianBlur(50)))
bulb = Image.new("RGBA", (W, H), (0, 0, 0, 0)); ImageDraw.Draw(bulb).ellipse([1370, 20, 1430, 80], fill=(255, 220, 170, 255))
near = Image.alpha_composite(near, glow(bulb, 24, 1.0)); near = Image.alpha_composite(near, bulb.filter(ImageFilter.GaussianBlur(3)))
near.save(os.path.join(OUT, "room_still_front.png"))
