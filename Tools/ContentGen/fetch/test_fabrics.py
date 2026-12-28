# Offline tests for fabrics.py (a fake network; nothing is downloaded).
# Run: python3 -I Tools/ContentGen/fetch/test_fabrics.py
import hashlib
import json
import os
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import fabrics  # noqa: E402
import fetch_polyhaven as fp  # noqa: E402

DL = "https://dl.polyhaven.org/file/ph-assets/Textures/jpg/2k/"
LISTED = ["brown_leather", "cotton_jersey", "crepe_satin", "denim_fabric", "rough_linen", "terry_cloth", "velour_velvet"]


def entry(url):
    data = ("contents of " + url).encode()
    return {"url": url, "size": len(data), "md5": hashlib.md5(data).hexdigest()}


def files(aid):
    colour = "albedo" if aid == "brown_leather" else "diff"   # as Poly Haven names them
    return {key: {"2k": {"jpg": entry(f"{DL}{aid}/{aid}_{stem}_2k.jpg")}}
            for key, stem in (("Diffuse", colour), ("nor_gl", "nor_gl"), ("nor_dx", "nor_dx"), ("Rough", "rough"), ("arm", "arm"))}


class FakeNet:
    def __init__(self, listed):
        self.listed = listed

    def get(self, url, headers):
        api = "https://api.polyhaven.com/"
        if url == api + "categories/textures":
            return json.dumps({"fabric": len(self.listed), "leather": 1, "wood": 9}).encode()
        if url.startswith(api + "assets?"):
            ids = [i for i in self.listed if ("leather" in i) == url.endswith("leather")]
            return json.dumps({i: {} for i in ids}).encode()
        if url.startswith(api + "files/"):
            return json.dumps(files(url.rsplit("/", 1)[1])).encode()
        if url.startswith(api + "info/"):
            return json.dumps({"name": url.rsplit("/", 1)[1], "authors": {"Someone": "All"}}).encode()
        if url.startswith(DL):
            return ("contents of " + url).encode()
        raise fp.FetchError(f"HTTP 404 for {url}")


class Fabrics(unittest.TestCase):
    def test_choose_prefers_the_named_sets_and_falls_back_on_the_keyword(self):
        self.assertEqual(fabrics.choose(LISTED)["velvet"], "velour_velvet")
        listed = [i for i in LISTED if i != "cotton_jersey"] + ["organic_cotton_02"]
        self.assertEqual(fabrics.choose(sorted(listed))["cotton"], "organic_cotton_02")
        with self.assertRaisesRegex(fp.FetchError, "satin"):
            fabrics.choose([i for i in LISTED if i != "crepe_satin"])

    def test_main_downloads_verifies_and_copies_three_maps_per_fabric(self):
        out, kit = tempfile.mkdtemp(prefix="rr_fab_out_"), tempfile.mkdtemp(prefix="rr_fab_kit_")
        os.rmdir(out)
        os.makedirs(os.path.join(kit, os.path.dirname(fabrics.CREDITS)))
        with open(os.path.join(kit, fabrics.CREDITS), "w") as fh:
            json.dump({"polyhaven": [{"id": "rough_linen", "name": "Rough Linen"}], "modelled": []}, fh)
        self.assertEqual(fabrics.main(["--out", out, "--kit", kit], net=FakeNet(LISTED)), 0)
        art = os.path.join(kit, fabrics.ART)
        for fabric in fabrics.FABRICS:
            self.assertEqual(sorted(os.listdir(os.path.join(art, fabric))),
                             sorted(f"{fabric}_{m}.jpg" for m in ("albedo", "normal", "rough")))
        credits = json.load(open(os.path.join(art, "credits_fabrics.json")))
        self.assertEqual(sorted(c["id"] for c in credits), sorted(fabrics.choose(LISTED).values()))
        self.assertTrue(all(c["licence"] == "CC0" for c in credits))
        listed = json.load(open(os.path.join(kit, fabrics.CREDITS)))["polyhaven"]
        self.assertEqual(len(listed), 6, "the five new fabrics join the one already credited, once")
        self.assertEqual(fabrics.merge_credits(kit, credits), 0, "a re-run adds nothing")


if __name__ == "__main__":
    unittest.main()
