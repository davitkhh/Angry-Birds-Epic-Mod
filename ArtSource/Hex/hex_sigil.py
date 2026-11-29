#!/usr/bin/env python3
"""Hex curse sigil: a regular pentagram inside a ring, polished from the user's sketch.

- The ring band is exactly as wide as the star's bands (BAND).
- Star tips end flush with the ring's outer edge; the pattern is a regular, symmetric pentagram.
- Like the sketch, the bands are drawn as outlined ribbons: bright rim lines, deep crimson fill,
  intersections merged (no lines across crossings), holes = centre pentagon + 5 tip triangles.
- Glow halo around everything, in the style of the Generic_Support_Magic ring.

Shape is an analytic signed distance field (positive inside); its distance gives the antialiasing.

Usage: python3 hex_sigil.py [out.png] [size]
"""
import math
import sys

from PIL import Image

OUT = sys.argv[1] if len(sys.argv) > 1 else "hex_sigil.png"
SIZE = int(sys.argv[2]) if len(sys.argv) > 2 else 512

RING_OUTER = 0.455  # of texture size (leaves room for the glow)
BAND = 0.072 * 2 * RING_OUTER  # band width (ring and star), of texture size

RIM = 0.15  # rim line thickness, fraction of BAND
GLOW = 0.42  # glow falloff, fraction of BAND
DENT_GAP = 1.6  # gap between the ring's inward V dents and the star's edges, fraction of BAND

RIM_COLOR = (255, 226, 232)  # pale rose (almost white)
FILL_COLOR = (168, 14, 38)  # deep crimson (the sketch's red)
FILL_CORE = (214, 40, 66)  # lighter crimson along the band centre
GLOW_COLOR = (226, 28, 58)

HALF = BAND / 2
COS72 = math.cos(math.radians(72))
# Offset (outer) star lines meet exactly on the ring's outer edge.
C = RING_OUTER * COS72 - HALF  # distance of each star line's centre from the middle
# line k joins pentagram vertices k and k+2; its normal points at their midpoint angle
NORMALS = [(math.cos(math.radians(162 + 72 * k)), math.sin(math.radians(162 + 72 * k))) for k in range(5)]


def sdf(x, y):
    """x, y in texture-size units, centred. Positive inside the sigil."""
    projs = [x * nx + y * ny for nx, ny in NORMALS]
    h = sorted((C + HALF) - p for p in projs)
    star = h[1]  # inside at least 4 of the 5 outward-offset half-planes
    r = math.hypot(x, y)
    # clipped to the ring's disk: the tips sit on its edge, and the exterior distance (glow) stays exact
    bands = min(max(min(HALF - abs(p - C), star) for p in projs), RING_OUTER - r)
    # Ring centre line: the boundary of the disk clipped by a bigger star whose lines run parallel to the star's,
    # DENT_GAP further out. Between two tips that bigger star's concave corner pokes the ring inward in a V,
    # keeping an even gap from the star's edges.
    d = C + BAND + DENT_GAP * BAND
    region = min((RING_OUTER - HALF) - r, sorted(d - p for p in projs)[1])
    ring = HALF - abs(region)
    return max(bands, ring)


def smooth(e0, e1, v):
    t = min(max((v - e0) / (e1 - e0), 0.0), 1.0)
    return t * t * (3 - 2 * t)


def mix(a, b, t):
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))


def main():
    n = SIZE
    px = 0.5 / n  # half a pixel in texture units: analytic antialiasing width
    rim = RIM * BAND
    img = Image.new("RGBA", (n, n))
    data = []
    for j in range(n):
        y = 0.5 - (j + 0.5) / n
        for i in range(n):
            x = (i + 0.5) / n - 0.5
            s = sdf(x, y)
            inside = smooth(-px, px, s)
            rim_amt = 1 - smooth(rim - px, rim + px, s)
            core_amt = smooth(rim, HALF, s)
            shape_rgb = mix(mix(FILL_COLOR, FILL_CORE, core_amt), RIM_COLOR, rim_amt)
            shape_a = 0.82 + 0.18 * rim_amt
            glow_a = 0.75 * math.exp(-max(-s, 0) / (GLOW * BAND)) * (1 - inside)
            sa = inside * shape_a
            a = sa + glow_a
            if a > 1e-6:
                rgb = tuple((shape_rgb[k] * sa + GLOW_COLOR[k] * glow_a) / a for k in range(3))
            else:
                rgb = GLOW_COLOR  # transparent pixels keep the glow colour: no dark fringes when filtered
            data.append(tuple(int(round(min(max(v, 0), 255))) for v in rgb) + (int(round(min(a, 1) * 255)),))
    img.putdata(data)
    img.save(OUT)
    print("wrote", OUT, img.size)


if __name__ == "__main__":
    main()
