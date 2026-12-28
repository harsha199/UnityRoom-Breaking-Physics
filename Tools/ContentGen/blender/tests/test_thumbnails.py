# Checks the weapon-menu thumbnails in the kit (Part 2 Task 0.1): a transparent background and a weapon that fills the card.
# Run: python3 -I Tools/ContentGen/blender/tests/test_thumbnails.py   (needs Pillow; no Blender)
import glob, os, sys

from PIL import Image

KIT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "..", ".."))


def check(path):
    im = Image.open(path).convert("RGBA")
    w, h = im.size
    a = im.getchannel("A")
    problems = []
    for (x0, y0) in ((0, 0), (w - 16, 0), (0, h - 16), (w - 16, h - 16)):
        if a.crop((x0, y0, x0 + 16, y0 + 16)).getextrema()[1] != 0:
            problems.append("corner at (%d, %d) is not transparent" % (x0, y0))
    box = a.point(lambda v: 255 if v > 8 else 0).getbbox()
    if box is None:
        problems.append("empty picture")
    else:
        span = max(box[2] - box[0], box[3] - box[1]) / float(max(w, h))
        if span < 0.70:
            problems.append("the weapon spans only %.0f%% of the card" % (span * 100))
    return problems


def main():
    files = sorted(glob.glob(os.path.join(KIT, "Assets", "Models", "**", "*_thumb.png"), recursive=True))
    failed = 0
    if len(files) < 18:   # 18 weapons; the stones and balls have one per variant
        print("FAIL  expected at least 18 thumbnails, found %d" % len(files))
        failed += 1
    for f in files:
        p = check(f)
        print(("FAIL  " if p else "PASS  ") + os.path.basename(f) + ("  " + "; ".join(p) if p else ""))
        failed += bool(p)
    print("%d passed, %d failed" % (len(files) + (len(files) < 18) - failed, failed))
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
