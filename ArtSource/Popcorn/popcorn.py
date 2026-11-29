#!/usr/bin/env python3
"""Popcorn projectiles: 10 popped kernels for the dynamite rogue (2026-11-28).

Scale: the grilled-corn dynamite's kernels are ~7.5 x 9.5 px (PITCH 7.2 along the cob, ~9.5 around it),
i.e. ~1 px per mm against a real sweet-corn kernel (~8 x 10 mm). A real popped kernel is ~2-3 cm across,
so each piece here is 20-28 px at its widest (outline included).

Style: story-asset fluffy lumps (Headgear_SnowBomb): soft lobes shaded from a lit top-left, warm crease
shadows where lobes overlap, a hand-drawn mid-tone outline; plus the amber hull flake real popcorn keeps.

Usage: python3 popcorn.py            -> out/Projectile_Popcorn_01..10.png + out/popcorn_sheet.png
"""
import math
import os
import random

import cairo
from PIL import Image, ImageChops, ImageFilter

SS = 4
CANVAS = 40
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "out")

P_LIGHT = (255, 255, 252)
P_BASE = (255, 250, 236)
P_SHADE = (240, 222, 186)
P_DEEP = (218, 190, 140)
P_CREASE = (214, 184, 132)
P_LINE = (156, 112, 60)          # warm mid-tone outline (~0.55x the fill), like the game's cream items
H_LIGHT = (250, 196, 96)         # hull (pericarp) flake
H_BASE = (222, 142, 40)
H_SHADE = (160, 86, 22)
H_TIP = (110, 58, 24)

# (max size px, kind, seed): kind "butterfly" = winged lobes around a centre, "mushroom" = round ball
PIECES = [
    (24, "butterfly", 11), (21, "mushroom", 12), (27, "butterfly", 13), (23, "butterfly", 14),
    (25, "mushroom", 15), (20, "butterfly", 16), (28, "butterfly", 17), (22, "butterfly", 18),
    (26, "butterfly", 19), (24, "mushroom", 20),
]


def rgb(c, a=1.0):
    return (c[0] / 255, c[1] / 255, c[2] / 255, a)


def lerp(a, b, t):
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))


def new_layer():
    s = cairo.ImageSurface(cairo.FORMAT_ARGB32, CANVAS * SS, CANVAS * SS)
    c = cairo.Context(s)
    c.scale(SS, SS)
    return s, c


def to_pil(surface):
    w, h = surface.get_width(), surface.get_height()
    im = Image.frombuffer("RGBa", (w, h), bytes(surface.get_data()), "raw", "BGRa", surface.get_stride(), 1)
    return im.convert("RGBA")


INK_LEVELS = [(0.8, 0.0), (1.2, 0.25), (1.6, 0.5), (2.0, 0.75)]


def outlined(fill, color, seed, px=1.0):
    """Hand-drawn outline: thin on the lit top-left, heavier on the shadow side, randomly swelling."""
    a = fill.getchannel("A")
    hard = a.point(lambda v: 255 if v > 90 else 0)
    rnd = random.Random(seed)
    w, h = fill.size
    noise = Image.new("L", (8, 8))
    noise.putdata([int(255 * rnd.random()) for _ in range(64)])
    noise = noise.resize((w, h), Image.BICUBIC).filter(ImageFilter.GaussianBlur(SS * 1.2))
    grad = Image.new("L", (w, h))
    grad.putdata([max(0, min(255, int(255 * (0.5 + 0.5 * ((x + y) / (w + h) - 0.5) * 2.2))))
                  for y in range(h) for x in range(w)])
    field = Image.blend(grad, noise, 0.45)
    rings = []
    for out_px, in_px in INK_LEVELS:
        ro = max(1, int(round(out_px * px * SS)))
        grown = hard.filter(ImageFilter.MaxFilter(2 * ro + 1))
        ri = int(round(in_px * px * SS))
        inner = hard.filter(ImageFilter.MinFilter(2 * ri + 1)) if ri > 0 else hard
        rings.append(ImageChops.subtract(grown, inner))
    ink = rings[0]
    for i in range(1, len(rings)):
        thr = int(255 * i / len(rings))
        m = field.point(lambda v, thr=thr: 255 if v > thr else 0).filter(ImageFilter.GaussianBlur(SS * 0.6))
        ink = Image.composite(rings[i], ink, m)
    ink = ink.filter(ImageFilter.GaussianBlur(SS * 0.22))
    base = Image.new("RGBA", fill.size, color + (255,))
    base.putalpha(ImageChops.lighter(ink, a))
    base.alpha_composite(fill)
    over = Image.new("RGBA", fill.size, color + (255,))
    over.putalpha(ImageChops.multiply(ink, hard.filter(ImageFilter.GaussianBlur(SS * 0.2))))
    base.alpha_composite(over)
    return base


