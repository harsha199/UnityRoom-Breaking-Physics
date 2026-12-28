"""Generates the 4.2 UI sprites (Pillow, deterministic). Usage: python3 -I make_ui_art.py OUTDIR"""
import sys, os, math, random
from PIL import Image, ImageDraw, ImageFilter

OUT = sys.argv[1]
os.makedirs(OUT, exist_ok=True)
SS = 4  # supersampling
RED = (255, 18, 23); CORAL = (255, 107, 87); PANEL = (20, 10, 13); EDGE = (255, 255, 255)

def save(img, name):
    img.save(os.path.join(OUT, name + ".png"))

def rounded(size, radius, fill, outline=None, width=0):
    w, h = size
    im = Image.new("RGBA", (w * SS, h * SS), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    d.rounded_rectangle([0, 0, w * SS - 1, h * SS - 1], radius * SS, fill=fill, outline=outline, width=width * SS)
    return im.resize((w, h), Image.LANCZOS)

# panel: dark glass, 1.5 px bright edge, 9-slice border 24
panel = rounded((128, 128), 24, PANEL + (235,), CORAL + (200,), 2)
save(panel, "ui_panel")
# card: slightly lighter, red edge
save(rounded((128, 128), 20, (32, 18, 22, 240), RED + (210,), 2), "ui_card")
# button: pill
save(rounded((128, 64), 16, (32, 16, 20, 245), CORAL + (230,), 2), "ui_button")
save(rounded((128, 64), 16, RED + (255,), (255, 255, 255, 255), 2), "ui_button_primary")
# glow: soft outer glow for 9-slice, border 40
g = Image.new("RGBA", (128, 128), (0, 0, 0, 0))
ImageDraw.Draw(g).rounded_rectangle([36, 36, 91, 91], 18, outline=CORAL + (255,), width=5)
g = g.filter(ImageFilter.GaussianBlur(9))
r_, g_, b_, a_ = g.split()
a_ = a_.point(lambda v: min(255, v * 3))
g = Image.merge("RGBA", (r_, g_, b_, a_))
save(g, "ui_glow")
# focus ring: thin bright ring
r = Image.new("RGBA", (128, 128), (0, 0, 0, 0))
ImageDraw.Draw(r).rounded_rectangle([3, 3, 124, 124], 22, outline=(255, 255, 255, 255), width=3)
save(r, "ui_focus")
# noise tile (seamless enough: random grain)
random.seed(42)
n = Image.new("RGBA", (64, 64))
n.putdata([(255, 255, 255, random.randint(0, 22)) for _ in range(64 * 64)])
save(n, "ui_noise")
# bar: stat bar track and fill
save(rounded((64, 16), 8, (56, 34, 38, 255)), "ui_bar_track")
save(rounded((64, 16), 8, CORAL + (255,)), "ui_bar_fill")
# tick and dot
t = Image.new("RGBA", (64, 64), (0, 0, 0, 0)); d = ImageDraw.Draw(t)
d.line([(14, 34), (27, 47), (50, 18)], fill=(255, 255, 255, 255), width=7, joint="curve")
save(t, "ui_tick")

# icons: 64x64 white glyphs, drawn at 4x
def icon(name, fn):
    im = Image.new("RGBA", (64 * SS, 64 * SS), (0, 0, 0, 0)); d = ImageDraw.Draw(im)
    fn(d, SS)
    save(im.resize((64, 64), Image.LANCZOS), "icon_" + name)

W = (255, 255, 255, 255)
def gear(d, s):
    c = 32 * s
    for k in range(8):
        a = k * math.pi / 4
        x, y = c + math.cos(a) * 22 * s, c + math.sin(a) * 22 * s
        d.ellipse([x - 5 * s, y - 5 * s, x + 5 * s, y + 5 * s], fill=W)
    d.ellipse([c - 18 * s, c - 18 * s, c + 18 * s, c + 18 * s], fill=W)
    d.ellipse([c - 8 * s, c - 8 * s, c + 8 * s, c + 8 * s], fill=(0, 0, 0, 0))
def speaker(d, s):
    d.polygon([(10*s,24*s),(22*s,24*s),(36*s,12*s),(36*s,52*s),(22*s,40*s),(10*s,40*s)], fill=W)
    d.arc([34*s,18*s,52*s,46*s], -50, 50, fill=W, width=4*s); d.arc([38*s,10*s,60*s,54*s], -50, 50, fill=W, width=4*s)
def pad(d, s):
    d.rounded_rectangle([6*s,18*s,58*s,46*s], 12*s, fill=W)
    d.rectangle([16*s,28*s,28*s,32*s], fill=(0,0,0,0)); d.rectangle([20*s,24*s,24*s,36*s], fill=(0,0,0,0))
    d.ellipse([40*s,26*s,46*s,32*s], fill=(0,0,0,0)); d.ellipse([46*s,32*s,52*s,38*s], fill=(0,0,0,0))
def game(d, s):
    d.polygon([(18*s,10*s),(50*s,32*s),(18*s,54*s)], fill=W)
def feel(d, s):
    for k in (0, 1, 2):
        d.arc([8*s+k*8*s, 8*s+k*8*s, 56*s-k*8*s, 56*s-k*8*s], 200, 340, fill=W, width=4*s)
    d.line([(4*s,34*s),(14*s,34*s),(20*s,22*s),(28*s,46*s),(36*s,22*s),(44*s,46*s),(50*s,34*s),(60*s,34*s)], fill=W, width=4*s)
def back(d, s):
    d.line([(40*s,12*s),(18*s,32*s),(40*s,52*s)], fill=W, width=7*s, joint="curve")
def close(d, s):
    d.line([(14*s,14*s),(50*s,50*s)], fill=W, width=7*s); d.line([(50*s,14*s),(14*s,50*s)], fill=W, width=7*s)
def home(d, s):
    d.polygon([(32*s,8*s),(58*s,32*s),(50*s,32*s),(50*s,54*s),(14*s,54*s),(14*s,32*s),(6*s,32*s)], fill=W)
    d.rectangle([26*s,38*s,38*s,54*s], fill=(0,0,0,0))
def hammer(d, s):
    d.rectangle([28*s,22*s,36*s,58*s], fill=W); d.rounded_rectangle([10*s,8*s,54*s,26*s], 4*s, fill=W)
def blade(d, s):
    d.polygon([(32*s,4*s),(42*s,40*s),(22*s,40*s)], fill=W); d.rectangle([14*s,40*s,50*s,45*s], fill=W); d.rectangle([29*s,45*s,35*s,60*s], fill=W)
def stone(d, s):
    d.polygon([(10*s,38*s),(18*s,18*s),(40*s,12*s),(56*s,30*s),(46*s,52*s),(20*s,54*s)], fill=W)
def spray(d, s):
    d.rounded_rectangle([14*s,22*s,34*s,58*s], 6*s, fill=W); d.rectangle([20*s,10*s,34*s,22*s], fill=W); d.rectangle([34*s,12*s,48*s,17*s], fill=W)
    for k in range(3): d.ellipse([(50+k*3)*s,(10+k*6)*s,(54+k*3)*s,(14+k*6)*s], fill=W)
def credits(d, s):
    d.rounded_rectangle([10*s,8*s,54*s,56*s], 6*s, fill=W)
    for y in (20, 30, 40): d.rectangle([18*s,y*s,46*s,(y+3)*s], fill=(0,0,0,0))
def quit_(d, s):
    d.rounded_rectangle([10*s,8*s,40*s,56*s], 4*s, outline=W, width=5*s); d.line([(30*s,32*s),(56*s,32*s)], fill=W, width=6*s); d.polygon([(48*s,22*s),(60*s,32*s),(48*s,42*s)], fill=W)
def world(d, s):
    d.ellipse([8*s,8*s,56*s,56*s], outline=W, width=5*s); d.ellipse([22*s,8*s,42*s,56*s], outline=W, width=4*s); d.line([(8*s,32*s),(56*s,32*s)], fill=W, width=4*s)
def pause(d, s):
    d.rounded_rectangle([14*s,10*s,26*s,54*s], 3*s, fill=W); d.rounded_rectangle([38*s,10*s,50*s,54*s], 3*s, fill=W)
def reset(d, s):
    d.arc([10*s,10*s,54*s,54*s], 40, 340, fill=W, width=6*s); d.polygon([(40*s,4*s),(58*s,16*s),(38*s,24*s)], fill=W)
def weapons(d, s):
    d.line([(12*s,52*s),(52*s,12*s)], fill=W, width=7*s); d.rectangle([40*s,8*s,56*s,22*s], fill=W)
def bill(d, s):
    d.rounded_rectangle([6*s,16*s,58*s,48*s], 6*s, outline=W, width=4*s); d.ellipse([24*s,24*s,40*s,40*s], outline=W, width=4*s)
def lock(d, s):
    d.rounded_rectangle([14*s,28*s,50*s,56*s], 6*s, fill=W); d.arc([20*s,8*s,44*s,40*s], 180, 360, fill=W, width=6*s)
def hand(d, s):
    d.rounded_rectangle([16*s,28*s,48*s,56*s], 8*s, fill=W)
    for k in range(4): d.rounded_rectangle([(16+k*9)*s,8*s,(23+k*9)*s,34*s], 3*s, fill=W)
def tutorial(d, s):
    d.ellipse([8*s,8*s,56*s,56*s], outline=W, width=5*s); d.rectangle([29*s,26*s,35*s,46*s], fill=W); d.ellipse([28*s,16*s,36*s,24*s], fill=W)
def skin(d, s):
    d.ellipse([10*s,10*s,54*s,54*s], fill=W); d.pieslice([10*s,10*s,54*s,54*s], 90, 270, fill=(0,0,0,0))
for nm, fn in [("gear",gear),("speaker",speaker),("controls",pad),("game",game),("feel",feel),("back",back),("close",close),("home",home),
               ("smash",hammer),("cut",blade),("throw",stone),("spray",spray),("credits",credits),("quit",quit_),("world",world),
               ("pause",pause),("reset",reset),("weapons",weapons),("bill",bill),("lock",lock),("hand",hand),("tutorial",tutorial),("skin",skin),("graphics",world)]:
    icon(nm, fn)
print(len(os.listdir(OUT)), "sprites")
