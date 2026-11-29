#!/usr/bin/env python3
"""MainHand_CornCob: a half-eaten corn cob on a wooden corn holder, for a future rogue minion pig.

Layout (left -> right, grip on the left like MainHand_Rogue):
  wooden corn holder (flared thumb cap, waisted handle) -> short steel pin -> bare cob (kernels
  bitten off, empty sockets showing) -> ragged bite line -> full kernel half -> rounded tip.

Style follows the minion-pig main hands (MainHand_Rogue, MainHand_FlowerPig): a dark outline tinted
with each part's own hue, soft top-light cylinder shading, a light streak along the top and a
darker band along the bottom.

usage: corn_cob.py [out.png]   (default: out/MainHand_CornCob.png next to this script)
"""
import math
import os
import random
import sys

import cairo
from PIL import Image, ImageChops, ImageFilter

W, H = 154, 56
OX = -4.6  # whole drawing shift: cap outline not clipped, space freed by the smaller holder trimmed
SS = 4
CY = 28.0

# ---- proportions (sprite px) ----
CAP_X0, CAP_X1 = 2.0, 9.0        # flared thumb cap
CAP_R = 10.0
NECK_X, NECK_R = 12.5, 5.2       # waist right after the cap
HOLD_X1, HOLD_R1 = 32.0, 6.4     # holder end where the pin comes out
PIN_X1 = 39.5                     # pin enters the cob here
COB_X0 = 36.5                     # cob butt
BARE_R0, BARE_R1 = 7.4, 9.3      # bare cob radius at butt / at bite (a real cob is ~60% of the ear's width)
BITE_X = 70.5                     # mean bite line
KERNEL_R = 17.6                   # radius over the kernels
TIP_X = 150.0
TIP_LEN = 17.0                    # length of the taper at the tip

ROWS = 12                         # kernel rows around the cob
KW = 7.0                          # kernel pitch along the cob

# ---- palette ----
K_LIGHT = (255, 246, 150)
K_BASE = (255, 214, 38)
K_SHADE = (236, 152, 18)
K_GAP = (226, 148, 14)
K_LINE = (186, 96, 18)          # carrot-like saturated orange-brown (game: 174,69,36)

C_LIGHT = (255, 249, 218)        # bare cob (eaten cob: ivory with a yellow tinge)
C_BASE = (247, 229, 162)
C_SHADE = (214, 180, 104)
C_PIT = (206, 172, 104)
C_PIT_DEEP = (176, 136, 70)
C_LINE = (150, 104, 50)          # cream part (game yellow/cream items: ~123,81,36)

W_LIGHT = (232, 156, 78)         # wood
W_BASE = (184, 104, 36)
W_SHADE = (130, 66, 20)
W_GRAIN = (150, 80, 26)
W_LINE = (124, 50, 18)           # wood (game wood: 150,60,28 / 109,28,4)

P_BASE = (190, 196, 204)         # steel pin
P_LINE = (88, 94, 108)

OUTLINE = 1.75                    # px outside the fill


def rgb(c, a=1.0):
    return (c[0] / 255.0, c[1] / 255.0, c[2] / 255.0, a)


def lerp(a, b, t):
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))


def new_layer():
    s = cairo.ImageSurface(cairo.FORMAT_ARGB32, W * SS, H * SS)
    c = cairo.Context(s)
    c.scale(SS, SS)
    c.translate(OX, 0)
    return s, c


def to_pil(surface):
    w, h = surface.get_width(), surface.get_height()
    im = Image.frombuffer("RGBa", (w, h), bytes(surface.get_data()), "raw", "BGRa", surface.get_stride(), 1)
    return im.convert("RGBA")


# hand-drawn line weight: (outer px, inner px) per level, thin lit side -> heavy shadow side
INK_LEVELS = [(0.8, 0.0), (1.25, 0.25), (1.7, 0.5), (2.2, 0.8)]
_ink_seed = [100]


def _weight_field(size):
    """0..1 line-weight field: heavier toward the bottom (shadow side) and toward the right,
    plus slow random swelling along the stroke like a brush/pen line."""
    _ink_seed[0] += 1
    rnd = random.Random(_ink_seed[0])
    w, h = size
    gw, gh = 30, 8
    noise = Image.new("L", (gw, gh))
    noise.putdata([int(255 * rnd.random()) for _ in range(gw * gh)])
    noise = noise.resize((w, h), Image.BICUBIC).filter(ImageFilter.GaussianBlur(SS * 1.2))
    grad = Image.new("L", (w, h))
    grad.putdata([max(0, min(255, int(255 * (0.5 + 0.55 * ((y / SS - CY) / (H * 0.5)) + 0.08 * (x / SS) / W))))
                  for y in range(h) for x in range(w)])
    return Image.blend(grad, noise, 0.5)


def outlined(fill, color, px=OUTLINE):
    """Hand-drawn outline: an ink ring whose width varies over the sprite (thin on the lit top,
    heavy on the shadow side, randomly swelling), drawn partly over the fill's edge like a
    real inked line. `px` scales the whole weight range (OUTLINE = the game's ~2 px line)."""
    a = fill.getchannel("A")
    hard = a.point(lambda v: 255 if v > 90 else 0)
    scale = px / OUTLINE
    field = _weight_field(fill.size)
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
    # ink over the fill's own edge (the inner part of the ring)
    over = Image.new("RGBA", fill.size, color + (255,))
    over.putalpha(ImageChops.multiply(ink, hard.filter(ImageFilter.GaussianBlur(SS * 0.2))))
    base.alpha_composite(over)
    return base


