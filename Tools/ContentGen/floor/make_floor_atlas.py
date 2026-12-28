#!/usr/bin/env python3
"""The Rage Room's floor textures: 15 Poly Haven sets (CC0) packed into one 4 x 4 atlas.

    python3 -I make_floor_atlas.py --out <new empty dir for the downloads>

Downloads each set's 1K diffuse, roughness and OpenGL normal map (md5 checked, only from polyhaven.com), then writes
Assets/_Project/Art/Room/FloorAtlas_{Albedo.jpg,Normal.jpg,Mask.png}, credits_polyhaven_floor.json beside them, and
adds any missing set to Assets/_Project/Data/credits.json. Needs Pillow. A re-run reuses the downloads.

One atlas, not 15 materials: the floor stays one material (one static batch), and its maps (two 2048, mask 1024) cost
the same texture memory as the single concrete set they replace. Each cell is 512 px: the texture at 480 px (one repeat covers
one 1 m floor tile) with 16 px of its own wrapped-round edge around it, so mipmaps don't bleed between neighbours.
"""
import argparse
import hashlib
import json
import os
import urllib.request

from PIL import Image

# (Poly Haven id, albedo brightness, metallic). The order is the atlas order, left to right from the top
# (TestRoomBuilder.FloorPatches counts them). Brightness tones the pale ones down for the neon room.
SETS = [
    ("concrete_floor_worn_02", 0.8, 0.0), ("garage_floor", 0.8, 0.0), ("hangar_concrete_floor", 1.1, 0.0),
    ("damaged_concrete_floor_03", 0.85, 0.0), ("cracked_concrete", 0.8, 0.0), ("metal_plate", 1.0, 0.6),
    ("metal_plate_02", 1.0, 0.7), ("green_metal_rust", 0.85, 0.25), ("floor_klinkers_04", 1.25, 0.0),
    ("brick_floor", 0.9, 0.0), ("interior_tiles", 0.55, 0.0), ("anti_skid_tiles", 0.8, 0.0),
    ("brown_floor_tiles", 0.75, 0.0), ("dark_wooden_planks", 1.0, 0.0), ("old_wooden_floor_03", 0.7, 0.0),
]
# The Wooden Room's stone patches (--stone): cells 0 to 9 (StoneFloor counts them).
STONE_SETS = [(s, 0.9, 0.0) for s in (
    "monastery_stone_floor", "stone_tiles", "stone_tiles_02", "rock_tile_floor", "slab_tiles", "medieval_blocks_05",
    "large_sandstone_blocks_01", "granite_tile", "stone_embedded_tiles", "cobblestone_floor_08")]
CELL, GUTTER = 512, 16
KIT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
ART = os.path.join("Assets", "_Project", "Art", "Room")
WOODEN = os.path.join("Assets", "_Project", "Rooms", "Wooden", "Textures")
CREDITS = os.path.join("Assets", "_Project", "Data", "credits.json")
MARKER = ".rr_floor"


def get(url):
    if not url.startswith(("https://api.polyhaven.com/", "https://dl.polyhaven.org/")):
        raise ValueError("refusing a URL outside Poly Haven: " + url)
    request = urllib.request.Request(url, headers={"User-Agent": "game-content-tool/1.0"})
    with urllib.request.urlopen(request, timeout=120) as response:
        return response.read()


def download(asset, out):
    files = json.loads(get("https://api.polyhaven.com/files/" + asset))
    paths = {}
    for key, tag in (("Diffuse", "diff"), ("Rough", "rough"), ("nor_gl", "nor")):
        entry = files[key]["1k"]["jpg"]
        path = paths[tag] = os.path.join(out, f"{asset}_{tag}.jpg")
        if os.path.exists(path):
            with open(path, "rb") as fh:
                if hashlib.md5(fh.read()).hexdigest() == entry["md5"]:
                    continue
        data = get(entry["url"])
        if hashlib.md5(data).hexdigest() != entry["md5"]:
            raise ValueError(f"{asset} {tag}: md5 mismatch")
        with open(path, "wb") as fh:
            fh.write(data)
    return paths


