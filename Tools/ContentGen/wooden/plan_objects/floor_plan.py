# floor_plan.py - the floor plan of the plan, to scale, with the walking routes and how narrow each one gets.
#   blender -b --factory-startup --python footprints.py -- feet.json     (real outlines of what stands on the floor)
#   python floor_plan.py feet.json out.png
import heapq, json, math, os, sys
from PIL import Image, ImageDraw, ImageFont
feet = {f["id"]: f["hull"] for f in json.load(open(sys.argv[1])) if f["floor"]}
S, Q, L, T = 132, 2, 120, 150            # pixels per metre, drawn at twice the size, left and top edge
X0, X1, Y0, Y1 = -4.25, 4.25, -1.5, 10.0
SPOT, LOG_NEW = (1.5, 5.4, -70), (-1.7, 6.75, 0)
P = lambda x, y: ((L + (x - X0) * S) * Q, (T + (Y1 - y) * S) * Q)
W, H = L + int((X1 - X0) * S) + 700, T + int((Y1 - Y0) * S) + 110
im = Image.new("RGB", (W * Q, H * Q), "#fbf8f2"); d = ImageDraw.Draw(im, "RGBA")
F = lambda s, w="Regular": ImageFont.truetype("/usr/share/fonts/opentype/inter/Inter-%s.otf" % w, int(s * Q))
INK, SOFT, WALL, WOOD, LOGC, STAR, NEW, WAY, SUN = "#2b2622", "#746a60", "#5b4636", "#d9c3a3", "#8a6b4e", "#c08a1e", "#1c4d48", "#b8432f", (255, 196, 84, 70)


def poly(pts, fill=None, line=INK, w=1.6): q = [P(*p) for p in pts]; d.polygon(q, fill=fill); (line and d.line(q + [q[0]], fill=line, width=int(w * Q), joint="curve"))
def rect(x0, x1, y0, y1, **k): poly([(x0, y0), (x1, y0), (x1, y1), (x0, y1)], **k)
def dash(pts, col, w=2.4, on=9, off=7):
    q, run, draw = [P(*p) for p in pts], 0.0, True
    for a, b in zip(q, q[1:]):
        n = math.dist(a, b); t = 0
        while t < n:
            step = min((on if draw else off) * Q - run, n - t); p0, p1 = [(a[0] + (b[0] - a[0]) * u / n, a[1] + (b[1] - a[1]) * u / n) for u in (t, t + step)]
            if draw: d.line([p0, p1], fill=col, width=int(w * Q))
            t += step; run += step
            if run >= (on if draw else off) * Q - 1e-6: run, draw = 0.0, not draw
def text(x, y, s, size=15, col=INK, w="Regular", a="mm"): d.multiline_text(P(x, y), s, font=F(size, w), fill=col, anchor=a, align="center", spacing=3 * Q)
def arrow(a, b, col, w=3, head=9):
    a, b = P(*a), P(*b); k = math.atan2(b[1] - a[1], b[0] - a[0]); d.line([a, b], fill=col, width=int(w * Q)); h = head * Q
    d.polygon([(b[0] + math.cos(k) * h * .5, b[1] + math.sin(k) * h * .5)] + [(b[0] - math.cos(k + s) * h, b[1] - math.sin(k + s) * h) for s in (.5, -.5)], fill=col)
def star_at(x, y, h, pts): a = math.radians(h); return [(x + math.cos(a) * u - math.sin(a) * v, y + math.sin(a) * u + math.cos(a) * v) for u, v in pts]


# ---- what is solid, for the routes ----
rects = [(-4.25, -3.69, 5.5, 7.65), (3.63, 4.25, 2.0, 9.5), (-4.25, -3.95, 2.39, 3.61)]
body = star_at(*SPOT, [(-.62, -.13), (.62, -.13), (.62, .13), (-.62, .13)]); bigs = [(LOG_NEW[0] - .6, LOG_NEW[1] - .17), (LOG_NEW[0] + .6, LOG_NEW[1] - .17), (LOG_NEW[0] + .6, LOG_NEW[1] + .17), (LOG_NEW[0] - .6, LOG_NEW[1] + .17)]
solid = [h for k, h in feet.items() if "twigs" not in k and k != "Big Log"] + [body, bigs] + [[(a, c), (b, c), (b, e), (a, e)] for a, b, c, e in rects]
def gap(x, y):
    g = min(x + 4.25, 4.25 - x, y + 1.44, 9.5 - y if abs(x) > 1.8 else 9.9 - y)
    for h in solid:
        inside, best = True, 9.0; n = len(h); area = sum(h[i][0] * h[(i + 1) % n][1] - h[(i + 1) % n][0] * h[i][1] for i in range(n))
        for i in range(n):
            (ax, ay), (bx, by) = h[i], h[(i + 1) % n]; ux, uy = bx - ax, by - ay; k = max(0, min(1, ((x - ax) * ux + (y - ay) * uy) / (ux * ux + uy * uy + 1e-12)))
            best = min(best, math.hypot(ax + ux * k - x, ay + uy * k - y))
            if (ux * (y - ay) - uy * (x - ax)) * area < 0: inside = False
        g = min(g, -best if inside else best)
    return g