def cyl_shade(ctx, x0, x1, cy, r, light, base, shade, top_streak=True):
    """Vertical cylinder ramp over the current clip: light on top, dark band at the bottom."""
    g = cairo.LinearGradient(0, cy - r, 0, cy + r)
    g.add_color_stop_rgba(0.00, *rgb(base))
    g.add_color_stop_rgba(0.16, *rgb(light))
    g.add_color_stop_rgba(0.34, *rgb(lerp(light, base, 0.55)))
    g.add_color_stop_rgba(0.60, *rgb(base))
    g.add_color_stop_rgba(0.74, *rgb(lerp(base, shade, 0.6)))
    g.add_color_stop_rgba(1.00, *rgb(shade))
    ctx.set_source(g)
    ctx.rectangle(x0, cy - r - 2, x1 - x0, 2 * r + 4)
    ctx.fill()


# ---------------------------------------------------------------- holder
def holder_path(c):
    # flared thumb cap (left), waist, then a gently swelling handle to the pin end
    c.new_path()
    c.move_to(CAP_X0 + 2.0, CY - CAP_R)
    c.curve_to(CAP_X1 - 1.0, CY - CAP_R - 0.4, CAP_X1 + 0.5, CY - CAP_R + 1.5, CAP_X1 + 0.8, CY - CAP_R + 3.0)
    c.curve_to(CAP_X1 + 1.6, CY - NECK_R - 0.6, NECK_X - 1.0, CY - NECK_R, NECK_X, CY - NECK_R)
    c.curve_to(20, CY - NECK_R - 0.2, 28, CY - HOLD_R1 - 0.6, HOLD_X1 - 1.6, CY - HOLD_R1)
    c.curve_to(HOLD_X1 + 0.3, CY - HOLD_R1 + 0.2, HOLD_X1 + 0.8, CY - 3.0, HOLD_X1 + 0.8, CY)
    c.curve_to(HOLD_X1 + 0.8, CY + 3.0, HOLD_X1 + 0.3, CY + HOLD_R1 - 0.2, HOLD_X1 - 1.6, CY + HOLD_R1)
    c.curve_to(28, CY + HOLD_R1 + 0.6, 20, CY + NECK_R + 0.2, NECK_X, CY + NECK_R)
    c.curve_to(NECK_X - 1.0, CY + NECK_R, CAP_X1 + 1.6, CY + NECK_R + 0.6, CAP_X1 + 0.8, CY + CAP_R - 3.0)
    c.curve_to(CAP_X1 + 0.5, CY + CAP_R - 1.5, CAP_X1 - 1.0, CY + CAP_R + 0.4, CAP_X0 + 2.0, CY + CAP_R)
    c.curve_to(CAP_X0 - 0.6, CY + CAP_R - 0.5, CAP_X0 - 0.6, CY - CAP_R + 0.5, CAP_X0 + 2.0, CY - CAP_R)
    c.close_path()


KNOT = (21.5, CY + 1.6)  # knot on the handle (centre)


def rough_holder_path(c):
    """holder_path with its outline roughened: low-frequency wobble plus a couple of chips."""
    holder_path(c)
    flat = c.copy_path_flat()
    rnd = random.Random(HV['wobble_seed'])
    chips = HV['chips']  # (x, side) where a small chip is taken out
    pts = []
    for kind, p in flat:
        if kind in (cairo.PATH_MOVE_TO, cairo.PATH_LINE_TO):
            x, y = p
            side = 1 if y > CY else -1
            d = 0.3 * math.sin(x * 0.9 + side) + 0.16 * math.sin(x * 2.3 + 2 * side) + rnd.uniform(-0.07, 0.07)
            for cx, cs in chips:
                if cs == side:
                    d -= 0.8 * max(0.0, 1 - abs(x - cx) / 1.6) ** 0.8
            pts.append((x, y + side * d))
    c.new_path()
    c.move_to(*pts[0])
    for q in pts[1:]:
        c.line_to(*q)
    c.close_path()
    return chips


def grain_line(c, x0, x1, y0, y1, rnd, knot_push=True):
    """A wavy grain streak; lines near the knot bow around it."""
    n = 16
    for i in range(n + 1):
        u = i / n
        x = x0 + (x1 - x0) * u
        y = y0 + (y1 - y0) * u + 0.35 * math.sin(x * 0.9 + rnd.uniform(0, 0.4))
        if knot_push:
            dx, dy = x - KNOT[0], y - KNOT[1]
            dist = math.hypot(dx * 0.6, dy)
            if dist < 4.0:
                y += math.copysign((4.0 - dist) * 0.8, dy if dy != 0 else 1)
        (c.move_to if i == 0 else c.line_to)(x, y)


# Holder variants: 0 = the butt holder; 1 = the tip holder (user 2026-11-27: make it a different piece),
# same wood colour, own grain/chips/knot, smaller cap and one carved band on the handle.
HOLDER_VARIANTS = [
    dict(wobble_seed=21, seed=7, chips=[(16.5, -1), (27.0, 1), (5.0, 1)], knot=(21.5, CY + 1.6),
         cap_r=10.0, rings=[], wood=None),
    dict(wobble_seed=5, seed=31, chips=[(24.0, -1), (14.5, 1)], knot=(27.0, CY - 1.8),
         cap_r=8.8, rings=[18.0],
         wood=None),   # same wood colour as the butt holder (user 2026-11-27)
]
HV = HOLDER_VARIANTS[0]


def draw_holder_variant(v):
    """draw_holder() with variant v's seeds/shape/palette swapped into the module globals."""
    global HV, KNOT, CAP_R, W_LIGHT, W_BASE, W_SHADE, W_GRAIN, W_LINE
    saved = (HV, KNOT, CAP_R, W_LIGHT, W_BASE, W_SHADE, W_GRAIN, W_LINE)
    HV = HOLDER_VARIANTS[v]
    KNOT, CAP_R = HV['knot'], HV['cap_r']
    if HV['wood']:
        g = HV['wood']
        W_LIGHT, W_BASE, W_SHADE, W_GRAIN, W_LINE = g['W_LIGHT'], g['W_BASE'], g['W_SHADE'], g['W_GRAIN'], g['W_LINE']
    try:
        return draw_holder()
    finally:
        HV, KNOT, CAP_R, W_LIGHT, W_BASE, W_SHADE, W_GRAIN, W_LINE = saved


