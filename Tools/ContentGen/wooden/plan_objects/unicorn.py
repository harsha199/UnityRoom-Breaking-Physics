# unicorn.py - the concept of the winged unicorn: every board, feather, axle and gear as its own object. For the plan's
# pictures only; the game model is built through ../../blender when the owner says go.
# Its own axes: x forward, y to its left, z up, metres. The open side is its right (-y). One angle turns everything: pose(turn).
import math
import bpy, bmesh
from mathutils import Matrix, Vector

M = 0.005                                  # gear module, so a gear of T teeth has a pitch radius of T * M / 2
SCALE = 0.96                               # 1.25 m as drawn, 1.2 m to the tip of the horn
WHEEL_R = 0.060
OPEN = -1


def spline(pts, n=7):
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
WINDOW = [(-.335, .69), (-.28, .742), (-.15, .757), (-.02, .762), (.08, .775), (.15, .815), (.20, .875), (.243, .930), (.285, .940), (.318, .905), (.325, .84),
          (.306, .755), (.290, .67), (.262, .575), (.18, .507), (.06, .482), (-.07, .482), (-.19, .510), (-.28, .552), (-.338, .62)]
CHEEK = [(.375, .955), (.40, 1.025), (.45, 1.03), (.50, .97), (.555, .895), (.56, .845), (.50, .85), (.44, .872), (.395, .895)]


