# print_unicorn.py - the winged unicorn as a push-along toy 20 cm tall, for a home 3D printer: one STL per part, in mm,
# lying as it should be printed, in Builds/wd_unicorn/.      python print_unicorn.py      (pip install bpy shapely trimesh manifold3d mapbox_earcut scipy networkx)
# The body, the gear train and the wings are the game model's (unicorn.py). In the game a sum moves its legs and wings; here
# a crank pin on each side of the leg gears runs in a slot in the leg, and a cam lifts each wing, which falls back by itself.
# The script turns the finished toy through a whole step and stops if two parts run into each other.
import math, os, sys
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [os.path.join(HERE, "..", "blender"), HERE]
sys.dont_write_bytecode = True
import numpy as np, trimesh
from shapely import affinity as af
from shapely.geometry import LineString, Point, Polygon, box
from shapely.ops import unary_union
import unicorn as U

OUT = os.path.join(HERE, "..", "..", "..", "Builds", "wd_unicorn")
K = 164.0                                       # mm for each metre of the drawing: 200 mm to the tip of the horn
MOD = U.M * K                                   # 1.64 mm
FIT, RUN = 0.10, 0.25                           # gap on each side: pressed or glued together, and running
GAP, PLATE, GEAR = 6.6, 4.0, 4.0                # between the two sides of the body; how thick a side is, and a gear
IN, SKIN = GAP / 2, GAP / 2 + PLATE             # y of a side's inner and outer face
BED = 220.0
PEG = 2.5                                       # radius of the pegs
SHAFT = box(-2.5, -2.5, 2.5, 2.5).intersection(Point(0, 0).buffer(3.2))       # a square bar, its corners rounded
HOLE = SHAFT.buffer(FIT, join_style=2)
CRANK_R, CRANK_T, LEG_T, LEG_Y = 5.0, 4.0, 4.0, SKIN + 4.7
P = {t[0]: (t[2][0] * K, t[2][1] * K) for t in U.TRAIN}
AXLE_F = (U.AXLE_F[0] * K, U.AXLE_F[1] * K)
WHEEL_R = U.WHEEL_R * K
poly = lambda pts: Polygon([(x * K, z * K) for x, z in pts]).buffer(0)
at = lambda g, p: af.translate(g, p[0], p[1])
disc = lambda p, r, n=24: Point(p).buffer(r, n)


def gear(teeth):
    """An involute gear, cut the way a rack would cut it, so small ones are undercut as they must be. A gap points along +x."""
    r, a = teeth * MOD / 2, math.tan(math.radians(22.5))
    half = math.pi * MOD / 4 + .13                                  # the cutter's half width at the pitch line: 0.13 mm of play on each flank
    deep, high = 1.2 * MOD, 1.3 * MOD
    tool = Polygon([(-deep, -half + a * deep), (high, -half - a * high), (high, half + a * high), (-deep, half - a * deep)])
    gap = unary_union([af.rotate(af.translate(tool, r, s), -math.degrees(s / r), origin=(0, 0)) for s in np.linspace(-1.3, 1.3, 61) * math.pi * MOD])
    body = Point(0, 0).buffer(r + MOD, 48)
    return body.difference(unary_union([af.rotate(gap, 360 * k / teeth, origin=(0, 0)) for k in range(teeth)])).buffer(0).simplify(.01)


def spokes(g, teeth, hub):
    """Openings in the big gears: lighter, quicker to print, and you see through them."""
    rim = teeth * MOD / 2 - 1.2 * MOD - 2.6
    if rim - hub < 4: return g
    ring = Point(0, 0).buffer(rim).difference(Point(0, 0).buffer(hub))
    bars = unary_union([af.rotate(box(0, -1.6, rim + 2, 1.6), 72 * k, origin=(0, 0)) for k in range(5)])
    return g.difference(ring.difference(bars).buffer(-.6).buffer(.6))