HOLDER_SCALE = 0.8   # holder drawn smaller (user 2026-11-27), scaled about its pin end so it stays on the cob


def draw_holder():
    s, c = new_layer()
    c.translate(HOLD_X1, CY)
    c.scale(HOLDER_SCALE, HOLDER_SCALE)
    c.translate(-HOLD_X1, -CY)
    chips = rough_holder_path(c)
    c.save()
    c.clip()
    cyl_shade(c, 0, HOLD_X1 + 2, CY, HOLD_R1 + 1.5, W_LIGHT, W_BASE, W_SHADE)
    # the cap is taller: its own ramp
    c.save()
    c.rectangle(0, 0, CAP_X1 + 1.2, H)
    c.clip()
    cyl_shade(c, 0, CAP_X1 + 1.2, CY, CAP_R, W_LIGHT, W_BASE, W_SHADE)
    c.restore()
    rnd = random.Random(HV['seed'])
    c.set_line_cap(cairo.LINE_CAP_ROUND)

    # blotchy tone: a few soft darker patches so the wood isn't one clean ramp
    for _ in range(7):
        bx, by = rnd.uniform(4, HOLD_X1), CY + rnd.uniform(-5, 5)
        c.save()
        c.translate(bx, by)
        c.scale(rnd.uniform(2.5, 5.0), rnd.uniform(0.8, 1.6))
        c.arc(0, 0, 1, 0, 2 * math.pi)
        c.restore()
        c.set_source_rgba(*rgb(W_SHADE, rnd.uniform(0.15, 0.3)))
        c.fill()

    # cap: vertical grain on the flange side, and the flange's shadowed lip
    c.set_line_width(0.5)
    for gx in (3.4, 5.0, 6.6, 8.0):
        c.set_source_rgba(*rgb(W_SHADE, rnd.uniform(0.4, 0.6)))
        c.move_to(gx + rnd.uniform(-0.3, 0.3), CY - CAP_R + rnd.uniform(1.5, 3.5))
        c.curve_to(gx - 0.8, CY - 2, gx + 0.8, CY + 2, gx + rnd.uniform(-0.4, 0.4), CY + CAP_R - rnd.uniform(1.5, 3.5))
        c.stroke()
    c.set_line_width(1.1)
    c.set_source_rgba(*rgb(W_SHADE, 0.85))
    c.move_to(CAP_X1 + 0.4, CY - CAP_R + 3.2)
    c.curve_to(CAP_X1 - 0.4, CY - 3, CAP_X1 - 0.4, CY + 3, CAP_X1 + 0.4, CY + CAP_R - 3.2)
    c.stroke()

    # handle grain: many wavy streaks, dark and light, of uneven length
    for k in range(11):
        off = -5.4 + k * 1.05 + rnd.uniform(-0.3, 0.3)
        x0 = NECK_X + rnd.uniform(-0.5, 6)
        x1 = HOLD_X1 - rnd.uniform(0, 9)
        dark = k % 3 != 0
        if dark:
            c.set_source_rgba(*rgb(lerp(W_SHADE, W_LINE, 0.4) if off > 0 else W_SHADE, rnd.uniform(0.35, 0.6)))
            c.set_line_width(rnd.uniform(0.5, 0.7))
        else:
            c.set_source_rgba(0.88, 0.8, 0.86, rnd.uniform(0.4, 0.6) if off < 0 else 0.2)
            c.set_line_width(0.6)
        grain_line(c, x0, x1, CY + off * 0.9, CY + off * 1.05, rnd)
        c.stroke()

    # knot: dark eye with a light ring and a darker core
    kx, ky = KNOT
    for rx, ry, col, a in ((2.3, 1.3, W_LIGHT, 0.45), (1.7, 0.95, W_SHADE, 0.85), (0.75, 0.42, W_LINE, 0.7)):
        c.save()
        c.translate(kx, ky)
        c.rotate(-0.15)
        c.scale(rx, ry)
        c.arc(0, 0, 1, 0, 2 * math.pi)
        c.restore()
        c.set_source_rgba(*rgb(col, a))
        c.fill()

    # chips: pale raw wood inside each nick
    for cx, side in chips:
        c.set_source_rgba(*rgb(W_LINE, 0.5))
        r = HOLD_R1 if cx > NECK_X else CAP_R
        r = NECK_R + (HOLD_R1 - NECK_R) * (cx - NECK_X) / (HOLD_X1 - NECK_X) if cx > NECK_X else CAP_R
        c.save()
        c.translate(cx, CY + side * (r - 1.6))
        c.scale(1.5, 0.35)
        c.arc(0, 0, 1, 0, 2 * math.pi)
        c.restore()
        c.fill()

    # carved band (variant only): a dark sunken groove ~2.4px wide with a lit lip on each side
    for rx in HV['rings']:
        u = (rx - NECK_X) / (HOLD_X1 - NECK_X)
        r = NECK_R + (HOLD_R1 - NECK_R) * u + 0.8
        c.set_source_rgba(*rgb(lerp(W_SHADE, W_LINE, 0.5), 0.95))
        c.move_to(rx - 1.2, CY - r)
        c.curve_to(rx - 0.2, CY - r * 0.4, rx - 0.2, CY + r * 0.4, rx - 1.2, CY + r)
        c.line_to(rx + 1.2, CY + r)
        c.curve_to(rx + 2.2, CY + r * 0.4, rx + 2.2, CY - r * 0.4, rx + 1.2, CY - r)
        c.close_path()
        c.fill()
        c.set_line_width(0.8)
        c.set_source_rgba(*rgb(W_LIGHT, 0.9))
        for dx in (-1.9, 1.9):
            c.move_to(rx + dx, CY - r + 0.9)
            c.curve_to(rx + dx + 0.9, CY - r * 0.4, rx + dx + 0.9, CY, rx + dx + 0.7, CY + r * 0.25)
            c.stroke()

    # broken lavender sheen along the top (game sticks)
    c.set_source_rgba(0.86, 0.78, 0.84, 0.7)
    c.set_line_width(1.1)
    for xa, xb in ((NECK_X + 2.5, 17.5), (19.0, 25.5), (27.0, HOLD_X1 - 2.5)):
        u = (xa - NECK_X) / (HOLD_X1 - NECK_X)
        y = CY - (NECK_R + (HOLD_R1 - NECK_R) * u) + 1.7
        c.move_to(xa, y)
        c.line_to(xb, y - 0.2)
        c.stroke()
    c.move_to(CAP_X0 + 2.5, CY - CAP_R + 2.6)
    c.line_to(CAP_X0 + 2.3, CY - 4.5)
    c.stroke()
    c.restore()
    return outlined(to_pil(s), W_LINE)