C, st = {}, .05
def c(n):
    if n not in C: C[n] = gap(n[0] * st, n[1] * st)
    return C[n]
def route(goal, a=(0, 1.2), keep=.5):
    """The widest way there, then the shortest of those; and the narrowest place on it before the last half metre."""
    A, B = [(round(p[0] / st), round(p[1] / st)) for p in (a, goal)]; near = lambda n: math.hypot(n[0] - B[0], n[1] - B[1]) * st <= .5
    best, h, wide = {A: c(A)}, [(-c(A), A)], 0
    while h:
        g, n = heapq.heappop(h)
        if near(n): wide = -g; break
        for m in [(n[0] + i, n[1] + j) for i in (-1, 0, 1) for j in (-1, 0, 1) if i or j]:
            v = min(-g, c(m))
            if v > 0 and v > best.get(m, -1): best[m] = v; heapq.heappush(h, (-v, m))
    lim = min(wide, keep) - 1e-9; dist, pre, h = {A: 0}, {}, [(0, A)]
    while h:
        g, n = heapq.heappop(h)
        if n == B: break
        if g > dist[n]: continue
        for i, j in [(i, j) for i in (-1, 0, 1) for j in (-1, 0, 1) if i or j]:
            m = (n[0] + i, n[1] + j)
            if c(m) < (.2 if near(m) else lim): continue
            v = g + math.hypot(i, j) * (1 + .12 / max(c(m), .05))
            if v < dist.get(m, 1e9): dist[m] = v; pre[m] = n; heapq.heappush(h, (v, m))
    p = [B]
    while p[-1] != A: p.append(pre[p[-1]])
    p = [(i * st, j * st) for i, j in p[::-1]]
    for _ in range(12): p = [p[0]] + [((a[0] + 2 * b[0] + e[0]) / 4, (a[1] + 2 * b[1] + e[1]) / 4) for a, b, e in zip(p, p[1:], p[2:])] + [p[-1]]
    return 2 * wide, p


# ---- drawing ----
rect(X0, X1, Y0 + .06, Y1, fill="#f1e7d6", line=None)
for i in range(1, 9): d.line([P(X0 + i, Y0 + .06), P(X0 + i, Y1)], fill=(120, 100, 80, 26), width=Q)
for j in range(-1, 10): d.line([P(X0, j), P(X1, j)], fill=(120, 100, 80, 26), width=Q)
for y, w in ((3.0, 1.30), (4.75, 1.35), (8.35, 1.30)):                                       # the sun: 0.40 to the far side per metre across, down 0.45
    far = lambda z: ((z / .45), z / .45 * .40); (a, b), (e, f) = far(.98), far(2.85); poly([(X0 + a, y - w / 2 + b), (X0 + a, y + w / 2 + b), (min(X1, X0 + e), y + w / 2 + f), (min(X1, X0 + e), y - w / 2 + f)], fill=SUN, line=None)
