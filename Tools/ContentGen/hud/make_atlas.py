#!/usr/bin/env python3
"""Paint the HUD's one texture (Art/UI/hud_atlas.png) and write where each picture is (Scripts/UI/HudAtlas.cs).
Overlay UI gets no bloom, so every glow is painted here. Run from anywhere: python3 make_atlas.py"""
import os
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "..", "Assets", "_Project"))
SIZE, PAD = 1024, 4
atlas = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
rects, cursor = {}, [PAD, PAD, 0]  # x, y, row height


def place(name, img):
    if cursor[0] + img.width + PAD > SIZE:
        cursor[0], cursor[1], cursor[2] = PAD, cursor[1] + cursor[2] + PAD, 0
    assert cursor[1] + img.height + PAD <= SIZE, "atlas full at " + name
    atlas.paste(img, (cursor[0], cursor[1]))
    rects[name] = (cursor[0], cursor[1], img.width, img.height)
    cursor[0] += img.width + PAD
    cursor[2] = max(cursor[2], img.height)


def layer(w, h):
    img = Image.new("RGBA", (w, h), (255, 255, 255, 0))
    return img, ImageDraw.Draw(img)


def white(mask):
    out = Image.new("RGBA", mask.size, (255, 255, 255, 0))
    out.putalpha(mask)
    return out


def plate():
    """The damage console: a dark slanted plate with a bright lower edge."""
    w, h, s = 760, 206, 3
    img = Image.new("RGBA", (w * s, h * s), (8, 6, 18, 0))
    d = ImageDraw.Draw(img)
    pts = [(0, 0), (w, 0), (w - 46, h - 8), (46, h - 8)]
    d.polygon([(x * s, y * s) for x, y in pts], fill=(8, 6, 18, 205))
    d.line([(46 * s, (h - 9) * s), ((w - 46) * s, (h - 9) * s)], fill=(255, 41, 133, 255), width=4 * s)
    d.line([(2 * s, 0), (46 * s, (h - 8) * s)], fill=(26, 217, 255, 190), width=3 * s)
    d.line([((w - 2) * s, 0), ((w - 46) * s, (h - 8) * s)], fill=(26, 217, 255, 190), width=3 * s)
    return img.resize((w, h), Image.LANCZOS)


def soft_dot(n):
    m = Image.new("L", (n, n), 0)
    for i in range(n // 2, 0, -1):
        a = int(255 * (1 - i / (n / 2)) ** 1.6)
        ImageDraw.Draw(m).ellipse([n / 2 - i, n / 2 - i, n / 2 + i, n / 2 + i], fill=a)
    return white(m)


def disc(n):
    s = 4
    m = Image.new("L", (n * s, n * s), 0)
    ImageDraw.Draw(m).ellipse([s, s, (n - 1) * s, (n - 1) * s], fill=255)
    return white(m.resize((n, n), Image.LANCZOS))


def slash():
    w, h = 256, 32
    m = Image.new("L", (w, h), 0)
    ImageDraw.Draw(m).polygon([(0, h / 2), (w * 0.62, 5), (w, h / 2), (w * 0.62, h - 5)], fill=255)
    return white(m.filter(ImageFilter.GaussianBlur(2)))


def segment():
    s = 4
    m = Image.new("L", (28 * s, 24 * s), 0)
    ImageDraw.Draw(m).polygon([(7 * s, 0), (27 * s, 0), (20 * s, 23 * s), (0, 23 * s)], fill=255)
    return white(m.resize((28, 24), Image.LANCZOS))


def edge():
    """Strong at the bottom row, gone at the top: the screen edge's glow."""
    m = Image.new("L", (8, 64), 0)
    d = ImageDraw.Draw(m)
    for y in range(64):
        d.line([(0, y), (7, y)], fill=int(255 * (y / 63) ** 2))
    return white(m)


def hexagon():
    n, s = 200, 4
    img = Image.new("RGBA", (n * s, n * s), (255, 255, 255, 0))
    d = ImageDraw.Draw(img)
    pts = [(100, 8), (180, 54), (180, 146), (100, 192), (20, 146), (20, 54)]
    big = [(x * s, y * s) for x, y in pts]
    d.polygon(big, fill=(255, 255, 255, 150))
    d.line(big + [big[0], big[1]], fill=(255, 255, 255, 255), width=7 * s, joint="curve")
    # a bolt
    d.polygon([(x * s, y * s) for x, y in [(112, 46), (66, 108), (96, 108), (86, 154), (136, 88), (104, 88)]], fill=(255, 255, 255, 255))
    img = img.resize((n, n), Image.LANCZOS)
    glow = white(img.getchannel("A").filter(ImageFilter.GaussianBlur(9)).point(lambda a: a // 2))
    glow.alpha_composite(img)
    return glow


def glyph(ch, font):
    """A white character with a dark outline and a soft shadow, on a fixed-height cell."""
    w = int(font.getlength(ch)) + 20
    h = 132
    mask = Image.new("L", (w, h), 0)
    ImageDraw.Draw(mask).text((w / 2, 112), ch, font=font, fill=255, anchor="ms")
    shadow = Image.new("RGBA", (w, h), (6, 2, 14, 0))
    shadow.putalpha(mask.filter(ImageFilter.MaxFilter(9)).filter(ImageFilter.GaussianBlur(3)).point(lambda a: min(255, int(a * 1.2))))
    shadow.alpha_composite(white(mask))
    return shadow


font = ImageFont.truetype(os.path.join(ROOT, "Art", "UI", "Fonts", "Rajdhani-Bold.ttf"), 136)
place("Plate", plate())
place("Glow", soft_dot(128))
place("Disc", disc(64))
place("White", white(Image.new("L", (8, 8), 255)))
place("Edge", edge())
place("Segment", segment())
place("Slash", slash())
place("Hex", hexagon())
for i, ch in enumerate("0123456789"):
    place("D%d" % i, glyph(ch, font))
place("Dollar", glyph("$", font))
place("Times", glyph("×", font))
place("Comma", glyph(",", font))
place("Dot", glyph(".", font))

atlas.save(os.path.join(ROOT, "Art", "UI", "hud_atlas.png"))

lines = []
for name, (x, y, w, h) in rects.items():
    # inset half a texel so the solid White never picks up a neighbour
    inset = 2 if name == "White" else 0
    u, v = (x + inset) / SIZE, 1 - (y + h - inset) / SIZE
    lines.append("        public static readonly HudSprite %s = new HudSprite(%.6ff, %.6ff, %.6ff, %.6ff, %d, %d);"
                 % (name, u, v, (w - 2 * inset) / SIZE, (h - 2 * inset) / SIZE, w, h))
open(os.path.join(ROOT, "Scripts", "UI", "HudAtlas.cs"), "w").write('''// Written by Tools/ContentGen/hud/make_atlas.py. Do not edit by hand.
using UnityEngine;

namespace RageRoom
{
    /// <summary>One picture in the HUD texture: where it is (UV) and its size in texels.</summary>
    public readonly struct HudSprite
    {
        public readonly Rect uv;
        public readonly float width, height;

        public HudSprite(float u, float v, float w, float h, int width, int height)
        {
            uv = new Rect(u, v, w, h);
            this.width = width;
            this.height = height;
        }
    }

    public static class HudAtlas
    {
''' + "\n".join(lines) + '''

        public static readonly HudSprite[] Digits = { D0, D1, D2, D3, D4, D5, D6, D7, D8, D9 };
    }
}
''')
print(len(rects), "pictures, lowest row ends at", cursor[1] + cursor[2])