def draw_pin():
    s, c = new_layer()
    c.rectangle(HOLD_X1, CY - 1.3, COB_X0 - 0.6 - HOLD_X1, 2.6)
    c.save()
    c.clip()
    g = cairo.LinearGradient(0, CY - 1.3, 0, CY + 1.3)
    g.add_color_stop_rgba(0, *rgb((240, 244, 250)))
    g.add_color_stop_rgba(0.5, *rgb(P_BASE))
    g.add_color_stop_rgba(1, *rgb((120, 126, 140)))
    c.set_source(g)
    c.paint()
    c.restore()
    return outlined(to_pil(s), P_LINE, 0.9)


# ---------------------------------------------------------------- cob geometry
def kernel_radius(x):
    """Barrel profile of the WHOLE ear (butt to tip), bulging widest at the middle of the entire
    corn, not of the kernel segment. The bitten part just removes kernels from this profile, so
    there is no neck/dip at the bite (that read like a chicken wing)."""
    x_mid = 0.5 * (COB_X0 + TIP_X)
    R_BUTT, R_END = 15.2, 14.6
    if x < x_mid:
        u = max(0.0, (x - COB_X0) / (x_mid - COB_X0))
        body = R_BUTT + (KERNEL_R - R_BUTT) * math.sin(0.5 * math.pi * u)
    else:
        v = min(1.0, (x - x_mid) / (TIP_X - TIP_LEN - x_mid))
        body = KERNEL_R - (KERNEL_R - R_END) * v * v
    body *= 1.0 + 0.025 * math.sin(x * 0.41)
    t0 = TIP_X - TIP_LEN
    if x <= t0:
        return body
    v = min(1.0, (x - t0) / TIP_LEN)
    return body * math.sqrt(max(0.0, 1.0 - v ** 2.4))


def _cup_hash(i, side):
    v = math.sin(i * 12.9898 + side * 78.233) * 43758.5453
    return v - math.floor(v)


def bare_radius(x, side=0):
    """Radius of the bare cob. side=0: the smooth body (used for the texture). side=-1/+1: the top/
    bottom silhouette, where the empty kernel cups seen edge-on make a row of small rounded scallops
    (slightly uneven, like papery chaff rims), offset by half a cup between the two edges."""
    t = max(0.0, min(1.0, (x - COB_X0) / (BITE_X - COB_X0)))
    t = t ** 0.75                                   # tapers more toward the stalk end
    r = BARE_R0 + (BARE_R1 - BARE_R0) * t + 0.18 * math.sin(x * 0.29)
    if side:
        s = (x - COB_X0) / KW + (0.5 if side > 0 else 0.0)
        cup = math.floor(s)
        f = s - cup
        amp = 0.95 + 0.45 * _cup_hash(cup, side)
        r += amp * (math.sqrt(max(0.0, 1.0 - (2 * f - 1) ** 2)) - 0.62)
    # the stalk end narrows and rounds off where the holder goes in
    u = max(0.0, min(1.0, (x - COB_X0) / 6.5))
    return r * (0.72 + 0.28 * math.sin(u * math.pi / 2))


def row_angles():
    # rows evenly spaced, rotated half a step so no row sits exactly on the silhouette
    step = 2 * math.pi / ROWS
    return [(-math.pi / 2) + step * (k + 0.5) for k in range(ROWS)], step


def bare_path(c):
    x0, x1 = COB_X0, BITE_X + 12
    c.new_path()
    c.move_to(x0 + 2.2, CY - bare_radius(x0 + 2.2, -1))
    n = 160
    for i in range(n + 1):
        x = x0 + 2.2 + (x1 - x0 - 2.2) * i / n
        c.line_to(x, CY - bare_radius(x, -1))
    for i in range(n, -1, -1):
        x = x0 + 2.2 + (x1 - x0 - 2.2) * i / n
        c.line_to(x, CY + bare_radius(x, 1))
    r = bare_radius(x0)
    c.curve_to(x0 - 0.6, CY + r - 0.4, x0 - 0.6, CY - r + 0.4, x0 + 2.2, CY - r)
    c.close_path()