def lobe_path(c, cx, cy, r, sx, sy, rot, rnd):
    """A puffy lobe: an ellipse with a soft, uneven (popped-starch) edge."""
    k1, k2 = rnd.uniform(0.04, 0.09), rnd.uniform(0.02, 0.05)
    p1, p2 = rnd.uniform(0, 6.3), rnd.uniform(0, 6.3)
    n1 = rnd.choice((3, 4, 5))
    c.new_path()
    for i in range(49):
        t = 2 * math.pi * i / 48
        rr = r * (1 + k1 * math.sin(n1 * t + p1) + k2 * math.sin(7 * t + p2))
        x, y = rr * sx * math.cos(t), rr * sy * math.sin(t)
        x, y = x * math.cos(rot) - y * math.sin(rot), x * math.sin(rot) + y * math.cos(rot)
        (c.move_to if i == 0 else c.line_to)(cx + x, cy + y)
    c.close_path()


def make_lobes(size, kind, rnd):
    """List of lobes (cx, cy, r, sx, sy, rot, depth). Coordinates are around (0, 0), later fitted."""
    lobes = []
    if kind == "mushroom":
        R = size * 0.42
        lobes.append((0.0, 0.0, R, 1.0, rnd.uniform(0.86, 0.96), rnd.uniform(0, 3), 0.0))
        for k in range(rnd.randint(3, 4)):      # surface puffs on the ball
            a = rnd.uniform(0, 2 * math.pi)
            d = R * rnd.uniform(0.25, 0.55)
            lobes.append((d * math.cos(a), d * math.sin(a), R * rnd.uniform(0.38, 0.52),
                          1.0, rnd.uniform(0.75, 0.95), rnd.uniform(0, 3), 0.5 + 0.1 * k))
        return lobes
    n = rnd.randint(5, 7)
    base = rnd.uniform(0, 2 * math.pi)
    for k in range(n):                          # wings around the centre, uneven like real flakes
        a = base + 2 * math.pi * k / n + rnd.uniform(-0.35, 0.35)
        d = size * rnd.uniform(0.17, 0.27)
        r = size * rnd.uniform(0.14, 0.27)
        lobes.append((d * math.cos(a), d * math.sin(a), r, rnd.uniform(1.1, 1.6), rnd.uniform(0.7, 0.95),
                      a + rnd.uniform(-0.4, 0.4), rnd.uniform(0, 1)))
    lobes.append((rnd.uniform(-1, 1), rnd.uniform(-1, 1), size * rnd.uniform(0.2, 0.25), 1.0, 0.9,
                  rnd.uniform(0, 3), 1.2))      # the puffy centre, in front
    return lobes


def draw_piece(size, kind, seed):
    """Render once, measure the fill's real extent, and redraw scaled so the piece is `size` px wide."""
    fill = render_piece(size, kind, seed, 1.0)
    x0, y0, x1, y1 = fill.getchannel("A").point(lambda v: 255 if v > 90 else 0).getbbox()
    span = max(x1 - x0, y1 - y0) / SS + 3.6      # + the ~1.8 px outline outside the fill on each side
    return outlined(render_piece(size, kind, seed, size / span), P_LINE, seed)


