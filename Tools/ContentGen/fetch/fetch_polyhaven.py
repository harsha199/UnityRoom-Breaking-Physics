#!/usr/bin/env python3
"""Downloads the kit's Poly Haven models and textures (all CC0) and verifies every file.

    python3 -I fetch_polyhaven.py --list assets_part1.json --out <new empty dir> [--dry-run] [--res 2k]

- Models: the glTF at 2K, with every file it includes (the .bin and its textures, including variants such as the
  trash can's rust set).
- Texture sets: every map at 2K as JPG (PNG where Poly Haven has no JPG, e.g. displacement). The DirectX normal map
  is skipped, because Unity uses the OpenGL one.
- Every file's size and md5 is checked against api.polyhaven.com/files/<id>. Files are written to <name>.part and
  renamed only once verified.
- A re-run resumes: files already on disk with the right md5 are skipped.
- Writes credits_polyhaven.json (id, name, authors, licence, URL) and fetch_report.json.
- Exit code: 0 when everything is verified, 1 when a file failed, 2 when the output directory isn't ours.

Standard library only. Requests go only to api.polyhaven.com and dl.polyhaven.org, with the User-Agent
rageroom-kit-builder/1.0.
"""
import argparse
import hashlib
import json
import os
import sys
import time
import urllib.error
import urllib.parse
import urllib.request

USER_AGENT = "rageroom-kit-builder/1.0"
API = "https://api.polyhaven.com"
HOSTS = ("api.polyhaven.com", "dl.polyhaven.org")
MARKER = ".rr_fetch"
SKIP_MAPS = {"blend", "gltf", "fbx", "usd", "mtlx", "nor_dx"}
FORMATS = ("jpg", "png")
RETRIES = 4


class FetchError(Exception):
    pass


class UrllibNet:
    """The real network: urllib through the environment's proxy and CA settings."""

    def get(self, url, headers):
        req = urllib.request.Request(url, headers=headers)
        try:
            with urllib.request.urlopen(req, timeout=120) as r:
                return r.read()
        except urllib.error.HTTPError as e:
            raise FetchError(f"HTTP {e.code} for {url}") from None
        except (urllib.error.URLError, OSError) as e:
            raise FetchError(f"{e} for {url}") from None


def check_url(url):
    u = urllib.parse.urlparse(url)
    if u.scheme != "https" or u.hostname not in HOSTS:
        raise FetchError(f"refusing a URL outside Poly Haven: {url}")
    return url


def safe_join(root, rel):
    """root/rel, refusing absolute paths and anything that climbs out of root."""
    if os.path.isabs(rel) or rel.startswith(("/", "\\")):
        raise FetchError(f"refusing an absolute path: {rel}")
    parts = rel.replace("\\", "/").split("/")
    if any(p in ("", ".", "..") for p in parts):
        raise FetchError(f"refusing an unsafe path: {rel}")
    return os.path.join(root, *parts)


def _get(net, url, sleep=time.sleep):
    check_url(url)
    delay = 1.0
    for attempt in range(RETRIES + 1):
        try:
            return net.get(url, {"User-Agent": USER_AGENT})
        except FetchError:
            if attempt == RETRIES or "HTTP 404" in str(sys.exc_info()[1]):
                raise
            sleep(delay)
            delay *= 2


def _json(net, url):
    try:
        return json.loads(_get(net, url).decode("utf-8"))
    except ValueError:
        raise FetchError(f"not JSON: {url}") from None


def _ids(lst):
    return [("model", m["id"], m) for m in lst.get("models", [])] + \
           [("texture", t["id"], t) for t in lst.get("textures", [])]


def plan_files(lst, net, res="2k"):
    """[{id, path, url, size, md5}] for every file to fetch. Raises FetchError naming an id that doesn't resolve."""
    plan = []
    for kind, aid, _ in _ids(lst):
        try:
            files = _json(net, f"{API}/files/{aid}")
        except FetchError as e:
            raise FetchError(f"{aid}: {e}") from None
        if kind == "model":
            g = files.get("gltf", {}).get(res, {}).get("gltf")
            if not g:
                raise FetchError(f"{aid}: no {res} glTF")
            plan.append(dict(id=aid, path=f"models/{aid}/{os.path.basename(g['url'])}", url=g["url"],
                             size=g["size"], md5=g["md5"]))
            for rel, f in g.get("include", {}).items():
                plan.append(dict(id=aid, path=f"models/{aid}/{rel}", url=f["url"], size=f["size"], md5=f["md5"]))
        else:
            maps = 0
            for key, by_res in files.items():
                if key in SKIP_MAPS or not isinstance(by_res, dict):
                    continue
                fmt = next((by_res.get(res, {})[f] for f in FORMATS if f in by_res.get(res, {})), None)
                if fmt is None:
                    continue
                maps += 1
                plan.append(dict(id=aid, path=f"textures/{aid}/{os.path.basename(fmt['url'])}", url=fmt["url"],
                                 size=fmt["size"], md5=fmt["md5"]))
            if not maps:
                raise FetchError(f"{aid}: no {res} texture maps")
    for f in plan:
        check_url(f["url"])
        safe_join("/", f["path"])
    return plan