def slab(shape, y0, y1):
    """Extrudes a drawing (x, z) from y0 to y1, standing up as in the toy."""
    shapes = [shape] if shape.geom_type == "Polygon" else sorted(shape.geoms, key=lambda s: -s.area)[:1]
    m = trimesh.creation.extrude_polygon(shapes[0], y1 - y0)
    m.apply_transform([[1, 0, 0, 0], [0, 0, -1, y1], [0, 1, 0, 0], [0, 0, 0, 1]])
    return m


def rod(p, q, r, n=24):
    m = trimesh.creation.cylinder(r, segment=[p, q], sections=n)
    return m


def add(*m): return trimesh.boolean.union(m, engine="manifold")
def sub(a, *m): return trimesh.boolean.difference([a, *m], engine="manifold")


def turn_y(deg, c=(0, 0)):
    """Clockwise seen from the open side: the way a wheel turns when the toy rolls forward."""
    return trimesh.transformations.rotation_matrix(math.radians(deg), (0, 1, 0), (c[0], 0, c[1]))


# ---- the parts, each standing where it belongs ---------------------------------------------------------------------------

parts, moves, tell, used = {}, {}, {}, {}                 # name -> mesh; how it moves; (file, how many, which way up)


def part(name, mesh, file, up, move=None):
    assert mesh.is_watertight and mesh.volume > 0, name
    parts[name], moves[name], used[name] = mesh, move, file
    tell.setdefault(file, [name, 0, up]); tell[file][1] += 1


ratio, first = {}, {}
for name, teeth, _, by, _ in U.TRAIN:
    if by is None: ratio[name] = 1.0; first[name] = 0.0; continue
    t0 = next(t[1] for t in U.TRAIN if t[0] == by)
    p, q = P[by], P[name]; phi = math.degrees(math.atan2(q[1] - p[1], q[0] - p[0]))
    ratio[name] = -ratio[by] * t0 / teeth
    # a gap of the driving gear and a tooth of this one meet on the line between them (angles anticlockwise in the drawing)
    first[name] = phi + 180 - 180 / teeth - (first[by] - phi) * t0 / teeth
# A crank's pin, and a cam's thick side, point along a side of the square bar, so one file fits both ends and both pairs of
# legs. A gear may go in a tooth further round: these turns bring the pins nearest to where the step wants them.
want = {"front_gear": 90, "rear_gear": -90, "wing_gear": -90}
turn = {}
for n, deg in want.items():
    teeth = next(t[1] for t in U.TRAIN if t[0] == n)
    off, j, k = min((abs((first[n] + 360 * j / teeth + 90 * k - deg + 180) % 360 - 180), j, k) for j in range(teeth) for k in range(4))
    first[n] += 360 * j / teeth; turn[n] = first[n] + 90 * k
    print(f"PIN of {n}: {off:.1f} degrees from where the step wants it")
G0 = IN - .5 - GEAR                             # the gears run half a millimetre from the closed side, which is on the left (+y)
on_shaft = {"wheel_gear", "front_gear", "rear_gear", "wing_gear"}
flat_gears = {}
for name, teeth, _, by, _ in U.TRAIN:
    g = gear(teeth)
    flat_gears[name] = at(af.rotate(g, first[name], origin=(0, 0)), P[name])
    square = name in on_shaft
    g = spokes(g, teeth, 6.0).difference(HOLE if square else Point(0, 0).buffer(PEG + RUN))
    m = slab(at(af.rotate(g, first[name], origin=(0, 0)), P[name]), G0, G0 + GEAR)
    if not square: m = add(m, slab(disc(P[name], 4.0).difference(disc(P[name], PEG + RUN)), G0 + GEAR - .01, G0 + GEAR + .35))   # a collar that keeps the teeth off the side
    part(name, m, f"gear_{teeth}" + ("_square" if square else ""), "-y", ("gear", name))

