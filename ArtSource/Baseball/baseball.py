"""Worn baseball sprite (no logo), for Bomb's baseball glove (ArtSource/BaseballGlove).

Style follows the game's own sports sprites, e.g. the soccer ball
Assets/content/4_Characters/2_Pigs/1_MinionPig/BodyParts/OffHand_SportsmanC.png:
warm cream leather, smooth cel shading lit from the upper left, a soft dark warm outline.
Real-ball details from the reference photo: two seams of red V-stitches.

Detail (scales with size; finer at larger diameters):
  - stitches: denser at bigger sizes, shaded by where they sit on the ball, needle holes,
    small cast shadows on the leather
  - seam: sunken groove with a lit lip, leather dipping in along both sides
  - leather: pebbled grain, soft warm bounce light at the bottom
  - wear: dirt (also worked into the stitches), rubbed rough patches, scratches, a nick,
    a faint grass stain, faded stitches
  - a short run of stitching coming loose: seam split open, stretched empty holes,
    a slack loop and a frayed end, both casting shadows on the ball

Usage: python3 baseball.py [diameter_px]  ->  out/Baseball[_<d>].png, out/preview[_<d>].png
The glove (258x156) pocket fits about 72 px; the first ~38 px design is the default.
"""
import math, os, random, sys
from PIL import Image, ImageChops, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "out")
DIAM = int(sys.argv[1]) if len(sys.argv) > 1 else 38
SS = 8                                  # supersampling
F = DIAM / 38                           # size relative to the 38 px design
U = F * SS                              # one "pixel" of the 38 px design, in canvas units
PX = SS                                 # one real output pixel, in canvas units
R = DIAM * SS / 2
PAD = R * 0.35
W = H = int(2 * (R + PAD))
CX = CY = W / 2
random.seed(5)

# finer stitching on bigger balls (a real ball has 108 stitches)
K = max(0.45, min(1.0, F ** -0.85))
STITCH = 1.3                            # stitch size multiplier

# --- palette (game sprites: warm, never pure white/black) ---
LIGHT = (250, 248, 236)
BASE = (236, 232, 212)
SHADE = (204, 196, 170)
SHADE2 = (178, 166, 138)
BOUNCE = (222, 212, 186)
OUTLINE = (78, 64, 50)
SEAM = (160, 146, 118)
SEAM_LIP = (252, 250, 240)
GAP = (90, 68, 52)
HOLE = (110, 84, 64)
DIRT = (168, 140, 100)
GRASS = (150, 158, 92)
SCUFF = (190, 178, 152)
RED = (214, 46, 40)
RED_SH = (172, 34, 34)
RED_FADED = (200, 104, 90)
RED_FADED_SH = (166, 84, 74)
RED_D = (124, 24, 24)
RED_H = (246, 124, 104)

# --- sphere / seam geometry ---
def rot(v, ax, ay, az):
    x, y, z = v
    c, s = math.cos(ax), math.sin(ax); y, z = y * c - z * s, y * s + z * c
    c, s = math.cos(ay), math.sin(ay); x, z = x * c + z * s, -x * s + z * c
    c, s = math.cos(az), math.sin(az); x, y = x * c - y * s, x * s + y * c
    return (x, y, z)

VIEW = (0.25, 0.45, -0.80)

def seam_pt(t, a=0.70):
    b = 1 - a
    p = (a * math.cos(t) + b * math.cos(3 * t), a * math.sin(t) - b * math.sin(3 * t),
         2 * math.sqrt(a * b) * math.sin(2 * t))
    n = math.sqrt(sum(c * c for c in p))
    return rot(tuple(c / n for c in p), *VIEW)

def norm(v):
    n = math.sqrt(sum(c * c for c in v)) or 1
    return tuple(c / n for c in v)

def cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])

def tangent(t):
    e = 1e-4
    return norm(tuple(q - p for p, q in zip(seam_pt(t - e), seam_pt(t + e))))

def offset(p, tv, nv, along, across):
    return norm(tuple(p[i] + tv[i] * along + nv[i] * across for i in range(3)))

