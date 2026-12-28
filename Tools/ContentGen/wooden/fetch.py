import json, sys, os, urllib.request
from concurrent.futures import ThreadPoolExecutor
src, out = sys.argv[1], sys.argv[2]
v = json.load(open(src)); wood = v["wood"] if isinstance(v, dict) else [x for x in v if x["id"] == "wood"][0]
def get(u):
    return urllib.request.urlopen(urllib.request.Request(u, headers={"User-Agent": "game-content-tool/1.0"}), timeout=60).read()
def one(a):
    if not a.replace("_", "").isalnum(): return a, "bad name"
    try:
        f = json.loads(get("https://api.polyhaven.com/files/" + a))
        for key, tag in (("Diffuse", "diff"), ("Rough", "rough"), ("nor_gl", "nor")):
            u = f.get(key, {}).get("1k", {}).get("jpg", {}).get("url", "")
            p = os.path.join(out, a + "_" + tag + ".jpg")
            if u.startswith("https://dl.polyhaven.org/") and not os.path.exists(p):
                open(p, "wb").write(get(u))
        return a, "ok"
    except Exception as e:
        return a, str(e)
with ThreadPoolExecutor(6) as pool:
    res = list(pool.map(one, wood["assets"]))
print(len(res), [r for r in res if r[1] != "ok"])
