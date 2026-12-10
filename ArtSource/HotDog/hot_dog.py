#!/usr/bin/env python3
"""Infinite Hot Dog trinket art: the hot dog meter (glass + fill), its full-meter backdrop and the trinket icon.

A plain hot dog (split bun, sausage) topped with diced onion and parsley only. Drawn like the rage chili
(BattleElements RageOMeter_*): lying on its side, rising to the right at the chili's slant, dark outline tinted
with each part's hue, glossy highlights.

Outputs (out/ next to this script; copies go to Assets/Resources/UI with --ship):
  HotDogMeter_Fill.png    the hot dog itself (the meter fill; NGUI fills it left -> right)
  HotDogMeter_Glass.png   the empty meter: the same silhouette as see-through glass with a dark rim
                          (RageOMeter_Body's look), same canvas so the two line up exactly
  HotDogMeter_Ready.png   the backdrop behind a full meter: RageOMeter_Ready's starburst recoloured to
                          sausage red / blue / green / mustard yellow bands, some see-through
  Trinket_HotDog.png      120x120 trinket icon (the fill, larger)
  preview.png             all of it on a dark background, plus half-full states

Textures are drawn at 2x the size they are shown at (HotDogMeter.cs sets the 1x widget sizes).
"""
import math
import os
import random
import shutil
import sys

import cairo
from PIL import Image, ImageChops, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "out")
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
UI_DIR = os.path.join(REPO, "Assets", "Resources", "UI")

# 1x meter canvas (HotDogMeter.cs MeterWidth / MeterHeight); textures are RES times this
W, H = 124, 72
RES = 2
SS = 4
ANGLE = -13.0  # degrees; rising to the right like the chili
BEND = -9.0    # 1x px the ends droop below the middle (negative: ends rise, the dog sags like a smile)
LIFT = -3.5    # 1x px the whole dog moves up (negative: down) so the arch stays centred on the canvas

# ---- shapes (1x px, hot dog frame: x along the dog, y down, origin = canvas centre) ----
SAUSAGE = (-52.0, 52.0, -2.5, 10.2)      # x0, x1, centre y, radius
BACK_BUN = (-41.0, 41.0, -6.5, 12.2)
CRUMB = (-37.5, 37.5, -7.4, 8.2)        # cut face of the back half, seen above the sausage
FRONT_BUN = (-43.0, 43.0, 8.4, 10.0)

# ---- palette ----
BUN_LIGHT = (255, 222, 150)
BUN_BASE = (236, 164, 70)
BUN_SHADE = (184, 104, 36)
BUN_LINE = (122, 56, 16)
CRUMB_BASE = (255, 240, 200)
CRUMB_SHADE = (236, 206, 150)

SAU_LIGHT = (246, 136, 98)
SAU_BASE = (204, 72, 46)
SAU_SHADE = (138, 34, 22)
SAU_LINE = (96, 20, 10)

ONION_BASE = (252, 248, 252)
ONION_SHADE = (214, 176, 214)
ONION_LINE = (120, 54, 110)

PARSLEY_LIGHT = (128, 206, 70)
PARSLEY_BASE = (64, 150, 38)
PARSLEY_LINE = (24, 74, 18)

GLASS_RIM = (112, 22, 6)                # chili glass: 119,0,0 (a hot dog's rim leans brown)

OUTLINE = 1.35                          # part outline width (1x)


def rgb(c, a=1.0):
    return (c[0] / 255.0, c[1] / 255.0, c[2] / 255.0, a)


def lerp(a, b, t):
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))


def new_ctx(w, h, scale):
    s = cairo.ImageSurface(cairo.FORMAT_ARGB32, int(w * scale), int(h * scale))
    c = cairo.Context(s)
    c.scale(scale, scale)
    return s, c