def draw_bare():
    s, c = new_layer()
    bare_path(c)
    c.save()
    c.clip()
    cyl_shade(c, 0, W, CY, BARE_R1, C_LIGHT, C_BASE, C_SHADE)
    # Eaten cob, like the real thing: kernel rows leave grooves along the cob; between them
    # each row is a chain of small cups (the sockets) walled by white papery chaff. Cups have a
    # shadowed upper wall and a yellowish floor. Bits of kernel skin cling here and there, and
    # whole stubs get common toward the bite where the teeth only sheared kernels off.
    angles, step = row_angles()
    rnd = random.Random(3)
    starts = bite_starts()
    x_lo, x_hi = COB_X0 + 1.0, max(starts) + 2

    def row_y(x, th):
        return CY + bare_radius(x) * math.sin(th)

    # 1) row grooves (darker) with a chaff ridge (white) just below each, front rows only
    for k, th in enumerate(angles):
        tb = th + step / 2
        if abs(tb) > math.radians(82):
            continue
        facing = math.cos(tb)
        n = 40
        c.new_path()
        for i in range(n + 1):
            x = x_lo + (min(starts[k], starts[(k + 1) % ROWS]) + 1 - x_lo) * i / n
            (c.move_to if i == 0 else c.line_to)(x, row_y(x, tb) + 0.15 * math.sin(x * 1.7 + k))
        c.set_source_rgba(*rgb((190, 146, 70), 0.55 + 0.3 * facing))
        c.set_line_width(0.45 + 0.4 * facing)
        c.stroke_preserve()
        c.set_source_rgba(*rgb((255, 252, 236), 0.75))
        c.save()
        c.translate(0, 0.65 * facing + 0.2)
        c.set_line_width(0.4 + 0.25 * facing)
        c.stroke()
        c.restore()
        c.new_path()

    # 2) socket cups along each row
    order = sorted(range(len(angles)), key=lambda k: math.cos(angles[k]))
    for k in order:
        th = angles[k]
        if abs(th) > math.radians(84):
            continue
        facing = math.cos(th)
        lit = 1.0 - (math.sin(th) + 1) / 2  # 1 at top
        x = COB_X0 + 3.4 + (KW * 0.5 if k % 2 else 0) + rnd.uniform(-0.8, 0.8)
        while x < starts[k] + 1.0:
            r = bare_radius(x)
            w = KW * rnd.uniform(0.66, 0.84)
            xx = x + rnd.uniform(-0.5, 0.5)
            th_j = th + rnd.uniform(-0.05, 0.05)
            ya = CY + r * math.sin(th_j - step * rnd.uniform(0.3, 0.38))
            yb = CY + r * math.sin(th_j + step * rnd.uniform(0.3, 0.38))
            hh = yb - ya
            if hh > 0.7:
                rr = min(w, hh) * 0.45
                rounded_rect(c, xx - w / 2, ya, w, hh, rr)
                floor = lerp((228, 192, 108), (246, 222, 148), lit)
                c.set_source_rgba(*rgb(floor, 0.95))
                c.fill()
                if hh > 1.2:   # shadowed upper wall
                    c.save()
                    rounded_rect(c, xx - w / 2, ya, w, hh, rr)
                    c.clip()
                    c.translate(xx, ya)
                    c.scale(w * 0.65, hh * 0.5 * (0.6 + 0.4 * facing))
                    c.arc(0, 0, 1, 0, 2 * math.pi)
                    c.restore()
                    c.set_source_rgba(*rgb((184, 136, 60), rnd.uniform(0.55, 0.8)))
                    c.fill()
                # chaff wall on the right of the cup (white papery divider)
                c.set_source_rgba(*rgb((255, 252, 236), 0.8))
                c.set_line_width(0.5)
                c.move_to(xx + w / 2 + 0.35, ya + hh * 0.15)
                c.line_to(xx + w / 2 + 0.35, yb - hh * 0.1)
                c.stroke()
                # leftover kernel stub: more likely the closer to the bite
                near = math.exp(-max(0.0, starts[k] - x - KW * 0.5) / 14.0)
                if hh > 1.2 and rnd.random() < 0.04 + 0.85 * near:
                    sh = hh * (rnd.uniform(0.35, 0.6) + 0.35 * near)
                    sw = w * (rnd.uniform(0.6, 0.8) + 0.2 * near)
                    sx = xx + rnd.uniform(-0.6, 0.6)
                    c.save()
                    c.translate(sx, yb - sh * 0.55)
                    c.scale(sw / 2, sh / 2)
                    c.arc(0, 0, 1, 0, 2 * math.pi)
                    c.restore()
                    c.set_source_rgba(*rgb(lerp(K_BASE, K_SHADE, 0.15 + 0.35 * (1 - lit))))
                    c.fill_preserve()
                    c.set_line_width(0.45)
                    c.set_source_rgba(*rgb(K_SHADE, 0.8))
                    c.stroke()
                    c.save()
                    c.translate(sx, yb - sh * 0.85)
                    c.scale(sw / 2 * 0.85, max(0.3, sh * 0.22))
                    c.arc(0, 0, 1, 0, 2 * math.pi)
                    c.restore()
                    c.set_source_rgba(*rgb((255, 240, 178), 0.95))
                    c.fill()
                elif hh > 1.0 and rnd.random() < 0.14:
                    # a torn bit of yellow kernel skin stuck in the cup
                    c.set_source_rgba(*rgb(lerp(K_BASE, K_SHADE, 0.3), 0.85))
                    c.save()
                    c.translate(xx + rnd.uniform(-w * 0.25, w * 0.25), yb - hh * 0.3)
                    c.rotate(rnd.uniform(-0.6, 0.6))
                    c.scale(rnd.uniform(0.5, 0.9), rnd.uniform(0.3, 0.5))
                    c.arc(0, 0, 1, 0, 2 * math.pi)
                    c.restore()
                    c.fill()
            x += KW

    # 3) stalk end: cut face seen slightly from the side, a woody ring around softer pith
    r0 = bare_radius(COB_X0 + 0.5)
    for rx, ry, col, a in ((1.9, r0 - 0.3, (206, 168, 92), 0.9), (1.3, r0 - 1.8, (236, 212, 150), 0.95), (0.7, r0 * 0.35, (220, 190, 120), 0.8)):
        c.save()
        c.translate(COB_X0 + 1.3, CY)
        c.scale(rx, ry)
        c.arc(0, 0, 1, 0, 2 * math.pi)
        c.restore()
        c.set_source_rgba(*rgb(col, a))
        c.fill()

    # soft sheen along the top (the cob is a little glossy/wet)
    c.set_source_rgba(1, 1, 0.95, 0.35)
    c.set_line_width(1.1)
    c.set_line_cap(cairo.LINE_CAP_ROUND)
    c.move_to(COB_X0 + 6, CY - BARE_R0 + 2.2)
    c.line_to(BITE_X - 6, CY - BARE_R1 + 2.2)
    c.stroke()
    c.restore()
    return outlined(to_pil(s), C_LINE)


