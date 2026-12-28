# unicorn.py - the winged unicorn, a wooden walking toy 1.2 m tall with brass gears: the model for build_objects.py.
# (plan_objects/unicorn.py is the concept its pictures were made from.)
# Drawn with x forward, y to its left, z up, in metres before SCALE; its right side (-y) is the open one. At the end it is
# turned to face -y, the front of every item. The road wheels turn everything, by tooth count: a leg or a wing is a "swing"
# that follows one of the gears (GearTrain.Swing), so there are no push rods.
import math
import bpy, bmesh
from mathutils import Matrix, Vector
from mathutils.geometry import tessellate_polygon
try: import breaklib as bl, shapes as S
except ImportError: bl = S = None         # print_unicorn.py only needs the outlines, and runs without Blender

M = 0.010                                  # gear module: a gear of T teeth has a pitch radius of T * M / 2
SCALE = 0.96
WHEEL_R = 0.060
TAU = math.tau
GAP = 0.0002
OAK, DARK = "oak_veneer_02", "walnut_veneer"


def spline(pts, n):
    """A smooth closed line through the points."""
    out, k = [], len(pts)
    for i in range(k):
        a, b, c, d = (Vector(pts[(i + j) % k]) for j in (-1, 0, 1, 2))
        for s in range(n):
            t = s / n
            out.append(tuple(0.5 * ((2 * b) + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3)))
    return out


BODY = [(-.385, .70), (-.33, .775), (-.24, .805), (-.10, .792), (.02, .797), (.11, .825), (.175, .885), (.225, .965), (.285, 1.045), (.35, 1.092),
        (.415, 1.082), (.47, 1.035), (.53, .955), (.588, .875), (.612, .835), (.597, .80), (.555, .795), (.50, .825), (.445, .852), (.405, .845),
        (.385, .80), (.362, .735), (.340, .665), (.318, .595), (.28, .525), (.20, .465), (.08, .445), (-.06, .447), (-.19, .475), (-.29, .515), (-.365, .565), (-.405, .635)]
TRUNK = [(-.375, .70), (-.32, .765), (-.24, .793), (-.10, .780), (.02, .785), (.115, .815), (.182, .880), (.226, .945), (.27, .985), (.325, .975), (.365, .925),
         (.375, .855), (.358, .78), (.338, .70), (.318, .625), (.29, .545), (.20, .477), (.08, .457), (-.06, .459), (-.19, .487), (-.285, .525), (-.355, .575), (-.392, .64)]
WINDOW = [(-.275, .70), (-.20, .752), (-.02, .762), (.08, .775), (.15, .815), (.20, .875), (.243, .930), (.285, .940), (.318, .905), (.325, .84),
          (.306, .755), (.275, .68), (.220, .61), (.215, .54), (.15, .495), (.06, .482), (-.07, .482), (-.19, .505), (-.250, .560), (-.262, .63)]
CHEEK = [(.381, .955), (.40, 1.025), (.45, 1.03), (.50, .97), (.555, .895), (.56, .845), (.50, .85), (.44, .872), (.397, .895)]
ARCH = [(-.120, .500), (-.02, .500), (.100, .500), (.108, .415), (.118, .27), (.150, .12), (.157, .062), (.140, .042), (.123, .060), (.120, .12),
        (.090, .26), (.050, .365), (-.02, .395), (-.080, .365), (-.112, .26), (-.140, .12), (-.143, .060), (-.160, .042), (-.177, .062), (-.170, .12), (-.150, .27), (-.128, .415)]


# ---- the machine -------------------------------------------------------------------------------------------------------

def meet(p, a, q, b, side):
    """The point a from p and b from q, on one side of the line between them."""
    d = math.dist(p, q); k = (a * a - b * b + d * d) / (2 * d); h = math.sqrt(max(a * a - k * k, 0)) * side
    ux, uz = (q[0] - p[0]) / d, (q[1] - p[1]) / d
    return (p[0] + ux * k - uz * h, p[1] + uz * k + ux * h)


