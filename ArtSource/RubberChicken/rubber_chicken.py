#!/usr/bin/env python3
"""MainHand_RubberChicken (+ _Squished): a yellow rubber chicken swung by its legs, for Lassie the
brute (pig_brute_lassie). No rod: the hand grips the bundled orange legs on the left, the plump
plucked body sits in the middle, and the long neck ends in the head (red comb + wattle, open
beak) on the right, the impact end.

The _Squished sprite is the impact frame: the same chicken squashed along its length (fat body,
accordion neck, flattened head, eye squeezed shut, beak wide open). Both sprites share one canvas
(cropped to the union bbox), and the legs/feet are identical, so the grip pivot is the same and
the two textures can be swapped on the MainHand bone without a jump.

Style: main-story brute main hands (MainHand_Brute, MainHand_Brawler): flat base tone, a darker
band along the bottom, a soft highlight on top, and a hand-drawn ink outline in a mid-dark shade
of each part's own hue.

usage: rubber_chicken.py            -> out/MainHand_RubberChicken.png + out/MainHand_RubberChicken_Squished.png
"""
import math
import os
import random

import cairo
from PIL import Image, ImageChops, ImageFilter

W, H = 262, 112          # working canvas (final sprites are cropped to the union bbox)
SS = 4

Y_LIGHT = (255, 246, 160)    # rubber yellow
Y_BASE = (252, 212, 52)
Y_SHADE = (228, 160, 26)
Y_LINE = (176, 104, 20)

R_LIGHT = (255, 120, 96)     # comb / wattle
R_BASE = (226, 50, 38)
R_SHADE = (170, 26, 24)
R_LINE = (128, 20, 18)

O_LIGHT = (255, 196, 110)    # beak / legs / feet
O_BASE = (248, 136, 34)
O_SHADE = (206, 92, 20)
O_LINE = (150, 64, 16)

MOUTH = (120, 30, 30)
TONGUE = (236, 96, 104)
EYE_WHITE = (255, 255, 250)
PUPIL = (34, 26, 24)

OUTLINE = 1.9


def rgb(c, a=1.0):
    return (c[0] / 255.0, c[1] / 255.0, c[2] / 255.0, a)


def lerp(a, b, t):
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))


def new_layer():
    s = cairo.ImageSurface(cairo.FORMAT_ARGB32, W * SS, H * SS)
    c = cairo.Context(s)
    c.scale(SS, SS)
    c.set_line_cap(cairo.LINE_CAP_ROUND)
    c.set_line_join(cairo.LINE_JOIN_ROUND)
    return s, c


def to_pil(surface):
    w, h = surface.get_width(), surface.get_height()
    im = Image.frombuffer("RGBa", (w, h), bytes(surface.get_data()), "raw", "BGRa", surface.get_stride(), 1)
    return im.convert("RGBA")


# ------------------------------------------------------------------ ink outline (as corn_cob.py)
INK_LEVELS = [(0.8, 0.0), (1.25, 0.25), (1.7, 0.5), (2.2, 0.8)]


def _weight_field(size, seed):
    rnd = random.Random(seed)
    w, h = size
    gw, gh = 40, 12
    noise = Image.new("L", (gw, gh))
    noise.putdata([int(255 * rnd.random()) for _ in range(gw * gh)])
    noise = noise.resize((w, h), Image.BICUBIC).filter(ImageFilter.GaussianBlur(SS * 1.2))
    grad = Image.linear_gradient("L").resize((w, h))          # 0 at the top -> 255 at the bottom
    return Image.blend(grad, noise, 0.5)