def rounded_rect(c, x, y, w, h, r):
    r = max(0.0, min(r, w / 2, h / 2))
    c.new_path()
    c.arc(x + w - r, y + r, r, -math.pi / 2, 0)
    c.arc(x + w - r, y + h - r, r, 0, math.pi / 2)
    c.arc(x + r, y + h - r, r, math.pi / 2, math.pi)
    c.arc(x + r, y + r, r, math.pi, 1.5 * math.pi)
    c.close_path()


# ---------------------------------------------------------------- kernels
def bite_starts():
    """Per-row x where kernels start: a ragged, bitten line, deeper bites in arcs."""
    rnd = random.Random(11)
    angles, _ = row_angles()
    starts = []
    for k, th in enumerate(angles):
        # two overlapping bite arcs give the line a scalloped look
        y = math.sin(th)
        arc = 10.0 * y + 2.5 * math.cos(y * 6.5)
        starts.append(BITE_X + arc + rnd.uniform(-3.0, 3.0))
    return starts


def draw_kernels():
    """Real-corn look: round, uneven kernels on a smaller core. Each kernel is an ellipse whose
    centre sits a little outside the core, so the edge rows stick out of the silhouette as bumps.
    Rows wander (angle jitter + wobble along the cob), kernel sizes vary, a few are missing,
    and the jitter grows towards the tip where the kernels get small and crowded."""
    s, c = new_layer()
    angles, step = row_angles()
    starts = bite_starts()
    rnd = random.Random(5)
    K_TALL = 1.18  # on-screen kernel height factor (taller kernels, user 2026-11-27)
    PROT = 5.2  # how far a kernel stands proud of the core (longer kernels, user 2026-11-27)

    def core_r(x):
        return max(0.0, kernel_radius(x) - 2.6)   # core unchanged; longer kernels reach further out

    # core / gap colour, per row from that row's bite (ragged edge)
    for k, th in enumerate(angles):
        if abs(th) > math.radians(88):
            continue
        x0 = starts[k] - KW * 0.3
        n = 30
        top, bot = [], []
        for i in range(n + 1):
            x = x0 + (TIP_X - 2 - x0) * i / n
            r = core_r(x)
            top.append((x, CY + r * math.sin(max(-math.pi / 2, th - step * 0.6))))
            bot.append((x, CY + r * math.sin(min(math.pi / 2, th + step * 0.6))))
        c.new_path()
        c.move_to(*top[0])
        for p in top[1:] + list(reversed(bot)):
            c.line_to(*p)
        c.close_path()
        c.set_source_rgba(*rgb(K_GAP))
        c.fill()

    # build every kernel, then paint back (edge rows) to front (rows facing us)
    kernels = []
    nrnd = random.Random(9)  # natural variation (colour/shape/glint), separate from layout RNG
    row_phase = [rnd.uniform(0, 6.28) for _ in angles]
    row_off = [rnd.uniform(-0.07, 0.07) for _ in angles]
    for k, th0 in enumerate(angles):
        if abs(th0) > math.radians(100):
            continue
        x = starts[k] + (KW * 0.5 if k % 2 else 0) + rnd.uniform(-0.8, 0.8) + nrnd.uniform(-1.2, 1.2)
        first = True
        nth = 0
        while x < TIP_X - 1.5:
            R = kernel_radius(x)
            if R < 3.0:
                break
            tipness = max(0.0, 1.0 - R / KERNEL_R)          # 0 on the body, ->1 at the tip
            th = th0 + row_off[k] + 0.07 * math.cos(th0) * math.sin(x * 0.17 + row_phase[k]) + rnd.uniform(-0.035, 0.035) * (1 + 1.2 * tipness)
            size = rnd.uniform(0.86, 1.12) * (1.0 - 0.35 * tipness)
            if not first and rnd.random() < 0.012:
                x += KW * size              # a missing kernel
                continue
            kernels.append((math.cos(th), x, th, R, size, first, nth))
            first = False
            nth += 1
            x += KW * size * rnd.uniform(0.95, 1.05)

    kernels.sort(key=lambda kk: kk[0])
    # squashed kernels on the striking end (separate RNG so the rest of the layout is unchanged)
    srnd = random.Random(SQUASH_SEED)
    cands = [i for i, kk in enumerate(kernels)
             if kk[1] > TIP_X - TIP_LEN - SQUASH_REACH and kk[0] > 0.2 and not kk[5]]
    squashed = set(srnd.sample(cands, min(SQUASH_COUNT, len(cands))))
    late = []
    for idx, (facing, x, th, R, size, first, nth) in enumerate(kernels):
        if facing < -0.05:
            continue
        rc = core_r(x) + PROT * (0.15, 0.35, 0.5)[min(nth, 2)]  # kernel centre radius (bitten ones sit lower)
        cy = CY + rc * math.sin(th)
        # projected half sizes: face-on part (row width) + side-on part (protrusion)
        hy = 0.5 * (2 * rc * math.sin(step * 0.5) * max(0.0, facing) * 1.05 * size + PROT * abs(math.sin(th)) * 0.8)
        hy *= K_TALL                                   # taller kernels (user 2026-11-27)
        hx = KW * 0.5 * 0.98 * size
        if hy < 0.5:
            continue
        lit = 1.0 - (math.sin(th) + 1) / 2                  # 1 at top
        if lit > 0.66:
            base = lerp(K_BASE, K_LIGHT, 0.22)
        elif lit > 0.3:
            base = K_BASE
        else:
            base = lerp(K_BASE, K_SHADE, 0.5)
        xx = x + rnd.uniform(-0.25, 0.25)
        stub = first and rnd.random() < 2.0  # (keeps RNG in step) every row's first kernel is sheared
        if idx in squashed:
            rnd.uniform(-0.12, 0.12)  # keep the main RNG in step
            late.append((xx, cy, hx, hy, th, lit, base))
            continue
        # kernel body: a slightly squarish ellipse (kernels press against each other)
        tint = nrnd.random()
        if tint < 0.18:
            base = lerp(base, (255, 186, 30), nrnd.uniform(0.3, 0.6))      # deeper, oranger kernel
        elif tint > 0.85:
            base = lerp(base, (255, 236, 130), nrnd.uniform(0.3, 0.55))    # paler kernel
        else:
            base = lerp(base, K_LIGHT, nrnd.uniform(-0.06, 0.1))
        base = tuple(max(0, min(255, v)) for v in base)
        n_shape = nrnd.uniform(2.1, 3.0)
        hx *= nrnd.uniform(0.9, 1.08)
        hy *= nrnd.uniform(0.9, 1.08)
        rot = rnd.uniform(-0.12, 0.12) + nrnd.uniform(-0.12, 0.12)
        # subtle sharpening (as on the grilled corn): a faint seam on the shadow side, the shaded
        # body, then a lit face shifted toward the light
        c.save()
        c.translate(xx + 0.25, cy + 0.25)
        c.rotate(rot)
        c.scale(hx * 1.04, hy * 1.04)
        superellipse(c, n_shape)
        c.restore()
        c.set_source_rgba(*rgb(lerp(K_GAP, K_LINE, 0.15), 0.6))
        c.fill()
        c.save()
        c.translate(xx, cy)
        c.rotate(rot)
        c.scale(hx, hy)
        superellipse(c, n_shape, lump=nrnd)
        c.restore()
        c.set_source_rgba(*rgb(lerp(base, K_SHADE, nrnd.uniform(0.35, 0.55))))   # shaded rim
        c.fill()
        c.save()
        c.translate(xx - hx * 0.1, cy - hy * 0.13)
        c.rotate(rot)
        c.scale(hx * 0.77, hy * 0.75)
        superellipse(c, n_shape - 0.2, lump=nrnd)
        c.restore()
        c.set_source_rgba(*rgb(base))
        c.fill()
        if stub:
            # sheared by the teeth: a pale flat cut face across most of the kernel, a torn
            # yellow skin rim left around it, and a darker bite edge on the bitten side
            c.set_source_rgba(*rgb((255, 236, 158)))
            c.save()
            c.translate(xx - hx * 0.12, cy - hy * 0.05)
            c.rotate(rot)
            c.scale(hx * 0.68, hy * 0.62)
            superellipse(c, 2.2, lump=nrnd)
            c.restore()
            c.fill()
        elif hy > 1.1 and lit > 0.2 and nrnd.random() > 0.12:
            # wet glint, upper left
            c.set_source_rgba(*rgb((255, 252, 214), (0.95 if lit > 0.5 else 0.7) * nrnd.uniform(0.75, 1.0)))
            c.save()
            c.translate(xx - hx * nrnd.uniform(0.2, 0.38), cy - hy * nrnd.uniform(0.3, 0.45))
            c.rotate(nrnd.uniform(-0.4, 0.2))
            c.scale(max(0.45, hx * nrnd.uniform(0.18, 0.3)), max(0.32, hy * nrnd.uniform(0.13, 0.2)))
            c.arc(0, 0, 1, 0, 2 * math.pi)
            c.restore()
            c.fill()
            if hy > 2.2 and lit > 0.45 and nrnd.random() > 0.35:
                c.set_source_rgba(1, 1, 0.95, 0.9)
                c.arc(xx - hx * 0.38, cy - hy * 0.42, 0.45, 0, 2 * math.pi)
                c.fill()

    for args in late:  # squashed kernels go on top so neighbours don't cover them
        draw_squashed_kernel(c, *args, srnd)

    im = to_pil(s)

    # cylinder darkening toward the bottom keeps the lumpy mass reading as one round cob
    s2, c2 = new_layer()
    g = cairo.LinearGradient(0, CY - KERNEL_R, 0, CY + KERNEL_R + 1)
    g.add_color_stop_rgba(0.0, 1, 1, 1, 0.0)
    g.add_color_stop_rgba(0.6, 0.5, 0.2, 0.0, 0.0)
    g.add_color_stop_rgba(1.0, 0.45, 0.15, 0.0, 0.28)
    c2.set_source(g)
    c2.paint()
    shade = to_pil(s2)
    shade.putalpha(ImageChops.multiply(shade.getchannel("A"), im.getchannel("A")))
    im.alpha_composite(shade)
    return outlined(im, K_LINE)


