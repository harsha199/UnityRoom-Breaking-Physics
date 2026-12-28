#!/usr/bin/env python3
"""The textures of the choppable logs, from Poly Haven (CC0).

    python3 -I make_textures.py --out <new empty dir for the downloads>

Downloads (md5 checked, only from polyhaven) the bark and maple sets and the panorama of a real log pile, then writes
Assets/_Project/Art/Wood/{Bark_Albedo,Bark_Normal,Wood_Albedo,Wood_Normal,Log_Ends}.jpg and adds the three to
Assets/_Project/Data/credits.json. Needs Pillow, numpy and scipy. A re-run reuses the downloads.

Log_Ends is two photographed log ends side by side. Each is unrolled from its own outline (OUTLINES) to a disc that fills
93% of its half, with its outermost ring repeated past the edge, so neither the background nor the other photo bleeds in.
"""
import argparse, hashlib, json, os, urllib.request
import numpy as np
from PIL import Image
from scipy.ndimage import map_coordinates

KIT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", ".."))
ART, CREDITS = os.path.join(KIT, "Assets/_Project/Art/Wood"), os.path.join(KIT, "Assets/_Project/Data/credits.json")
SETS = [("bark_brown_01", "Bark", 2048), ("white_maple_veneer", "Wood", 1024)]
PHOTO, HALF, EDGE = "barnaslingan_01", 512, 0.93

# Per photo: where it is in the panorama (x, y and radius on an 1800 x 900 copy), its middle, and where the sawn face ends,
# clockwise from the top, both in pixels of the 700 px view.
OUTLINES = [
    ((1729, 370, 30), (385, 342),
     [(380, 78), (300, 88), (235, 112), (180, 140), (142, 185), (122, 250), (116, 330), (128, 400), (150, 460), (190, 520), (235, 562),
      (300, 596), (390, 612), (470, 600), (540, 565), (598, 510), (632, 450), (640, 380), (638, 310), (620, 245), (590, 190), (545, 150), (500, 110), (440, 86)]),
    ((750, 474, 40), (415, 335),
     [(400, 108), (330, 112), (262, 122), (215, 165), (195, 215), (180, 278), (110, 296), (78, 335), (82, 400), (108, 470), (128, 530),
      (118, 590), (175, 622), (260, 625), (350, 600), (440, 592), (520, 560), (575, 500), (612, 440), (640, 370), (640, 270), (612, 215), (560, 160), (490, 122)]),
]


def get(url):
    if not url.startswith(("https://api.polyhaven.com/", "https://dl.polyhaven.org/")):
        raise SystemExit("not a Poly Haven address: " + url)
    return urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "asset-fetch"}), timeout=180).read()


def fetch(entry, path):
    if not (os.path.exists(path) and hashlib.md5(open(path, "rb").read()).hexdigest() == entry["md5"]):
        data = get(entry["url"])
        if hashlib.md5(data).hexdigest() != entry["md5"]:
            raise SystemExit("wrong md5: " + entry["url"])
        with open(path, "wb") as fh:
            fh.write(data)
    return path


def view(pano, px, py, r, size=700):
    """What a camera sees from the middle of the panorama."""
    h, w, _ = pano.shape
    yaw, pitch, half = (px / 1800 - 0.5) * 2 * np.pi, (0.5 - py / 900) * np.pi, np.tan(r / 1800 * 2 * np.pi * 1.2)
    u, v = np.meshgrid(np.linspace(-half, half, size), np.linspace(half, -half, size))
    ahead = np.array([np.cos(pitch) * np.sin(yaw), np.sin(pitch), np.cos(pitch) * np.cos(yaw)])
    right = np.array([np.cos(yaw), 0, -np.sin(yaw)])
    d = ahead + u[..., None] * right + v[..., None] * np.cross(ahead, right)
    d /= np.linalg.norm(d, axis=-1, keepdims=True)
    at = [(0.5 - np.arcsin(d[..., 1]) / np.pi) * h - 0.5, (np.arctan2(d[..., 0], d[..., 2]) / (2 * np.pi) + 0.5) * w - 0.5]
    return np.stack([map_coordinates(pano[..., c], at, order=1, mode="nearest") for c in range(3)], -1)


def disc(photo, centre, outline):
    p, c = np.array(outline, float), np.array(centre, float)
    angles, reach = np.linspace(-np.pi, np.pi, 2049), []
    for t in angles:
        d, best = np.array([np.cos(t), np.sin(t)]), 0.0
        for a, b in zip(p, np.roll(p, -1, 0)):
            m = np.array([d, a - b]).T
            if abs(np.linalg.det(m)) > 1e-9:
                r, s = np.linalg.solve(m, a - c)
                if r > 0 and 0 <= s <= 1:
                    best = max(best, r)
        reach.append(best)
    y, x = (np.mgrid[0:HALF, 0:HALF] + 0.5) / HALF * 2 - 1
    t = np.arctan2(y, x)
    r = np.minimum(np.hypot(x, y) / EDGE, 0.985) * np.interp(t, angles, reach)
    at = [c[1] + r * np.sin(t), c[0] + r * np.cos(t)]
    return np.stack([map_coordinates(photo[..., k], at, order=3, mode="nearest") for k in range(3)], -1).clip(0, 255)


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--out", required=True)
    out = os.path.abspath(ap.parse_args().out)
    os.makedirs(out, exist_ok=True)
    os.makedirs(ART, exist_ok=True)
    for asset, name, size in SETS:
        files = json.loads(get("https://api.polyhaven.com/files/" + asset))
        for kind, label in (("Diffuse", "Albedo"), ("nor_gl", "Normal")):
            image = Image.open(fetch(files[kind]["2k"]["jpg"], os.path.join(out, f"{asset}_{label}.jpg"))).convert("RGB")
            image.resize((size, size), Image.LANCZOS).save(os.path.join(ART, f"{name}_{label}.jpg"), quality=92)
    Image.MAX_IMAGE_PIXELS = None
    path = fetch(json.loads(get("https://api.polyhaven.com/files/" + PHOTO))["tonemapped"], os.path.join(out, PHOTO + ".jpg"))
    pano = np.asarray(Image.open(path).convert("RGB"), dtype=np.float32)
    ends = [disc(view(pano, *where), centre, outline) for where, centre, outline in OUTLINES]
    a, b = (e[HALF // 4:-HALF // 4, HALF // 4:-HALF // 4].mean((0, 1)) for e in ends)
    ends[1] = (ends[1] * (a / b)).clip(0, 255)  # they were lit differently
    Image.fromarray(np.concatenate(ends, 1).round().astype(np.uint8)).save(os.path.join(ART, "Log_Ends.jpg"), quality=94)

    with open(CREDITS) as fh:
        data = json.load(fh)
    have = {c.get("id") for c in data["polyhaven"]}
    for asset, kind in ((SETS[0][0], "texture"), (SETS[1][0], "texture"), (PHOTO, "hdri")):
        if asset in have:
            continue
        info = json.loads(get("https://api.polyhaven.com/info/" + asset))
        data["polyhaven"].append({"id": asset, "type": kind, "name": info["name"], "authors": sorted(info["authors"]),
                                  "licence": "CC0", "url": "https://polyhaven.com/a/" + asset})
    with open(CREDITS, "w") as fh:
        json.dump(data, fh, indent=1)


if __name__ == "__main__":
    main()