def outlined(fill, color, seed, px=OUTLINE):
    """Variable-weight ink ring (thin on the lit top, heavy at the bottom, randomly swelling),
    partly over the fill's edge like a real inked line."""
    a = fill.getchannel("A")
    hard = a.point(lambda v: 255 if v > 90 else 0)
    scale = px / 1.75
    field = _weight_field(fill.size, seed)
    rings = []
    for out_px, in_px in INK_LEVELS:
        ro = max(1, int(round(out_px * scale * SS)))
        grown = hard.filter(ImageFilter.MaxFilter(2 * ro + 1))
        ri = int(round(in_px * scale * SS))
        inner = hard.filter(ImageFilter.MinFilter(2 * ri + 1)) if ri > 0 else hard
        rings.append(ImageChops.subtract(grown, inner))
    ink = rings[0]
    n = len(rings)
    for i in range(1, n):
        thr = int(255 * i / n)
        m = field.point(lambda v, thr=thr: 255 if v > thr else 0).filter(ImageFilter.GaussianBlur(SS * 0.6))
        ink = Image.composite(rings[i], ink, m)
    ink = ink.filter(ImageFilter.GaussianBlur(SS * 0.22))
    outer = ImageChops.lighter(ink, a)
    base = Image.new("RGBA", fill.size, color + (255,))
    base.putalpha(outer)
    base.alpha_composite(fill)
    over = Image.new("RGBA", fill.size, color + (255,))
    over.putalpha(ImageChops.multiply(ink, hard.filter(ImageFilter.GaussianBlur(SS * 0.2))))
    base.alpha_composite(over)
    return base


# ------------------------------------------------------------------ geometry helpers
def bez(p0, p1, p2, p3, t):
    u = 1 - t
    return tuple(u * u * u * p0[i] + 3 * u * u * t * p1[i] + 3 * u * t * t * p2[i] + t * t * t * p3[i] for i in range(2))


def tube(c, pts, widths):
    """Closed outline of a tube of varying width along a polyline (round caps)."""
    left, right = [], []
    for i, p in enumerate(pts):
        q0 = pts[max(0, i - 1)]
        q1 = pts[min(len(pts) - 1, i + 1)]
        dx, dy = q1[0] - q0[0], q1[1] - q0[1]
        L = math.hypot(dx, dy) or 1
        nx, ny = -dy / L, dx / L
        w = widths[i] * 0.5
        left.append((p[0] + nx * w, p[1] + ny * w))
        right.append((p[0] - nx * w, p[1] - ny * w))
    c.move_to(*left[0])
    for p in left[1:]:
        c.line_to(*p)
    for p in reversed(right):
        c.line_to(*p)
    c.close_path()
    # caps as separate circles (union under fill)
    c.new_sub_path()
    c.arc(pts[0][0], pts[0][1], widths[0] * 0.5, 0, 2 * math.pi)
    c.new_sub_path()
    c.arc(pts[-1][0], pts[-1][1], widths[-1] * 0.5, 0, 2 * math.pi)


def ellipse(c, cx, cy, rx, ry, rot=0.0):
    c.save()
    c.translate(cx, cy)
    c.rotate(math.radians(rot))
    c.scale(rx, ry)
    c.new_sub_path()
    c.arc(0, 0, 1, 0, 2 * math.pi)
    c.restore()


def blob(c, cx, cy, rx, ry, rot, seed, amp=0.035, n=72, egg=0.0):
    """Slightly lumpy ellipse (soft rubber)."""
    rnd = random.Random(seed)
    ph = [rnd.uniform(0, 6.28) for _ in range(3)]
    cr, sr = math.cos(math.radians(rot)), math.sin(math.radians(rot))
    for i in range(n + 1):
        t = 2 * math.pi * i / n
        k = 1 + amp * (math.sin(3 * t + ph[0]) + 0.6 * math.sin(5 * t + ph[1]) + 0.4 * math.sin(7 * t + ph[2]))
        x, y = rx * k * math.cos(t), ry * k * math.sin(t) * (1 + egg * math.cos(t))
        X, Y = cx + x * cr - y * sr, cy + x * sr + y * cr
        (c.move_to if i == 0 else c.line_to)(X, Y)
    c.close_path()


