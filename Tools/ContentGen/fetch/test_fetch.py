# Offline tests for fetch_polyhaven.py (a fake network; nothing is downloaded).
# Run: python3 -I Tools/ContentGen/fetch/test_fetch.py
import hashlib
import json
import os
import shutil
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import fetch_polyhaven as fp  # noqa: E402


def blob(name):
    return ("contents of " + name).encode()


def entry(url):
    data = blob(url)
    return {"url": url, "size": len(data), "md5": hashlib.md5(data).hexdigest()}


DL = "https://dl.polyhaven.org/file/ph-assets/"
FILES = {
    "vase": {
        "gltf": {"2k": {"gltf": dict(entry(DL + "Models/gltf/2k/vase/vase_2k.gltf"), include={
            "vase.bin": entry(DL + "Models/gltf/vase/vase.bin"),
            "textures/vase_diff_2k.jpg": entry(DL + "Models/jpg/2k/vase/vase_diff_2k.jpg"),
        })}, "4k": {"gltf": entry(DL + "Models/gltf/4k/vase/vase_4k.gltf")}},
        "blend": {"2k": {"blend": entry(DL + "Models/blend/vase.blend")}},
    },
    "plywood": {
        "Diffuse": {"2k": {"jpg": entry(DL + "Textures/jpg/2k/plywood/plywood_diff_2k.jpg"),
                           "png": entry(DL + "Textures/png/2k/plywood/plywood_diff_2k.png")}},
        "nor_gl": {"2k": {"jpg": entry(DL + "Textures/jpg/2k/plywood/plywood_nor_gl_2k.jpg")}},
        "nor_dx": {"2k": {"jpg": entry(DL + "Textures/jpg/2k/plywood/plywood_nor_dx_2k.jpg")}},
        "Rough": {"2k": {"jpg": entry(DL + "Textures/jpg/2k/plywood/plywood_rough_2k.jpg")}},
        "arm": {"2k": {"jpg": entry(DL + "Textures/jpg/2k/plywood/plywood_arm_2k.jpg")}},
        "Displacement": {"2k": {"png": entry(DL + "Textures/png/2k/plywood/plywood_disp_2k.png")}},
        "blend": {"2k": {"blend": entry(DL + "Textures/blend/plywood.blend")}},
    },
}
INFO = {
    "vase": {"name": "Vase", "authors": {"Someone": "All"}},
    "plywood": {"name": "Plywood", "authors": {"Rob Tuytel": "All"}},
}


class FakeNet:
    def __init__(self, corrupt=(), missing=()):
        self.requests = []
        self.corrupt, self.missing = set(corrupt), set(missing)

    def get(self, url, headers):
        self.requests.append((url, dict(headers)))
        for kind, table in (("files", FILES), ("info", INFO)):
            prefix = f"https://api.polyhaven.com/{kind}/"
            if url.startswith(prefix):
                key = url[len(prefix):]
                if key not in table:
                    raise fp.FetchError(f"HTTP 404 for {url}")
                return json.dumps(table[key]).encode()
        if url in self.missing:
            raise fp.FetchError(f"HTTP 404 for {url}")
        data = blob(url)
        return data[:-1] + b"X" if url in self.corrupt else data


LIST = {"models": [{"id": "vase", "note": "test"}], "textures": [{"id": "plywood", "role": "plywood"}]}


class FetchTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.mkdtemp(prefix="rr_fetch_test_")
        self.list = os.path.join(self.tmp, "list.json")
        json.dump(LIST, open(self.list, "w"))
        self.out = os.path.join(self.tmp, "out")

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def run_fetch(self, net, *extra):
        return fp.main(["--list", self.list, "--out", self.out, *extra], net=net)

    def test_plan_picks_2k_gltf_with_includes_and_2k_texture_maps(self):
        plan = fp.plan_files(LIST, FakeNet())
        paths = sorted(f["path"] for f in plan)
        self.assertEqual(paths, sorted([
            "models/vase/vase_2k.gltf", "models/vase/vase.bin", "models/vase/textures/vase_diff_2k.jpg",
            "textures/plywood/plywood_diff_2k.jpg", "textures/plywood/plywood_nor_gl_2k.jpg",
            "textures/plywood/plywood_rough_2k.jpg", "textures/plywood/plywood_arm_2k.jpg",
            "textures/plywood/plywood_disp_2k.png"]))
        self.assertNotIn("nor_dx", " ".join(paths), "Unity wants the OpenGL normal map only")

    def test_downloads_verify_and_credits(self):
        net = FakeNet()
        self.assertEqual(self.run_fetch(net), 0)
        for f in fp.plan_files(LIST, FakeNet()):
            p = os.path.join(self.out, f["path"])
            self.assertTrue(os.path.exists(p), p)
            self.assertEqual(hashlib.md5(open(p, "rb").read()).hexdigest(), f["md5"])
        self.assertTrue(all(h.get("User-Agent") == "rageroom-kit-builder/1.0" for _, h in net.requests))
        credits = json.load(open(os.path.join(self.out, "credits_polyhaven.json")))
        self.assertEqual([c["id"] for c in credits], ["vase", "plywood"])
        c = credits[1]
        self.assertEqual((c["name"], c["authors"], c["licence"], c["url"]),
                         ("Plywood", ["Rob Tuytel"], "CC0", "https://polyhaven.com/a/plywood"))
        self.assertFalse([n for n in os.listdir(os.path.join(self.out, "textures", "plywood")) if n.endswith(".part")])

    def test_resume_skips_verified_files(self):
        self.assertEqual(self.run_fetch(FakeNet()), 0)
        net = FakeNet()
        self.assertEqual(self.run_fetch(net), 0)
        self.assertFalse([u for u, _ in net.requests if u.startswith(DL)], "nothing re-downloaded")

    def test_bad_md5_fails_and_keeps_nothing(self):
        bad = DL + "Models/gltf/vase/vase.bin"
        self.assertEqual(self.run_fetch(FakeNet(corrupt=[bad])), 1)
        self.assertFalse(os.path.exists(os.path.join(self.out, "models", "vase", "vase.bin")))
        self.assertFalse(os.path.exists(os.path.join(self.out, "models", "vase", "vase.bin.part")))
        report = json.load(open(os.path.join(self.out, "fetch_report.json")))
        self.assertEqual([f["path"] for f in report["failed"]], ["models/vase/vase.bin"])
        self.assertIn("md5", report["failed"][0]["error"])

    def test_unknown_id_is_named(self):
        json.dump({"models": [{"id": "no_such_model"}], "textures": []}, open(self.list, "w"))
        with self.assertRaises(fp.FetchError) as e:
            fp.plan_files(json.load(open(self.list)), FakeNet())
        self.assertIn("no_such_model", str(e.exception))

    def test_dry_run_downloads_nothing_and_totals(self):
        net = FakeNet()
        self.assertEqual(self.run_fetch(net, "--dry-run"), 0)
        self.assertFalse([u for u, _ in net.requests if u.startswith(DL)])
        self.assertFalse(os.path.exists(os.path.join(self.out, "models")))

    def test_refuses_unsafe_paths_and_foreign_hosts(self):
        with self.assertRaises(fp.FetchError):
            fp.safe_join("/tmp/x", "models/../../etc/passwd")
        with self.assertRaises(fp.FetchError):
            fp.safe_join("/tmp/x", "/etc/passwd")
        with self.assertRaises(fp.FetchError):
            fp.check_url("https://evil.example.com/a.jpg")
        fp.check_url(DL + "Models/a.jpg")

    def test_refuses_an_out_dir_with_other_files(self):
        os.makedirs(self.out)
        open(os.path.join(self.out, "stranger.txt"), "w").write("x")
        self.assertEqual(self.run_fetch(FakeNet()), 2)


if __name__ == "__main__":
    r = unittest.main(exit=False, verbosity=1).result
    print(f"{r.testsRun - len(r.failures) - len(r.errors)} passed, {len(r.failures) + len(r.errors)} failed")
    sys.exit(0 if r.wasSuccessful() else 1)