def to_pil(surface):
    w, h = surface.get_width(), surface.get_height()
    im = Image.frombuffer("RGBA", (w, h), bytes(surface.get_data()), "raw", "BGRA", surface.get_stride(), 1)
    # cairo is premultiplied
    px = im.load()
    out = Image.new("RGBA", (w, h))
    op = out.load()
    for y in range(h):
        for x in range(w):
            r, g, b, a = px[x, y]
            if a:
                op[x, y] = (min(255, r * 255 // a), min(255, g * 255 // a), min(255, b * 255 // a), a)
    return out


def capsule(c, x0, x1, cy, r):
    c.new_sub_path()
    c.arc(x1 - r, cy, r, -math.pi / 2, math.pi / 2)
    c.arc(x0 + r, cy, r, math.pi / 2, 3 * math.pi / 2)
    c.close_path()


def front_bun_path(c):
    # front half: a capsule whose top edge sags a little in the middle (the cut seen from above)
    x0, x1, cy, r = FRONT_BUN
    top = cy - r
    c.new_sub_path()
    c.move_to(x0 + r, top)
    c.curve_to(-14.0, top + 1.6, 14.0, top + 1.6, x1 - r, top)
    c.arc(x1 - r, cy, r, -math.pi / 2, math.pi / 2)
    c.curve_to(14.0, cy + r + 1.2, -14.0, cy + r + 1.2, x0 + r, cy + r)
    c.arc(x0 + r, cy, r, math.pi / 2, 3 * math.pi / 2)
    c.close_path()


def vgrad(y0, y1, stops):
    g = cairo.LinearGradient(0, y0, 0, y1)
    for t, col, a in stops:
        g.add_color_stop_rgba(t, *rgb(col, a))
    return g


def silhouette(c):
    capsule(c, *SAUSAGE[:2], SAUSAGE[2], SAUSAGE[3])
    capsule(c, *BACK_BUN[:2], BACK_BUN[2], BACK_BUN[3])
    front_bun_path(c)


def draw_hot_dog(c):
    c.set_line_join(cairo.LINE_JOIN_ROUND)
    c.set_line_cap(cairo.LINE_CAP_ROUND)

    # back half of the bun: crust rim, then the pale cut face
    x0, x1, cy, r = BACK_BUN
    capsule(c, x0, x1, cy, r)
    c.set_source(vgrad(cy - r, cy + r, [(0, BUN_LIGHT, 1), (0.35, BUN_BASE, 1), (1, BUN_SHADE, 1)]))
    c.fill_preserve()
    c.set_source_rgba(*rgb(BUN_LINE))
    c.set_line_width(OUTLINE)
    c.stroke()
    x0, x1, cy, r = CRUMB
    capsule(c, x0, x1, cy, r)
    c.set_source(vgrad(cy - r, cy + r, [(0, CRUMB_SHADE, 1), (0.5, CRUMB_BASE, 1), (1, CRUMB_BASE, 1)]))
    c.fill_preserve()
    c.set_source_rgba(*rgb(lerp(BUN_LINE, BUN_BASE, 0.45), 0.9))
    c.set_line_width(0.8)
    c.stroke()

    # sausage: top-lit cylinder, darker ends, a light streak along the top
    x0, x1, cy, r = SAUSAGE
    capsule(c, x0, x1, cy, r)
    c.set_source(vgrad(cy - r, cy + r, [(0, SAU_LIGHT, 1), (0.3, SAU_BASE, 1), (0.8, SAU_SHADE, 1), (1, SAU_SHADE, 1)]))
    c.fill_preserve()
    c.save()
    c.clip_preserve()
    for ex, dx in ((x0, 1), (x1, -1)):
        g = cairo.LinearGradient(ex, 0, ex + dx * 9.0, 0)
        g.add_color_stop_rgba(0, *rgb(SAU_SHADE, 0.55))
        g.add_color_stop_rgba(1, *rgb(SAU_SHADE, 0.0))
        c.set_source(g)
        c.paint()
    c.restore()
    c.set_source_rgba(*rgb(SAU_LINE))
    c.set_line_width(OUTLINE)
    c.stroke()
    # end creases (the casing twist)
    for ex, dx in ((x0 + 2.4, 1), (x1 - 2.4, -1)):
        c.move_to(ex + dx * 1.2, cy - r * 0.5)
        c.curve_to(ex, cy - r * 0.15, ex, cy + r * 0.15, ex + dx * 1.2, cy + r * 0.5)
        c.set_source_rgba(*rgb(SAU_LINE, 0.55))
        c.set_line_width(0.7)
        c.stroke()
    # glossy streaks: one long, one short dash at the left end (both visible past the bun)
    c.move_to(x0 + 6.0, cy - r * 0.55)
    c.curve_to(x0 + 9.0, cy - r * 0.78, x0 + 13.0, cy - r * 0.8, x0 + 16.0, cy - r * 0.78)
    c.set_source_rgba(1, 1, 1, 0.75)
    c.set_line_width(1.5)
    c.stroke()
    c.move_to(x1 - 15.0, cy - r * 0.78)
    c.curve_to(x1 - 11.0, cy - r * 0.82, x1 - 7.5, cy - r * 0.7, x1 - 5.0, cy - r * 0.45)
    c.set_source_rgba(1, 1, 1, 0.7)
    c.set_line_width(1.5)
    c.stroke()
    c.move_to(-26.0, cy - r * 0.62)
    c.line_to(18.0, cy - r * 0.62)
    c.set_source_rgba(1, 1, 1, 0.35)
    c.set_line_width(1.1)
    c.stroke()

    # front half of the bun
    x0, x1, cy, r = FRONT_BUN
    front_bun_path(c)
    c.set_source(vgrad(cy - r, cy + r + 1, [(0, CRUMB_BASE, 1), (0.14, BUN_LIGHT, 1), (0.42, BUN_BASE, 1), (1, BUN_SHADE, 1)]))
    c.fill_preserve()
    c.set_source_rgba(*rgb(BUN_LINE))
    c.set_line_width(OUTLINE)
    c.stroke()
    # crust shine along the front, and the shadow line under the cut lip
    c.move_to(x0 + 9.0, cy - 1.0)
    c.curve_to(-12.0, cy + 0.2, 12.0, cy + 0.2, x1 - 9.0, cy - 1.0)
    c.set_source_rgba(1, 0.96, 0.84, 0.55)
    c.set_line_width(1.6)
    c.stroke()
    c.move_to(x0 + 6.0, cy - r + 2.2)
    c.curve_to(-14.0, cy - r + 3.6, 14.0, cy - r + 3.6, x1 - 6.0, cy - r + 2.2)
    c.set_source_rgba(*rgb(BUN_SHADE, 0.35))
    c.set_line_width(0.8)
    c.stroke()

    draw_toppings(c)


def draw_toppings(c):
    rnd = random.Random(7)
    x0, x1, cy, r = SAUSAGE
    top = cy - r
    # parsley first (onions sit on it)
    for i in range(14):
        x = -40.0 + i * 6.0 + rnd.uniform(-2.0, 2.0)
        y = top + rnd.uniform(1.2, 5.5)
        size = rnd.uniform(1.6, 2.6)
        pts = []
        n = rnd.randint(5, 7)
        for k in range(n):
            a = 2 * math.pi * k / n + rnd.uniform(-0.3, 0.3)
            rr = size * rnd.uniform(0.6, 1.15)
            pts.append((x + math.cos(a) * rr * 1.2, y + math.sin(a) * rr * 0.8))
        c.move_to(*pts[0])
        for p in pts[1:]:
            c.line_to(*p)
        c.close_path()
        c.set_source(vgrad(y - size, y + size, [(0, PARSLEY_LIGHT, 1), (1, PARSLEY_BASE, 1)]))
        c.fill_preserve()
        c.set_source_rgba(*rgb(PARSLEY_LINE))
        c.set_line_width(0.75)
        c.stroke()
    # diced onion: little rounded cubes, white with a lavender shaded side (red onion)
    for i in range(11):
        x = -37.0 + i * 7.4 + rnd.uniform(-2.2, 2.2)
        y = top + rnd.uniform(1.0, 5.0)
        s = rnd.uniform(2.6, 3.4)
        rot = rnd.uniform(-0.6, 0.6)
        c.save()
        c.translate(x, y)
        c.rotate(rot)
        rr = 0.7
        c.new_sub_path()
        c.arc(s / 2 - rr, -s / 2 + rr, rr, -math.pi / 2, 0)
        c.arc(s / 2 - rr, s / 2 - rr, rr, 0, math.pi / 2)
        c.arc(-s / 2 + rr, s / 2 - rr, rr, math.pi / 2, math.pi)
        c.arc(-s / 2 + rr, -s / 2 + rr, rr, math.pi, 3 * math.pi / 2)
        c.close_path()
        c.set_source(vgrad(-s / 2, s / 2, [(0, ONION_BASE, 1), (0.55, ONION_BASE, 1), (1, ONION_SHADE, 1)]))
        c.fill_preserve()
        c.set_source_rgba(*rgb(ONION_LINE))
        c.set_line_width(0.7)
        c.stroke()
        c.restore()


def draw_glass(c):
    # the empty meter, RageOMeter_Body style: faint teal glass, lighter upper band, dark rim, white glints
    c.set_line_join(cairo.LINE_JOIN_ROUND)
    silhouette(c)
    c.set_fill_rule(cairo.FILL_RULE_WINDING)
    c.set_source_rgba(*rgb((34, 68, 68), 0.16))
    c.fill_preserve()
    c.save()
    c.clip()
    top = BACK_BUN[2] - BACK_BUN[3]
    c.set_source(vgrad(top, top + 14.0, [(0, (136, 170, 170), 0.45), (1, (136, 170, 170), 0.0)]))
    c.paint()
    # where the parts meet: faint seams so the empty glass still reads as a hot dog
    c.set_line_width(0.9)
    c.set_source_rgba(*rgb((150, 186, 186), 0.45))
    capsule(c, *SAUSAGE[:2], SAUSAGE[2], SAUSAGE[3])
    c.stroke()
    front_bun_path(c)
    c.stroke()
    c.restore()
    # dark rim around the whole silhouette (drawn as one outline: stroke every part, then knock the inside out)
    c.save()
    c.push_group()
    silhouette(c)
    c.set_source_rgba(*rgb(GLASS_RIM))
    c.set_line_width(5.0)
    c.stroke_preserve()
    c.set_operator(cairo.OPERATOR_CLEAR)
    c.fill()
    c.pop_group_to_source()
    c.paint()
    c.restore()
    # inner rim shading, like the chili's (a thin darker line just inside the rim)
    c.save()
    silhouette(c)
    c.clip_preserve()
    c.set_source_rgba(*rgb((25, 59, 59), 0.35))
    c.set_line_width(4.6)
    c.stroke()
    c.restore()
    # glints
    c.set_line_cap(cairo.LINE_CAP_ROUND)
    top = BACK_BUN[2] - BACK_BUN[3]
    bottom = FRONT_BUN[2] + FRONT_BUN[3]
    c.move_to(14.0, top + 2.6)
    c.curve_to(21.0, top + 1.4, 29.0, top + 1.6, 34.0, top + 3.2)
    c.set_source_rgba(1, 1, 1, 0.95)
    c.set_line_width(2.0)
    c.stroke()
    c.arc(38.6, top + 4.6, 1.05, 0, 2 * math.pi)
    c.fill()
    c.move_to(-28.0, bottom - 3.0)
    c.curve_to(-16.0, bottom - 1.8, 2.0, bottom - 1.6, 14.0, bottom - 2.6)
    c.set_source_rgba(1, 1, 1, 0.9)
    c.set_line_width(1.5)
    c.stroke()
    x0, cy, r = SAUSAGE[0], SAUSAGE[2], SAUSAGE[3]
    c.move_to(x0 + 3.0, cy - 2.0)
    c.curve_to(x0 + 3.8, cy - r * 0.55, x0 + 5.6, cy - r * 0.75, x0 + 7.8, cy - r * 0.82)
    c.set_source_rgba(1, 1, 1, 0.6)
    c.set_line_width(1.2)
    c.stroke()


def unpremultiply(im):
    px = im.load()
    w, h = im.size
    out = Image.new("RGBA", (w, h))
    op = out.load()
    for y in range(h):
        for x in range(w):
            r, g, b, a = px[x, y]
            if a:
                op[x, y] = (min(255, r * 255 // a), min(255, g * 255 // a), min(255, b * 255 // a), a)
    return out


def bend(im, droop, half):
    """Curve the straight (unrotated) dog down: each column moves down by droop * (x / half)^2 (texture px)."""
    w, h = im.size
    cx = w / 2.0
    step = 2
    mesh = []
    for x in range(0, w, step):
        x1 = min(w, x + step)
        d0 = droop * ((x - cx) / half) ** 2
        d1 = droop * ((x1 - cx) / half) ** 2
        # output column box <- source quad (UL, LL, LR, UR), shifted up by the droop
        mesh.append(((x, 0, x1, h), (x, -d0, x, h - d0, x1, h - d1, x1, -d1)))
    return im.transform((w, h), Image.MESH, mesh, resample=Image.BICUBIC)


def render(draw, w=W, h=H, scale=RES, angle=ANGLE, size=1.0, droop=BEND):
    # drawn straight on a roomy canvas, bent, then turned to the chili's slant (all at SS, premultiplied)
    k = scale * SS
    big = int(max(w, h) * 1.6)
    s, c = new_ctx(big, big, k)
    c.translate(big / 2.0, big / 2.0 - LIFT * size)
    c.scale(size, size)
    draw(c)
    s.flush()
    im = Image.frombuffer("RGBA", (s.get_width(), s.get_height()), bytes(s.get_data()), "raw", "BGRA", s.get_stride(), 1)
    if droop:
        im = bend(im, droop * size * k, SAUSAGE[1] * size * k)
    im = im.rotate(-angle, resample=Image.BICUBIC)  # PIL turns counterclockwise; cairo's angle is clockwise
    bw = big * k
    cw, ch = w * k, h * k
    im = im.crop((int((bw - cw) / 2), int((bw - ch) / 2), int((bw - cw) / 2) + int(cw), int((bw - ch) / 2) + int(ch)))
    im = im.resize((int(w * scale), int(h * scale)), Image.LANCZOS)
    return unpremultiply(im)


# ---- backdrop: RageOMeter_Ready recoloured ----

READY_RECT = (264, 58, 206, 166)  # BattleElements atlas (NGUI rect, y from the top)
READY_SIZE = (168, 126)           # 1x size it is shown at behind the hot dog (wider and flatter than the chili's)

BANDS = [
    # (min depth in 1x px from the starburst's edge, colour, alpha)
    (0.0, (214, 58, 40), 0.62),     # sausage red, outer spikes (see-through)
    (6.0, (64, 148, 255), 0.72),    # blue (see-through)
    (12.0, (88, 214, 72), 0.9),     # relish green
    (18.0, (255, 226, 60), 1.0),    # mustard yellow
]
CORE = (255, 252, 196)              # the pale centre the chili's backdrop has too
CORE_DEPTH = 30.0


def inset(solid, px):
    """The shape shrunk by about px texture pixels, with rounded corners (blur, keep the near-solid part)."""
    if px <= 0:
        return solid
    blurred = solid.filter(ImageFilter.GaussianBlur(px * 0.6))
    return blurred.point(lambda a: 255 if a > 247 else 0)


def make_ready():
    atlas = Image.open(os.path.join(REPO, "Assets", "Texture2D", "BattleElements.png")).convert("RGBA")
    x, y, w, h = READY_RECT
    src = atlas.crop((x, y, x + w, y + h))
    size = (READY_SIZE[0] * RES, READY_SIZE[1] * RES)
    src = src.resize(size, Image.LANCZOS)
    alpha = src.getchannel("A")
    solid = alpha.point(lambda a: 255 if a > 150 else 0)
    out = Image.new("RGBA", size, (0, 0, 0, 0))
    layers = [(start, col, al) for start, col, al in BANDS] + [(CORE_DEPTH, CORE, 1.0)]
    for i, (start, col, al) in enumerate(layers):
        if i == 0:
            mask = alpha  # the outer band keeps the original's soft glow edge
        else:
            mask = inset(solid, start * RES).filter(ImageFilter.GaussianBlur(1.1 * RES if i < len(layers) - 1 else 5.0 * RES))
        layer = Image.new("RGBA", size, (int(col[0]), int(col[1]), int(col[2]), 255))
        # outer band: the original alpha (soft glow); inner bands: flat alpha, the mask only blends them in
        layer.putalpha(mask.point(lambda a, al=al: int(a * al)) if i == 0 else Image.new("L", size, int(255 * al)))
        if i == 0:
            out = layer
            continue
        # a band replaces what is under it (so a see-through band stays see-through), blended at its soft edge
        under = out
        over = Image.alpha_composite(Image.new("RGBA", size, (0, 0, 0, 0)), layer)
        m = mask
        out = Image.composite(over, under, m)
    return out


def on_bg(im, bg=(40, 40, 60, 255)):
    b = Image.new("RGBA", im.size, bg)
    b.alpha_composite(im)
    return b


def fill_part(fill, glass, amount):
    # NGUI horizontal fill: the fill texture's left `amount` part over the glass
    w, h = fill.size
    cut = fill.crop((0, 0, int(round(w * amount)), h))
    out = glass.copy()
    out.alpha_composite(cut, (0, 0))
    return out


def main():
    os.makedirs(OUT, exist_ok=True)
    fill = render(draw_hot_dog)
    glass = render(draw_glass)
    ready = make_ready()
    icon = render(draw_hot_dog, w=120, h=120, scale=1, angle=ANGLE - 2.0, size=0.9)
    fill.save(os.path.join(OUT, "HotDogMeter_Fill.png"))
    glass.save(os.path.join(OUT, "HotDogMeter_Glass.png"))
    ready.save(os.path.join(OUT, "HotDogMeter_Ready.png"))
    icon.save(os.path.join(OUT, "Trinket_HotDog.png"))

    # preview: empty / 40% / 75% / full on its backdrop / icon, 2x texture scale
    pad = 16
    cell_w = max(ready.size[0], fill.size[0]) + pad
    sheet = Image.new("RGBA", (cell_w * 4 + 120 * 2 + pad, ready.size[1] + pad * 2), (40, 40, 60, 255))
    for i, amount in enumerate((0.0, 0.4, 0.75, 1.0)):
        cx = pad + i * cell_w
        if amount >= 1.0:
            sheet.alpha_composite(ready, (cx + (cell_w - pad - ready.size[0]) // 2, pad))
        img = fill_part(fill, glass, amount) if amount < 1.0 else fill_part(fill, glass, 1.0)
        sheet.alpha_composite(img, (cx + (cell_w - pad - img.size[0]) // 2, pad + (ready.size[1] - img.size[1]) // 2))
    sheet.alpha_composite(icon.resize((240, 240), Image.LANCZOS).crop((0, 0, 240, min(240, sheet.size[1] - pad))), (pad + 4 * cell_w - 8, pad))
    sheet.save(os.path.join(OUT, "preview.png"))

    if "--ship" in sys.argv:
        for name in ("HotDogMeter_Fill", "HotDogMeter_Glass", "HotDogMeter_Ready", "Trinket_HotDog"):
            shutil.copy(os.path.join(OUT, name + ".png"), os.path.join(UI_DIR, name + ".png"))
        print("shipped to", UI_DIR)


if __name__ == "__main__":
    main()