def poly_mesh(name, outline, holes, thick, bevel):
    cu = bpy.data.curves.new(name, "CURVE"); cu.dimensions = "2D"; cu.fill_mode = "BOTH"
    cu.extrude = max(thick / 2 - bevel, 1e-5); cu.bevel_depth = bevel; cu.bevel_resolution = 1; cu.offset = -bevel
    for line in [outline] + list(holes):
        sp = cu.splines.new("POLY"); sp.points.add(len(line) - 1); sp.use_cyclic_u = True
        for p, q in zip(sp.points, line): p.co = (q[0], q[1], 0, 1)
    tmp = bpy.data.objects.new(name, cu); bpy.context.scene.collection.objects.link(tmp)
    me = bpy.data.meshes.new_from_object(tmp.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    bpy.data.objects.remove(tmp); bpy.data.curves.remove(cu); me.name = name
    return me


class Kit:
    """Holds the parts: each knows its kind, where it belongs and which way it goes when the thing is taken apart."""
    def __init__(self, mats): self.m, self.parts, self.root = mats, [], None

    def add(self, me, mat, kind, base=None, apart=(0, 0, 0), smooth=35):
        me.materials.clear(); me.materials.append(self.m[mat])
        for p in me.polygons: p.use_smooth = True
        o = bpy.data.objects.new("uni_" + kind, me); bpy.context.scene.collection.objects.link(o)
        if smooth:
            me.set_sharp_from_angle(angle=math.radians(smooth)) if hasattr(me, "set_sharp_from_angle") else None
        self.parts.append(dict(o=o, kind=kind, base=base or Matrix.Identity(4), apart=Vector(apart), turn=Matrix.Identity(4)))
        return self.parts[-1]

    def plate(self, outline, y, thick, mat, kind, holes=(), bevel=0.0012, at=(0, 0), apart=(0, 0, 0)):
        """A board standing in the x-z plane with its middle at y; 'at' is its pivot, in x and z."""
        me = poly_mesh(kind, [(x - at[0], z - at[1]) for x, z in outline], [[(x - at[0], z - at[1]) for x, z in h] for h in holes], thick, bevel)
        me.transform(Matrix.Rotation(math.pi / 2, 4, "X"))          # (x, y, z) -> (x, -z, y)
        return self.add(me, mat, kind, Matrix.Translation((at[0], y, at[1])), apart)

    def rod(self, p, q, r, mat, kind, apart=(0, 0, 0), seg=20, head=0.0):
        p, q = Vector(p), Vector(q); d = q - p
        bm = bmesh.new(); bmesh.ops.create_cone(bm, cap_ends=True, segments=seg, radius1=r, radius2=r, depth=d.length)
        if head:
            for s in (-1, 1):
                h = bmesh.ops.create_cone(bm, cap_ends=True, segments=seg, radius1=r * head, radius2=r * head, depth=r * 1.1)
                bmesh.ops.translate(bm, verts=h["verts"], vec=(0, 0, s * d.length / 2))
        me = bpy.data.meshes.new(kind); bm.to_mesh(me); bm.free()
        return self.add(me, mat, kind, Matrix.Translation((p + q) / 2) @ d.to_track_quat("Z", "Y").to_matrix().to_4x4(), apart)


def circle(x, z, r, n=28): return [(x + r * math.cos(math.tau * i / n), z + r * math.sin(math.tau * i / n)) for i in range(n)]


def gear_lines(teeth, spokes=5):
    r, tau = teeth * M / 2, math.tau
    tip, root = r + 0.92 * M, r - 1.15 * M
    line = []
    for i in range(teeth):
        c = tau * i / teeth; w = tau / teeth
        for f, rad in ((-.36, root), (-.27, r - .35 * M), (-.115, tip), (.115, tip), (.27, r - .35 * M), (.36, root)):
            line.append((rad * math.cos(c + f * w), rad * math.sin(c + f * w)))
    holes = []
    hub, rim = max(0.013, 0.24 * r), root - max(0.006, 0.12 * r)
    if rim - hub > 0.012:
        for k in range(spokes):
            a0, a1 = tau * k / spokes, tau * (k + 1) / spokes
            g0, g1 = 0.0048 / hub, 0.0048 / rim           # half a spoke's width, as an angle
            outer = [(rim * math.cos(a), rim * math.sin(a)) for a in [a0 + g1 + (a1 - a0 - 2 * g1) * i / 10 for i in range(11)]]
            if a1 - a0 - 2 * g0 > 0.1: inner = [(hub * math.cos(a), hub * math.sin(a)) for a in [a1 - g0 - (a1 - a0 - 2 * g0) * i / 5 for i in range(6)]]
            else: inner = [(hub * 1.25 * math.cos((a0 + a1) / 2), hub * 1.25 * math.sin((a0 + a1) / 2))]
            holes.append(outer + inner)
    return line, holes


# ---- the machine: which gear turns which -----------------------------------------------------------------------------
def meet(p, a, q, b, side):
    """The point a from p and b from q, on one side of the line between them."""
    d = math.dist(p, q); k = (a * a - b * b + d * d) / (2 * d); h = math.sqrt(max(a * a - k * k, 0)) * side
    ux, uz = (q[0] - p[0]) / d, (q[1] - p[1]) / d
    return (p[0] + ux * k - uz * h, p[1] + uz * k + ux * h)


def next_to(p, t0, t1, deg):
    d = (t0 + t1) * M / 2
    return (p[0] + d * math.cos(math.radians(deg)), p[1] + d * math.sin(math.radians(deg)))


AXLE_R, AXLE_F, CRANK = (-.16, WHEEL_R), (.14, WHEEL_R), (-.02, .585)
I1 = next_to(AXLE_R, 20, 40, 80)
I2 = meet(I1, (40 + 38) * M / 2, CRANK, (38 + 44) * M / 2, -1)
FRONT, REAR = (CRANK[0] + .19, CRANK[1]), (CRANK[0] - .19, CRANK[1])
WING = next_to(CRANK, 44, 20, 72)
N1 = next_to(FRONT, 32, 16, 58); N2 = next_to(N1, 16, 16, 66); N3 = next_to(N2, 16, 16, 66)
TAIL = next_to(REAR, 32, 16, 128)
#        name            teeth centre  driven by        plane (y)
TRAIN = [("wheel gear", 20, AXLE_R, None, 0.0), ("idler 1", 40, I1, "wheel gear", 0.0), ("idler 2", 38, I2, "idler 1", 0.0),
         ("main gear", 44, CRANK, "idler 2", 0.0), ("front leg gear", 32, FRONT, "main gear", 0.0), ("rear leg gear", 32, REAR, "main gear", 0.0),
         ("wing gear", 20, WING, "main gear", 0.0), ("neck gear 1", 16, N1, "front leg gear", 0.0), ("neck gear 2", 16, N2, "neck gear 1", 0.0),
         ("neck gear 3", 16, N3, "neck gear 2", 0.0), ("tail gear", 16, TAIL, "rear leg gear", 0.0)]


def angles(turn, missing=()):
    """Every gear's angle from how far the wheels rolled forward: only tooth counts. A gear whose driver is missing stands still."""
    out, info = {}, {t[0]: t for t in TRAIN}
    for name, teeth, at, by, _ in TRAIN:
        if name in missing: continue
        if by is None: out[name] = -turn; continue        # rolling forward turns the wheel clockwise, seen from the open side
        if by not in out: continue
        t0, p = info[by][1], info[by][2]
        phi = math.atan2(at[1] - p[1], at[0] - p[0])
        out[name] = phi + math.pi - math.pi / teeth - (out[by] - phi) * t0 / teeth
    return out


WING_START = 1.6                            # where in its beat the wing begins
STRIDE = math.tau * WHEEL_R * 32 / 20       # how far it goes in one turn of the leg gears, m (before SCALE)


def limb(rows, length):
    """A leg board from (down, front half-width, back half-width) rows, as an outline hanging from (0, 0)."""
    rows = [(d * length / rows[-1][0], a, b) for d, a, b in rows]; f = [(a, -d) for d, a, _ in rows]; b = [(-c, -d) for d, _, c in rows][::-1]
    top, bottom = rows[0], rows[-1]
    return spline([(0, -top[0] + top[1] * .95)] + f + [(0, -bottom[0] - bottom[1] * .85)] + b, 5)


UPPER_F = [(0, .056, .056), (.08, .056, .050), (.18, .034, .032), (.27, .026, .025)]
LOWER_F = [(0, .026, .024), (.06, .020, .020), (.14, .0155, .0165), (.205, .021, .022)]
UPPER_H = [(0, .072, .082), (.09, .070, .078), (.19, .036, .046), (.28, .024, .029)]
LOWER_H = [(0, .024, .031), (.06, .020, .025), (.15, .0165, .018), (.225, .021, .023)]
LEGS = {"front": dict(hip=(.262, .600), up=.300, low=.245, knee=1, upper=UPPER_F, lower=LOWER_F),
        "hind": dict(hip=(-.300, .610), up=.305, low=.250, knee=-1, upper=UPPER_H, lower=LOWER_H)}
FETLOCK = 0.088
HOOF = [(.012, .012), (.020, -.020), (.040, -.052), (.054, -.086), (-.012, -.086), (-.020, -.055), (-.016, -.018), (-.010, .012)]


def step(phase):
    """Where a hoof is, along and above the floor, for a phase of 0..1: half the time on the floor going back, half in the air."""
    phase %= 1.0; half = STRIDE / 4
    if phase < .5: return half - 4 * half * phase, 0.0, 0.0
    t = (phase - .5) * 2
    foot = -math.radians(48) * math.sin(math.pi * min(1, t * 1.15)) * (1 - t * .6)
    return -half + 2 * half * (0.5 - 0.5 * math.cos(math.pi * t)), 0.06 * math.sin(math.pi * t) + .056 * math.sin(-foot), foot      # the toe never dips below the floor


GAIT = {("front", -1): .10, ("front", 1): .60, ("hind", -1): .84, ("hind", 1): .34}


def build(mats, turn=0.0, apart=0.0, missing=()):
    k = Kit(mats); body, trunk, window, cheek = spline(BODY), spline(TRUNK), spline(WINDOW), spline(CHEEK)
    # boards of the body: three in the middle with the head, one more each side, a closed face on the left, an open frame on the right
    for i, y in enumerate((-.020, 0, .020)):
        k.plate(body, y, .0196, ("light", "dark", "light")[i], "body board", [window], .002, apart=(0, y * 9, 0))
    for s in (-1, 1):
        k.plate(trunk, s * .041, .0216, "light", "body board", [window], .004, apart=(0, s * .34, 0))
        k.plate(cheek, s * .0365, .013, "light", "cheek board", (), .005, apart=(.16, s * .34, .04))
        k.plate(circle(.478, .948, .0085), s * .0445, .006, "brass", "eye", (), .002, apart=(.16, s * .42, .04))
    inset = [(x * .985 + .001, (z - .62) * .975 + .62) for x, z in trunk]
    k.plate(inset, .058, .012, "light", "body board", (), .004, apart=(0, .62, 0))
    k.plate([(x * .97, (z - .62) * .93 + .62) for x, z in trunk], .0505, .002, "dark", "inner lining", (), .0004, apart=(0, .56, 0))
    k.plate(inset, -.058, .012, "light", "open side frame", [window], .004, apart=(0, -.62, 0))
    # undercarriage: two arched boards carry the axles
    arch = spline([(-.120, .478), (-.02, .466), (.100, .478), (.108, .415), (.118, .27), (.150, .12), (.157, .062), (.140, .042), (.123, .060), (.120, .12),
                   (.090, .26), (.050, .365), (-.02, .395), (-.080, .365), (-.112, .26), (-.140, .12), (-.143, .060), (-.160, .042), (-.177, .062), (-.170, .12), (-.140, .27), (-.128, .415)], 5)
    for s in (-1, 1): k.plate(arch, s * .026, .010, "light", "axle board", (), .002, apart=(0, s * .16, -.10))
    for x, z in (AXLE_R, AXLE_F):
        k.rod((x, -.064, z), (x, .064, z), .0055, "steel", "axle", (0, 0, -.12))
        for s in (-1, 1):
            hub = [[(x + (.043) * math.cos(a) , z + .043 * math.sin(a)) for a in [math.tau * j / 6 + .17 + (math.tau / 6 - .34) * i / 6 for i in range(7)]] +
                   [(x + .017 * math.cos(a), z + .017 * math.sin(a)) for a in [math.tau * (j + 1) / 6 - .38 - (math.tau / 6 - .76) * i / 3 for i in range(4)]] for j in range(6)]
            p = k.plate(circle(x, z, WHEEL_R, 48), s * .050, .012, "brass", "wheel", hub, .002, at=(x, z), apart=(0, s * .30, -.12))
            p["turn"] = Matrix.Rotation(turn, 4, "Y")
    # the gears
    ang = angles(turn, missing)
    order = {t[0]: i for i, t in enumerate(TRAIN)}
    for name, teeth, at, by, y in TRAIN:
        if name in missing: continue
        line, holes = gear_lines(teeth, 5 if teeth > 30 else 4 if teeth > 18 else 3)
        up = {"wheel gear": -.12, "idler 1": -.12, "idler 2": -.10}.get(name, 0)
        p = k.plate(line, y, .012, "brass", name, holes, .0009, apart=(0, -.98, up))
        p["base"] = Matrix.Translation((at[0], y, at[1]))
        p["turn"] = Matrix.Rotation(-ang.get(name, .3), 4, "Y")
        if by is not None: k.rod((at[0], -.066, at[1]), (at[0], .052, at[1]), .0052, "steel", "axle", (0, -.80 if up == 0 else -.60, up), head=1.7)
    # legs: a crank pin on the leg gear pushes a brass rod, the leg swings on its pin at the hip
    for (which, side), start in GAIT.items():
        L = LEGS[which]; hip, y0 = L["hip"], side * .0735
        dx, up, foot = step(start + turn * 20 / 32 / math.tau)
        hoof = (hip[0] + dx + (.0 if which == "front" else -.015), up)
        fet = (hoof[0] - .012 * math.cos(foot) , hoof[1] + FETLOCK * math.cos(foot * .6))
        d = min(math.dist(hip, fet), L["up"] + L["low"] - 1e-4)
        knee = meet(hip, L["up"], fet, L["low"], L["knee"])
        a_up = math.atan2(knee[0] - hip[0], hip[1] - knee[1]); a_low = math.atan2(fet[0] - knee[0], knee[1] - fet[1])
        out = side * .30; far = (0.10 if which == "front" else -0.12)
        hole = [spline([(.018, -.03), (.022, -.09), (.008, -.16), (-.006, -.16), (-.016, -.09), (-.016, -.03)] if which == "front" else
                       [(.030, -.02), (.030, -.09), (.008, -.17), (-.012, -.17), (-.034, -.09), (-.036, -.02)], 5)]
        p = k.plate(limb(L["upper"], L["up"]), y0, .013, "light", "upper leg", hole, .003, apart=(far, out + side * .06, -.02)); p["base"] = Matrix.Translation((hip[0], y0, hip[1])); p["turn"] = Matrix.Rotation(-a_up, 4, "Y")
        p = k.plate(limb(L["lower"], L["low"]), y0 + side * .0135, .013, "light", "lower leg", (), .003, apart=(far, out + side * .06, -.10)); p["base"] = Matrix.Translation((knee[0], y0 + side * .0135, knee[1])); p["turn"] = Matrix.Rotation(-a_low, 4, "Y")
        p = k.plate(spline(HOOF, 4), y0, .030, "dark", "hoof", (), .004, apart=(far, out + side * .06, -.17)); p["base"] = Matrix.Translation((fet[0], y0 + side * .004, fet[1])); p["turn"] = Matrix.Rotation(-foot, 4, "Y")
        for q, yy in ((hip, y0), (knee, y0 + side * .007), (fet, y0 + side * .010)):
            k.rod((q[0], yy - .016, q[1]), (q[0], yy + .016, q[1]), .0062, "brass", "leg pin", (far, out + side * .13, -.02 if q == hip else -.10), head=1.5)
        g = FRONT if which == "front" else REAR
        a = -math.tau * (start + turn * 20 / 32 / math.tau)      # the pin sits on the leg gear and leads the hoof
        pin = (g[0] + .034 * math.cos(a), g[1] + .034 * math.sin(a))
        joint = (hip[0] + math.sin(a_up) * .085, hip[1] - math.cos(a_up) * .085)
        v = Vector((joint[0] - pin[0], joint[1] - pin[1])); n = Vector((-v.y, v.x)).normalized() * .0065
        bar = [(pin[0] + n.x, pin[1] + n.y), (joint[0] + n.x, joint[1] + n.y), (joint[0] - n.x, joint[1] - n.y), (pin[0] - n.x, pin[1] - n.y)]
        k.plate(bar, side * .0655, .003, "brass", "push rod", (), .0006, apart=(0, side * .52 if side > 0 else -.80, -.02))
    # tail and mane: thin leaves of stained wood
    def leaf(root, tip, w, bend, n=14):
        r, t = Vector(root), Vector(tip); d = t - r; side_ = Vector((-d.y, d.x)).normalized(); a, b = [], []
        for i in range(n + 1):
            f = i / n; mid = r + d * f + side_ * bend * d.length * math.sin(math.pi * f)
            tan = (d + side_ * bend * d.length * math.pi * math.cos(math.pi * f)).normalized(); nn = Vector((-tan.y, tan.x))
            half = w * (math.sin(math.pi * min(1, .16 + f * .84)) ** .75) * (1 if f < .5 else 1 - (f - .5) * .35)
            a.append(tuple(mid + nn * half)); b.append(tuple(mid - nn * half))
        return a + b[::-1][1:]
    crest = [(.090, .800), (.128, .832), (.163, .872), (.193, .918), (.222, .962), (.254, 1.005), (.290, 1.042), (.330, 1.070)]
    for i, (x, z) in enumerate(crest):
        a = math.radians(196 + 3 * i if i < 7 else 205); ln = .135 + .012 * min(i, 5)
        k.plate(leaf((x + .03, z - .012), (x + ln * math.cos(a), z - ln * .42 + ln * math.sin(a) * .2), .019, -.20), (-.013, .013, 0)[i % 3], .010, "green", "mane slat", (), .002,
                apart=(-.12, (-.013, .013, 0)[i % 3] * 6, .13))
    k.plate(leaf((.405, 1.068), (.500, 1.010), .013, .22), 0, .010, "green", "mane slat", (), .002, apart=(.06, 0, .12))
    for i, (tip, bend) in enumerate((((-.60, .275), -.20), ((-.555, .235), -.17), ((-.645, .34), -.23), ((-.52, .29), -.12), ((-.60, .40), -.22))):
        k.plate(leaf((-.375, .715 - .004 * i), tip, .023, bend, 20), (0, .013, -.013, .026, -.026)[i], .011, "green", "tail slat", (), .002, apart=(-.20, (0, .013, -.013, .026, -.026)[i] * 5, 0))
    for s in (-1, 1): k.plate(leaf((.352, 1.070), (.345, 1.165), .017, .10), s * .021, .008, "light", "ear", (), .002, apart=(-.02, s * .10, .14))
    # horn: turned wood with a twist
    bm = bmesh.new(); rings, seg, n = [], 28, 44
    for i in range(n + 1):
        f = i / n; r = .0185 * (1 - f) ** .9 + .0018
        rings.append([bm.verts.new((r * (1 + .17 * math.cos(2 * (math.tau * j / seg) - 26 * f)) * math.cos(math.tau * j / seg), r * (1 + .17 * math.cos(2 * (math.tau * j / seg) - 26 * f)) * math.sin(math.tau * j / seg), .205 * f)) for j in range(seg)])
    for a, b in zip(rings, rings[1:]):
        for j in range(seg): bm.faces.new((a[j], a[(j + 1) % seg], b[(j + 1) % seg], b[j]))
    bm.faces.new(rings[0][::-1]); bm.faces.new(rings[-1]); me = bpy.data.meshes.new("horn"); bm.to_mesh(me); bm.free()
    aim = Vector((math.cos(math.radians(52)), 0, math.sin(math.radians(52))))
    k.add(me, "horn", "horn", Matrix.Translation((.432, 0, 1.060)) @ aim.to_track_quat("Z", "Y").to_matrix().to_4x4(), (.09, 0, .16), smooth=60)
    k.rod((.430, 0, 1.057), (.441, 0, 1.071), .0225, "brass", "horn ring", (.05, 0, .09), 28)
    # wings: one arm and ten feathers a side, hinged on the back; the wing gear's crank swings them
    beat = math.radians(24) + math.radians(36) * math.sin(-ang["wing gear"] + WING_START if "wing gear" in ang else .4)
    W = .80
    arm = spline([(0, -.045), (.10, -.072), (.22, -.080), (.33, -.056), (.405, -.004), (.385, .024), (.30, .010), (.20, .010), (.10, .026), (0, .045)], 6)
    cover = spline([(.03, -.036), (.12, -.058), (.22, -.064), (.32, -.042), (.375, .000), (.355, .060), (.30, .044), (.27, .078), (.215, .052), (.18, .084), (.13, .056), (.09, .086), (.04, .055)], 6)
    feathers = [((.375, .000), 14, .335), ((.362, .008), 26, .350), ((.346, .012), 38, .345), ((.326, .012), 50, .330), ((.302, .010), 62, .310), ((.274, .008), 73, .290),
                ((.226, .006), 82, .272), ((.176, .006), 87, .258), ((.126, .008), 90, .242), ((.076, .012), 93, .226)]
    for s in (-1, 1):
        # wing's own plane: u out, v back. As a matrix: u -> outwards and up, v -> backwards, thickness across
        u = Vector((0, s * math.cos(beat), math.sin(beat))); v = Vector((-1, 0, -.10)).normalized(); w = u.cross(v)
        T = Matrix(((u.x, v.x, w.x, .055), (u.y, v.y, w.y, s * .040), (u.z, v.z, w.z, .822), (0, 0, 0, 1)))
        def wing(outline, lift, thick, mat, kind, apart, bevel=.0012):
            me = poly_mesh(kind, [(p[0] * W, p[1] * W) for p in outline], (), thick, bevel); me.transform(Matrix.Translation((0, 0, lift * s)))
            return k.add(me, mat, kind, T, apart)
        off = u * .30 + Vector((0, 0, .20))
        wing(arm, .004, .012, "light", "wing arm", off, .003)
        wing(cover, .0125, .005, "dark", "wing cover", off + w * s * .07, .0015)
        for i, (root, deg, ln) in enumerate(feathers):
            a = math.radians(deg); d = (math.cos(a), math.sin(a)); nn = (-d[1], d[0]); half = .0265 if i > 5 else .0255
            shape = []
            for f, h in ((-.06, .45), (.10, .70), (.35, .95), (.62, 1.0), (.82, .88), (.93, .60), (1.0, .12)): shape.append((root[0] + d[0] * ln * f + nn[0] * half * h, root[1] + d[1] * ln * f + nn[1] * half * h))
            for f, h in ((.965, -.45), (.86, -.80), (.62, -1.0), (.35, -.95), (.10, -.70), (-.06, -.45)): shape.append((root[0] + d[0] * ln * f + nn[0] * half * h, root[1] + d[1] * ln * f + nn[1] * half * h))
            fan = u * d[0] * .16 + v * d[1] * .16
            wing(spline(shape, 4), -.004 - .0019 * (i % 2), .0034, "feather", "feather", off + fan * (1.0 + .06 * i), .0008)
        k.rod((.105, s * .040, .822), (.005, s * .040, .822), .006, "brass", "wing hinge", (0, s * .12, .16))
        tip = T @ Vector((.10 * W, 0, 0)); k.rod((WING[0] , s * .034, WING[1] + .012), tip, .0035, "brass", "wing rod", (0, s * .22, .10))
    place(k, apart)
    return k


def place(k, apart):
    for p in k.parts: p["o"].matrix_world = Matrix.Scale(SCALE, 4) @ Matrix.Translation(p["apart"] * apart) @ p["base"] @ p["turn"]


def stand(k, T):
    for p in k.parts: p["o"].matrix_world = T @ p["o"].matrix_world


def count(k):
    out = {}
    for p in k.parts: out[p["kind"]] = out.get(p["kind"], 0) + 1
    return out