def next_to(p, t0, t1, deg):
    d = (t0 + t1) * M / 2
    return (p[0] + d * math.cos(math.radians(deg)), p[1] + d * math.sin(math.radians(deg)))


AXLE_R, AXLE_F, CRANK = (-.16, WHEEL_R), (.14, WHEEL_R), (-.02, .585)
I1 = next_to(AXLE_R, 10, 20, 80)
I2 = meet(I1, (20 + 19) * M / 2, CRANK, (19 + 22) * M / 2, -1)
FRONT, REAR = (CRANK[0] + .19, CRANK[1]), (CRANK[0] - .19, CRANK[1])
WING = next_to(CRANK, 22, 10, 72)
N1 = next_to(FRONT, 16, 8, 58); N2 = next_to(N1, 8, 8, 66); N3 = next_to(N2, 8, 8, 66)
TAIL = next_to(REAR, 16, 8, 128)
#         name          teeth centre  driven by       spokes
TRAIN = [("wheel_gear", 10, AXLE_R, None, 0), ("idler_1", 20, I1, "wheel_gear", 5), ("idler_2", 19, I2, "idler_1", 5),
         ("main_gear", 22, CRANK, "idler_2", 5), ("front_gear", 16, FRONT, "main_gear", 4), ("rear_gear", 16, REAR, "main_gear", 4),
         ("wing_gear", 10, WING, "main_gear", 0), ("neck_1", 8, N1, "front_gear", 0), ("neck_2", 8, N2, "neck_1", 0),
         ("neck_3", 8, N3, "neck_2", 0), ("tail_gear", 8, TAIL, "rear_gear", 0)]


def gear_angles():
    """How far each gear is turned as modelled, so that every tooth stands in a gap."""
    out, info = {}, {t[0]: t for t in TRAIN}
    for name, teeth, at, by, _ in TRAIN:
        if by is None: out[name] = 0.0; continue
        t0, p = info[by][1], info[by][2]
        phi = math.atan2(at[1] - p[1], at[0] - p[0])
        out[name] = phi + math.pi - math.pi / teeth - (out[by] - phi) * t0 / teeth
    return out


# ---- the legs ----------------------------------------------------------------------------------------------------------

UPPER_F = [(0, .056, .056), (.08, .056, .050), (.18, .034, .032), (.27, .026, .025)]
LOWER_F = [(0, .026, .024), (.06, .020, .020), (.14, .0155, .0165), (.205, .021, .022)]
UPPER_H = [(0, .072, .082), (.09, .070, .078), (.19, .036, .046), (.28, .024, .029)]
LOWER_H = [(0, .024, .031), (.06, .020, .025), (.15, .0165, .018), (.225, .021, .023)]
LEGS = {"front": dict(hip=(.262, .600), up=.300, low=.245, knee=1, upper=UPPER_F, lower=LOWER_F),
        "hind": dict(hip=(-.300, .610), up=.305, low=.250, knee=-1, upper=UPPER_H, lower=LOWER_H)}
HOOF = [(.016, .010), (.022, -.022), (.040, -.052), (.054, -.086), (-.014, -.086), (-.021, -.055), (-.018, -.018), (-.014, .010)]
GAIT = {("front", -1): .10, ("front", 1): .60, ("hind", -1): .84, ("hind", 1): .34}
STRIDE = TAU * WHEEL_R * 16 / 10            # how far it goes in one turn of the leg gears, before SCALE
CLEAR = 0.004                               # the hooves pass this far over the floor: its wheels carry it


def swung(p, a):
    """A point of a leg that hangs straight down, once the leg is swung forward by a."""
    return (p[0] * math.cos(a) - p[1] * math.sin(a), p[0] * math.sin(a) + p[1] * math.cos(a))