# the sides
body, trunk, window, arch = poly(U.spline(U.BODY, 5)), poly(U.spline(U.TRUNK, 5)), poly(U.spline(U.WINDOW, 5)), poly(U.spline(U.ARCH, 5))
arch = arch.union(unary_union([disc(p, 6.5) for p in (P["wheel_gear"], AXLE_F)]))
for p in (P["idler_1"], P["idler_2"]): arch = arch.union(disc(p, 5.5))
ear = poly(U.leaf((.352, 1.050), (.345, 1.165), .020, .10, 8))
shafts = [P[n] for n in ("wheel_gear", "front_gear", "rear_gear", "wing_gear")] + [AXLE_F]
hips = {w: (U.LEGS[w]["hip"][0] * K, U.LEGS[w]["hip"][1] * K) for w in U.LEGS}
posts = [(-42.3, 125.0), (-58.9, 104.7), (54.5, 152.8), (13.6, 71.0)]
busy = unary_union([disc(P[t[0]], (t[1] / 2 + 1) * MOD + .8) for t in U.TRAIN])
for p in posts: assert disc(p, 3.6).distance(busy) > 0 and body.union(arch).contains(disc(p, 3.6)), ("a post stands in a gear's way", p)
seat = 132.4                                                    # the wings' saddle sits in a notch in the back
saddle_x = (P["wing_gear"][0] - 18.5, P["wing_gear"][0] + 18.5)
body = body.difference(box(saddle_x[0] - .2, seat, saddle_x[1] + .2, 160))
left = body.union(arch).union(ear)
left = left.difference(unary_union([disc(p, 3.2 + RUN) for p in shafts] + [disc(P[t[0]], PEG + .02) for t in U.TRAIN if t[0] not in on_shaft] + [disc(p, PEG + .02) for p in hips.values()]))
m = slab(left, IN, SKIN)
for p in posts: m = add(m, slab(disc(p, 3.6), -IN, IN + .01), slab(disc(p, PEG - FIT), -SKIN, -IN + .01))
part("body_left", m, "body_left", "+y")
frame = trunk.difference(window).union(arch)
for n, to in (("front_gear", hips["front"]), ("rear_gear", hips["hind"]), ("wing_gear", (P["wing_gear"][0], 131.0))):       # arms that carry the shafts across the open side
    frame = frame.union(disc(P[n], 6.4)).union(LineString([P[n], to]).buffer(3.2))
frame = frame.intersection(body.union(arch)).difference(unary_union([disc(p, 3.2 + RUN) for p in shafts] + [disc(p, PEG + .02) for p in list(hips.values()) + posts])).buffer(-.3).buffer(.3)
part("body_right", slab(frame, -SKIN, -IN), "body_right", "-y")

# head, mane and tail fill the gap between the sides; the right side of the head is glued on
free = body.difference(busy).difference(unary_union([disc(p, 3.9) for p in posts]))
head = free.intersection(box(58, 120, 120, 200)).buffer(-.8).buffer(.8)
tip = np.array([math.cos(math.radians(52)), 0, math.sin(math.radians(52))]); foot = np.array([.428 * K, 0, 1.050 * K]) + tip * 3
cut = af.translate(af.rotate(box(-20, 0, 20, 40), 52 - 90, origin=(0, 0)), foot[0], foot[2])
dowel = rod(foot - tip * 7, foot + tip * 7, 1.0, 16)          # a bit of 1.75 mm filament holds the horn
part("head_core", sub(slab(head.difference(cut), -IN + .05, IN - .05), dowel), "head_core", "-y")
part("head_right", slab(body.union(ear).difference(trunk.buffer(.2)).intersection(box(50, 110, 120, 200)).buffer(-.5).buffer(.5), -SKIN, -IN), "head_right", "-y")
h = 32.0
horn = trimesh.creation.revolve([(0, 0)] + [((3.3 * (1 - f) ** .9 + .6) * (1.08 if i % 2 else 1), h * f) for i, f in enumerate(np.linspace(0, 1, 13))] + [(0, h)], sections=28)
part("horn", sub(horn, rod((0, 0, -1), (0, 0, 7), 1.0, 16)), "horn", "+z")
stand = np.eye(4); stand[:3, 2] = tip; stand[:3, 0] = (tip[2], 0, -tip[0]); stand[:3, 1] = np.cross(tip, stand[:3, 0]); stand[:3, 3] = foot
parts["horn"].apply_transform(stand)
hair = []
for i, (x, z) in enumerate([(.100, .808), (.150, .856), (.193, .918), (.240, .986), (.300, 1.050)]):
    a, ln = math.radians(196 + 5 * i), .150 + .012 * i
    hair.append(poly(U.leaf((x + .03, z - .012), (x + ln * math.cos(a), z - ln * .42 + ln * math.sin(a) * .2), .024, -.20, 10)))
