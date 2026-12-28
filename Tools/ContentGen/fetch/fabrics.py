#!/usr/bin/env python3
"""Fetches the six fabrics soft goods are made of (4.1) from Poly Haven (all CC0) and copies them into the kit.

    python3 -I fabrics.py --out <new empty download dir> [--kit <kit root>] [--res 2k] [--dry-run]

- Chooses one texture set per fabric (cotton, linen, velvet, satin, terry, leather) by name from Poly Haven's
  'fabric' category (and 'leather', when the API lists it): the preferred id when it is listed, otherwise the first id
  containing the fabric's keyword. The choice is printed and written to fabrics_chosen.json.
- Downloads with fetch_polyhaven.py (every file's size and md5 verified, credits written) into <out>/download.
- Copies the colour, OpenGL normal and roughness maps to
  <kit>/Assets/_Project/Art/Fabric/<fabric>/<fabric>_albedo.jpg, _normal.jpg and _rough.jpg, and writes
  Assets/_Project/Art/Fabric/credits_fabrics.json. Unity's Editor/FabricContent.cs builds the materials from them.

Standard library only. Requests go only to api.polyhaven.com and dl.polyhaven.org (User-Agent rageroom-kit-builder/1.0).
"""
import argparse
import json
import os
import shutil
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import fetch_polyhaven as fp  # noqa: E402

# fabric -> (preferred Poly Haven ids, in order; keyword to fall back on)
CHOICES = (
    ("cotton", ("cotton_jersey", "waffle_pique_cotton"), "cotton"),
    ("linen", ("rough_linen",), "linen"),
    ("velvet", ("velour_velvet",), "velvet"),
    ("satin", ("crepe_satin",), "satin"),
    ("terry", ("terry_cloth",), "terry"),
    ("leather", ("brown_leather",), "leather"),
)
FABRICS = tuple(c[0] for c in CHOICES)
CATEGORIES = ("fabric", "leather")
# the kit's map name -> the stems Poly Haven's file names use for it (the colour map is "diff" on most sets, "albedo" on some)
MAPS = {"albedo": ("diff", "albedo", "diffuse", "col"), "normal": ("nor_gl",), "rough": ("rough", "roughness")}
ART = os.path.join("Assets", "_Project", "Art", "Fabric")
CREDITS = os.path.join("Assets", "_Project", "Data", "credits.json")
KIT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", ".."))


def listing(net):
    """Every texture id in the fabric (and leather) categories, sorted."""
    cats = fp._json(net, f"{fp.API}/categories/textures")
    ids = set()
    for cat in CATEGORIES:
        if cat in cats:
            ids.update(fp._json(net, f"{fp.API}/assets?type=textures&categories={cat}"))
    return sorted(ids)


def choose(ids):
    """{fabric: id}. Raises FetchError naming a fabric nothing in the listing matches."""
    chosen = {}
    for fabric, preferred, keyword in CHOICES:
        pick = next((p for p in preferred if p in ids), None) or next((i for i in ids if keyword in i), None)
        if pick is None:
            raise fp.FetchError(f"no Poly Haven fabric matches '{fabric}'")
        chosen[fabric] = pick
    return chosen


def copy_maps(download, chosen, kit, res):
    """Copies each fabric's maps into the kit, all or nothing: every map is found before any is copied. Returns the
    paths written (relative to the kit)."""
    copies = []
    for fabric, aid in chosen.items():
        src_dir = os.path.join(download, "textures", aid)
        names = set(os.listdir(src_dir)) if os.path.isdir(src_dir) else set()
        for ours, stems in MAPS.items():
            name = next((f"{aid}_{s}_{res}.jpg" for s in stems if f"{aid}_{s}_{res}.jpg" in names), None)
            if name is None:
                raise fp.FetchError(f"{aid}: no {ours} map ({aid}_{stems[0]}_{res}.jpg) in the download")
            copies.append((os.path.join(src_dir, name), os.path.join(kit, ART, fabric, f"{fabric}_{ours}.jpg")))
    for src, dst in copies:
        os.makedirs(os.path.dirname(dst), exist_ok=True)
        shutil.copyfile(src, dst)
    return [os.path.relpath(dst, kit) for _, dst in copies]


def merge_credits(kit, credits):
    """Adds each fabric credit to the kit's credits.json (the Credits page's source), by id: a re-run changes nothing.
    Returns how many it added; 0 when the kit has no credits.json."""
    path = os.path.join(kit, CREDITS)
    if not os.path.isfile(path):
        return 0
    with open(path) as fh:
        data = json.load(fh)
    listed = data.setdefault("polyhaven", [])
    have = {c.get("id") for c in listed}
    added = [c for c in credits if c["id"] not in have]
    if added:
        listed.extend(added)
        with open(path, "w") as fh:
            json.dump(data, fh, indent=2)
            fh.write("\n")
    return len(added)


def main(argv=None, net=None):
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--out", required=True)
    ap.add_argument("--kit", default=KIT)
    ap.add_argument("--res", default="2k")
    ap.add_argument("--dry-run", action="store_true")
    a = ap.parse_args(argv)
    net = net or fp.UrllibNet()
    out = os.path.abspath(a.out)
    chosen = choose(listing(net))
    for fabric, aid in chosen.items():
        print(f"  {fabric:8} {aid}")
    if a.dry_run:
        return 0
    os.makedirs(out, exist_ok=True)
    lst = {"version": 1, "source": "Poly Haven (polyhaven.com), all CC0", "resolution": a.res,
           "textures": [{"id": aid, "role": f"fabric:{fabric}"} for fabric, aid in chosen.items()]}
    list_path = os.path.join(out, "fabrics_chosen.json")
    with open(list_path, "w") as fh:
        json.dump(lst, fh, indent=2)
    download = os.path.join(out, "download")
    code = fp.main(["--list", list_path, "--out", download, "--res", a.res], net=net)
    if code != 0:
        print("the download did not verify; nothing copied into the kit")
        return code
    written = copy_maps(download, chosen, os.path.abspath(a.kit), a.res)
    shutil.copyfile(os.path.join(download, "credits_polyhaven.json"), os.path.join(a.kit, ART, "credits_fabrics.json"))
    with open(os.path.join(download, "credits_polyhaven.json")) as fh:
        added = merge_credits(os.path.abspath(a.kit), json.load(fh))
    print(f"added {added} credits to {CREDITS}")
    print(f"copied {len(written)} maps into {os.path.join(a.kit, ART)}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
