# scatter_logs.py - picks the random spots of the two giant logs in Data/Rooms/WoodenRoom.logs.json, always the same ones for a seed.
#   python scatter_logs.py [seed]
# A spot counts when nothing is nearer than CLEAR metres (walls, furniture, the other logs), it is further than FROM_START from
# where you start, and a person (60 cm wide) can still walk from the start to the desk and right round every log.
# Coordinates are the study's: x right, y away from the door.
import json, math, os, random, sys

CLEAR, FROM_START, START, DESK, PERSON = 0.45, 1.0, (0.0, 1.2), (0.1, 7.15), 0.32
X, Y = (-4.13, 3.63), (0.0, 7.49)   # wall panels, shelf counter; the open end of the floor is at y = -1.5
here = os.path.dirname(os.path.abspath(__file__))
project = os.path.join(here, "../../../Assets")
logs_path = os.path.join(project, "_Project/Data/Rooms/WoodenRoom.logs.json")
load = lambda path: json.load(open(path, encoding="utf-8"))


def boxes():
    """What stands on the floor: (x0, x1, y0, y1)."""
    out = [(-4.25, -3.69, 5.5, 7.65)]   # the cabinet under the swords is part of the room itself
    for p in load(os.path.join(project, "_Project/Rooms/Wooden/layout.json")):
        if p["z"] > 0.3: continue
        m = load(os.path.join(project, "Models/Modelled/%s/%s.model.json" % (p["id"], p["id"])))
        lo, hi = m["boundsMin"], m["boundsMax"]
        out.append((p["x"] + lo["x"], p["x"] + hi["x"], p["y"] + lo["z"], p["y"] + hi["z"]))
    return out


def outline(log):
    """Points down the middle of a log, and how far its wood reaches from them."""
    if not log["lies"]: return [(log["x"], log["y"])], log["radius"]
    half, a = 0.5 * log["length"], math.radians(log["yaw"])
    n = 40
    return [(log["x"] + math.cos(a) * half * (2 * i / n - 1), log["y"] + math.sin(a) * half * (2 * i / n - 1)) for i in range(n + 1)], log["radius"]


def room_round(log, others, things):
    """The narrowest gap beside it (m); the way to the start is counted as FROM_START - CLEAR shorter."""
    points, r = outline(log)
    gap = 1e9
    for x, y in points:
        gap = min(gap, x - X[0], X[1] - x, y - Y[0], Y[1] - y, math.hypot(x - START[0], y - START[1]) - (FROM_START - CLEAR))
        for x0, x1, y0, y1 in things: gap = min(gap, math.hypot(max(x0 - x, 0, x - x1), max(y0 - y, 0, y - y1)))
        for px, py, pr in others: gap = min(gap, math.hypot(px - x, py - y) - pr)
    return gap - r


def walkable(spots, things):
    """Can you get from the start to the desk and to four places round every log?"""
    s, solid = 0.1, [(x, y, outline(l)[1]) for l in spots for x, y in outline(l)[0]]
    def free(x, y):
        return X[0] + PERSON <= x <= X[1] - PERSON and Y[0] <= y <= Y[1] and all(
            math.hypot(max(x0 - x, 0, x - x1), max(y0 - y, 0, y - y1)) >= PERSON for x0, x1, y0, y1 in things) and all(
            math.hypot(px - x, py - y) >= pr + PERSON for px, py, pr in solid)
    cell = lambda x, y: (round(x / s), round(y / s))
    seen, todo = {cell(*START)}, [cell(*START)]
    while todo:
        i, j = todo.pop()
        for n in ((i + 1, j), (i - 1, j), (i, j + 1), (i, j - 1)):
            if n not in seen and free(n[0] * s, n[1] * s): seen.add(n); todo.append(n)
    near = lambda x, y, far: any(math.hypot(i * s - x, j * s - y) <= far for i, j in seen)
    if not near(*DESK, 0.15): return False
    for l in spots:
        r, a, half = l["radius"] + 0.5, math.radians(l["yaw"]), 0.5 * l["length"] if l["lies"] else 0
        for along, across in ((half * 0.5, r), (-half * 0.5, r), (half * 0.5, -r), (-half * 0.5, -r)):
            if not near(l["x"] + math.cos(a) * along - math.sin(a) * across, l["y"] + math.sin(a) * along + math.cos(a) * across, 0.35): return False
    return True


def main():
    seed = int(sys.argv[1]) if len(sys.argv) > 1 else 34
    logs = load(logs_path)["logs"]
    rng, things = random.Random(seed), boxes()
    fixed = [l for l in logs if not l.get("look")]
    for tries in range(100000):
        spots = []
        for log in (l for l in logs if l.get("look")):
            rest = [(x, y, outline(l)[1]) for l in fixed + spots for x, y in outline(l)[0]]
            for _ in range(60):
                spot = dict(log, x=round(rng.uniform(*X), 2), y=round(rng.uniform(*Y), 2), yaw=rng.randrange(180))
                if room_round(spot, rest, things) >= CLEAR: spots.append(spot); break
            else: break
        if len(spots) < 2 or not walkable(fixed + spots, things): continue
        for s in spots:
            rest = [(x, y, outline(o)[1]) for o in fixed + spots if o is not s for x, y in outline(o)[0]]
            print("%-16s x %5.2f  y %5.2f  yaw %3d  narrowest gap %.2f m" % (s["name"], s["x"], s["y"], s["yaw"], room_round(s, rest, things)))
        print("seed %d, try %d: copy these into %s" % (seed, tries + 1, os.path.normpath(logs_path)))
        return
    sys.exit("nothing fits with %.2f m clear" % CLEAR)


main()