def proj(p):
    return (CX + p[0] * R, CY - p[1] * R)

def vis(p, m=0.0):
    return p[2] > m

L = norm((-0.55, 0.60, 0.58))

def light_at(x, y):
    nx, ny = (x - CX) / R, -(y - CY) / R
    nz = math.sqrt(max(0.0, 1 - nx * nx - ny * ny))
    return nx * L[0] + ny * L[1] + nz * L[2]

def layer():
    return Image.new("RGBA", (W, H), (0, 0, 0, 0))

def tint(color, alpha_mask):
    l = Image.new("RGBA", (W, H), color + (0,))
    l.putalpha(alpha_mask)
    return l

def clip(img):
    img.putalpha(ImageChops.multiply(img.getchannel("A"), mask))
    return img

def blob(d, x0, y0, rx, ry, fill, n=11, jitter=0.3):
    pts = []
    for k in range(n):
        a = k / n * math.tau
        j = 1 + random.uniform(-jitter, jitter)
        pts.append((x0 + math.cos(a) * rx * j, y0 + math.sin(a) * ry * j))
    d.polygon(pts, fill=fill)

# --- body: smooth cel shading ---
mask = Image.new("L", (W, H), 0)
ImageDraw.Draw(mask).ellipse((CX - R, CY - R, CX + R, CY + R), fill=255)

body = layer()
px = body.load()
mk = mask.load()
for y in range(H):
    for x in range(W):
        if not mk[x, y]:
            continue
        nx, ny = (x - CX) / R, -(y - CY) / R
        d = light_at(x, y)
        if d > 0.80:
            c = LIGHT
        elif d > 0.22:
            c = BASE
        elif d > -0.18:
            c = SHADE
        else:
            c = SHADE2
        # warm bounce light along the bottom edge
        rr = nx * nx + ny * ny
        if rr > 0.78 and ny < -0.35 and nx > -0.55 and d < 0.0:
            c = BOUNCE
        px[x, y] = c + (255,)
body = body.filter(ImageFilter.GaussianBlur(U * 0.35))   # soften tone steps, painted look

