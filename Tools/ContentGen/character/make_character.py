"""Makes the whole player character from nothing, stage by stage (about 25 minutes on four cores).
Run: python make_character.py MPFB_DATA WORKDIR OUTDIR [first stage]
MPFB_DATA is src/mpfb/data of the MPFB 2 repository (CC0 assets) at the commit named in Data/credits.json; needs the bpy, numpy,
scipy, opencv-python, scikit-image and pymeshlab packages. OUTDIR is Assets/Models/Character."""
import os
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))


def main():
    data, work, out = (os.path.abspath(p) for p in sys.argv[1:4])
    first = sys.argv[4] if len(sys.argv) > 4 else "body"
    body, tex = os.path.join(work, "body.npz"), os.path.join(work, "tex")
    os.makedirs(tex, exist_ok=True)
    stages = [("body", [data, body]), ("clothes", [data, body, work, "both", "8"]), ("wear", [data, body, work]), ("skinparts", [data, body, work]),
              ("skin", [body, work, tex, "both", "2048"]), ("eyes", [data, body, work, tex]), ("garments", [body, work, tex, "2048"]),
              ("hair", [body, work, tex]), ("build", [body, work, tex, out])]
    names = [n for n, _ in stages]
    for name, args in stages[names.index(first):]:
        print("==", name, flush=True)
        subprocess.run([sys.executable, "-B", os.path.join(HERE, name + ".py"), "--", *args], check=True)


if __name__ == "__main__":
    main()