def leg_pose(which, phase, flat=None):
    """The two bones' angles at a phase of the step, 0..1: half of it on the floor going back, half in the air going forward.
    'flat': the shin's angle at which the hoof stands level."""
    L = LEGS[which]; hip = L["hip"]; phase %= 1.0; half = STRIDE / 4
    if phase < .5: x, up = half - 4 * half * phase, 0.0
    else:
        t = (phase - .5) * 2
        x, up = -half + 2 * half * (0.5 - 0.5 * math.cos(math.pi * t)), 0.075 * math.sin(math.pi * t)
    x += hip[0] + (0 if which == "front" else -.015)
    z = 0.092 + up
    for _ in range(12):                    # the lowest point of the hoof is where the step says
        fet = (x, z)
        d = min(math.dist(hip, fet), L["up"] + L["low"] - 1e-4)
        knee = meet(hip, L["up"], fet, L["low"], L["knee"])
        a, b = math.atan2(knee[0] - hip[0], hip[1] - knee[1]), math.atan2(fet[0] - knee[0], knee[1] - fet[1])
        if flat is None: break
        z += CLEAR + up - (z + min(swung(p, b - flat)[1] for p in HOOF))
    return a, b, knee, fet


def limb(rows, length):
    """A leg board from (down, front half-width, back half-width) rows, as an outline hanging from (0, 0)."""
    rows = [(d * length / rows[-1][0], a, b) for d, a, b in rows]; f = [(a, -d) for d, a, _ in rows]; b = [(-c, -d) for d, _, c in rows][::-1]
    top, bottom = rows[0], rows[-1]
    return spline([(0, -top[0] + top[1] * .95)] + f + [(0, -bottom[0] - bottom[1] * .85)] + b, 2)


# ---- shapes ------------------------------------------------------------------------------------------------------------

def board(name, line, holes, y0, y1, mat, edge=0.0):
    """A flat board standing in the x-z plane from y0 to y1, its edges broken by 'edge'."""
    def area(r): return sum(r[i - 1][0] * r[i][1] - r[i][0] * r[i - 1][1] for i in range(len(r)))

    def inset(ring, by, hole):
        ring = ring if (area(ring) > 0) != hole else ring[::-1]              # wood lies to the left of the line
        out = []
        for i, p in enumerate(ring):
            a, b = Vector(ring[i - 1]), Vector(ring[(i + 1) % len(ring)])
            t = (b - a).normalized()
            out.append((p[0] - t.y * by, p[1] + t.x * by))
        return ring, out
    bm = bmesh.new()
    rings = [inset(r, edge, k > 0) for k, r in enumerate([line] + list(holes))]
    caps = [r[1] for r in rings] if edge else [r[0] for r in rings]
    levels = [(y0, True), (y0 + edge, False), (y1 - edge, False), (y1, True)] if edge else [(y0, True), (y1, True)]
    verts = [[[bm.verts.new((x, y, z)) for x, z in (caps[k] if cap else rings[k][0])] for k in range(len(rings))] for y, cap in levels]
    flat0, flat1 = [v for r in verts[0] for v in r], [v for r in verts[-1] for v in r]
    for a, b, c in tessellate_polygon([[Vector((x, z, 0)) for x, z in r] for r in caps]):
        bm.faces.new((flat0[a], flat0[b], flat0[c])); bm.faces.new((flat1[a], flat1[c], flat1[b]))
    for lo, hi in zip(verts, verts[1:]):
        for r0, r1 in zip(lo, hi):
            for i in range(len(r0)):
                j = (i + 1) % len(r0)
                bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
    return S.obj_from_bm(name, bm, [mat])


def circle(x, z, r, n): return [(x + r * math.cos(TAU * i / n), z + r * math.sin(TAU * i / n)) for i in range(n)]


def leaf(root, tip, w, bend, n=6):
    r, t = Vector(root), Vector(tip); d = t - r; side = Vector((-d.y, d.x)).normalized(); a, b = [], []
    for i in range(n + 1):
        f = i / n; mid = r + d * f + side * bend * d.length * math.sin(math.pi * f)
        tan = (d + side * bend * d.length * math.pi * math.cos(math.pi * f)).normalized(); nn = Vector((-tan.y, tan.x))
        half = w * (math.sin(math.pi * min(1, .16 + f * .84)) ** .75 + .04) * (1 if f < .5 else 1 - (f - .5) * .35)
        a.append(tuple(mid + nn * half)); b.append(tuple(mid - nn * half))
    return a + b[::-1]