SQUASH_SEED = 4
SQUASH_COUNT = 5
SQUASH_REACH = 14.0   # how far back from the dome squashed kernels can sit


def draw_squashed_kernel(c, xx, cy, hx, hy, th, lit, base, rnd):
    """A kernel flattened by a hit: pushed in toward the core and splayed wider, still yellow but
    duller, with a dented (shadowed) top, a short burst split showing pale flesh, and a wet sheen."""
    cy = CY + (cy - CY) * 0.92          # pushed in: flattens the silhouette bump on edge rows
    w, h = hx * 1.25, hy * 0.7
    rot = rnd.uniform(-0.2, 0.2)
    dull = lerp(base, K_SHADE, 0.5)

    def blob(sx, sy, jitter, n=14):
        c.new_path()
        for i in range(n):
            a = 2 * math.pi * i / n
            r = 1.0 + rnd.uniform(-jitter, jitter * 0.6)
            (c.move_to if i == 0 else c.line_to)(math.cos(a) * sx * r, math.sin(a) * sy * r)
        c.close_path()

    c.save()
    c.translate(xx, cy)
    c.rotate(rot)
    blob(w, h, 0.12)
    c.set_source_rgba(*rgb(lerp(dull, K_GAP, 0.35)))       # squashed rim
    c.fill()
    blob(w * 0.86, h * 0.8, 0.1)
    c.set_source_rgba(*rgb(dull))
    c.fill()
    # dent: shadow crescent along the top inside (the surface is pushed in)
    c.save()
    c.scale(w * 0.7, h * 0.55)
    c.new_path()
    c.arc(0, 0.15, 1, math.radians(200), math.radians(340))
    c.arc_negative(0, -0.35, 0.9, math.radians(330), math.radians(210))
    c.close_path()
    c.restore()
    c.set_source_rgba(*rgb(lerp(K_GAP, K_LINE, 0.35), 0.8))
    c.fill()
    # burst split: short pale slit with a dark edge under it
    sx = rnd.uniform(-0.15, 0.15) * w
    c.set_line_cap(cairo.LINE_CAP_ROUND)
    c.set_source_rgba(*rgb(lerp(K_GAP, K_LINE, 0.5), 0.9))
    c.set_line_width(1.2)
    c.move_to(sx - w * 0.4, h * 0.22)
    c.curve_to(sx - w * 0.1, h * 0.05, sx + w * 0.1, h * 0.35, sx + w * 0.4, h * 0.15)
    c.stroke()
    c.set_source_rgba(*rgb((255, 242, 190)))
    c.set_line_width(0.8)
    c.move_to(sx - w * 0.35, h * 0.12)
    c.curve_to(sx - w * 0.1, -h * 0.03, sx + w * 0.1, h * 0.25, sx + w * 0.35, h * 0.05)
    c.stroke()
    c.restore()
    # wet sheen on the flattened face
    c.set_source_rgba(1, 0.96, 0.75, 0.7)
    c.save()
    c.translate(xx + w * 0.2, cy + h * 0.45)
    c.scale(max(0.5, w * 0.22), max(0.3, h * 0.12))
    c.arc(0, 0, 1, 0, 2 * math.pi)
    c.restore()
    c.fill()