def shade_fill(path_fn, base, shade, light, off=(-1.6, -4.2), hl=None):
    """Flat story-style shading for a part: shade colour, then the base colour shifted up-left
    (leaves a shadow band along the bottom), then an optional soft highlight ellipse."""
    s, c = new_layer()
    path_fn(c)
    c.clip()
    c.set_source_rgba(*rgb(shade))
    c.paint()
    c.save()
    c.translate(*off)
    path_fn(c)
    c.set_source_rgba(*rgb(base))
    c.fill()
    c.restore()
    if hl:
        cx, cy, rx, ry, rot = hl
        c.save()
        c.translate(cx, cy)
        c.rotate(math.radians(rot))
        c.scale(rx, ry)
        g = cairo.RadialGradient(0, 0, 0, 0, 0, 1)
        g.add_color_stop_rgba(0.0, *rgb(light, 0.95))
        g.add_color_stop_rgba(0.55, *rgb(light, 0.75))
        g.add_color_stop_rgba(1.0, *rgb(light, 0.0))
        c.set_source(g)
        c.arc(0, 0, 1, 0, 2 * math.pi)
        c.fill()
        c.restore()
    return s, c


# ------------------------------------------------------------------ chicken pose
NORMAL = dict(
    body=(122, 55, 46, 24, -10),         # cx, cy, rx, ry, rot
    egg=0.16,
    tail=[(82, 50), (64, 36), (72, 28), (92, 42)],
    neck=[(160, 44), (184, 26), (200, 52), (222, 44)],
    neck_w=(19, 11),
    head=(228, 42, 15.0, 14.5),
    wrinkles=5,
    beak_open=9.0,
    eye="open",
    comb_flat=0.0,
)
SQUISHED = dict(
    body=(116, 55, 37, 33, -6),
    egg=0.12,
    tail=[(82, 46), (62, 30), (71, 21), (90, 37)],
    neck=[(146, 44), (158, 36), (166, 52), (178, 45)],
    neck_w=(24, 16),
    head=(186, 44, 10.5, 19.0),
    wrinkles=7,
    beak_open=19.0,
    eye="squeeze",
    comb_flat=1.0,
)

LEG_HIPS = [(98, 66), (106, 71)]          # far leg, near leg (same in both poses: they're in the fist)
ANKLES = [(33, 55), (38, 71)]


def neck_pts(P, n=40):
    return [bez(*P["neck"], t=i / (n - 1)) for i in range(n)]


def neck_widths(P, n=40):
    w0, w1 = P["neck_w"]
    return [w0 + (w1 - w0) * (i / (n - 1)) ** 0.8 for i in range(n)]


def yellow_path(P):
    def f(c):
        bx, by, rx, ry, rot = P["body"]
        blob(c, bx, by, rx, ry, rot, seed=3, egg=P.get("egg", 0.0))
        c.new_sub_path()
        t = P["tail"]
        c.move_to(*t[0])
        c.curve_to(*t[1], *t[2], *t[3])
        c.close_path()
        tube(c, neck_pts(P), neck_widths(P))
        hx, hy, hrx, hry = P["head"]
        ellipse(c, hx, hy, hrx, hry)
    return f