def cell(image):
    """The image at content size, with its own opposite edges wrapped round it (the textures tile)."""
    size = CELL - 2 * GUTTER
    tiled = Image.new(image.mode, (image.width * 3, image.height * 3))
    for x in range(3):
        for y in range(3):
            tiled.paste(image, (x * image.width, y * image.height))
    tiled = tiled.resize((size * 3, size * 3), Image.LANCZOS)
    return tiled.crop((size - GUTTER, size - GUTTER, 2 * size + GUTTER, 2 * size + GUTTER))


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--out", required=True)
    ap.add_argument("--stone", action="store_true", help="make the Wooden Room's stone atlas instead")
    args = ap.parse_args()
    out = os.path.abspath(args.out)
    sets = STONE_SETS if args.stone else SETS
    if os.path.isdir(out) and os.listdir(out) and MARKER not in os.listdir(out):
        raise SystemExit(f"refusing {out}: it isn't empty and wasn't made by this script")
    os.makedirs(out, exist_ok=True)
    with open(os.path.join(out, MARKER), "w") as fh:
        fh.write("made by make_floor_atlas.py\n")

    albedo = Image.new("RGB", (4 * CELL, 4 * CELL))
    normal = Image.new("RGB", (4 * CELL, 4 * CELL), (128, 128, 255))
    mask = Image.new("RGBA", (4 * CELL, 4 * CELL), (0, 255, 0, 64))
    credits = []
    for index, (asset, brightness, metallic) in enumerate(sets):
        paths = download(asset, out)
        info = json.loads(get("https://api.polyhaven.com/info/" + asset))
        credits.append({"id": asset, "type": "texture", "name": info["name"], "authors": sorted(info["authors"]),
                        "licence": "CC0", "url": "https://polyhaven.com/a/" + asset})
        at = (index % 4 * CELL, index // 4 * CELL)
        colour = Image.open(paths["diff"]).convert("RGB").point(lambda v: min(255, round(v * brightness)))
        albedo.paste(cell(colour), at)
        normal.paste(cell(Image.open(paths["nor"]).convert("RGB")), at)
        # Mask as the room's other surfaces: R metallic, G contact shadow (none), A gloss. A little extra gloss
        # so the neon shows in the floor.
        gloss = cell(Image.open(paths["rough"]).convert("L")).point(lambda v: min(230, 255 - v + 20))
        flat = Image.new("L", gloss.size, 255)
        mask.paste(Image.merge("RGBA", (flat.point(lambda v: round(v * metallic)), flat, flat.point(lambda v: 0), gloss)), at)
    albedo.paste(albedo.crop((0, 0, CELL, CELL)), (3 * CELL, 3 * CELL))  # the spare 16th cell

    art = os.path.join(KIT, WOODEN if args.stone else ART)
    names = ("stone_atlas_diff.jpg", "stone_atlas_nor.jpg", "stone_atlas_rough_ms.png") if args.stone \
        else ("FloorAtlas_Albedo.jpg", "FloorAtlas_Normal.jpg", "FloorAtlas_Mask.png")
    albedo.save(os.path.join(art, names[0]), quality=90)
    normal.save(os.path.join(art, names[1]), quality=92)
    # Half size, as the room's other masks: keeps the floor within the memory of the set it replaced (W15).
    mask.resize((2 * CELL, 2 * CELL), Image.BOX).save(os.path.join(art, names[2]), optimize=True)
    with open(os.path.join(art, "credits_polyhaven_stone.json" if args.stone else "credits_polyhaven_floor.json"), "w") as fh:
        json.dump(credits, fh, indent=1)
        fh.write("\n")
    path = os.path.join(KIT, CREDITS)
    with open(path) as fh:
        data = json.load(fh)
    have = {c.get("id") for c in data["polyhaven"]}
    added = [c for c in credits if c["id"] not in have]
    if added:
        data["polyhaven"].extend(added)
        with open(path, "w") as fh:
            json.dump(data, fh, indent=1)
    print(f"{len(sets)} sets packed, {len(added)} added to credits.json")


if __name__ == "__main__":
    main()