def render_piece(size, kind, seed, fit, c=None, center=None, shapes=None, hull_ok=True):
    """Paint one piece. With `c` given, paints onto that context at `center` (shared `shapes` list makes
    creases show where it overlaps earlier puffs) and returns None; else returns its own layer."""
    X0, Y0 = center if center else (CANVAS / 2, CANVAS / 2)
    rnd = random.Random(seed)
    lobes = make_lobes(size, kind, rnd)
    # fit to the target size: measure the lobes' extent and scale them
    xs = [l[0] + s * l[2] * max(l[3], l[4]) for l in lobes for s in (-1, 1)]
    ys = [l[1] + s * l[2] * max(l[3], l[4]) for l in lobes for s in (-1, 1)]
    span = max(max(xs) - min(xs), max(ys) - min(ys))
    k = size / span * fit
    ox, oy = X0 - k * (max(xs) + min(xs)) / 2, Y0 - k * (max(ys) + min(ys)) / 2
    lobes = [(ox + k * l[0], oy + k * l[1], k * l[2], l[3], l[4], l[5], l[6]) for l in lobes]
    lobes.sort(key=lambda l: l[6])

    own = c is None
    if own:
        s, c = new_layer()
    hull = None
    if hull_ok and (kind == "butterfly" or rnd.random() < 0.6):   # amber hull flake, tucked under the front lobes
        a = rnd.uniform(0, 2 * math.pi)
        d = k * size * rnd.uniform(0.14, 0.24)
        hull = (X0 + d * math.cos(a), Y0 + d * math.sin(a), a, k * size * rnd.uniform(0.15, 0.2))
    hull_at = max(1, len(lobes) - 2)
    shapes = [] if shapes is None else shapes
    for i, (cx, cy, r, sx, sy, rot, depth) in enumerate(lobes):
        if hull and i == hull_at:
            draw_hull(c, *hull, rnd)
        lrnd = random.Random(seed * 100 + i)
        lobe_path(c, cx, cy, r, sx, sy, rot, lrnd)
        path = c.copy_path()
        # fill: lit top-left -> cream -> warm shadow toward the bottom-right; back lobes a bit darker
        back = 1.0 - min(1.0, depth)
        g = cairo.RadialGradient(cx - r * 0.38, cy - r * 0.42, r * 0.1, cx + r * 0.1, cy + r * 0.12, r * 1.25)
        g.add_color_stop_rgba(0.0, *rgb(lerp(P_LIGHT, P_BASE, 0.3 * back)))
        g.add_color_stop_rgba(0.45, *rgb(lerp(P_BASE, P_SHADE, 0.25 * back)))
        g.add_color_stop_rgba(0.85, *rgb(lerp(P_SHADE, P_DEEP, 0.35 * back)))
        g.add_color_stop_rgba(1.0, *rgb(P_DEEP))
        c.set_source(g)
        c.fill()
        # crease: this lobe's rim, shown only where it lies over the lobes behind it
        if shapes:
            c.save()
            c.new_path()
            for p in shapes:
                c.append_path(p)
            c.set_fill_rule(cairo.FILL_RULE_WINDING)
            c.clip()
            c.rectangle(cx - r * 2, cy - r * 0.15, r * 4, r * 3)          # lower half only
            c.rectangle(cx + r * 0.1, cy - r * 2, r * 3, r * 4)           # and right half
            c.set_fill_rule(cairo.FILL_RULE_WINDING)
            c.clip()
            c.new_path()
            c.append_path(path)
            c.set_source_rgba(*rgb(P_CREASE, 0.6))
            c.set_line_width(0.7)
            c.stroke()
            c.restore()
        # inner fold: a short soft arc on the shadow side of the bigger lobes
        if r > size * 0.16 and lrnd.random() < 0.7:
            c.save()
            c.new_path()
            c.append_path(path)
            c.clip()
            a0 = lrnd.uniform(0.2, 1.2)
            c.arc(cx + r * 0.15, cy + r * 0.1, r * 0.62, a0, a0 + lrnd.uniform(0.8, 1.4))
            c.set_source_rgba(*rgb(P_SHADE, 0.55))
            c.set_line_width(0.6)
            c.stroke()
            c.restore()
        # glint on the lit side of front lobes
        if depth > 0.45 and lrnd.random() < 0.75:
            c.save()
            c.translate(cx - r * 0.42, cy - r * 0.45)
            c.rotate(-0.6)
            c.scale(max(0.7, r * 0.26), max(0.45, r * 0.15))
            c.arc(0, 0, 1, 0, 2 * math.pi)
            c.restore()
            c.set_source_rgba(1, 1, 1, 0.9)
            c.fill()
        shapes.append(path)
    if hull and hull_at >= len(lobes):
        draw_hull(c, *hull, rnd)
    return to_pil(s) if own else None