crest = free.difference(body.buffer(-5.0)).intersection(Polygon([(24.5, 128), (52, 183), (30, 183), (15, 135)]))
mane = unary_union(hair + [crest]).difference(box(-50, 0, saddle_x[1] + .5, 143)).difference(busy).difference(unary_union([disc(p, 3.9) for p in posts])).difference(head.buffer(.3))
part("mane", slab(mane.buffer(-.5).buffer(.5), -IN + .05, IN - .05), "mane", "-y")
tail = unary_union([poly(U.leaf((-.352, .706), t, .027, b, 12)) for t, b in (((-.60, .275), -.20), ((-.645, .345), -.23), ((-.545, .245), -.15))])
part("tail", slab(tail.union(free.intersection(box(-68, 106, -52, 126))).difference(busy).difference(unary_union([disc(p, 3.9) for p in posts])).buffer(-.5).buffer(.5), -IN + .05, IN - .05), "tail", "-y")

# pegs, shafts and wheels
for t in U.TRAIN:
    if t[0] in on_shaft: continue
    p = P[t[0]]
    part("peg_" + t[0], add(slab(disc(p, 4.4), G0 - RUN - 1.7, G0 - RUN), slab(disc(p, PEG), G0 - RUN - .01, SKIN - .2)), "gear_peg", "-y")
short, long = SKIN + CRANK_T, SKIN + 6.2
for n, c, l in (("wheel_gear", P["wheel_gear"], short), ("front_axle", AXLE_F, short), ("front_gear", P["front_gear"], short), ("rear_gear", P["rear_gear"], short), ("wing_gear", P["wing_gear"], long)):
    lean = first.get(n, 0.0)
    part("shaft_" + n, slab(at(af.rotate(SHAFT, lean, origin=(0, 0)), c), -l, l), "shaft_long" if l == long else "shaft_short", "bar", ("gear", n) if n in ratio else ("wheel", c))
for n, c in (("rear", P["wheel_gear"]), ("front", AXLE_F)):
    for s, side in ((1, "l"), (-1, "r")):
        y = sorted((s * (SKIN + .3), s * (SKIN + .3 + 3.9)))
        mid = (y[0] + y[1]) / 2
        holes = unary_union([disc((c[0] + 6.3 * math.cos(a), c[1] + 6.3 * math.sin(a)), 1.4, 6) for a in [math.tau * k / 6 for k in range(6)]])
        rim, groove = disc(c, WHEEL_R, 40).difference(at(HOLE, c)).difference(holes), disc(c, WHEEL_R - .9, 40).difference(at(HOLE, c)).difference(holes)     # a groove for a rubber band
        part(f"wheel_{n}_{side}", add(slab(rim, y[0], mid - .9), slab(groove, mid - .95, mid + .95), slab(rim, mid + .9, y[1])), "wheel", "-y", ("wheel", c))