def superellipse(c, n, steps=28, lump=None):
    c.new_path()
    bumps = [lump.uniform(-0.07, 0.07) for _ in range(4)] if lump else [0.0] * 4
    for i in range(steps):
        a = 2 * math.pi * i / steps
        ca, sa = math.cos(a), math.sin(a)
        k = 1.0 + bumps[0] * math.sin(2 * a) + bumps[1] * math.cos(3 * a) + bumps[2] * math.sin(a) + bumps[3] * math.cos(a)
        x = math.copysign(abs(ca) ** (2.0 / n), ca) * k
        y = math.copysign(abs(sa) ** (2.0 / n), sa) * k
        (c.move_to if i == 0 else c.line_to)(x, y)
    c.close_path()


# Second holder in the tip end (user 2026-11-27): the same holder + pin mirrored about x = TIP_MIRROR_X,
# so its pin goes into the dome along the cob's axis and the cap faces outward.
TIP_PIN_IN = 148.5                                   # where the mirrored pin's inner end sits (inside the dome)
TIP_MIRROR_X = 0.5 * ((COB_X0 - 0.6) + TIP_PIN_IN)
PAD_R = 34                                           # extra canvas px on the right for the second holder


def mirrored(layer, wide):
    """Mirror a layer about drawing x = TIP_MIRROR_X into a canvas `wide` px (supersampled) wide."""
    xm = (TIP_MIRROR_X + OX) * SS
    out = Image.new("RGBA", (wide, layer.height), (0, 0, 0, 0))
    out.paste(layer.transpose(Image.FLIP_LEFT_RIGHT), (int(round(2 * xm - layer.width)), 0))
    return out


TIP_BEND_DEG = 3.0    # tip holder tilted up, ~3 deg north of east (user 2026-11-27)


def bent(layer):
    """Rotate the tip holder up by TIP_BEND_DEG about where its pin enters the dome."""
    px, py = (TIP_PIN_IN + OX) * SS, CY * SS
    return layer.rotate(TIP_BEND_DEG, resample=Image.BICUBIC, center=(px, py))


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "out", "MainHand_CornCob.png")
    os.makedirs(os.path.dirname(out), exist_ok=True)
    wide = (W + PAD_R) * SS
    big = Image.new("RGBA", (wide, H * SS), (0, 0, 0, 0))
    # ORIGINAL evaluation order (bare, kernels, pin, holder): each outlined() call takes the next ink seed,
    # so changing this order changes every outline's hand-drawn wobble.
    bare, kernels, pin, holder = draw_bare(), draw_kernels(), draw_pin(), draw_holder_variant(0)
    holder2 = draw_holder_variant(1)                 # drawn last so the other layers' ink seeds are unchanged
    big.alpha_composite(bare)
    for layer in (pin, holder2):                      # tip holder sits BEHIND the kernels (pushed into the end)
        big.alpha_composite(bent(mirrored(layer, wide)))
    for layer in (kernels, pin, holder):
        big.alpha_composite(layer)
    small = big.resize((W + PAD_R, H), Image.LANCZOS)
    x0, y0, x1, y1 = small.getbbox()
    small = small.crop((0, 0, min(W + PAD_R, x1 + 1), H))
    small.save(out)
    print(out, small.size, "bbox", small.getbbox())


if __name__ == "__main__":
    main()
