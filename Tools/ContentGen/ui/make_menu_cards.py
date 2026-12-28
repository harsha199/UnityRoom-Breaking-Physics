"""Paints the home card's pictures for Settings, Credits and Quit: a neon sign for each on a dark wall.

Usage: python3 -I make_menu_cards.py OUTDIR"""
import math, os, sys
from PIL import Image, ImageChops, ImageDraw, ImageFilter

W, H = 1040, 580
CX, CY = W // 2, H // 2
PINK, CYAN = (255, 41, 133), (26, 217, 255)


def wall():
    img = Image.new("RGB", (W, H))
    d = ImageDraw.Draw(img)
    for y in range(H):
        t = y / H
        d.line([(0, y), (W, y)], fill=(int(12 + 10 * t), int(10 + 4 * t), int(24 + 14 * t)))
    for x in range(0, W, 130):
        d.line([(x, 0), (x, H)], fill=(24, 20, 40), width=2)
    return img


def sign(draw_shape, colour, out):
    mask = Image.new("L", (W, H), 0)
    draw_shape(ImageDraw.Draw(mask))
    img = wall()
    for radius, strength in ((60, 0.55), (22, 0.7), (7, 0.9)):
        glow = mask.filter(ImageFilter.GaussianBlur(radius)).point(lambda v: int(min(255, v * strength * (2 if radius > 20 else 1))))
        img = ImageChops.screen(img, Image.composite(Image.new("RGB", (W, H), colour), Image.new("RGB", (W, H)), glow))
    core = tuple(int(c + (255 - c) * 0.75) for c in colour)
    img.paste(Image.new("RGB", (W, H), core), (0, 0), mask)
    img.save(out)


def gear(d):
    for k in range(8):
        a = math.tau * k / 8
        d.line([(CX + 105 * math.cos(a), CY + 105 * math.sin(a)), (CX + 160 * math.cos(a), CY + 160 * math.sin(a))], fill=255, width=40)
    d.ellipse([CX - 115, CY - 115, CX + 115, CY + 115], outline=255, width=26)
    d.ellipse([CX - 45, CY - 45, CX + 45, CY + 45], outline=255, width=20)


def star(d):
    def points(r, cx, cy):
        return [(cx + (r if k % 2 == 0 else r * 0.45) * math.sin(math.pi * k / 5),
                 cy - (r if k % 2 == 0 else r * 0.45) * math.cos(math.pi * k / 5)) for k in range(11)]
    d.line(points(125, CX, CY - 55), fill=255, width=18, joint="curve")
    for i, half in enumerate((190, 140)):
        y = CY + 125 + i * 55
        d.line([(CX - half, y), (CX + half, y)], fill=255, width=18)


def power(d):
    d.arc([CX - 140, CY - 125, CX + 140, CY + 155], start=-58, end=238, fill=255, width=30)
    d.line([(CX, CY - 175), (CX, CY - 5)], fill=255, width=30)


out = sys.argv[1]
sign(gear, CYAN, os.path.join(out, "card_settings.png"))
sign(star, PINK, os.path.join(out, "card_credits.png"))
sign(power, PINK, os.path.join(out, "card_quit.png"))
