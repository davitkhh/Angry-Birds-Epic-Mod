#!/usr/bin/env python3
"""Primal boar/warthog PigBrute: procedural design render (cairo only).

Game art style rules (measured from 3_PigBrute/BodyParts):
  * outline = dark shade of the part's own colour (brute: 24,82,4 on 44,188,18)
  * bodies are flat fills + a darker rim band + flat darker patches, no texture
  * eyes = white oval, dark outline, tiny red pupil; brows = flat near-black bar
  * snout = rounded shape, light rim upper-left, darker lower-right, dark nostrils
  * teeth/tusks = cream 255,249,146 with a near-black brown outline
References: ref_brute.png (layout), ref_fur_colors.png, ref_snout_pink.png,
ref_tusk_shape.png (left tusk; right one mirrored).

Canvas is the full composite at ~2.6x base-brute texture scale; the body is
drawn ~1.35x the base brute's proportions (bigger, hulking).
Run:  python3 primal_brute.py   -> out/primal_brute.png, out/preview.png
"""
import math, random, os, cairo

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "out")
W, H = 1000, 940

def rgb(r, g, b, a=1.0): return (r / 255, g / 255, b / 255, a)
FUR      = rgb(130, 75, 38)    # ref colour 1 (main)
FUR_DK   = rgb(99, 58, 30)     # ref colour 2 (rim band / fur marks)
FUR_DEEP = rgb(78, 44, 21)     # fur marks inside the rim band
FUR_LT   = rgb(156, 94, 50)    # lit band on the dome
LINE     = rgb(52, 27, 10)     # outline (dark shade of the fur)
PINK     = rgb(180, 76, 140)   # ref snout pink
PINK_LT  = rgb(224, 136, 188)
PINK_DK  = rgb(140, 50, 106)
PINK_LN  = rgb(72, 18, 50)
NOSTRIL  = rgb(46, 8, 30)
MUD      = rgb(96, 78, 52)     # muted dirt, like the brute's olive patches
MUD_DK   = rgb(74, 58, 38)
TOOTH    = rgb(255, 249, 146)  # brute tooth cream
TOOTH_SH = rgb(222, 196, 104)
TOOTH_ST = rgb(170, 140, 78)   # stained root
TOOTH_LN = rgb(44, 12, 2)
BROW     = rgb(30, 20, 14)
WHITE    = rgb(253, 253, 253)
PUPIL    = rgb(193, 1, 1)

rnd = random.Random(11)

# ---------------------------------------------------------------- helpers
def catmull(pts, closed=True, steps=14):
    out, n = [], len(pts)
    rng = range(n) if closed else range(n - 1)
    for i in rng:
        p0 = pts[(i - 1) % n] if (closed or i > 0) else pts[i]
        p1, p2 = pts[i], pts[(i + 1) % n]
        p3 = pts[(i + 2) % n] if (closed or i + 2 < n) else p2
        for s in range(steps):
            t = s / steps; t2, t3 = t * t, t * t * t
            out.append(tuple(0.5 * ((2 * p1[k]) + (-p0[k] + p2[k]) * t +
                     (2 * p0[k] - 5 * p1[k] + 4 * p2[k] - p3[k]) * t2 +
                     (-p0[k] + 3 * p1[k] - 3 * p2[k] + p3[k]) * t3) for k in (0, 1)))
    if not closed: out.append(pts[-1])
    return out

def resample(poly, n):
    seg = [math.dist(poly[i], poly[(i + 1) % len(poly)]) for i in range(len(poly))]
    L = sum(seg); out, acc, i = [], 0.0, 0
    for k in range(n):
        d = L * k / n
        while acc + seg[i] < d: acc += seg[i]; i += 1
        t = (d - acc) / seg[i] if seg[i] else 0
        a, b = poly[i], poly[(i + 1) % len(poly)]
        out.append((a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t))
    return out