# the legs: a crank on each end of a leg gear's shaft; its pin runs in the slot of the leg
start = {("front", -1): turn["front_gear"], ("front", 1): turn["front_gear"] + 180, ("hind", -1): turn["rear_gear"], ("hind", 1): turn["rear_gear"] + 180}      # where the pin stands, degrees anticlockwise from forward
for (which, s), deg in start.items():
    n = "front_gear" if which == "front" else "rear_gear"; c, hip, side = P[n], hips[which], "l" if s > 0 else "r"
    y = sorted((s * (SKIN + .3), s * (SKIN + CRANK_T)))
    a = math.radians(deg); pin = (c[0] + CRANK_R * math.cos(a), c[1] + CRANK_R * math.sin(a))
    lean = first[n]
    m = slab(disc(c, 5.6).union(disc(pin, 3.4)).convex_hull.difference(at(af.rotate(HOLE, lean, origin=(0, 0)), c)), *y)
    y2 = sorted((s * (SKIN + CRANK_T - .01), s * (LEG_Y + LEG_T - .2)))
    m = add(m, slab(disc(pin, 2.1), *y2))
    part(f"crank_{which}_{side}", m, "crank", "in" if s > 0 else "in-", ("gear", n))
    # the leg, drawn half way through its swing: thigh, shin and hoof in one, and the arm with the slot, which points at the shaft
    L = U.LEGS[which]
    flat = U.leg_pose(which, .25)[1]; up, low, knee, fet = U.leg_pose(which, .25, flat)
    shape = [Polygon([(L["hip"][0] + q[0], L["hip"][1] + q[1]) for q in (U.swung(v, up) for v in U.limb(L["upper"], L["up"]))]),
             Polygon([(knee[0] + q[0], knee[1] + q[1]) for q in (U.swung(v, low) for v in U.limb(L["lower"], L["low"]))]).buffer(.004),
             Polygon([(fet[0] + q[0], fet[1] + q[1]) for q in U.HOOF])]
    shape = af.scale(unary_union([q.buffer(0) for q in shape]).buffer(.004).buffer(-.004), K, K, origin=(0, 0))
    v = np.array(c) - hip; d = np.linalg.norm(v); v /= d
    slot = LineString([hip + v * (d - CRANK_R - .6), hip + v * (d + CRANK_R + .6)]).buffer(2.1 + RUN)
    reach = math.degrees(math.asin(CRANK_R / d))
    def low_point(g): return min(af.rotate(g, r, origin=tuple(hip)).bounds[1] for r in np.linspace(-reach, reach, 21))
    leg = shape
    for _ in range(4): leg = af.scale(leg, 1, (hip[1] - 1.0) / (hip[1] - low_point(leg)), origin=tuple(hip))        # as long as clears the floor by 1 mm
    lowest = low_point(leg)
    leg = leg.union(LineString([hip, hip + v * (d + CRANK_R + .6)]).buffer(2.1 + RUN + 2.6)).buffer(0).simplify(.02)
    leg = leg.difference(slot).difference(disc(hip, PEG + RUN))
    y = sorted((s * LEG_Y, s * (LEG_Y + LEG_T)))
    m = slab(leg, *y)
    swing0 = math.degrees(math.atan2(pin[1] - hip[1], pin[0] - hip[0]) - math.atan2(v[1], v[0]))
    part(f"leg_{which}_{side}", m, f"leg_{which}", "-y", ("leg", n, c, tuple(hip), a, tuple(v)))
    y = sorted((s * (SKIN + .05), s * (LEG_Y - .25)))
    part(f"ring_{which}_{side}", slab(disc(hip, 4.4).difference(disc(hip, PEG + RUN)), *y), "hip_ring", "-y")
    e = LEG_Y + LEG_T + .3
    y, y2 = sorted((s * e, s * (e + 1.8))), sorted((s * (IN + .2), s * (e + .01)))
    part(f"hip_peg_{which}_{side}", add(slab(disc(hip, 4.4), *y), slab(disc(hip, PEG), *y2)), "hip_peg", "out" if s > 0 else "out-")
    print(f"LEG {which} {side}: swings {reach:.0f} degrees each way, its hoof passes {lowest:.1f} mm over the floor")