# pebbled leather grain (fine speckle, about 1 output px)
cell = max(2, int(PX * 0.9))
gn = Image.effect_noise((W // cell + 2, H // cell + 2), 70).resize(
    ((W // cell + 2) * cell, (H // cell + 2) * cell), Image.BILINEAR).crop((0, 0, W, H))
gstr = min(1.0, 0.35 + 0.25 * F)
body.alpha_composite(tint(SHADE2, gn.point(lambda v: int(max(0, 128 - v) * 0.9 * gstr))))
body.alpha_composite(tint(LIGHT, gn.point(lambda v: int(max(0, v - 128) * 0.7 * gstr))))

# dirt: soft smudges, heavier toward the bottom and the shaded side
dirt = Image.new("L", (W, H), 0)
dd = ImageDraw.Draw(dirt)
for _ in range(9):
    ang = random.uniform(0.15 * math.pi, 1.05 * math.pi)        # lower half (screen y down)
    rr = random.uniform(0.35, 0.95) * R
    x0, y0 = CX + math.cos(ang) * rr, CY + math.sin(ang) * rr
    s = random.uniform(2.0, 4.5) * U
    dd.ellipse((x0 - s * 1.4, y0 - s, x0 + s * 1.4, y0 + s), fill=random.randint(60, 110))
for _ in range(4):
    ang = random.uniform(0, math.tau); rr = random.uniform(0.1, 0.7) * R
    x0, y0 = CX + math.cos(ang) * rr, CY + math.sin(ang) * rr
    s = random.uniform(1.5, 3.0) * U
    dd.ellipse((x0 - s, y0 - s * 0.7, x0 + s, y0 + s * 0.7), fill=random.randint(30, 60))
dirt = dirt.filter(ImageFilter.GaussianBlur(U * 1.6))
# grime gathers in the grain inside dirty areas
dirt_grain = ImageChops.multiply(dirt, gn.point(lambda v: min(255, max(0, (128 - v) * 4))))
body.alpha_composite(tint(DIRT, dirt))
body.alpha_composite(tint((128, 104, 72), dirt_grain.point(lambda v: v * 3 // 4)))

# faint grass stain, lower left
gs = Image.new("L", (W, H), 0)
gd = ImageDraw.Draw(gs)
gx, gy = CX - R * 0.45, CY + R * 0.55
for _ in range(4):
    blob(gd, gx + random.uniform(-2, 2) * U, gy + random.uniform(-1.5, 1.5) * U,
         random.uniform(2.0, 3.2) * U, random.uniform(1.0, 1.8) * U, random.randint(40, 70))
gs = gs.filter(ImageFilter.GaussianBlur(U * 0.9))
body.alpha_composite(tint(GRASS, gs))

# rubbed patches: leather worn rough and dull (lighter, with exposed rough speckle)
for (ax, ay) in ((-0.30, -0.10), (0.10, 0.60)):
    pm = Image.new("L", (W, H), 0)
    blob(ImageDraw.Draw(pm), CX + ax * R, CY + ay * R, 3.6 * U, 2.0 * U, 255, n=13, jitter=0.35)
    pm = pm.filter(ImageFilter.GaussianBlur(U * 0.7))
    body.alpha_composite(tint((214, 206, 184), pm.point(lambda v: v * 150 // 255)))
    rough = ImageChops.multiply(pm, gn.point(lambda v: 255 if v < 96 else 0))
    body.alpha_composite(tint((170, 156, 128), rough.point(lambda v: v * 170 // 255)))

draw = ImageDraw.Draw(body)

# scratches: a few short, gently curved strokes, spread out (never clumped into letter-like marks)
spots = [(-0.55, 0.05), (0.35, -0.45), (-0.15, 0.45), (0.55, 0.45), (-0.45, -0.45)]
for sx, sy in spots[: 3 + int(2 * min(1, F - 1))]:
    x0, y0 = CX + sx * R, CY + sy * R
    a2 = random.uniform(-0.5, 0.5) + (0 if random.random() < 0.5 else math.pi)
    ln = random.uniform(2.2, 3.4) * U
    pts = [(x0 + math.cos(a2 + u * 0.35) * ln * u, y0 + math.sin(a2 + u * 0.35) * ln * u)
           for u in (k / 6 for k in range(7))]
    draw.line(pts, fill=SCUFF + (255,), width=max(1, int(PX * 0.7)), joint="curve")
    if F > 1.4:
        draw.line([(x + PX * 0.5, y + PX * 0.6) for x, y in pts[1:-1]], fill=LIGHT + (255,),
                  width=max(1, int(PX * 0.5)), joint="curve")

# a nick: small curved cut, dark inside, torn lighter lip below
nx0, ny0 = CX - R * 0.05, CY - R * 0.62
nick = [(nx0 + math.cos(1.1 + u * 0.9) * 3.2 * U - 1.6 * U, ny0 + math.sin(1.1 + u * 0.9) * 1.4 * U)
        for u in (k / 8 for k in range(9))]
draw.line([(x, y + PX * 0.9) for x, y in nick], fill=(255, 253, 244, 255), width=max(1, int(PX * 0.9)), joint="curve")
draw.line(nick, fill=(150, 128, 100, 255), width=max(1, int(PX * 1.2)), joint="curve")

# --- seams ---
N = 2400
ts = [k / N * math.tau for k in range(N + 1)]

# loose run: the front-most stretch of the seam that crosses the ball's middle-right
cands = [t for t in ts if vis(seam_pt(t), 0.55)]
best = max(cands, key=lambda t: seam_pt(t)[2] + 0.35 * seam_pt(t)[0] - 0.25 * abs(seam_pt(t)[1]))
LOOSE = (best - 0.30, best + 0.30)
def loose(t):
    return LOOSE[0] <= t <= LOOSE[1]

def runs(cond):
    out, cur = [], []
    for t in ts:
        p = seam_pt(t)
        if vis(p) and cond(t):
            cur.append(proj(p))
        elif cur:
            out.append(cur); cur = []
    if cur:
        out.append(cur)
    return out

# leather dips into the seam: soft shade band on both sides
dip = Image.new("L", (W, H), 0)
for r in runs(lambda t: True):
    ImageDraw.Draw(dip).line(r, fill=255, width=int(U * 2.6 * STITCH), joint="curve")
dip = dip.filter(ImageFilter.GaussianBlur(U * 0.9))
body.alpha_composite(tint(SHADE2, dip.point(lambda v: v * 85 // 255)))
draw = ImageDraw.Draw(body)

# groove: lit lip on the light-facing side, dark sunken line
lip_dx, lip_dy = -PX * 0.55, -PX * 0.55
for r in runs(lambda t: not loose(t)):
    draw.line([(x + lip_dx, y + lip_dy) for x, y in r], fill=SEAM_LIP + (255,), width=max(1, int(PX * 0.7)), joint="curve")
    draw.line(r, fill=SEAM + (255,), width=max(1, int(PX * 0.85)), joint="curve")
for r in runs(loose):                      # the seam has split open here
    draw.line([(x + lip_dx, y + lip_dy) for x, y in r], fill=SEAM_LIP + (255,), width=int(U * 1.2), joint="curve")
    draw.line(r, fill=GAP + (255,), width=int(U * 1.35), joint="curve")
    draw.line([(x + PX * 0.3, y + PX * 0.3) for x, y in r], fill=(62, 46, 36, 255), width=max(1, int(U * 0.6)), joint="curve")

# stitches: V pairs straddling the seam (herringbone), foreshortened on the sphere
STEP = 0.165 * K * STITCH
ALONG_A, ALONG_B = 0.045 * K * STITCH, -0.040 * K * STITCH
ACROSS_A, ACROSS_B = 0.014, 0.115 * max(0.8, K ** 0.5) * STITCH
SW = max(K, 0.55) * 1.1 * STITCH                         # stitch line width scale
segs, holes = [], []
t = 0.0
while t < math.tau:
    p = seam_pt(t)
    if vis(p, 0.05):
        tv = tangent(t)
        nv = cross(p, tv)
        fs = 0.55 + 0.45 * p[2]                     # thinner toward the rim
        if loose(t):
            for side in (-1, 1):
                hx, hy = proj(offset(p, tv, nv, -0.03 * K, side * ACROSS_B * 0.92))
                holes.append((hx, hy, side, t, fs))
        else:
            faded = random.random() < 0.25
            for side in (-1, 1):
                A = proj(offset(p, tv, nv, ALONG_A, side * ACROSS_A))
                B = proj(offset(p, tv, nv, ALONG_B, side * ACROSS_B))
                segs.append((A, B, fs, faded, p[2]))
    t += STEP

# stitch cast shadows (down-right, away from the light)
sh = Image.new("L", (W, H), 0)
sd = ImageDraw.Draw(sh)
for A, B, fs, faded, z in segs:
    o = U * 0.55
    sd.line([(A[0] + o, A[1] + o), (B[0] + o, B[1] + o)], fill=255, width=max(1, int(U * 1.5 * fs * SW)))
sh = sh.filter(ImageFilter.GaussianBlur(U * 0.35))
body.alpha_composite(tint((140, 124, 98), sh.point(lambda v: v * 110 // 255)))
draw = ImageDraw.Draw(body)

for A, B, fs, faded, z in segs:
    lit = light_at((A[0] + B[0]) / 2, (A[1] + B[1]) / 2) > 0.15
    fill = (RED_FADED if lit else RED_FADED_SH) if faded else (RED if lit else RED_SH)
    w_out = max(1, int(U * 1.55 * fs * SW))
    w_in = max(1, int(U * 0.85 * fs * SW))
    # needle hole at the outer end
    hr = w_out * 0.42
    draw.ellipse((B[0] - hr, B[1] - hr, B[0] + hr, B[1] + hr), fill=(96, 70, 56, 255))
    draw.line([A, B], fill=RED_D + (255,), width=w_out)
    draw.line([A, B], fill=fill + (255,), width=w_in)
    # tiny highlight on the lit stitches
    if lit and not faded and z > 0.35:
        m0 = (A[0] * 0.75 + B[0] * 0.25 - PX * 0.25, A[1] * 0.75 + B[1] * 0.25 - PX * 0.3)
        m1 = (A[0] * 0.45 + B[0] * 0.55 - PX * 0.25, A[1] * 0.45 + B[1] * 0.55 - PX * 0.3)
        draw.line([m0, m1], fill=RED_H + (255,), width=max(1, int(w_in * 0.45)))

# empty, stretched holes along the loose run (torn lighter rim)
for hx, hy, side, t, fs in holes:
    r = U * 0.5 * fs
    draw.ellipse((hx - r * 1.2 + lip_dx, hy - r + lip_dy, hx + r * 1.2 + lip_dx, hy + r + lip_dy), fill=SEAM_LIP + (255,))
    draw.ellipse((hx - r * 1.2, hy - r, hx + r * 1.2, hy + r), fill=HOLE + (255,))
    draw.ellipse((hx - r * 0.5 + PX * 0.3, hy - r * 0.4 + PX * 0.3, hx + r * 0.6, hy + r * 0.5), fill=(60, 44, 34, 255))

# dirt worked into the stitches too
body.alpha_composite(tint(DIRT, dirt.point(lambda v: v * 3 // 5)))

clip(body)

# --- outline: soft, even, warm dark (slightly heavier at the bottom-right, away from the light) ---
grow = mask.filter(ImageFilter.MaxFilter(int(U * 2.0) | 1))
grow_heavy = mask.filter(ImageFilter.MaxFilter(int(U * 2.8) | 1))
heavy = Image.new("L", (W, H), 0)
ImageDraw.Draw(heavy).ellipse((CX - R * 0.6, CY - R * 0.4, CX + R * 1.6, CY + R * 1.8), fill=255)
heavy = heavy.filter(ImageFilter.GaussianBlur(R * 0.35))
ring = Image.composite(grow_heavy, grow, heavy).filter(ImageFilter.GaussianBlur(U * 0.25))
img = tint(OUTLINE, ring)
img.alpha_composite(body)
# inner rim: a thin darker band just inside the edge, as on the soccer ball
inner = mask.filter(ImageFilter.MinFilter(int(U * 1.3) | 1))
band = Image.composite(Image.new("L", (W, H), 0), mask, inner).filter(ImageFilter.GaussianBlur(U * 0.4))
img.alpha_composite(clip(tint((120, 104, 84), band.point(lambda v: v * 110 // 255))))

# --- loose threads (drawn over the outline; may poke out past the edge) ---
def bez(p0, p1, p2, p3, n=48):
    pts = []
    for s in range(n + 1):
        u = s / n; v = 1 - u
        pts.append((v ** 3 * p0[0] + 3 * v * v * u * p1[0] + 3 * v * u * u * p2[0] + u ** 3 * p3[0],
                    v ** 3 * p0[1] + 3 * v * v * u * p1[1] + 3 * v * u * u * p2[1] + u ** 3 * p3[1]))
    return pts

threads = []
if len(holes) >= 4:
    by_y = sorted(holes, key=lambda h: h[1])
    top, rest = by_y[0], by_y[1:]
    # slack loop: between two of the lower holes, sagging out past the right edge
    la, lb = rest[len(rest) // 2 - 1], rest[-1]
    lx = max(la[0], lb[0]) + U * 5.0
    my = (la[1] + lb[1]) / 2 + U * 1.0
    threads.append((bez(la[:2], (la[0] + U * 5, la[1] - U * 0.5), (lx, my - U * 3.0), (lx, my), 24)
                    + bez((lx, my), (lx, my + U * 3.0), (lb[0] + U * 5, lb[1] + U * 0.5), lb[:2], 24)[1:], False))
    # broken end: curls up and out from the top hole
    h = top
    threads.append((bez(h[:2], (h[0] + U * 3.5, h[1] - U * 1.0), (h[0] + U * 7.5, h[1] - U * 2.0),
                        (h[0] + U * 8.5, h[1] - U * 5.5)), True))

# their shadows on the ball
tsh = Image.new("L", (W, H), 0)
for pts, _ in threads:
    ImageDraw.Draw(tsh).line([(x + U * 0.9, y + U * 1.1) for x, y in pts], fill=255, width=int(U * 1.1), joint="curve")
tsh = ImageChops.multiply(tsh.filter(ImageFilter.GaussianBlur(U * 0.45)), inner)
img.alpha_composite(tint((120, 100, 76), tsh.point(lambda v: v * 120 // 255)))

th = ImageDraw.Draw(img)
TW = max(0.6, min(1.0, K * 1.3))
for pts, frayed in threads:
    th.line(pts, fill=RED_D + (255,), width=int(U * 1.25 * TW), joint="curve")
    th.line(pts, fill=RED + (255,), width=max(1, int(U * 0.6 * TW)), joint="curve")
    # twist: little dark ticks along the thread on bigger sizes
    if F > 1.4:
        for i in range(2, len(pts) - 2, 3):
            (x0, y0), (x1, y1) = pts[i - 1], pts[i + 1]
            d = norm((x1 - x0, y1 - y0, 0))
            nx, ny = -d[1], d[0]
            w = U * 0.3 * TW
            th.line([(pts[i][0] - nx * w - d[0] * w, pts[i][1] - ny * w - d[1] * w),
                     (pts[i][0] + nx * w + d[0] * w, pts[i][1] + ny * w + d[1] * w)],
                    fill=RED_SH + (255,), width=max(1, int(PX * 0.45)))
    # highlight on the upper-left side
    th.line([(x - PX * 0.3, y - PX * 0.3) for x, y in pts[: len(pts) * 2 // 3]],
            fill=RED_H + (255,), width=max(1, int(PX * 0.4)), joint="curve")
    if frayed:
        (x1, y1), (x0, y0) = pts[-1], pts[-6]
        d = norm((x1 - x0, y1 - y0, 0))
        for a in (-0.7, -0.1, 0.6):
            c, s = math.cos(a), math.sin(a)
            fx, fy = d[0] * c - d[1] * s, d[0] * s + d[1] * c
            th.line([(x1, y1), (x1 + fx * U * 1.1, y1 + fy * U * 1.1)], fill=RED_D + (255,),
                    width=max(1, int(PX * 0.7)))

# --- downsample, crop, save ---
small = img.resize((W // SS, H // SS), Image.LANCZOS)
bb = small.getchannel("A").point(lambda v: 255 if v > 6 else 0).getbbox()
small = small.crop((bb[0] - 1, bb[1] - 1, bb[2] + 1, bb[3] + 1))
os.makedirs(OUT, exist_ok=True)
suffix = "" if len(sys.argv) < 2 else f"_{DIAM}"
small.save(os.path.join(OUT, f"Baseball{suffix}.png"))
# where the ball is in the saved image (for pivots): centre and radius in output pixels
import json
json.dump({"size": list(small.size), "center": [round(CX / SS - (bb[0] - 1), 2), round(CY / SS - (bb[1] - 1), 2)],
           "radius": round(R / SS, 2)}, open(os.path.join(OUT, f"Baseball{suffix}.json"), "w"), indent=1)

z = max(2, round(240 / small.width))
big = small.resize((small.width * z, small.height * z), Image.NEAREST)
prev = Image.new("RGBA", (big.width + small.width + 30, big.height + 20), (150, 150, 150, 255))
prev.alpha_composite(big, (10, 10))
prev.alpha_composite(small, (big.width + 20, 10))
prev.save(os.path.join(OUT, f"preview{suffix}.png"))
print(f"Baseball{suffix}.png", small.size)
