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

W, H = 152, 50
SS = 4
CY = 25.0

# ---- proportions (sprite px) ----
CAP_X0, CAP_X1 = 2.0, 9.0        # flared thumb cap
CAP_R = 10.0
NECK_X, NECK_R = 12.5, 5.2       # waist right after the cap
HOLD_X1, HOLD_R1 = 32.0, 6.4     # holder end where the pin comes out
PIN_X1 = 39.5                     # pin enters the cob here
COB_X0 = 36.5                     # cob butt
BARE_R0, BARE_R1 = 8.8, 10.2     # bare cob radius at butt / at bite
BITE_X = 68.0                     # mean bite line
KERNEL_R = 19.0                   # radius over the kernels
TIP_X = 150.0
TIP_LEN = 15.0                    # length of the taper at the tip

ROWS = 14                         # kernel rows around the cob
KW = 6.2                          # kernel pitch along the cob

# ---- palette ----
K_LIGHT = (255, 246, 150)
K_BASE = (255, 214, 38)
K_SHADE = (236, 152, 18)
K_GAP = (226, 148, 14)
K_LINE = (110, 52, 4)

C_LIGHT = (255, 250, 222)        # bare cob
C_BASE = (250, 234, 176)
C_SHADE = (214, 186, 120)
C_PIT = (206, 172, 104)
C_PIT_DEEP = (176, 136, 70)
C_LINE = (120, 86, 36)

W_LIGHT = (232, 156, 78)         # wood
W_BASE = (184, 104, 36)
W_SHADE = (130, 66, 20)
W_GRAIN = (150, 80, 26)
W_LINE = (66, 28, 6)

P_BASE = (190, 196, 204)         # steel pin
P_LINE = (60, 64, 76)

OUTLINE = 1.05                    # px outside the fill


def rgb(c, a=1.0):
    return (c[0] / 255.0, c[1] / 255.0, c[2] / 255.0, a)


def lerp(a, b, t):
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))


def new_layer():
    s = cairo.ImageSurface(cairo.FORMAT_ARGB32, W * SS, H * SS)
    c = cairo.Context(s)
    c.scale(SS, SS)
    return s, c


def to_pil(surface):
    w, h = surface.get_width(), surface.get_height()
    im = Image.frombuffer("RGBa", (w, h), bytes(surface.get_data()), "raw", "BGRa", surface.get_stride(), 1)
    return im.convert("RGBA")


def outlined(fill, color, px=OUTLINE):
    """Composite `fill` over a dilated copy of its alpha painted in `color`."""
    a = fill.getchannel("A")
    hard = a.point(lambda v: 255 if v > 90 else 0)
    r = max(1, int(round(px * SS)))
    grown = hard.filter(ImageFilter.MaxFilter(2 * r + 1)).filter(ImageFilter.GaussianBlur(SS * 0.35))
    grown = ImageChops.lighter(grown, a)
    base = Image.new("RGBA", fill.size, color + (255,))
    base.putalpha(grown)
    base.alpha_composite(fill)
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


def draw_holder():
    s, c = new_layer()
    holder_path(c)
    c.save()
    c.clip()
    cyl_shade(c, 0, HOLD_X1 + 2, CY, HOLD_R1 + 1.5, W_LIGHT, W_BASE, W_SHADE)
    # the cap is taller: its own ramp
    c.save()
    c.rectangle(0, 0, CAP_X1 + 1.2, H)
    c.clip()
    cyl_shade(c, 0, CAP_X1 + 1.2, CY, CAP_R, W_LIGHT, W_BASE, W_SHADE)
    c.restore()
    # cap rim: the face of the flange catching light on its right edge, shadowed lip below it
    c.set_line_width(1.1)
    c.set_source_rgba(*rgb(W_SHADE, 0.8))
    c.move_to(CAP_X1 + 0.4, CY - CAP_R + 3.2)
    c.curve_to(CAP_X1 - 0.4, CY - 3, CAP_X1 - 0.4, CY + 3, CAP_X1 + 0.4, CY + CAP_R - 3.2)
    c.stroke()
    # wood grain: a few thin streaks along the handle, following the waist
    rnd = random.Random(7)
    c.set_line_width(0.6)
    for k, off in enumerate((-3.6, -1.2, 2.2, 4.4)):
        c.set_source_rgba(*rgb(W_GRAIN, 0.55 if off > 0 else 0.35))
        x0 = NECK_X + 2 + rnd.uniform(0, 4)
        x1 = HOLD_X1 - 2 - rnd.uniform(0, 5)
        c.move_to(x0, CY + off * 0.85)
        c.curve_to(x0 + 6, CY + off * 0.9, x1 - 6, CY + off * 1.1, x1, CY + off * 1.08)
        c.stroke()
    # top highlight streak (the game's sticks use a cool lavender-grey sheen on brown)
    c.set_source_rgba(0.86, 0.78, 0.84, 0.7)
    c.set_line_width(1.2)
    c.set_line_cap(cairo.LINE_CAP_ROUND)
    c.move_to(NECK_X + 3, CY - NECK_R + 1.6)
    c.curve_to(20, CY - NECK_R + 1.3, 27, CY - HOLD_R1 + 1.3, HOLD_X1 - 3, CY - HOLD_R1 + 1.7)
    c.stroke()
    c.move_to(CAP_X0 + 2.5, CY - CAP_R + 2.6)
    c.line_to(CAP_X0 + 2.5, CY - 3.5)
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
    """Club profile over the kernels: narrow at the bite, swelling to a fat head, blunt dome end."""
    u = max(0.0, min(1.0, (x - BITE_X) / (TIP_X - TIP_LEN - BITE_X)))
    swell = u * u * (3 - 2 * u)                              # smoothstep
    body = (12.6 + (KERNEL_R - 12.6) * swell) * (1.0 + 0.025 * math.sin(x * 0.41))
    t0 = TIP_X - TIP_LEN
    if x <= t0:
        return body
    v = min(1.0, (x - t0) / TIP_LEN)
    return body * math.sqrt(max(0.0, 1.0 - v ** 2.4))