# the wings: hinged on a saddle on the back, lifted by a cam on each end of the wing gear's shaft
wx, wz = P["wing_gear"]
hz, hy = seat + 2.0 + 2.9, 2.95                                 # where the two hinges are
R_KNUCKLE, WING_T, FOLLOW, DROP, ECC = 2.6, 2.4, 7.4, 9.2, 2.5
UNDER = R_KNUCKLE - WING_T                                       # the wing's top is level with its hinge, so it prints lying on its back
rest = math.radians(-4)


def follower(b): return hy + FOLLOW * math.cos(b) + DROP * math.sin(b), hz + FOLLOW * math.sin(b) - DROP * math.cos(b)


cam_r = follower(rest)[1] + ECC - wz
base = box(saddle_x[0], seat, saddle_x[1], seat + 2.0)
m = slab(base, -SKIN, SKIN)
top = body.buffer(.15)
filler = box(saddle_x[0], 126, saddle_x[1], seat + .01).difference(top)
m = add(m, slab(filler.buffer(0) if filler.geom_type == "Polygon" else unary_union(filler), -SKIN, SKIN))
for x0, x1 in ((saddle_x[0], saddle_x[0] + 4.5), (saddle_x[1] - 4.5, saddle_x[1])):
    m = add(m, slab(box(x0, seat + 1.9, x1, hz + 2.9), -hy - 2.7, hy + 2.7))
    q = box(x0 if x0 < wx else x0 - 1.0, 122.5, x1 + (1.0 if x0 < wx else 0), seat + .5).difference(disc((wx, wz), 6 * MOD + 1.0)).difference(unary_union([disc(p, 4.0) for p in posts])).difference(busy)
    m = add(m, slab(q if q.geom_type == "Polygon" else max(q.geoms, key=lambda g: g.area), -IN + .1, IN - .1))
for s in (1, -1): m = sub(m, rod((saddle_x[0] - 1, s * hy, hz), (saddle_x[1] + 1, s * hy, hz), 1.05, 16))
part("wing_saddle", m, "wing_saddle", "-x")
W = .80 * K
arm = Polygon([(-v * W, u * W) for u, v in U.spline([(0, -.045), (.10, -.072), (.22, -.080), (.33, -.056), (.405, -.004), (.385, .024), (.30, .030), (.20, .030), (.10, .036), (0, .045)], 4)])
feathers, lines = [], []
for i, (root, deg, ln) in enumerate([((.375, .000), 12, .340), ((.358, .010), 26, .352), ((.332, .012), 40, .345), ((.298, .012), 53, .325), ((.252, .012), 66, .300), ((.196, .012), 78, .275), ((.138, .012), 87, .255), ((.080, .012), 93, .235)]):
    c = math.radians(deg); d = np.array([math.cos(c), math.sin(c)]); nn = np.array([-d[1], d[0]]); r0 = np.array(root)
    pts = [r0 + d * ln * f + nn * .033 * k for f, k in ((-.06, .55), (.40, 1), (.75, .97), (.95, .5), (1, 0), (.95, -.5), (.75, -.97), (.40, -1), (-.06, -.55))]
    feathers.append(Polygon([(-v * W, u * W) for u, v in pts])); lines.append(LineString([(-v * W, u * W) for u, v in (r0 + d * ln * .12, r0 + d * ln * .92)]).buffer(.35))