def path(cr, poly, close=True):
    cr.move_to(*poly[0])
    for p in poly[1:]: cr.line_to(*p)
    if close: cr.close_path()

def lerp(a, b, t): return a + (b - a) * t

def in_poly(x, y, poly):
    c = False; n = len(poly)
    for i in range(n):
        x1, y1 = poly[i]; x2, y2 = poly[(i + 1) % n]
        if (y1 > y) != (y2 > y) and x < (x2 - x1) * (y - y1) / (y2 - y1) + x1: c = not c
    return c

def blob(cx, cy, r, n=9, jag=0.3, sy=0.72):
    pts = []
    for k in range(n):
        a = 2 * math.pi * k / n; rr = r * (1 + rnd.uniform(-jag, jag))
        pts.append((cx + math.cos(a) * rr, cy + math.sin(a) * rr * sy))
    return catmull(pts, steps=8)

def blade(cx, cy, ang, h, w, bend=0.18):
    """Curved fur blade (slim triangle with one bowed side) as a polygon."""
    ca, sa = math.cos(ang), math.sin(ang); px, py = -sa, ca
    b1 = (cx + px * w / 2, cy + py * w / 2); b2 = (cx - px * w / 2, cy - py * w / 2)
    tip = (cx + ca * h + px * h * bend, cy + sa * h + py * h * bend)
    side1 = catmull([b1, (lerp(b1[0], tip[0], .5) + px * h * bend * .45, lerp(b1[1], tip[1], .5) + py * h * bend * .45), tip], closed=False, steps=6)
    side2 = catmull([tip, (lerp(b2[0], tip[0], .5) + px * h * bend * .25, lerp(b2[1], tip[1], .5) + py * h * bend * .25), b2], closed=False, steps=6)
    return side1 + side2[1:]

def fill(cr, poly, col): path(cr, poly); cr.set_source_rgba(*col); cr.fill()

def fill_line(cr, poly, col, line, lw):
    path(cr, poly); cr.set_source_rgba(*line); cr.set_line_width(lw)
    cr.set_line_join(cairo.LINE_JOIN_ROUND); cr.stroke_preserve()
    cr.set_source_rgba(*col); cr.fill()

LW = 9   # outline width at this scale (brute ~3.5px native)

# ---------------------------------------------------------------- layout
FACE_CX = 450
SNOUT = (450, 606)
EYE_L, EYE_R = (178, 508), (734, 514)

# ---------------------------------------------------------------- body
# Hulking boar dome; the brute's old head bump has become the shoulder hump
# that lifts the back-left of the silhouette (mane rides on it).
BODY_KEYS = [(500, 856), (780, 846), (902, 772), (944, 640), (918, 498),
             (846, 396), (748, 306), (640, 236), (540, 200), (432, 180),
             (326, 176), (238, 206), (164, 278), (108, 380), (72, 512),
             (68, 664), (128, 792), (300, 850)]
BODY = resample(catmull(BODY_KEYS), 1200)