def draw_yellow(P, seed):
    path = yellow_path(P)
    bx, by, rx, ry, rot = P["body"]
    s, c = shade_fill(path, Y_BASE, Y_SHADE, Y_LIGHT, off=(-1.4, -4.6),
                      hl=(bx - rx * 0.12, by - ry * 0.5, rx * 0.62, ry * 0.26, rot - 4))
    # highlight streak along the top of the neck and the head
    pts = neck_pts(P)
    ws = neck_widths(P)
    c.set_source_rgba(*rgb(Y_LIGHT, 0.85))
    c.set_line_width(2.2)
    started = False
    for i in range(6, len(pts) - 6):
        q0, q1 = pts[i - 1], pts[i + 1]
        dx, dy = q1[0] - q0[0], q1[1] - q0[1]
        L = math.hypot(dx, dy) or 1
        nx, ny = -dy / L, dx / L
        if ny > 0:
            nx, ny = -nx, -ny
        o = ws[i] * 0.26
        (c.line_to if started else c.move_to)(pts[i][0] + nx * o, pts[i][1] + ny * o)
        started = True
    c.stroke()
    hx, hy, hrx, hry = P["head"]
    g = cairo.RadialGradient(hx - hrx * 0.35, hy - hry * 0.45, 0, hx - hrx * 0.35, hy - hry * 0.45, hrx * 0.6)
    g.add_color_stop_rgba(0, *rgb(Y_LIGHT, 0.9))
    g.add_color_stop_rgba(1, *rgb(Y_LIGHT, 0))
    c.set_source(g)
    c.paint()

    # plucked-skin goosebumps on the body
    rnd = random.Random(seed)
    cr, sr = math.cos(math.radians(rot)), math.sin(math.radians(rot))
    for _ in range(34):
        a = rnd.uniform(0, 2 * math.pi)
        d = math.sqrt(rnd.uniform(0.04, 0.8))
        x, y = rx * d * math.cos(a), ry * d * math.sin(a)
        X, Y = bx + x * cr - y * sr, by + x * sr + y * cr
        r = rnd.uniform(0.8, 1.3)
        c.set_source_rgba(*rgb(Y_SHADE, 0.55))
        c.arc(X + 0.35, Y + 0.45, r, 0, 2 * math.pi)
        c.fill()
        c.set_source_rgba(*rgb(Y_LIGHT, 0.7))
        c.arc(X - 0.3, Y - 0.35, r * 0.55, 0, 2 * math.pi)
        c.fill()

    # neck wrinkles (rubber folds): short arcs across the neck
    n = P["wrinkles"]
    for k in range(n):
        i = int(len(pts) * (0.12 + 0.72 * k / max(1, n - 1)))
        q0, q1 = pts[max(0, i - 1)], pts[min(len(pts) - 1, i + 1)]
        dx, dy = q1[0] - q0[0], q1[1] - q0[1]
        L = math.hypot(dx, dy) or 1
        tx, ty = dx / L, dy / L
        nx, ny = -ty, tx
        hw = ws[i] * 0.42
        p = pts[i]
        bow = 1.6
        c.set_source_rgba(*rgb(lerp(Y_SHADE, Y_LINE, 0.45), 0.85))
        c.set_line_width(1.25)
        c.move_to(p[0] + nx * hw, p[1] + ny * hw)
        c.curve_to(p[0] + nx * hw * 0.3 + tx * bow, p[1] + ny * hw * 0.3 + ty * bow,
                   p[0] - nx * hw * 0.3 + tx * bow, p[1] - ny * hw * 0.3 + ty * bow,
                   p[0] - nx * hw, p[1] - ny * hw)
        c.stroke()
        c.set_source_rgba(*rgb(Y_LIGHT, 0.75))
        c.set_line_width(0.8)
        c.move_to(p[0] + nx * hw * 0.8 - tx * 1.1, p[1] + ny * hw * 0.8 - ty * 1.1)
        c.curve_to(p[0] + nx * hw * 0.3 + tx * (bow - 1.1), p[1] + ny * hw * 0.3 + ty * (bow - 1.1),
                   p[0] - nx * hw * 0.3 + tx * (bow - 1.1), p[1] - ny * hw * 0.3 + ty * (bow - 1.1),
                   p[0] - nx * hw * 0.8 - tx * 1.1, p[1] - ny * hw * 0.8 - ty * 1.1)
        c.stroke()

    # wing nub: a plucked little wing folded on the body
    wx, wy = bx - rx * 0.05, by - ry * 0.02
    c.save()
    c.translate(wx, wy)
    c.rotate(math.radians(rot + 8))
    sq = 0.85 * rx / 47.0
    c.scale(sq, 0.85 * ry / 26.0)
    c.move_to(18, -10)
    c.curve_to(4, -16, -20, -10, -26, 2)
    c.curve_to(-22, 6, -18, 8, -14, 6)
    c.curve_to(-12, 10, -8, 11, -4, 8)
    c.curve_to(-1, 12, 4, 12, 7, 8)
    c.curve_to(14, 6, 20, 0, 18, -10)
    c.close_path()
    c.set_source_rgba(*rgb(lerp(Y_BASE, Y_SHADE, 0.3)))
    c.fill_preserve()
    c.restore()
    c.set_source_rgba(*rgb(lerp(Y_SHADE, Y_LINE, 0.6), 0.85))
    c.set_line_width(1.3)
    c.stroke()
    c.save()
    c.translate(wx, wy)
    c.rotate(math.radians(rot + 8))
    c.scale(sq, 0.85 * ry / 26.0)
    c.move_to(14, -9)
    c.curve_to(2, -13, -14, -9, -20, -1)
    c.restore()
    c.set_source_rgba(*rgb(Y_LIGHT, 0.85))
    c.set_line_width(1.6)
    c.stroke()
    return outlined(to_pil(s), Y_LINE, seed=seed + 11)