knuckle = (saddle_x[0] + 4.5 + .4, saddle_x[1] - 4.5 - .4)
plan = unary_union([arm] + feathers + [box(knuckle[0], 0, knuckle[1], 17)]).buffer(.4).buffer(-.4).intersection(box(-200, 0, 200, 200))
veins = unary_union(lines).difference(box(-200, -10, 200, 17))
for s, side in ((1, "l"), (-1, "r")):
    def lift(shape, z0, z1):                                     # drawn (x, how far out), standing level
        shapes = [shape] if shape.geom_type == "Polygon" else list(shape.geoms)
        ms = []
        for q in shapes:
            w = trimesh.creation.extrude_polygon(q, z1 - z0); w.apply_translation((0, 0, z0))
            if s < 0: w.apply_transform(np.diag([1, -1, 1, 1])); w.invert() if w.volume < 0 else None
            w.apply_translation((0, s * hy, hz)); ms.append(w)
        return ms
    w = lift(plan.difference(box(-200, -1, 200, 1.2)), UNDER, R_KNUCKLE)[0]
    w = add(w, rod((knuckle[0], s * hy, hz), (knuckle[1], s * hy, hz), R_KNUCKLE, 24), *lift(box(wx - 2.2, FOLLOW - 1.2, wx + 2.2, FOLLOW + 1.2), -DROP + 1.2, UNDER + .5))
    tipz = hz - DROP + 1.2
    w = add(w, rod((wx - 2.2, s * (hy + FOLLOW), tipz), (wx + 2.2, s * (hy + FOLLOW), tipz), 1.2, 16))
    w = sub(w, rod((knuckle[0] - 1, s * hy, hz), (knuckle[1] + 1, s * hy, hz), 1.05, 16), *lift(veins, UNDER - .1, UNDER + .5))      # grooves between the feathers' two halves
    part(f"wing_{side}", w, "wing_left" if s > 0 else "wing_right", "top", ("wing", s))
    y = sorted((s * (SKIN + .3), s * long))
    e0 = math.radians(turn["wing_gear"]); ecc = (wx + ECC * math.cos(e0), wz + ECC * math.sin(e0))      # both cams alike: the wings beat together
    part(f"cam_{side}", slab(disc(ecc, cam_r, 32).difference(at(af.rotate(HOLE, first["wing_gear"], origin=(0, 0)), (wx, wz))), *y), "cam", "-y", ("gear", "wing_gear"))


# ---- turn it, and look for parts that run into each other -----------------------------------------------------------------

def wing_angle(turned):
    """The wing rests on its cam: the angle at which the follower's round tip just touches it."""
    a = math.radians(turn["wing_gear"] - turned); cz = wz + ECC * math.sin(a); cx = wx + ECC * math.cos(a)
    top = max(cz + math.sqrt(max(cam_r ** 2 - (x - cx) ** 2, 0)) for x in np.linspace(wx - 2.2, wx + 2.2, 9))
    lo, hi = math.radians(-20), math.radians(60)
    for _ in range(40):
        mid = (lo + hi) / 2
        y, z = hy + FOLLOW * math.cos(mid) + (DROP - 1.2) * math.sin(mid), hz + FOLLOW * math.sin(mid) - (DROP - 1.2) * math.cos(mid)
        lo, hi = (mid, hi) if z - 1.2 < top + .02 else (lo, mid)
    return math.degrees(hi)


def place(name, wheel):
    """Where a part is once the wheels have turned this many degrees."""
    how = moves[name]
    if how is None: return np.eye(4)
    if how[0] == "gear": return turn_y(wheel * ratio[how[1]], P[how[1]])
    if how[0] == "wheel": return turn_y(wheel, how[1])
    if how[0] == "wing":
        return trimesh.transformations.rotation_matrix(math.radians(wing_angle(wheel * ratio["wing_gear"])) * how[1], (1, 0, 0), (0, how[1] * hy, hz))
    _, n, c, hip, a, v = how
    a -= math.radians(wheel * ratio[n]); pin = (c[0] + CRANK_R * math.cos(a), c[1] + CRANK_R * math.sin(a))
    now = math.atan2(pin[1] - hip[1], pin[0] - hip[0]) - math.atan2(v[1], v[0])
    return turn_y(-math.degrees(now), hip)


def overlap(a, b):
    lo, hi = np.maximum(a.bounds[0], b.bounds[0]), np.minimum(a.bounds[1], b.bounds[1])
    if (hi - lo < .02).any(): return 0.0
    m = trimesh.boolean.intersection([a, b], engine="manifold")
    return 0.0 if m.is_empty else abs(m.volume)