def bare_radius(x):
    t = (x - COB_X0) / (BITE_X - COB_X0)
    return BARE_R0 + (BARE_R1 - BARE_R0) * max(0.0, min(1.0, t)) + 0.3 * math.sin(x * 0.33)


def row_angles():
    # rows evenly spaced, rotated half a step so no row sits exactly on the silhouette
    step = 2 * math.pi / ROWS
    return [(-math.pi / 2) + step * (k + 0.5) for k in range(ROWS)], step


def bare_path(c):
    x0, x1 = COB_X0, BITE_X + 8
    c.new_path()
    c.move_to(x0 + 2.2, CY - bare_radius(x0))
    n = 20
    for i in range(n + 1):
        x = x0 + 2.2 + (x1 - x0 - 2.2) * i / n
        c.line_to(x, CY - bare_radius(x))
    for i in range(n, -1, -1):
        x = x0 + 2.2 + (x1 - x0 - 2.2) * i / n
        c.line_to(x, CY + bare_radius(x))
    r = bare_radius(x0)
    c.curve_to(x0 - 0.6, CY + r - 0.4, x0 - 0.6, CY - r + 0.4, x0 + 2.2, CY - r)
    c.close_path()


def draw_bare():
    s, c = new_layer()
    bare_path(c)
    c.save()
    c.clip()
    cyl_shade(c, 0, W, CY, BARE_R1, C_LIGHT, C_BASE, C_SHADE)
    # empty kernel sockets: soft, irregular cups in the kernel grid; some rows read only as a
    # faint ridge. Kept low-contrast so the bare half stays a calm cream shape.
    angles, step = row_angles()
    rnd = random.Random(3)
    starts = bite_starts()
    for k, th in enumerate(angles):
        if abs(th) > math.radians(80):
            continue
        lit = 1.0 - (math.sin(th) + 1) / 2  # 1 at top
        x = COB_X0 + 3.0 + (KW * 0.5 if k % 2 else 0) + rnd.uniform(-1, 1)
        while x < starts[k] + 1.5:
            r = bare_radius(x)
            ya = CY + r * math.sin(th - step * 0.34)
            yb = CY + r * math.sin(th + step * 0.34)
            hh = yb - ya
            if hh > 0.8 and rnd.random() > 0.1:
                w = KW * rnd.uniform(0.72, 0.84)
                xx = x + rnd.uniform(-0.4, 0.4)
                pit = lerp(C_PIT_DEEP, C_PIT, 0.3 + 0.6 * lit)
                c.save()
                c.translate(xx, (ya + yb) / 2)
                c.scale(w / 2, hh / 2)
                c.arc(0, 0, 1, 0, 2 * math.pi)
                c.restore()
                c.set_source_rgba(*rgb(pit, 0.45 + 0.25 * (1 - lit)))
                c.fill()
                # papery light lip along the lower rim of the cup
                if hh > 2.0:
                    c.set_line_width(0.5)
                    c.set_source_rgba(*rgb(C_LIGHT, 0.75))
                    c.save()
                    c.translate(xx, (ya + yb) / 2)
                    c.scale(w / 2, hh / 2)
                    c.arc(0, 0, 1, math.radians(25), math.radians(155))
                    c.restore()
                    c.stroke()
            x += KW
    # butt end of the cob: a small darker cut face
    r0 = bare_radius(COB_X0)
    c.set_source_rgba(*rgb(C_SHADE, 0.7))
    c.save()
    c.translate(COB_X0 + 1.6, CY)
    c.scale(1.4, r0 - 0.8)
    c.arc(0, 0, 1, 0, 2 * math.pi)
    c.restore()
    c.fill()
    # top streak
    c.set_source_rgba(1, 1, 1, 0.5)
    c.set_line_width(1.3)
    c.set_line_cap(cairo.LINE_CAP_ROUND)
    c.move_to(COB_X0 + 5, CY - BARE_R0 + 2.4)
    c.line_to(BITE_X - 4, CY - BARE_R1 + 2.4)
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
        arc = 5.0 * y + 2.6 * math.cos(y * 5.5)
        starts.append(BITE_X + arc + rnd.uniform(-2.2, 2.2))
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
    PROT = 3.0  # how far a kernel stands proud of the core

    def core_r(x):
        return max(0.0, kernel_radius(x) - PROT + 0.4)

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
    row_phase = [rnd.uniform(0, 6.28) for _ in angles]
    row_off = [rnd.uniform(-0.07, 0.07) for _ in angles]
    for k, th0 in enumerate(angles):
        if abs(th0) > math.radians(100):
            continue
        x = starts[k] + (KW * 0.5 if k % 2 else 0) + rnd.uniform(-0.8, 0.8)
        first = True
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
            kernels.append((math.cos(th), x, th, R, size, first))
            first = False
            x += KW * size * rnd.uniform(0.95, 1.05)

    kernels.sort(key=lambda kk: kk[0])
    for facing, x, th, R, size, first in kernels:
        if facing < -0.05:
            continue
        rc = core_r(x) + PROT * 0.5                        # kernel centre radius
        cy = CY + rc * math.sin(th)
        # projected half sizes: face-on part (row width) + side-on part (protrusion)
        hy = 0.5 * (2 * rc * math.sin(step * 0.5) * max(0.0, facing) * 1.05 * size + PROT * abs(math.sin(th)) * 0.8)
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
        stub = first and rnd.random() < 0.6
        # kernel body: a slightly squarish ellipse (kernels press against each other)
        c.save()
        c.translate(xx, cy)
        c.rotate(rnd.uniform(-0.12, 0.12))
        c.scale(hx, hy)
        superellipse(c, 2.6)
        c.restore()
        c.set_source_rgba(*rgb(lerp(base, K_SHADE, 0.45)))   # shaded rim
        c.fill()
        c.save()
        c.translate(xx - hx * 0.08, cy - hy * 0.1)
        c.scale(hx * 0.84, hy * 0.8)
        superellipse(c, 2.4)
        c.restore()
        c.set_source_rgba(*rgb(base))
        c.fill()
        if stub:
            # bitten: pale torn face on the bite side
            c.set_source_rgba(*rgb((255, 240, 178)))
            c.save()
            c.translate(xx - hx * 0.45, cy)
            c.scale(hx * 0.55, hy * 0.8)
            c.arc(0, 0, 1, 0, 2 * math.pi)
            c.restore()
            c.fill()
        elif hy > 1.1 and lit > 0.2:
            # wet glint, upper left
            c.set_source_rgba(*rgb(K_LIGHT, 0.95 if lit > 0.5 else 0.65))
            c.save()
            c.translate(xx - hx * 0.3, cy - hy * 0.38)
            c.scale(max(0.5, hx * 0.3), max(0.35, hy * 0.2))
            c.arc(0, 0, 1, 0, 2 * math.pi)
            c.restore()
            c.fill()
            if hy > 2.2 and lit > 0.45:
                c.set_source_rgba(1, 1, 0.95, 0.9)
                c.arc(xx - hx * 0.38, cy - hy * 0.42, 0.45, 0, 2 * math.pi)
                c.fill()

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


def superellipse(c, n, steps=28):
    c.new_path()
    for i in range(steps):
        a = 2 * math.pi * i / steps
        ca, sa = math.cos(a), math.sin(a)
        x = math.copysign(abs(ca) ** (2.0 / n), ca)
        y = math.copysign(abs(sa) ** (2.0 / n), sa)
        (c.move_to if i == 0 else c.line_to)(x, y)
    c.close_path()


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "out", "MainHand_CornCob.png")
    os.makedirs(os.path.dirname(out), exist_ok=True)
    big = Image.new("RGBA", (W * SS, H * SS), (0, 0, 0, 0))
    for layer in (draw_bare(), draw_kernels(), draw_pin(), draw_holder()):
        big.alpha_composite(layer)
    small = big.resize((W, H), Image.LANCZOS)
    small.save(out)
    print(out, small.size, "bbox", small.getbbox())


if __name__ == "__main__":
    main()