def draw_head_details(P):
    """Eye (open / squeezed shut) and nostril, drawn over the outlined yellow layer."""
    s, c = new_layer()
    hx, hy, hrx, hry = P["head"]
    ex, ey = hx + hrx * 0.22, hy - hry * 0.28
    if P["eye"] == "open":
        c.set_source_rgba(*rgb(EYE_WHITE))
        ellipse(c, ex, ey, 4.6, 5.0)
        c.fill_preserve()
        c.set_source_rgba(*rgb(Y_LINE))
        c.set_line_width(1.2)
        c.stroke()
        c.set_source_rgba(*rgb(PUPIL))
        ellipse(c, ex + 1.5, ey + 0.4, 2.0, 2.4)
        c.fill()
        c.set_source_rgba(1, 1, 1, 1)
        c.arc(ex + 2.1, ey - 0.6, 0.65, 0, 2 * math.pi)
        c.fill()
    else:
        # squeezed shut: a ">" pointing toward the beak, plus strain lines
        c.set_source_rgba(*rgb(PUPIL))
        c.set_line_width(2.1)
        c.move_to(ex - 3.6, ey - 4.8)
        c.line_to(ex + 3.0, ey)
        c.line_to(ex - 3.6, ey + 4.8)
        c.stroke()
        c.set_source_rgba(*rgb(Y_LINE, 0.9))
        c.set_line_width(1.0)
        for dy in (-6.2, 6.4):
            c.move_to(ex - 4.0, ey + dy)
            c.line_to(ex - 1.2, ey + dy * 1.25)
            c.stroke()
    return to_pil(s)


def draw_red(P, seed):
    """Comb on top of the head and wattle under the beak (drawn behind the head)."""
    hx, hy, hrx, hry = P["head"]
    fl = P["comb_flat"]

    def comb(c):
        # three lobes along the top of the head, leaning back; flattened + splayed when squished
        top = hy - hry
        lobes = [(-8.5, 9.0, -26), (0.0, 11.0, -6), (8.0, 8.5, 16)]
        for dx, r, ang in lobes:
            spread = 1 + 0.35 * fl
            ox = hx - 1.5 + dx * spread
            oy = top + 2.0
            a = math.radians(ang * spread - 90)
            L = r * (1 - 0.4 * fl)
            cx, cy = ox + math.cos(a) * L * 0.7, oy + math.sin(a) * L * 0.7
            ellipse(c, cx, cy, 5.0 * (1 + 0.25 * fl), L * 0.62, ang * spread)
        ellipse(c, hx - 1.0, top + 3.0, 10 * (1 + 0.3 * fl), 3.6, 0)

    def wattle(c):
        bx = hx + hrx * 0.55
        by = hy + hry * 0.55
        ellipse(c, bx - 1.0, by + 5.0 - 1.5 * fl, 4.8 * (1 + 0.4 * fl), 7.5 * (1 - 0.3 * fl), 10)
        ellipse(c, bx - 7.0, by + 3.0 - 1.0 * fl, 3.8 * (1 + 0.4 * fl), 5.6 * (1 - 0.3 * fl), -8)

    def both(c):
        comb(c)
        wattle(c)

    s, c = shade_fill(both, R_BASE, R_SHADE, R_LIGHT, off=(-0.8, -2.2),
                      hl=(hx - 2.0, hy - hry - 3.0 + 2.5 * fl, 7.0, 2.8, 0))
    return outlined(to_pil(s), R_LINE, seed=seed + 21, px=1.6)


