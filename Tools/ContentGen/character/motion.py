"""Pictures in Blender of poses the game's own movement code made (dotnet run --project Tools/Verification/Tests -- --dump-poses poses.json).
Run: python motion.py -- BODY.npz WORKDIR TEXDIR OUTDIR POSES.json [view=side|back|front|game|top] [level=0] [samples=8] [size=420x640] [names...]
A name may end in * (walk*). All pictures of one run are put side by side in OUTDIR/VIEW_TAG.png."""
import fnmatch
import json
import os
import pickle
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np  # noqa: E402

import build  # noqa: E402
import chains as C  # noqa: E402
import poses as P  # noqa: E402
import preview as V  # noqa: E402
import shoes  # noqa: E402
import skeleton as S  # noqa: E402

U = P.TO_UNITY
K = np.array([0, 0, shoes.SOLE])


def matrices(rig, frame):
    """Per bone the 4x4 that moves its resting points (Blender axes, soles at 0 after the lift) to the frame's pose."""
    out = []
    for n, at, q in zip(rig.names, frame["at"], frame["turn"]):
        m = np.eye(4)
        m[:3, :3] = U.T @ P.quat(q) @ U
        m[:3, 3] = U.T @ np.array(at) - m[:3, :3] @ rig.head[n]
        out.append(m)
    return np.array(out)


def weapon(frame):
    if frame.get("weapon") != "baseball_bat":
        return
    g = P.grips("baseball_bat")["main"]
    grip = np.eye(4)
    grip[:3, :3], grip[:3, 3] = P.quat(g["rotation"]), g["position"]
    hand = np.eye(4)
    hand[:3, :3], hand[:3, 3] = P.quat(frame["grip"][1]), frame["grip"][0]
    back = np.eye(4)
    back[:3, :3] = U.T
    V.bat_object(back @ hand @ np.linalg.inv(grip))


VIEWS = {"side": ((4.2, -0.3, 1.1), (0, -0.15, 0.95), 32), "back": ((-0.9, 3.4, 1.6), (0, 0, 0.95), 32), "front": ((-1.6, -3.4, 1.35), (0, 0, 0.95), 32),
         "top": ((-0.8, 0.8, 3.6), (0, -0.2, 0.9), 34), "right": ((-4.2, -0.3, 1.1), (0, -0.15, 0.95), 32), "feet": ((1.5, -1.3, 0.45), (0, -0.05, 0.22), 40), "elbow": ((-1.3, 0.9, 1.75), (-0.1, -0.15, 1.3), 34), "shoulder": ((-0.75, 1.05, 1.62), (-0.16, -0.02, 1.36), 24), "hair": ((-1.0, 1.5, 1.6), (0, 0.05, 1.42), 26)}


def main():
    a = sys.argv[sys.argv.index("--") + 1:]
    rig, work, tex, out, file = S.Rig(a[0]), a[1], a[2], a[3], a[4]
    opt = dict(x.split("=", 1) for x in a[5:] if "=" in x)
    names = [x for x in a[5:] if "=" not in x] or ["*"]
    level, view = int(opt.get("level", 0)), opt.get("view", "side")
    size = tuple(int(x) for x in opt.get("size", "420x640").split("x"))
    os.makedirs(out, exist_ok=True)
    sys.modules["__main__"].Piece = build.Piece
    levels, _, _ = pickle.load(open(os.path.join(work, "built.pkl"), "rb"))
    C.add_bones(rig, pickle.load(open(os.path.join(work, "hair.pkl"), "rb"))[0])
    parts = [k for k in levels[level] if view != "eyes" or k == "body"]      # her own eyes see no head, hair or arms
    pieces = [p for k in parts for p in levels[level][k]]
    frames = [f for f in json.load(open(file)) if any(fnmatch.fnmatch(f["name"], n) for n in names)]
    done = []
    for f in frames:
        V.stage(opt.get("light", "studio"), int(opt.get("samples", 8)))
        mats = V.materials(tex)
        m = matrices(rig, f)
        V.put([p.posed(m) for p in pieces], mats)
        weapon(f)
        if view in ("game", "eyes"):
            at, q, fov = f["camera"]
            r = P.quat(q)
            at = np.array(at)
            place = (tuple(U.T @ at), tuple(U.T @ (at + r @ [0, 0, 1.0])), fov)
        else:
            place = VIEWS[view]
        path = os.path.abspath(os.path.join(out, f"{view}_{f['name']}.png"))
        V.shot(path, *place, size)
        done.append(path)
    from PIL import Image, ImageDraw
    sheet = Image.new("RGB", (size[0] * len(done), size[1]))
    for i, (f, p) in enumerate(zip(frames, done)):
        sheet.paste(Image.open(p).convert("RGB"), (i * size[0], 0))
        ImageDraw.Draw(sheet).text((i * size[0] + 6, 6), f["name"], fill=(255, 255, 0))
    sheet.save(os.path.join(out, f"{view}_{opt.get('tag', 'sheet')}.png"))


if __name__ == "__main__":
    main()