def unicorn(M_):
    import build_objects as B
    oak, dark = B.wood(M_, OAK, "wd_desk"), B.wood(M_, DARK, "wd_bench")
    br, st = B.brass(), B.steel()
    green = M_.make("Stain_Green", (0.020, 0.125, 0.108), roughness=0.45)      # the room's accent, #1C4D48, a little lighter so it reads as green in the shade
    objs, parts, swings = [], [], []

    def part(ob, name, material, **how):
        S.tag_part(ob, name)
        objs.append(ob); parts.append(dict(name=name, material=material, **how))
        return ob
    shape = spline(BODY, 2)
    trunk, window = spline(TRUNK, 2), spline(WINDOW, 2)
    def solid(): return board("body_solid", shape, [], -.0351, .0351, oak)       # what stands on the body ends where it begins

    # five boards, glued face to face: the middle one is cut out round the gears; behind them a dark one; the right side is open
    middle = board("middle", shape, [], -.0120, .0120, oak)
    room = {t[0]: (t[2], t[1] * M / 2 + .92 * M + .006) for t in TRAIN}
    for name, teeth, at, by, _ in TRAIN:
        S.cut(middle, S.cylinder("hole", room[name][1], .06, (at[0], -.03, at[1]), "Y", oak, segs=14))
        if by is None: continue
        # where two holes meet, no razor-thin tips: they would break off, and count as touching the gears
        (p, a), (q, b) = room[name], room[by]
        d = Vector((q[0] - p[0], q[1] - p[1])); k = (a * a - b * b + d.length ** 2) / (2 * d.length); h = math.sqrt(max(a * a - k * k, 0)) + .007
        d.normalize(); n = Vector((-d.y, d.x)); c = Vector(p) + d * k
        S.cut(middle, board("tip", [tuple(c + d * i * .016 + n * j * h) for i, j in ((-1, -1), (1, -1), (1, 1), (-1, 1))], [], -.03, .03, oak))
    x, z = room["wing_gear"][0]
    S.cut(middle, board("tip", [(x - .055, z + .030), (x + .055, z + .030), (x + .055, z + .1), (x - .055, z + .1)], [], -.03, .03, oak))
    for name, o in zip(("middle", "rump"), sorted(bl.islands(middle), key=lambda o: -S_volume(o))):      # the wing gear parts it in two
        part(B.grain(o, 0), name, "Oak")
    part(B.grain(board("left", shape, [], .0120 + GAP, .0340, dark), 0), "left", "Oak")
    part(B.grain(board("right", shape, [window], -.0340, -.0120 - GAP, oak, .003), 0), "right", "Oak")
    part(B.grain(board("side", trunk, [], .0340 + GAP, .0560, oak, .004), 0), "side", "Oak")
    part(B.grain(board("frame", trunk, [window], -.0560, -.0340 - GAP, oak, .004), 0), "frame", "Oak")
    for s, tag in ((1, "l"), (-1, "r")):
        y = sorted((s * (.0340 + GAP), s * .0490))
        cheek = B.grain(board("cheek", spline(CHEEK, 2), [], y[0], y[1], oak, .004), 0)
        eye = S.cylinder("eye", .0095, .004, (.478, s * .0485, .948), "Y" if s > 0 else "-Y", br, segs=12)
        S.uv_box(eye, .1)
        part(bl.join([cheek, eye], "cheek_" + tag), "cheek_" + tag, "Oak", whole=True)
        # the undercarriage: an arched board each side carries the axles
        y = sorted((s * .0125, s * .0300))
        arch = board("arch", spline(ARCH, 2), [circle(x, z, .0072, 8) for x, z in (AXLE_R, AXLE_F)], y[0], y[1], oak)
        S.cut(arch, solid())
        part(B.grain(arch, 2), "arch_" + tag, "Oak")

    # the gears, each with its steel pin; the first one is on the rear axle
    on = dict(axis=(0, -1, 0))
    turned = gear_angles()
    for name, teeth, at, by, spokes in TRAIN:
        line, holes = B.gear_lines(teeth, M, spokes, .020)
        holes = [[h[i] for i in (0, 2, 4, 6, 7, 9)] for h in holes]              # fewer points: there are eleven gears
        g = B.plate(name, B.turned(line, turned[name], at), [B.turned(h, turned[name], at) for h in holes], -.0060, .0060, br)
        reach = (-.0560, .0560) if by is None else (-.0115, .0120)
        pin = S.cylinder("pin", .0065, reach[1] - reach[0], (at[0], reach[0], at[1]), "Y", st, segs=8)
        g = bl.join([g, pin], name)
        S.uv_box(g, .1)
        part(g, name, "Brass", whole=True, moves={"rollRadius": round((teeth / 2 + .92) * M * SCALE, 5)},
             wheel=dict(on, centre=(at[0], 0, at[1]), teeth=teeth, driven_by=by, same_shaft=False))
    axle = S.cylinder("front_axle", .0065, .112, (AXLE_F[0], -.0560, AXLE_F[1]), "Y", st, segs=8)
    S.uv_box(axle, .1)
    part(axle, "front_axle", "Steel", whole=True, moves={"rollRadius": .0062}, wheel=dict(on, centre=(AXLE_F[0], 0, AXLE_F[1]), teeth=0, driven_by=None))
    for (x, z), on_axle, tag in ((AXLE_R, "wheel_gear", "rear"), (AXLE_F, "front_axle", "front")):
        for s, side in ((1, "l"), (-1, "r")):
            holes = [[(x + r * math.cos(a), z + r * math.sin(a)) for r, a in [(.043, TAU * j / 4 + .20 + (TAU / 4 - .40) * i / 3) for i in range(4)]
                      + [(.019, TAU * (j + 1) / 4 - .42 - (TAU / 4 - .84) * i) for i in range(2)]] for j in range(4)]
            y = sorted((s * .0440, s * .0560))
            w = board("wheel", circle(x, z, WHEEL_R, 20), holes, y[0], y[1], br)
            S.uv_box(w, .1)
            part(w, f"road_{tag}_{side}", "Brass", whole=True, moves={"rollRadius": round(WHEEL_R * SCALE, 5)},
                 wheel=dict(on, centre=(x, 0, z), teeth=0, driven_by=on_axle, same_shaft=True, on_floor=True))

    # the legs: thigh and shin follow their gear. The hoof is one with the shin.
    steps = 24
    for (which, side), start in GAIT.items():
        L, tag = LEGS[which], f"{which}_{'l' if side > 0 else 'r'}"
        flat = leg_pose(which, .25)[1]
        a0, b0, knee, fet = leg_pose(which, start, flat)
        poses = [leg_pose(which, start + k / steps, flat) for k in range(steps)]
        y = sorted((side * .0600, side * .0730))
        thigh = B.grain(board("thigh", [(L["hip"][0] + p[0], L["hip"][1] + p[1]) for p in (swung(q, a0) for q in limb(L["upper"], L["up"]))], [], y[0], y[1], oak, .003), 2)
        pin = S.cylinder("pin", .0110, .0200, (L["hip"][0], side * (.0560 + GAP), L["hip"][1]), "Y" if side > 0 else "-Y", br, segs=8)
        S.uv_box(pin, .1)
        part(bl.join([thigh, pin], "thigh_" + tag), "thigh_" + tag, "Oak", swing="thigh_" + tag)
        y = sorted((side * .0732, side * .0860))
        shin = B.grain(board("shin", [(knee[0] + p[0], knee[1] + p[1]) for p in (swung(q, b0) for q in limb(L["lower"], L["low"]))], [], y[0], y[1], oak), 2)
        y = sorted((side * .0660, side * .0960))
        hoof = B.grain(board("hoof", [(fet[0] + p[0], fet[1] + p[1]) for p in (swung(q, b0 - flat) for q in HOOF)], [], y[0], y[1], dark), 2)
        S.union(shin, hoof)
        pin = S.cylinder("pin", .0095, .0170, (knee[0], side * .0732, knee[1]), "Y" if side > 0 else "-Y", br, segs=8)
        S.uv_box(pin, .1)
        part(bl.join([shin, pin], "shin_" + tag), "shin_" + tag, "Oak", swing="shin_" + tag)
        gear = "front_gear" if which == "front" else "rear_gear"
        swings.append(dict(name="thigh_" + tag, centre=(L["hip"][0], 0, L["hip"][1]), axis=(0, -1, 0), driven_by=gear, carried_by=None,
                           angles=[math.degrees(a0 - p[0]) for p in poses]))
        swings.append(dict(name="shin_" + tag, centre=(knee[0], 0, knee[1]), axis=(0, -1, 0), driven_by=gear, carried_by="thigh_" + tag,
                           angles=[math.degrees((b0 - p[1]) - (a0 - p[0])) for p in poses]))

    # mane, tail, ears and horn
    crest = [(.100, .808), (.150, .856), (.193, .918), (.240, .986), (.300, 1.050)]
    for i, (x, z) in enumerate(crest):
        a, ln, y = math.radians(196 + 5 * i), .150 + .012 * i, (-.014, .014, 0)[i % 3]
        s = board("mane", leaf((x + .03, z - .012), (x + ln * math.cos(a), z - ln * .42 + ln * math.sin(a) * .2), .027, -.20, 5), [], y - .0065, y + .0065, green)
        S.cut(s, solid())
        part(S.uv_box(s, .3) or s, f"mane_{i}", "Oak", whole=True)
    for i, (tip, bend) in enumerate((((-.60, .275), -.20), ((-.645, .345), -.23), ((-.545, .245), -.15))):
        y = (0, .0135, -.0135)[i]
        s = board("tail", leaf((-.370, .712 - .006 * i), tip, .030, bend, 8), [], y - .0065, y + .0065, green)
        S.cut(s, solid())
        part(S.uv_box(s, .3) or s, f"tail_{i}", "Oak", whole=True)
    for s, tag in ((1, "l"), (-1, "r")):
        e = board("ear", leaf((.352, 1.070), (.345, 1.165), .018, .10, 5), [], s * .021 - .005, s * .021 + .005, oak)
        S.cut(e, solid())
        part(B.grain(e, 2), "ear_" + tag, "Oak", whole=True)
    rings, segs, bm = 9, 10, bmesh.new()
    loops = []
    for i in range(rings):
        f = i / (rings - 1); r = (.0200 * (1 - f) ** .9 + .0022) * (1.12 if i % 2 else 1.0)      # turned, with a bead every other ring
        loops.append([bm.verts.new((r * math.cos(TAU * j / segs), r * math.sin(TAU * j / segs), .215 * f)) for j in range(segs)])
    for a, b in zip(loops, loops[1:]):
        for j in range(segs): bm.faces.new((a[j], a[(j + 1) % segs], b[(j + 1) % segs], b[j]))
    bm.faces.new(loops[0][::-1]); bm.faces.new(loops[-1])
    horn = S.obj_from_bm("horn", bm, [oak])
    aim = Vector((math.cos(math.radians(52)), 0, math.sin(math.radians(52))))
    horn.data.transform(Matrix.Translation((.428, 0, 1.050)) @ aim.to_track_quat("Z", "Y").to_matrix().to_4x4())
    S.cut(horn, solid())
    part(B.grain(horn, 2), "horn", "Oak", whole=True)
    horn_points = [tuple(v.co) for v in horn.data.vertices]

    # the wings: an arm on its hinge along the back, and eight feathers in two layers under it. Drawn raised by the middle of the beat.
    W, rest, swing = .80, math.radians(24), 36.0
    arm = spline([(0, -.045), (.10, -.072), (.22, -.080), (.33, -.056), (.405, -.004), (.385, .024), (.30, .030), (.20, .030), (.10, .036), (0, .045)], 2)
    feathers = [((.375, .000), 12, .340), ((.358, .010), 26, .352), ((.332, .012), 40, .345), ((.298, .012), 53, .325),
                ((.252, .012), 66, .300), ((.196, .012), 78, .275), ((.138, .012), 87, .255), ((.080, .012), 93, .235)]
    wing_points = {}
    for s, tag in ((1, "l"), (-1, "r")):
        o, u = Vector((0, s * .046, .793)), Vector((0, s * math.cos(rest), math.sin(rest)))
        v, n = Vector((-1, 0, 0)), Vector((0, -s * math.sin(rest), math.cos(rest)))
        T = Matrix(((u.x, n.x, v.x, o.x), (u.y, n.y, v.y, o.y), (u.z, n.z, v.z, o.z), (0, 0, 0, 1)))
        pts = wing_points[tag] = []

        def flat_board(name, line, t0, t1, mat, edge=0.0, along=0):
            b = board(name, [(p[0] * W, p[1] * W) for p in line], [], t0, t1, mat, edge)
            B.grain(b, along)
            b.data.transform(T)
            if s < 0: b.data.flip_normals()
            pts.extend(tuple(w.co) for w in b.data.vertices)
            return b
        a = flat_board("arm", arm, -.0060, .0060, dark)
        rod = S.cylinder("hinge", .0090, .100, (-.05, s * .046, .793), "X", br, segs=10)
        S.uv_box(rod, .1)
        part(bl.join([a, rod], "wing_" + tag), "wing_" + tag, "Oak", whole=True, swing="wing_" + tag)
        for i, (root, deg, ln) in enumerate(feathers):
            c = math.radians(deg); d = (math.cos(c), math.sin(c)); nn = (-d[1], d[0]); half = .034
            line = [(root[0] + d[0] * ln * f + nn[0] * half * h, root[1] + d[1] * ln * f + nn[1] * half * h)
                    for f, h in ((-.06, .55), (.40, 1.0), (.75, .97), (.95, .50), (.95, -.50), (.75, -.97), (.40, -1.0), (-.06, -.55))]
            t = -.0062 if i % 2 == 0 else -.0109
            part(flat_board("feather", line, t - .0045, t, oak, along=0 if deg < 45 else 2), f"feather_{tag}{i}", "Oak", whole=True, swing="wing_" + tag)
        swings.append(dict(name="wing_" + tag, centre=tuple(o), axis=(-s, 0, 0), driven_by="wing_gear", carried_by=None,
                           angles=[swing * math.sin(TAU * k / 16) for k in range(16)]))

    ob = S.join("wd_unicorn", objs)
    neck = [(.11, .80), (.33, .70), (.385, .80), (.60, .80), (.612, .835), (.588, .875), (.415, 1.085), (.35, 1.095), (.2, .95)]
    shells = [S.box_shell("wd_unicorn_Shell_0", (-.42, -.088, 0), (.37, .088, .45)), S.box_shell("wd_unicorn_Shell_1", (-.39, -.057, .45), (.33, .057, .79)),
              S.hull_shell("wd_unicorn_Shell_2", [(x, y, z) for x, z in neck for y in (-.045, .045)]),
              S.hull_shell("wd_unicorn_Shell_3", wing_points["l"], 120), S.hull_shell("wd_unicorn_Shell_4", wing_points["r"], 120),
              S.hull_shell("wd_unicorn_Shell_5", horn_points, 120)]
    turn = Matrix.Scale(SCALE, 4) @ Matrix(((0, 1, 0, 0), (-1, 0, 0, 0), (0, 0, 1, 0), (0, 0, 0, 1)))       # forward becomes -y, its left +x
    for o in [ob] + shells: o.data.transform(turn); o.data.update()
    for w in [p["wheel"] for p in parts if "wheel" in p] + swings:
        w["centre"], w["axis"] = tuple(turn @ Vector(w["centre"])), tuple((turn.to_3x3() @ Vector(w["axis"])).normalized())
    return dict(ob=ob, parts=parts, shells=shells,
                machine=dict(jolt_spin=0.0, slowing=120.0, road_wheel=WHEEL_R * SCALE, walk_speed=0.35, swings=swings))


def S_volume(ob):
    bm = bmesh.new(); bm.from_mesh(ob.data); v = abs(bm.calc_volume()); bm.free()
    return v