def draw_beak(P, seed):
    hx, hy, hrx, hry = P["head"]
    bx = hx + hrx * 0.78
    by = hy + hry * 0.08
    op = P["beak_open"]
    up_len, lo_len = 15.0, 12.0

    def upper(c):
        c.move_to(bx - 2.0, by - 6.0)
        c.curve_to(bx + 6, by - 7.5, bx + up_len - 2, by - 3.5, bx + up_len, by - 0.6 - op * 0.15)
        c.curve_to(bx + up_len - 4, by + 0.2, bx + 4, by + 0.6, bx - 2.0, by + 0.8)
        c.close_path()

    def lower(c):
        a = math.radians(14 + op * 2.2)
        tip = (bx + math.cos(a) * lo_len, by + 1.5 + math.sin(a) * lo_len)
        c.move_to(bx - 2.0, by + 1.5)
        c.curve_to(bx + 4, by + 2.0, tip[0] - 3, tip[1] - 2.5, tip[0], tip[1])
        c.curve_to(tip[0] - 4, tip[1] + 2.2, bx + 2, by + 7.5, bx - 2.0, by + 7.0)
        c.close_path()

    def mouth(c):
        a = math.radians(14 + op * 2.2)
        tip = (bx + math.cos(a) * lo_len * 0.85, by + 1.5 + math.sin(a) * lo_len * 0.85)
        c.move_to(bx - 1.0, by + 0.8)
        c.line_to(bx + up_len * 0.82, by - 0.8 - op * 0.12)
        c.line_to(tip[0], tip[1])
        c.close_path()

    s, c = new_layer()
    mouth(c)
    c.set_source_rgba(*rgb(MOUTH))
    c.fill()
    if op > 12:
        a = math.radians(14 + op * 2.2)
        tx, ty = bx + math.cos(a) * 6.5, by + 2.5 + math.sin(a) * 6.5
        ellipse(c, tx, ty, 4.0, 2.2, math.degrees(a) - 10)
        c.set_source_rgba(*rgb(TONGUE))
        c.fill()
    mouth_im = outlined(to_pil(s), O_LINE, seed=seed + 31, px=1.0)

    lo, _ = shade_fill(lower, O_BASE, O_SHADE, O_LIGHT, off=(-0.6, -1.8))
    up, uc = shade_fill(upper, O_BASE, O_SHADE, O_LIGHT, off=(-0.5, -2.0),
                        hl=(bx + 4.5, by - 4.6, 5.0, 1.3, 8))
    # nostril
    uc.reset_clip()
    uc.set_source_rgba(*rgb(O_LINE))
    ellipse(uc, bx + 3.0, by - 3.6, 0.9, 0.6, 0)
    uc.fill()
    out = mouth_im
    out.alpha_composite(outlined(to_pil(lo), O_LINE, seed=seed + 32, px=1.5))
    out.alpha_composite(outlined(to_pil(up), O_LINE, seed=seed + 33, px=1.5))
    return out


