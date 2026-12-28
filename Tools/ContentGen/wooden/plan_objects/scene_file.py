# scene_file.py - reads what stands where out of the saved game scene (WoodenRoom.unity), for the plan's pictures.
# The scene is the truth: the builder pushes overlapping things apart, so layout.json is not quite what you see in the game.
# Room coordinates, as in layout.json: x to the right, y ahead of the start, z up. Unity's are (-x, z, -y).
import json, os, re, struct
HERE = os.path.dirname(os.path.abspath(__file__))
KIT = os.path.normpath(os.path.join(HERE, "../../../.."))
SCENE = os.path.join(KIT, "Assets/_Project/Rooms/Wooden/WoodenRoom.unity")
ITEMS = os.path.join(KIT, "Assets/Models/Modelled")


def docs():
    text = open(SCENE, encoding="utf-8").read()
    out = {}
    for d in re.split(r"\n--- ", text)[1:]:
        m = re.match(r"!u!(\d+) &(-?\d+)", d)
        if m: out[m.group(2)] = (int(m.group(1)), d)
    return out


def items(all_docs=None):
    """Every breakable in the scene: id, x, y, z, yaw, scale."""
    names = {}
    for i in os.listdir(ITEMS):
        p = os.path.join(ITEMS, i, i + ".model.json")
        if i.startswith("wd_") and os.path.exists(p): names[json.load(open(p))["displayName"]] = i
    yaw = {}
    for p in json.load(open(os.path.join(KIT, "Assets/_Project/Rooms/Wooden/layout.json"))):
        yaw.setdefault(p["id"], []).append(p)
    out = []
    for kind, d in (all_docs or docs()).values():
        if kind != 1001: continue
        mods = {}
        for m in re.finditer(r"propertyPath: ([^\n]+)\n\s+value: ([^\n]*)", d): mods.setdefault(m.group(1), m.group(2))
        name = mods.get("m_Name")
        if name not in names or "m_LocalPosition.x" not in mods: continue
        if names[name] not in yaw: continue                                    # made for the room since: WoodenRoom.objects.json has them
        u = [float(mods["m_LocalPosition." + a]) for a in "xyz"]
        e = dict(id=names[name], x=-u[0], y=-u[2], z=u[1], scale=float(mods.get("m_LocalScale.x", 1)))
        near = min(yaw[e["id"]], key=lambda p: abs(p["scale"] - e["scale"]) * 100 + abs(p["x"] - e["x"]) + abs(p["y"] - e["y"]))
        e["yaw"] = near["yaw"]; e["moved"] = [e["x"] - near["x"], e["y"] - near["y"], e["z"] - near["z"]]
        out.append(e)
    return out


def _mat(q, p, s):
    x, y, z, w = q
    r = [[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
         [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
         [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]]
    return [[r[i][j] * s[j] for j in range(3)] + [p[i]] for i in range(3)] + [[0, 0, 0, 1]]


def _mul(a, b): return [[sum(a[i][k] * b[k][j] for k in range(4)) for j in range(4)] for i in range(4)]


def meshes(all_docs=None):
    """The meshes saved inside the scene (stone floor, logs): name -> [(room-space vertices, uvs, triangles)]."""
    D = all_docs or docs()
    num = r"(-?[\d.]+(?:e-?\d+)?)"
    def vec(d, key, n):
        m = re.search(key + r": \{" + ", ".join(a + ": " + num for a in "xyzw"[:n]) + r"\}", d)
        return [float(v) for v in m.groups()]
    transform_of = {}
    for i, (kind, d) in D.items():
        if kind == 4 and "m_LocalPosition" in d: transform_of[re.search(r"m_GameObject: \{fileID: (-?\d+)", d).group(1)] = i
    def world(tid):
        kind, d = D[tid]
        if "m_LocalPosition" not in d: return _mat((0, 0, 0, 1), (0, 0, 0), (1, 1, 1))
        m = _mat(vec(d, "m_LocalRotation", 4), vec(d, "m_LocalPosition", 3), vec(d, "m_LocalScale", 3))
        up = re.search(r"m_Father: \{fileID: (-?\d+)", d).group(1)
        return _mul(world(up), m) if up in D else m
    out = {}
    for kind, d in D.values():
        if kind != 33: continue
        go = re.search(r"m_GameObject: \{fileID: (-?\d+)", d).group(1)
        mesh = re.search(r"m_Mesh: \{fileID: (-?\d+)", d).group(1)
        if mesh not in D or go not in transform_of: continue
        e = D[mesh][1]; name = re.search(r"m_Name: (.*)", e).group(1)
        n = int(re.search(r"m_VertexCount: (\d+)", e).group(1)); raw = bytes.fromhex(re.search(r"_typelessdata: (\S+)", e).group(1))
        idx = bytes.fromhex(re.search(r"m_IndexBuffer: (\S+)", e).group(1)); step = len(raw) // n
        ch = re.findall(r"- stream: \d+\n\s+offset: (\d+)\n\s+format: (\d+)\n\s+dimension: (\d+)", e)
        uv_at = int(ch[4][0]) if ch[4][2] != "0" and ch[4][1] == "0" else None
        W = world(transform_of[go]); vs, uvs = [], []
        for k in range(n):
            p = struct.unpack_from("<3f", raw, k * step)
            u = [sum(W[i][j] * p[j] for j in range(3)) + W[i][3] for i in range(3)]
            vs.append((-u[0], -u[2], u[1]))
            uvs.append(struct.unpack_from("<2f", raw, k * step + uv_at) if uv_at is not None else (0, 0))
        t = struct.unpack("<%dH" % (len(idx) // 2), idx)
        # Unity winds the other way round; (-x, z, -y) turns the hand once more, so the order flips
        out.setdefault(name, []).append((vs, uvs, [(t[i], t[i + 1], t[i + 2]) for i in range(0, len(t), 3)]))
    return out


if __name__ == "__main__":
    D = docs()
    for e in items(D):
        far = max(abs(v) for v in e["moved"])
        print("%-18s x %6.2f y %6.2f z %5.2f yaw %4.0f%s" % (e["id"], e["x"], e["y"], e["z"], e["yaw"], "   moved %.2f m by the builder" % far if far > 0.02 else ""))
    for n, l in meshes(D).items():
        for v, _, t in l:
            print("mesh %-32s %5d tris  x %.2f..%.2f  y %.2f..%.2f  z %.2f..%.2f" % ((n, len(t)) + sum(((min(p[i] for p in v), max(p[i] for p in v)) for i in range(3)), ())))
