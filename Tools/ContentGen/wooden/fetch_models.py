import json, sys, os, urllib.request
from concurrent.futures import ThreadPoolExecutor
out = sys.argv[1]
def get(u):
    assert u.startswith("https://dl.polyhaven.org/") or u.startswith("https://api.polyhaven.com/")
    return urllib.request.urlopen(urllib.request.Request(u, headers={"User-Agent": "game-content-tool/1.0"}), timeout=120).read()
def save(root, rel, u):
    p = os.path.realpath(os.path.join(root, rel))
    assert p.startswith(os.path.realpath(root) + os.sep)
    if not os.path.exists(p):
        os.makedirs(os.path.dirname(p), exist_ok=True)
        open(p, "wb").write(get(u))
def one(a):
    try:
        g = json.loads(get("https://api.polyhaven.com/files/" + a))["gltf"]["1k"]["gltf"]
        root = os.path.join(out, a); os.makedirs(root, exist_ok=True)
        save(root, a + ".gltf", g["url"])
        for rel, f in g["include"].items(): save(root, rel, f["url"])
        return a, "ok"
    except Exception as e:
        return a, repr(e)
with ThreadPoolExecutor(6) as pool:
    print([r for r in pool.map(one, sys.argv[2:]) if r[1] != "ok"])