def _verified(path, f):
    if not os.path.isfile(path) or os.path.getsize(path) != f["size"]:
        return False
    h = hashlib.md5()
    with open(path, "rb") as fh:
        for chunk in iter(lambda: fh.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest() == f["md5"]


def _download(net, out, f):
    path = safe_join(out, f["path"])
    os.makedirs(os.path.dirname(path), exist_ok=True)
    part = path + ".part"
    last = None
    for _ in range(2):              # a transfer that arrives damaged gets one more try
        data = _get(net, f["url"])
        if len(data) != f["size"]:
            last = f"size {len(data)} != {f['size']}"
        elif hashlib.md5(data).hexdigest() != f["md5"]:
            last = "md5 mismatch"
        else:
            with open(part, "wb") as fh:
                fh.write(data)
            os.replace(part, path)
            return
    if os.path.exists(part):
        os.remove(part)
    raise FetchError(last)


def _credits(lst, net):
    out = []
    for kind, aid, entry in _ids(lst):
        info = _json(net, f"{API}/info/{aid}")
        c = {"id": aid, "type": kind, "name": info.get("name", aid), "authors": sorted(info.get("authors", {})),
             "licence": "CC0", "url": f"https://polyhaven.com/a/{aid}"}
        for k in ("role", "note"):
            if k in entry:
                c[k] = entry[k]
        out.append(c)
    return out


def _out_ok(out):
    if not os.path.exists(out):
        return True
    names = set(os.listdir(out))
    return not names or MARKER in names


def main(argv=None, net=None):
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--list", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--res", default="2k")
    ap.add_argument("--dry-run", action="store_true")
    a = ap.parse_args(argv)
    net = net or UrllibNet()
    out = os.path.abspath(a.out)
    if not _out_ok(out):
        print(f"refusing {out}: it isn't empty and wasn't made by this script")
        return 2
    lst = json.load(open(a.list))
    plan = plan_files(lst, net, a.res)
    total = sum(f["size"] for f in plan)
    n_ids = len(_ids(lst))
    print(f"{n_ids} assets resolve: {len(plan)} files, {total / 1e6:.1f} MB")
    if a.dry_run:
        for kind, aid, _ in _ids(lst):
            files = [f for f in plan if f["id"] == aid]
            print(f"  {kind:7} {aid:32} {len(files):3} files {sum(f['size'] for f in files) / 1e6:7.1f} MB")
        return 0
    os.makedirs(out, exist_ok=True)
    open(os.path.join(out, MARKER), "w").write("made by fetch_polyhaven.py\n")
    report = {"assets": n_ids, "files": len(plan), "bytes": total, "verified_already": 0, "downloaded": 0,
              "failed": []}
    for i, f in enumerate(plan, 1):
        path = safe_join(out, f["path"])
        if _verified(path, f):
            report["verified_already"] += 1
            continue
        try:
            _download(net, out, f)
            report["downloaded"] += 1
        except FetchError as e:
            report["failed"].append({"path": f["path"], "url": f["url"], "error": str(e)})
            print(f"  FAILED {f['path']}: {e}")
        if i % 25 == 0:
            print(f"  {i}/{len(plan)} files")
    credits = _credits(lst, net)
    with open(os.path.join(out, "credits_polyhaven.json"), "w") as fh:
        json.dump(credits, fh, indent=2)
    with open(os.path.join(out, "fetch_report.json"), "w") as fh:
        json.dump(report, fh, indent=2)
    print(f"verified {report['verified_already'] + report['downloaded']}/{len(plan)} files "
          f"({report['downloaded']} downloaded, {report['verified_already']} already there), "
          f"{len(report['failed'])} failed")
    return 1 if report["failed"] else 0


if __name__ == "__main__":
    sys.exit(main())