worst, beats = {}, []
for wheel in np.linspace(0, 576, 33)[:-1] + 3.0:                 # one whole turn of the leg gears
    now = {n: m.copy().apply_transform(place(n, wheel)) for n, m in parts.items()}
    beats.append(wing_angle(wheel * ratio["wing_gear"]))
    names = list(now)
    for i, a in enumerate(names):
        for b in names[i + 1:]:
            if moves[a] is None and moves[b] is None and wheel > 4: continue
            v = overlap(now[a], now[b])
            if v > worst.get((a, b), (0, 0))[0]: worst[(a, b)] = (v, wheel)
bad = {k: v for k, v in worst.items() if v[0] > .35}
print(f"WINGS beat from {min(beats):.0f} to {max(beats):.0f} degrees, {ratio['wing_gear'] / ratio['front_gear']:.1f} times in a step")
for (a, b), (v, w) in sorted(bad.items(), key=lambda t: -t[1][0]): print(f"HIT {a} and {b}: {v:.2f} mm3 at {w:.0f} degrees")

# ---- the files: each part lying down as it is printed -----------------------------------------------------------------------

LAY = {"+y": (1, 0, 0, -90), "-y": (1, 0, 0, 90), "in": (1, 0, 0, 90), "in-": (1, 0, 0, -90), "out": (1, 0, 0, -90), "out-": (1, 0, 0, 90), "top": (1, 0, 0, 180), "-x": (0, 1, 0, -90)}
os.makedirs(OUT, exist_ok=True)
for f in os.listdir(OUT):
    if f.endswith(".stl"): os.remove(os.path.join(OUT, f))
def like(a, b):
    """Is b the same solid as a, turned about its own axis or turned over? Compares what neither turn changes."""
    return abs(a.volume - b.volume) < .5 and np.allclose(np.sort(a.principal_inertia_components), np.sort(b.principal_inertia_components), rtol=.01)


for name, file in used.items():
    if not like(parts[tell[file][0]], parts[name]): sys.exit(f"{name} is not the part in {file}.stl")
grams = 0
for file, (name, count, up) in tell.items():
    m = parts[name].copy()
    if up == "+z": m.apply_transform(np.linalg.inv(stand))
    elif up == "bar": m.apply_transform(turn_y(first.get(name[6:], 0.0), (0, 0)))
    else: m.apply_transform(trimesh.transformations.rotation_matrix(math.radians(LAY[up][3]), LAY[up][:3]))
    size = m.extents
    if size[1] > size[0]: m.apply_transform(trimesh.transformations.rotation_matrix(math.pi / 2, (0, 0, 1)))
    m.apply_translation((-m.bounds.mean(0)[0], -m.bounds.mean(0)[1], -m.bounds[0][2]))
    area = m.area_faces[(m.face_normals[:, 2] < -.99) & (m.triangles_center[:, 2] < .05)].sum()
    ok = m.is_watertight and max(m.extents[:2]) < BED - 10
    m.export(os.path.join(OUT, file + ".stl")); grams += m.volume * count * 1.24e-3
    print(f"FILE {file:16s} x{count}  {m.extents[0]:6.1f} x {m.extents[1]:5.1f} x {m.extents[2]:5.1f} mm  on the bed {area:6.0f} mm2  {'ok' if ok else 'BAD'}")
whole = trimesh.util.concatenate([m for m in parts.values()])
print(f"TOY {len(parts)} parts, {len(tell)} files, {grams:.0f} g if solid, {whole.extents[0]:.0f} long, {whole.extents[1]:.0f} wide, {whole.bounds[1][2]:.0f} mm tall")
if "--show" in sys.argv: trimesh.util.concatenate([m.copy().apply_transform(place(n, 60)) for n, m in parts.items()]).export(sys.argv[-1])
sys.exit(1 if bad else 0)