d.rectangle([0, 0, W * Q, P(0, Y1)[1]], fill="#fbf8f2")                        # nothing outside the room
rect(X1, X1 + .16, Y0 - .1, Y1 + .16, fill=WALL, line=None); rect(X0 - .16, X0, Y0 - .1, Y1 + .16, fill=WALL, line=None); rect(X0, X1, Y1, Y1 + .16, fill=WALL, line=None); rect(X0, X1, Y0 - .1, Y0 + .06, fill=WALL, line=None)
for y, w in ((3.0, 1.30), (4.75, 1.35), (8.35, 1.30)): rect(X0 - .16, X0, y - w / 2, y + w / 2, fill="#cfe3ea", line=INK, w=1.2)
for r in ((-3.78, -1.8, 9.5, 10), (1.8, 3.78, 9.5, 10), (3.63, 4.25, 2.0, 9.5), (-4.25, -3.69, 5.5, 7.65)): rect(*r, fill=WOOD)
rect(.75, 2.5, 4.15, 6.75, fill=(28, 77, 72, 70), line=NEW, w=2.2); rect(.84, 2.41, 4.24, 6.66, line=NEW, w=1)
a = math.radians(SPOT[2]); lane = star_at(*SPOT, [(-2.2, -.15), (-1.86, -.15), (-1.86, -.61), (2.04, -.61), (2.04, -.15), (2.55, -.15), (2.55, .15), (2.04, .15), (2.04, .61), (-1.86, .61), (-1.86, .15), (-2.2, .15)]); dash(lane + [lane[0]], STAR, 2)
for k, h in feet.items():
    if "twigs" in k: continue
    if k == "Big Log": dash(h + [h[0]], LOGC, 2, 5, 5); continue
    poly(h, fill=LOGC if "Log" in k else WOOD)
rect(-4.25, -3.95, 2.39, 3.61, fill=NEW); poly(bigs, fill=LOGC); arrow((.62, 5.0), (-.95, 6.62), LOGC, 2, 9)
out = star_at(*SPOT, [(.60, .02), (.58, -.03), (.42, -.045), (.22, -.06), (-.36, -.075), (-.40, -.03), (-.62, -.02), (-.62, .02), (-.40, .03), (-.36, .075), (.22, .06), (.42, .045), (.58, .03)])
for s in (-1, 1): poly(star_at(*SPOT, [(.09, .04 * s), (.02, .38 * s), (-.10, .60 * s), (-.24, .52 * s), (-.26, .28 * s), (-.12, .04 * s)]), fill="#f0d79a", line=STAR)
poly(out, fill=STAR); arrow(star_at(*SPOT, [(.8, 0)])[0], star_at(*SPOT, [(1.5, 0)])[0], STAR, 3.4, 12)
ways = [("low bookshelf", (-3.35, 2.95)), ("sword wall", (-3.2, 6.55)), ("desk", (-.55, 7.2)), ("behind the star, to push it", (1.15, 6.5)), ("desk chair", (.35, 9.05)), ("ladder", (2.3, 3.85)), ("right-hand shelves", (3.05, 2.6)), ("armchair", (-2.05, 8.6))]
found = []
for name, goal in ways:
    w, p = route(goal); found.append((name, w)); d.line([P(*q) for q in p], fill=WAY, width=int(2.6 * Q), joint="curve"); x, y = P(*p[-1]); d.ellipse([x - 5 * Q, y - 5 * Q, x + 5 * Q, y + 5 * Q], fill=WAY)
x, y = P(0, 1.2); d.ellipse([x - 13 * Q, y - 13 * Q, x + 13 * Q, y + 13 * Q], fill=WAY); arrow((0, 1.2), (0, 1.62), WAY, 4, 12)
cams = {2: ((3.45, -.9), (-.55, 6.2)), 3: ((-3.75, 9.0), (1.55, 3.9)), 4: ((3.0, 9.15), (-.55, 3.4))}
for n, (e, t) in cams.items():
    k = math.atan2(t[1] - e[1], t[0] - e[0]); poly([e] + [(e[0] + math.cos(k + s) * .42, e[1] + math.sin(k + s) * .42) for s in (-.5, .5)], fill=(70, 90, 140, 90), line="#465a8c", w=1.4); x, y = P(*e); d.ellipse([x - 11 * Q, y - 11 * Q, x + 11 * Q, y + 11 * Q], fill="#465a8c"); d.text((x, y), str(n), font=F(14, "Bold"), fill="white", anchor="mm")
