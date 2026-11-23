#!/usr/bin/env python3
"""Clockwork cog marker: the taunt crosshair (Texture2D/Curse_ForceTarget.png) redrawn as a cog.

Same structure as the crosshair: a ring with radial bars, a 1px outline and a soft glow, lighter fill in the
upper-left and darker fill in the lower-right. Differences:
  - the ring is thicker and reaches further in, covering the bar stubs the crosshair has inside the ring;
  - the 4 bars are cog teeth, a bit wider and longer, and 4 more teeth sit at 45 degrees between them (8 in all);
  - the fill is the two browns of the user's swatch, the outline/glow a darker brown of the same hue.

usage: cog.py [out.png]   (default: out/Curse_ClockworkCog.png next to this script)
"""
import math
import os
import sys

from PIL import Image

SIZE = 64
SS = 8  # supersampling per axis
CX = CY = 32.0  # same centre as the crosshair

# Fill: the user's swatch (light upper-left, dark lower-right like the crosshair's orange/red split)
LIGHT = (129, 74, 37)
DARK = (99, 58, 30)
# Outline and glow: a darker brown, the way the crosshair's outline (153,34,34) is its red at ~60%
EDGE = (60, 35, 18)

RING_IN = 14.0   # crosshair ~18 (its bar stubs reach ~16.5)
RING_OUT = 20.0  # crosshair ~21
TOOTH_W = 8.0    # crosshair bars 7
TOOTH_TIP = 30.0  # crosshair bars end at ~30 from a ring of 21 (9 out), teeth stick out 10
TOOTH_COUNT = 8

OUTLINE = 1.15   # opaque outline band, px
GLOW = 1.6       # fading glow band beyond it, px


def ring_sdf(px, py):
    d = math.hypot(px, py)
    return max(RING_IN - d, d - RING_OUT)


def tooth_sdf(px, py, angle):
    # radial direction (y down: angle 0 = straight up)
    ux, uy = math.sin(angle), -math.cos(angle)
    along = px * ux + py * uy
    perp = -px * uy + py * ux
    start = RING_IN + 1.0
    centre = (start + TOOTH_TIP) * 0.5
    half_len = (TOOTH_TIP - start) * 0.5
    qx = abs(along - centre) - half_len
    qy = abs(perp) - TOOTH_W * 0.5
    outside = math.hypot(max(qx, 0.0), max(qy, 0.0))
    return outside + min(max(qx, qy), 0.0)


ANGLES = [i * 2.0 * math.pi / TOOTH_COUNT for i in range(TOOTH_COUNT)]


def sdf(px, py):
    d = ring_sdf(px, py)
    for a in ANGLES:
        d = min(d, tooth_sdf(px, py, a))
    return d


def fill_colour(x, y):
    # hard split, like the crosshair (and the swatch's staircase): a shallow line falling to the right
    return LIGHT if y + 0.31 * x < 45.0 else DARK


def render():
    img = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    px_out = img.load()
    n = SS * SS
    for y in range(SIZE):
        for x in range(SIZE):
            fill = edge = 0.0
            for sy in range(SS):
                for sx in range(SS):
                    d = sdf(x + (sx + 0.5) / SS - CX, y + (sy + 0.5) / SS - CY)
                    if d <= 0.0:
                        fill += 1.0
                    elif d <= OUTLINE:
                        edge += 1.0
                    elif d <= OUTLINE + GLOW:
                        edge += 1.0 - (d - OUTLINE) / GLOW
            fill /= n
            edge /= n
            a = fill + edge
            if a <= 0.0:
                continue
            fc = fill_colour(x + 0.5, y + 0.5)
            col = tuple(int(round((fc[i] * fill + EDGE[i] * edge) / a)) for i in range(3))
            px_out[x, y] = col + (int(round(min(1.0, a) * 255)),)
    return img


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(here, "out", "Curse_ClockworkCog.png")
    os.makedirs(os.path.dirname(out), exist_ok=True)
    render().save(out)
    print(out)


if __name__ == "__main__":
    main()