def tufted(poly, tufts):
    """Add a few swept fur tufts (triangle notches) to an otherwise smooth
    outline - the game keeps silhouettes clean and only notches them."""
    out = []; n = len(poly)
    cx = sum(p[0] for p in poly) / n; cy = sum(p[1] for p in poly) / n
    marks = {}
    for (i0, count, size, lean) in tufts:
        i = i0
        for k in range(count):
            step = int(size * rnd.uniform(0.75, 1.0) / 2.2)
            marks[i % n] = (step, size * rnd.uniform(0.7, 1.15), lean)
            i += step + rnd.randint(1, 4)
    i = 0
    while i < n:
        if i in marks:
            step, amp, lean = marks[i]
            a, b = poly[i], poly[(i + step) % n]; m = poly[(i + step // 2) % n]
            tx, ty = b[0] - a[0], b[1] - a[1]; L = math.hypot(tx, ty) or 1
            nx, ny = ty / L, -tx / L
            if (m[0] - cx) * nx + (m[1] - cy) * ny < 0: nx, ny = -nx, -ny
            tip = (m[0] + nx * amp + tx / L * amp * lean, m[1] + ny * amp + ty / L * amp * lean)
            out += [a, tip]; i += step
        else:
            out.append(poly[i]); i += 1
    return out

def idx_near(poly, x, y): return min(range(len(poly)), key=lambda i: math.dist(poly[i], (x, y)))

BODY_FUR = tufted(BODY, [
    (idx_near(BODY, 920, 520), 4, 34, -0.9),   # right flank tuft, sweeps down
    (idx_near(BODY, 878, 420), 3, 26, -0.9),
    (idx_near(BODY, 78, 470), 4, 34, 0.9),     # left flank tuft
    (idx_near(BODY, 100, 700), 3, 24, 0.9),
    (idx_near(BODY, 700, 262), 3, 22, -0.8),   # behind the ears
])

def body(cr):
    fill(cr, BODY_FUR, FUR_DK)                 # rim band colour
    cr.save(); path(cr, BODY_FUR); cr.clip()
    # main flat fill = body pushed up-left, leaving the dark rim bottom/right/left
    inner = [(450 + (x - 450) * 0.93 - 10, 470 + (y - 470) * 0.93 - 16) for x, y in BODY]
    fill(cr, inner, FUR)
    # lit band across the dome/hump
    lit = catmull([(150, 330), (220, 220), (340, 182), (470, 200), (600, 240),
                   (560, 262), (440, 238), (320, 236), (220, 290)], steps=10)
    fill(cr, lit, FUR_LT)
    cr.restore()

def fur_marks(cr):
    """Flat triangle fur marks (no outlines) in rows flowing off the crest,
    the way the brute paints wrinkles: same-hue darker shapes."""
    cr.save(); path(cr, BODY_FUR); cr.clip()
    rim = [(450 + (x - 450) * 0.93 - 10, 470 + (y - 470) * 0.93 - 16) for x, y in BODY]
    rows = [(262, 7), (340, 8), (418, 8), (470, 4), (640, 4), (730, 6)]
    for r, (y0, count) in enumerate(rows):
        for k in range(count):
            t = (k + 0.5 + rnd.uniform(-0.25, 0.25)) / count
            x = lerp(110, 900, t)
            y = y0 - 50 * math.sin(t * math.pi) + rnd.uniform(-14, 14)
            if y0 in (490, 690):            # flank rows only on the sides
                x = lerp(95, 175, rnd.random()) if k % 2 == 0 else lerp(800, 900, rnd.random())
            if not in_poly(x, y, BODY): continue
            if math.dist((x, y), SNOUT) < 210 or math.dist((x, y), EYE_L) < 105 or math.dist((x, y), EYE_R) < 105:
                continue
            ang = math.atan2(y - 60, (x - FACE_CX) * 0.75)
            h = rnd.uniform(34, 66); w = h * rnd.uniform(0.34, 0.5)
            ang += rnd.uniform(-0.25, 0.25)
            col = FUR_DEEP if not in_poly(x, y, rim) else FUR_DK
            n_bl = rnd.choice((1, 2, 2, 3))
            for b in range(n_bl):
                o = b * (1 if rnd.random() < 0.5 else -1)
                sc = (1, 0.7, 0.5)[b]
                bx = x + math.cos(ang + math.pi / 2) * o * w * 0.75
                by = y + math.sin(ang + math.pi / 2) * o * w * 0.75 - b * 8
                fill(cr, blade(bx, by, ang + o * 0.15, h * sc, w * sc, bend=0.14 * (1 if x > FACE_CX else -1)), col)
    cr.restore()

def mud(cr):
    """Dirt: flat muted patches + a caked hem along the ground, like the
    brute's olive patches. A few splash dots."""
    cr.save(); path(cr, BODY_FUR); cr.clip()
    hem = [(30, 940), (30, 760)]
    x = 30
    while x < 990:
        x += rnd.uniform(40, 70); hem.append((x, 796 + rnd.uniform(-16, 12)))
    hem += [(990, 940)]
    fill(cr, catmull(hem, steps=6), MUD)
    # drips running up into the fur (inverted splash)
    for x in (200, 690, 840):
        y = 796; fill(cr, catmull([(x - 14, y + 6), (x - 6, y - 36), (x, y - 48), (x + 7, y - 34), (x + 15, y + 6)], steps=6), MUD)
    for (cx, cy, r) in [(860, 640, 52), (640, 262, 34), (116, 700, 30)]:
        fill(cr, blob(cx, cy, r, jag=0.28), MUD)
    for _ in range(14):
        x, y = rnd.uniform(90, 920), rnd.uniform(700, 790)
        if math.dist((x, y), SNOUT) < 230: continue
        cr.arc(x, y, rnd.uniform(4, 9), 0, 2 * math.pi); cr.set_source_rgba(*MUD); cr.fill()
    cr.restore()

def outline(cr):
    path(cr, BODY_FUR); cr.set_source_rgba(*LINE); cr.set_line_width(LW)
    cr.set_line_join(cairo.LINE_JOIN_ROUND); cr.stroke()

# ---------------------------------------------------------------- mane
def mane(cr):
    """Warthog mane on the hump: clean outlined fur spikes, sweeping back."""
    xs = [150, 186, 226, 268, 312, 356, 400, 444, 488, 530]
    for k, x0 in enumerate(xs):
        t = k / (len(xs) - 1)
        x, y = min((p for p in BODY if p[1] < 420 and abs(p[0] - x0) < 30), key=lambda p: p[1] + abs(p[0] - x0) * 3)
        ang = -math.pi / 2 - 0.95 + 0.6 * t + rnd.uniform(-0.08, 0.08)
        h = (52 + 58 * math.sin(math.pi * (0.1 + 0.75 * t))) * rnd.uniform(0.85, 1.1)
        w = rnd.uniform(50, 62)
        poly = blade(x - math.cos(ang) * 26, y - math.sin(ang) * 26, ang, h + 26, w, bend=-0.2)
        fill_line(cr, poly, FUR if k % 2 else FUR_DK, LINE, LW)

# ---------------------------------------------------------------- ears
def ear(cr, base, tip, width, torn=False):
    bx, by = base; tx, ty = tip
    ang = math.atan2(ty - by, tx - bx); px, py = -math.sin(ang), math.cos(ang)
    l = (bx + px * width, by + py * width); r = (bx - px * width, by - py * width)
    outer = [l, (lerp(l[0], tx, .5) + px * 14, lerp(l[1], ty, .5) + py * 14), (tx, ty)]
    back = [(tx, ty), (lerp(r[0], tx, .5) - px * 6, lerp(r[1], ty, .5) - py * 6), r]
    poly = catmull(outer, closed=False, steps=8) + catmull(back, closed=False, steps=8)[1:]
    if torn:   # bite notch out of the back edge
        j = len(poly) - 9
        a, b = poly[j - 3], poly[j + 3]
        poly = poly[:j - 3] + [a, ((a[0] + b[0]) / 2 + px * 22, (a[1] + b[1]) / 2 + py * 22), b] + poly[j + 4:]
    fill_line(cr, poly, FUR, LINE, LW)
    inner = catmull([(lerp(bx, l[0], .5), lerp(by, l[1], .5)),
                     (lerp(bx, tx, .55) + px * 12, lerp(by, ty, .55) + py * 12),
                     (lerp(bx, tx, .8), lerp(by, ty, .8)),
                     (lerp(bx, r[0], .35), lerp(by, r[1], .35))], closed=False, steps=8)
    fill(cr, inner, FUR_DEEP)
    # tuft at the tip
    for k in (-1, 0, 1):
        fill(cr, blade(tx - math.cos(ang) * 4, ty - math.sin(ang) * 4, ang + k * 0.4, 30 - 6 * abs(k), 12, 0.1), LINE)

# ---------------------------------------------------------------- face
def wart(cr, x, y, r):
    """The brute's head bump, moved down to a warthog cheek wart."""
    fill_line(cr, blob(x, y, r, n=8, jag=0.08, sy=0.85), FUR, LINE, LW - 2)
    fill(cr, blob(x - r * 0.25, y - r * 0.25, r * 0.45, n=7, jag=0.1, sy=0.8), FUR_LT)

def eye(cr, c, side):
    cx, cy = c
    # eye bag arcs (brute has teal ones; ours are dark fur)
    for k in range(2):
        cr.save(); cr.translate(cx - side * 4, cy + 8 + k * 9); cr.scale(1, 0.95)
        cr.arc(0, 0, 50 + k * 8, math.radians(30 if side < 0 else 70), math.radians(110 if side < 0 else 150))
        cr.restore(); cr.set_source_rgba(*FUR_DEEP); cr.set_line_width(7 - k * 2)
        cr.set_line_cap(cairo.LINE_CAP_ROUND); cr.stroke()
    cr.save(); cr.translate(cx, cy); cr.scale(42, 50); cr.arc(0, 0, 1, 0, 2 * math.pi); cr.restore()
    cr.set_source_rgba(*LINE); cr.set_line_width(LW - 1); cr.stroke_preserve()
    cr.set_source_rgba(*WHITE); cr.fill()
    px, py = cx - side * 9, cy + 10
    cr.arc(px, py, 10, 0, 2 * math.pi); cr.set_source_rgba(*rgb(24, 16, 0)); cr.fill()
    cr.arc(px, py, 7.5, 0, 2 * math.pi); cr.set_source_rgba(*PUPIL); cr.fill()
    cr.arc(px - 3, py - 3, 2.5, 0, 2 * math.pi); cr.set_source_rgba(1, .94, .94, 1); cr.fill()
    # heavy angry lid (brute Lid_Down style: body colour, outlined bottom edge)
    cr.save(); cr.translate(cx, cy); cr.scale(42, 50); cr.arc(0, 0, 1, 0, 2 * math.pi); cr.restore()
    cr.save(); cr.clip()
    lo, hi = (cy - 4, cy - 26) if side < 0 else (cy - 26, cy - 4)   # low on the snout side
    lid = [(cx - 50, cy - 60), (cx + 50, cy - 60), (cx + 50, hi if side < 0 else lo), (cx - 50, lo if side < 0 else hi)]
    lid = [(cx - 50, cy - 60), (cx + 50, cy - 60), (cx + 50, lo if side < 0 else hi), (cx - 50, hi if side < 0 else lo)]
    path(cr, lid); cr.set_source_rgba(*FUR); cr.fill_preserve()
    cr.set_source_rgba(*LINE); cr.set_line_width(LW); cr.stroke()
    cr.restore()

def brow(cr, c, side):
    """Brute-style flat dark brow bar, roughed up with triangular fur tips."""
    cx, cy = c[0] - side * 6, c[1] - 58
    inner = 1 if side < 0 else -1          # +x is towards the snout for left eye
    L, T = 88, 24
    drop = 26                               # inner end lower = scowl
    a = (cx - inner * L, cy - drop * 0.4); b = (cx + inner * L, cy + drop * 0.6)
    ang = math.atan2(b[1] - a[1], b[0] - a[0]); px, py = -math.sin(ang), math.cos(ang)
    top = []
    for k in range(4):
        t = k / 3
        x, y = lerp(a[0], b[0], t), lerp(a[1], b[1], t)
        top.append((x - px * T, y - py * T))
        if k < 3:   # fur spike between samples, raking back away from the snout
            t2 = (k + 0.5) / 3
            x2, y2 = lerp(a[0], b[0], t2), lerp(a[1], b[1], t2)
            top.append((x2 - px * (T + 30) - math.cos(ang) * 34, y2 - py * (T + 30) - math.sin(ang) * 34))
    bot = [(lerp(b[0], a[0], t) + px * T * 0.9, lerp(b[1], a[1], t) + py * T * 0.9 + 6 * math.sin(math.pi * t)) for t in [k / 8 for k in range(9)]]
    poly = top + bot
    path(cr, poly); cr.set_source_rgba(*BROW); cr.set_line_join(cairo.LINE_JOIN_ROUND)
    cr.set_line_width(4); cr.stroke_preserve(); cr.fill()

def scar(cr):
    """Claw scar over the right eye: three flat dark gashes (brute uses flat
    stitch marks the same way)."""
    for k in range(3):
        x0, y0 = 690 + k * 30, 380 + k * 6
        pts = catmull([(x0, y0), (x0 + 26, y0 + 90), (x0 + 58, y0 + 200)], closed=False, steps=10)
        path(cr, pts, close=False); cr.set_source_rgba(*FUR_DEEP); cr.set_line_width(12 - k)
        cr.set_line_cap(cairo.LINE_CAP_ROUND); cr.stroke()
        path(cr, pts[3:-3], close=False); cr.set_source_rgba(*PINK_DK); cr.set_line_width(4); cr.stroke()

def snout(cr):
    cx, cy = SNOUT
    # broad flat warthog disc: rounded trapezoid, wider than tall
    shape = catmull([(cx - 70, cy - 86), (cx + 70, cy - 86), (cx + 132, cy - 40), (cx + 150, cy + 30),
                     (cx + 112, cy + 82), (cx, cy + 96), (cx - 112, cy + 82), (cx - 150, cy + 30),
                     (cx - 132, cy - 40)], steps=10)
    fill_line(cr, shape, PINK_DK, PINK_LN, LW)
    cr.save(); path(cr, shape); cr.clip()
    inner = [(cx + (x - cx) * 0.95 - 8, cy + (y - cy) * 0.92 - 8) for x, y in shape]
    fill(cr, inner, PINK)
    # light rim on upper-left (as on the brute nose)
    rim = catmull([(cx - 138, cy + 20), (cx - 124, cy - 40), (cx - 66, cy - 80), (cx + 60, cy - 80),
                   (cx - 40, cy - 64), (cx - 104, cy - 26)], steps=8)
    fill(cr, rim, PINK_LT)
    # rooting dirt on the lower lip of the disc
    fill(cr, blob(cx + 70, cy + 84, 46, jag=0.35), MUD)
    fill(cr, blob(cx - 90, cy + 86, 30, jag=0.35), MUD)
    cr.restore()
    for s in (-1, 1):   # nostrils: brute-style dark teardrops, flared outward
        nx, ny = cx + s * 54, cy + 10
        tear = catmull([(nx + s * 6, ny - 52), (nx + s * 26, ny - 8), (nx + s * 18, ny + 34),
                        (nx - s * 10, ny + 40), (nx - s * 22, ny + 8)], steps=8)
        fill(cr, [(x + s * 4, y + 5) for x, y in tear], PINK_LN)
        fill(cr, tear, NOSTRIL)
    cr.save(); cr.translate(cx + 112, cy + 40); cr.rotate(-0.5); cr.scale(9, 14)
    cr.arc(0, 0, 1, 0, 2 * math.pi); cr.restore(); cr.set_source_rgba(1, 0.92, 0.96, 0.9); cr.fill()

def muzzle(cr):
    """Fur barrel behind the disc: makes the snout jut out like a boar's."""
    cx, cy = SNOUT
    m = catmull([(cx - 120, cy - 120), (cx + 120, cy - 120), (cx + 196, cy - 10), (cx + 186, cy + 110),
                 (cx, cy + 150), (cx - 186, cy + 110), (cx - 196, cy - 10)], steps=10)
    fill_line(cr, m, FUR, LINE, LW)
    cr.save(); path(cr, m); cr.clip()
    fill(cr, [(x, y + 40) for x, y in blob(cx + 10, cy + 70, 200, n=10, jag=0.05, sy=0.55)], FUR_DK)
    for k in range(3):   # wrinkle ridges on the bridge
        y = cy - 104 + k * 13
        pts = catmull([(cx - 64 + k * 10, y + 8), (cx, y - 4), (cx + 64 - k * 10, y + 8)], closed=False, steps=8)
        path(cr, pts, close=False); cr.set_source_rgba(*FUR_DK); cr.set_line_width(6)
        cr.set_line_cap(cairo.LINE_CAP_ROUND); cr.stroke()
    for s in (-1, 1):    # fur blades on the muzzle cheeks
        for k in range(3):
            fill(cr, blade(cx + s * (150 + k * 8), cy - 30 + k * 40, math.pi / 2 + s * -0.9, 40, 16, 0.1 * s), FUR_DK)
    cr.restore()

def mouth(cr):
    cx = SNOUT[0]
    lip = catmull([(cx - 168, 738), (cx - 90, 792), (cx, 806), (cx + 90, 792), (cx + 168, 738),
                   (cx + 90, 770), (cx, 778), (cx - 90, 770)], steps=8)
    fill_line(cr, lip, rgb(41, 0, 0), LINE, LW - 2)
    for k, (dx, h, chip) in enumerate([(-96, 34, 0), (-40, 28, 1), (16, 36, 0), (72, 26, 0)]):
        x = cx + dx; y = 790
        top = y - h
        pts = [(x - 20, y + 2), (x - 20, top + 6), (x - 14, top)]
        pts += [(x - 2, top + 12), (x + 6, top - 2)] if chip else []
        pts += [(x + 14, top), (x + 20, top + 6), (x + 20, y + 2)]
        fill_line(cr, pts, TOOTH, TOOTH_LN, 5)
        fill(cr, [(x + 8, top + 8), (x + 16, top + 8), (x + 16, y - 2), (x + 8, y - 2)], TOOTH_SH)

def upper_tusks(cr):
    """Warthog's second, shorter pair, curling out from under the disc."""
    for s in (-1, 1):
        x, y = SNOUT[0] + s * 128, 706
        pts = catmull([(x, y + 14), (x + s * 34, y + 2), (x + s * 62, y - 34), (x + s * 50, y - 6),
                       (x + s * 22, y + 26)], steps=6)
        fill_line(cr, pts, TOOTH, TOOTH_LN, LW - 3)

# Left tusk traced from ref_tusk_shape.png: outer edge up to the tip, then
# the inner edge back down.  The open bottom is the root.
TUSK_OUTER = [(172, 362), (138, 334), (122, 290), (128, 246), (150, 214), (186, 192), (226, 180), (257, 175)]
TUSK_INNER = [(257, 175), (240, 196), (222, 230), (208, 266), (203, 298), (210, 322), (224, 336)]
TUSK_SX, TUSK_SY = 1.3, 1.5
TUSK_THIN = 0.3    # pull the inner edge toward the outer one

def tusk(cr, side):
    bx, by = SNOUT[0] + side * 172, 752
    def m(p):
        x, y = p
        dx = (x - 198) * TUSK_SX
        return (bx + (dx if side < 0 else -dx), by + (y - 350) * TUSK_SY)
    o_s = catmull(TUSK_OUTER, closed=False, steps=10)
    i_s = catmull(TUSK_INNER, closed=False, steps=10)
    i_s = [i_s[0]] + [(lerp(p[0], q[0], TUSK_THIN * min(1, k / 12)), lerp(p[1], q[1], TUSK_THIN * min(1, k / 12)))
                      for k, p in enumerate(i_s[1:], 1)
                      for q in [min(o_s, key=lambda o: math.dist(o, p))]]
    outer = [m(p) for p in o_s]
    inner = [m(p) for p in i_s]
    poly = outer + inner[1:]
    fill_line(cr, poly, TOOTH, TOOTH_LN, LW)
    cr.save(); path(cr, poly); cr.clip()
    # shade band along the inner curve (flat, cel)
    sh = inner + [(x + (12 if side < 0 else -12) * -1 * -1, y) for x, y in []]
    band = inner + [(lerp(i[0], o[0], 0.32), lerp(i[1], o[1], 0.32)) for i, o in zip(reversed(inner), outer)]
    fill(cr, band, TOOTH_SH)
    # highlight sliver along the outer curve
    hl = [(lerp(o[0], i[0], 0.16), lerp(o[1], i[1], 0.16)) for o, i in zip(outer[6:50], list(reversed(inner))[6:50])]
    path(cr, hl, close=False); cr.set_source_rgba(1, 1, 0.92, 1); cr.set_line_width(7)
    cr.set_line_cap(cairo.LINE_CAP_ROUND); cr.stroke()
    # stained root + growth rings
    ys = [p[1] for p in poly]; bot = max(ys)
    root = [(-50 + bx, bot + 20), (bx + 70, bot + 20), (bx + 70, bot - 48), (bx + 20, bot - 34), (bx - 20, bot - 52), (bx - 50, bot - 40)]
    fill(cr, catmull(root, steps=6), TOOTH_ST)
    fill(cr, blob(bx + side * 6, bot - 6, 34, jag=0.4), MUD)
    for f in (0.16, 0.26):
        i0 = int(f * len(outer)); a = outer[i0]; b = list(reversed(inner))[min(i0, len(inner) - 1)]
        path(cr, [a, b], close=False); cr.set_source_rgba(*TOOTH_ST); cr.set_line_width(4); cr.stroke()
    cr.restore()

def shadow(cr):
    cr.save(); cr.translate(500, 862); cr.scale(1, 0.12)
    cr.arc(0, 0, 470, 0, 2 * math.pi); cr.restore(); cr.set_source_rgba(0, 0, 0, 0.35); cr.fill()

# ---------------------------------------------------------------- compose
def render():
    surf = cairo.ImageSurface(cairo.FORMAT_ARGB32, W, H)
    cr = cairo.Context(surf)
    shadow(cr)
    mane(cr)
    ear(cr, (580, 250), (630, 104), 48)
    ear(cr, (756, 330), (856, 212), 46, torn=True)
    body(cr)
    fur_marks(cr)
    mud(cr)
    outline(cr)
    scar(cr)
    eye(cr, EYE_L, -1); eye(cr, EYE_R, 1)
    brow(cr, EYE_L, -1); brow(cr, EYE_R, 1)
    wart(cr, 120, 610, 30)       # the old head bump -> warthog cheek wart
    wart(cr, 800, 612, 22)
    muzzle(cr)
    mouth(cr)
    upper_tusks(cr)
    snout(cr)
    tusk(cr, -1); tusk(cr, 1)
    os.makedirs(OUT, exist_ok=True)
    surf.write_to_png(os.path.join(OUT, "primal_brute.png"))
    from PIL import Image
    art = Image.open(os.path.join(OUT, "primal_brute.png"))
    # base brute at matching scale: its body texture is 332 px; ours spans
    # ~876 px at 2.6x texture scale -> base brute shown at 332*2.6/1.35 ...
    ref = Image.open(os.path.join(HERE, "ref_brute.png")).convert("RGBA")
    k = (876 / 1.35) / 560
    ref = ref.resize((int(ref.width * k), int(ref.height * k)))
    pv = Image.new("RGBA", (W + ref.width + 40, H), (200, 200, 200, 255))
    pv.alpha_composite(ref, (10, H - ref.height - 70)); pv.alpha_composite(art, (ref.width + 30, 0))
    pv.save(os.path.join(OUT, "preview.png"))

if __name__ == "__main__":
    render()