x, y = P(.30, 1.02); d.ellipse([x - 11 * Q, y - 11 * Q, x + 11 * Q, y + 11 * Q], fill="#465a8c"); d.text((x, y), "1", font=F(14, "Bold"), fill="white", anchor="mm")
for x, y, s in ((.12, 8.05, "Desk"), (-3.35, 4.22, "Candles"), (-3.0, 8.42, "Armchair"), (-.82, 8.92, "Chair"), (3.12, 3.78, "Ladder"), (3.2, 7.0, "Plant"), (-2.79, 9.75, "Bookcase"), (2.79, 9.75, "Bookcase"), (3.94, 5.75, "Shelves\nand\ncabinets"), (-3.97, 6.58, "Swords")): text(x, y, s, 13.5)
text(-.68, 2.78, "Giant log, lying (1.0 m high)", 14, "white", "SemiBold"); text(-.06, 5.71, "Giant log,\nupright\n(1.8 m high)", 13, "white", "SemiBold"); text(-1.7, 6.75, "Big Log, new place", 11.5, "white", "SemiBold")
text(-1.74, 5.30, "Basket", 12); text(-1.12, 3.68, "Small Log", 12); text(.93, 3.93, "Rug\n1.75 x 2.60 m", 12.5, NEW, "SemiBold"); text(-3.88, 2.98, "Low\nshelf", 12.5, NEW, "SemiBold", "lm"); text(0, .82, "Start", 14, WAY, "SemiBold"); text(1.17, 4.44, "Unicorn", 14, "#7a5508", "Bold"); text(3.25, 8.98, "Side table", 12)
for y in (3.0, 4.75, 8.35): text(X0 - .30, y, "W", 13, "#4a7a8c", "Bold")
text(2.9, Y1 + .30, "Far wall", 14, SOFT); text(0, Y0 - .32, "Wall behind you", 14, SOFT)
d.text((L * Q, 34 * Q), "Wooden Room: floor plan with the new objects", font=F(30, "Bold"), fill=INK)
d.text((L * Q, 76 * Q), "To scale, seen from above. One square is 1 m. x runs to the right, y away from the start, as in layout.json.", font=F(16), fill=SOFT)
# key
kx, ky = (L + (X1 - X0) * S + 70) * Q, T * Q
def line(s, size=16, col=INK, w="Regular", dy=27):
    global ky
    d.text((kx, ky), s, font=F(size, w), fill=col); ky += dy * Q
def key(kind, s):
    global ky
    y = ky + 10 * Q
    if kind == "way": d.line([kx, y, kx + 44 * Q, y], fill=WAY, width=3 * Q)
    elif kind == "lane": [d.line([kx + i * Q, y, kx + (i + 9) * Q, y], fill=STAR, width=int(2.4 * Q)) for i in (0, 16, 32)]
    elif kind == "cam": d.ellipse([kx + 11 * Q, y - 11 * Q, kx + 33 * Q, y + 11 * Q], fill="#465a8c"); d.text((kx + 22 * Q, y), "1", font=F(14, "Bold"), fill="white", anchor="mm")
    else: d.rectangle([kx, y - 9 * Q, kx + 44 * Q, y + 9 * Q], fill=kind, outline=INK)
    d.text((kx + 58 * Q, ky), s, font=F(16), fill=INK); ky += 32 * Q
line("New", 20, NEW, "Bold", 34); key(STAR, "Winged unicorn at x 1.5, y 5.4, wings open 1.2 m"); key("lane", "Its lane: 4.7 x 1.2 m (it moves 3.5 m)"); key("#8fa9a2", "Rug in the accent colour"); key(NEW, "Low bookshelf 1.22 x 0.28 m, 0.71 m high")
ky += 12 * Q; line("Already there", 20, INK, "Bold", 34); key(WOOD, "Furniture and fitted cabinets"); key(LOGC, "Logs. Dashed: where the Big Log lies now"); key("#fbdf9f", "Late sun on the floor (calculated, no shadows)"); key("#cfe3ea", "W: windows"); key("cam", "Where the pictures were taken")
ky += 12 * Q; line("Walking routes from the start", 20, WAY, "Bold", 34); key("way", "How wide the narrowest place on the way is:")
for name, w in found: d.text((kx + 58 * Q, ky), name[0].upper() + name[1:], font=F(16), fill=INK); d.text((kx + 400 * Q, ky), "%.1f m" % w, font=F(16, "SemiBold"), fill=INK, anchor="ra"); ky += 26 * Q
ky += 10 * Q; line("Rule: at least 0.9 m.", 16, SOFT)
x, y = P(X0, Y0); y += 74 * Q; d.line([x, y, x + 2 * S * Q, y], fill=INK, width=3 * Q)
for i in range(3): d.line([x + i * S * Q, y - 7 * Q, x + i * S * Q, y + 7 * Q], fill=INK, width=2 * Q); d.text((x + i * S * Q, y - 20 * Q), "%d m" % i, font=F(13), fill=INK, anchor="mm")
im.resize((W, H), Image.LANCZOS).quantize(200, dither=Image.Dither.NONE).save(sys.argv[2], optimize=True)
print("ROUTES", [(n, round(w, 2)) for n, w in found], im.size)