def draw_leg(i, seed):
    """One orange leg + foot. The hand grips the legs, so both poses share these exactly."""
    hip, ank = LEG_HIPS[i], ANKLES[i]

    def path(c):
        n = 24
        mid = ((hip[0] + ank[0]) / 2 + 2, (hip[1] + ank[1]) / 2 + 3.5)
        pts = [bez(hip, mid, mid, ank, t=k / (n - 1)) for k in range(n)]
        ws = [5.6 - 1.8 * (k / (n - 1)) for k in range(n)]
        tube(c, pts, ws)
        # thigh stub where the leg joins the body
        ellipse(c, hip[0] + 4, hip[1] - 2.5, 10.5, 6.5, -24)
        # ankle knuckle
        ellipse(c, ank[0], ank[1], 3.6, 3.6)
        # toes: three forward (to the left), one back
        rnd = random.Random(seed + i)
        toes = [(-138 + 8 * i, 15.0), (-176 + 5 * i, 18.0), (-214 + 4 * i, 14.0), (-22 + 10 * i, 7.5)]
        for ang, L in toes:
            ang += rnd.uniform(-4, 4)
            a = math.radians(ang)
            m = 6
            tp = [(ank[0] + math.cos(a) * L * k / (m - 1) + math.sin(a) * 1.2 * math.sin(math.pi * k / (m - 1)),
                   ank[1] + math.sin(a) * L * k / (m - 1) - math.cos(a) * 1.2 * math.sin(math.pi * k / (m - 1)))
                  for k in range(m)]
            tw = [3.0, 2.8, 2.6, 2.4, 2.2, 2.0]
            tube(c, tp, tw)
            tip = tp[-1]
            ellipse(c, tip[0] + math.cos(a) * 0.8, tip[1] + math.sin(a) * 0.8, 1.8, 1.4, ang)

    s, c = shade_fill(path, O_BASE, O_SHADE, O_LIGHT, off=(-0.6, -1.9))
    # scale ridges along the shin
    c.set_source_rgba(*rgb(O_SHADE, 0.8))
    c.set_line_width(0.9)
    for k in range(1, 6):
        t = k / 6.5
        x = hip[0] + (ank[0] - hip[0]) * t
        y = hip[1] + (ank[1] - hip[1]) * t + 3.5 * math.sin(math.pi * t)
        c.move_to(x - 0.4, y - 2.0)
        c.line_to(x + 0.6, y + 2.0)
        c.stroke()
    return outlined(to_pil(s), O_LINE, seed=seed + 41 + i, px=1.5)


def render(P, seed=7):
    im = Image.new("RGBA", (W * SS, H * SS), (0, 0, 0, 0))
    im.alpha_composite(draw_leg(0, seed))         # far leg behind everything
    im.alpha_composite(draw_red(P, seed))         # comb + wattle behind the head
    im.alpha_composite(draw_yellow(P, seed))
    im.alpha_composite(draw_head_details(P))
    im.alpha_composite(draw_beak(P, seed))
    im.alpha_composite(draw_leg(1, seed))         # near leg in front of the body
    return im.resize((W, H), Image.LANCZOS)


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    out = os.path.join(here, "out")
    os.makedirs(out, exist_ok=True)
    a = render(NORMAL)
    b = render(SQUISHED)
    # one shared crop (union bbox + 1 px) so both sprites have the same size and grip pivot
    ba, bb = a.getchannel("A").getbbox(), b.getchannel("A").getbbox()
    box = (max(0, min(ba[0], bb[0]) - 1), max(0, min(ba[1], bb[1]) - 1),
           min(W, max(ba[2], bb[2]) + 1), min(H, max(ba[3], bb[3]) + 1))
    a.crop(box).save(os.path.join(out, "MainHand_RubberChicken.png"))
    b.crop(box).save(os.path.join(out, "MainHand_RubberChicken_Squished.png"))
    print("size", (box[2] - box[0], box[3] - box[1]), "crop", box)


if __name__ == "__main__":
    main()
