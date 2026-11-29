#!/usr/bin/env python3
"""Stinkeye mark art: white (tintable) crosshair, spike blade and streak textures.

Style of the taunt crosshair (Texture2D/Curse_ForceTarget.png) and the user's sketch: flat, thick, no outlines.
Ring + 4 thick lines with flat (square) ends, inner ends inside the ring, outer ends past it. When empowered a blade grows
from each line's outer end, tapering to a point outward. The streaks are the short lines flicked off as a blade stabs out.
Tinted at runtime (#D1CC4B regular, #BB192E empowered), so everything is white.
Shapes are analytic signed distance fields in battle units (positive inside).

Usage: python3 stinkeye_mark.py <out_dir>
Writes Stinkeye_Mark.png, Stinkeye_Spike.png, Stinkeye_Streak.png. Geometry constants must match
Assets/Editor/StinkeyeMarkBuilder.cs.
"""
import math
import os
import sys

from PIL import Image

OUT = sys.argv[1] if len(sys.argv) > 1 else "."

# --- crosshair (battle units) ---
MARK_HALF = 216.0  # texture half extent
MARK_PX = 1024
RING_R = 140.0  # ring band centre
RING_HALF_W = 12.0
LINE_HALF_W = 15.0
LINE_IN = 112.0  # inner flat end (inside the ring)
LINE_OUT = 210.0  # outer flat end (past the ring); the blade's base sits here

# --- blade: base (full line width) from SPIKE_Y0 to 0, then bulges a little and tapers to a point at SPIKE_LEN ---
SPIKE_HALF_W = LINE_HALF_W
SPIKE_LEN = 40.0
SPIKE_W_UNITS = 44.0  # texture covers x in [-22, 22]
SPIKE_Y0, SPIKE_Y1 = -16.0, 42.0  # bottom cut inside the line (the blade is drawn over it)
SPIKE_PX_PER_UNIT = 4.0

# --- streak: a thin line along y from 0 (head, round) to 1 (tail, tapering), half width STREAK_HALF_W ---
STREAK_HALF_W = 0.09
STREAK_PX_W, STREAK_PX_H = 24, 128


def smooth(e0, e1, v):
    t = min(max((v - e0) / (e1 - e0), 0.0), 1.0)
    return t * t * (3 - 2 * t)


def bar(x, y, ax, ay, a0, a1, hw):
    """Distance-inside of a flat-ended bar along unit axis (ax, ay) from a0 to a1."""
    along = x * ax + y * ay
    across = abs(-x * ay + y * ax)
    return min(hw - across, along - a0, a1 - along)


def mark_sdf(x, y):
    d = RING_HALF_W - abs(math.hypot(x, y) - RING_R)
    for ax, ay in ((1, 0), (0, 1), (-1, 0), (0, -1)):
        d = max(d, bar(x, y, ax, ay, LINE_IN, LINE_OUT, LINE_HALF_W))
    return d


def spike_sdf(x, y):
    if y <= 0:
        return min(SPIKE_HALF_W - abs(x), SPIKE_LEN - y)
    t = min(y / SPIKE_LEN, 1.0)
    # swells a little past the base, then a long taper to a sharp point
    hw = SPIKE_HALF_W * (1 + 0.28 * math.sin(math.pi * min(t / 0.55, 1.0))) * (1 - t) ** 0.85
    dt = 1e-3
    t2 = min(t + dt, 1.0)
    hw2 = SPIKE_HALF_W * (1 + 0.28 * math.sin(math.pi * min(t2 / 0.55, 1.0))) * (1 - t2) ** 0.85
    slope = (hw - hw2) / (dt * SPIKE_LEN) if t2 > t else 0.0
    return min((hw - abs(x)) / math.sqrt(1 + slope * slope), SPIKE_LEN - y)


def streak_sdf(x, y):
    # round head at y=0, tapering to nothing at y=1
    t = min(max(y, 0.0), 1.0)
    hw = STREAK_HALF_W * (1 - t) ** 0.7
    if y < 0:
        return STREAK_HALF_W - math.hypot(x, y)
    return min(hw - abs(x), 1.0 - y)


def render(path, w, h, x0, x1, y0, y1, sdf):
    img = Image.new("RGBA", (w, h))
    px = 0.5 * (x1 - x0) / w
    data = []
    for j in range(h):
        y = y1 - (j + 0.5) / h * (y1 - y0)
        for i in range(w):
            x = x0 + (i + 0.5) / w * (x1 - x0)
            a = smooth(-px, px, sdf(x, y))
            data.append((255, 255, 255, int(round(255 * a))))
    img.putdata(data)
    img.save(path)
    print("wrote", path, w, h)


def main():
    os.makedirs(OUT, exist_ok=True)
    render(os.path.join(OUT, "Stinkeye_Mark.png"), MARK_PX, MARK_PX, -MARK_HALF, MARK_HALF, -MARK_HALF, MARK_HALF,
           mark_sdf)
    sw = int(SPIKE_W_UNITS * SPIKE_PX_PER_UNIT)
    sh = int((SPIKE_Y1 - SPIKE_Y0) * SPIKE_PX_PER_UNIT)
    render(os.path.join(OUT, "Stinkeye_Spike.png"), sw, sh, -SPIKE_W_UNITS / 2, SPIKE_W_UNITS / 2, SPIKE_Y0, SPIKE_Y1,
           spike_sdf)
    # streak texture covers x in [-0.12, 0.12], y in [-0.1, 1.0]
    render(os.path.join(OUT, "Stinkeye_Streak.png"), STREAK_PX_W, STREAK_PX_H, -0.12, 0.12, -0.1, 1.0, streak_sdf)


if __name__ == "__main__":
    main()