def draw_hull(c, hx, hy, ang, L, rnd):
    """The hard amber pericarp a popped kernel keeps: a small curled flake with its darker tip cap."""
    c.save()
    c.translate(hx, hy)
    c.rotate(ang + rnd.uniform(-0.5, 0.5))
    c.new_path()
    c.move_to(-L * 0.55, -L * 0.42)
    c.curve_to(L * 0.1, -L * 0.62, L * 0.7, -L * 0.25, L * 0.62, L * 0.05)
    c.curve_to(L * 0.55, L * 0.38, L * 0.05, L * 0.55, -L * 0.5, L * 0.38)
    c.curve_to(-L * 0.25, L * 0.1, -L * 0.25, -L * 0.15, -L * 0.55, -L * 0.42)
    c.close_path()
    g = cairo.LinearGradient(0, -L * 0.6, 0, L * 0.55)
    g.add_color_stop_rgba(0, *rgb(H_LIGHT))
    g.add_color_stop_rgba(0.5, *rgb(H_BASE))
    g.add_color_stop_rgba(1, *rgb(H_SHADE))
    c.set_source(g)
    c.fill_preserve()
    c.set_source_rgba(*rgb(H_SHADE, 0.9))
    c.set_line_width(0.5)
    c.stroke()
    c.set_source_rgba(*rgb(H_TIP))
    c.arc(L * 0.5, 0.0, L * 0.16, 0, 2 * math.pi)
    c.fill()
    c.set_source_rgba(1, 0.96, 0.8, 0.8)
    c.move_to(-L * 0.3, -L * 0.3)
    c.line_to(L * 0.2, -L * 0.38)
    c.set_line_width(0.45)
    c.stroke()
    c.restore()


def main():
    os.makedirs(OUT, exist_ok=True)
    smalls = []
    for i, (size, kind, seed) in enumerate(PIECES, 1):
        big = draw_piece(size, kind, seed)
        small = big.resize((CANVAS, CANVAS), Image.LANCZOS)
        x0, y0, x1, y1 = small.getbbox()
        small = small.crop((max(0, x0 - 1), max(0, y0 - 1), min(CANVAS, x1 + 1), min(CANVAS, y1 + 1)))
        path = os.path.join(OUT, "Projectile_Popcorn_%02d.png" % i)
        small.save(path)
        smalls.append(small)
        print(path, small.size, kind)
    # contact sheet at 4x, with the dynamite corn for scale
    corn = Image.open(os.path.join(HERE, "..", "GrilledCorn", "out", "MainHand_GrilledCornDynamite.png")).convert("RGBA")
    Z = 4
    gap = 6
    row_w = sum(s.width for s in smalls) + gap * (len(smalls) - 1)
    W = (corn.width + 12 + row_w + 8) * Z
    H = (max(corn.height, 40) + 8) * Z
    sheet = Image.new("RGBA", (W, H), (236, 240, 244, 255))
    sheet.alpha_composite(corn.resize((corn.width * Z, corn.height * Z), Image.NEAREST), (4 * Z, 4 * Z))
    x = corn.width + 12
    for s in smalls:
        sheet.alpha_composite(s.resize((s.width * Z, s.height * Z), Image.NEAREST),
                              (x * Z, (H // Z - 4 - s.height) * Z))
        x += s.width + gap
    sheet.save(os.path.join(OUT, "popcorn_sheet.png"))


if __name__ == "__main__":
    main()
