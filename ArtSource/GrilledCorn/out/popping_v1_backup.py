#!/usr/bin/env python3
"""Transition sprite for the grilled-corn dynamite: the kernels turning into popcorn as it goes off
(2026-11-28). Swapped in at the explosion, before the popcorn projectiles (ArtSource/Popcorn) fly out.

- Same canvas, crop box and pivot as MainHand_GrilledCornDynamite.png, so the swap lines up exactly.
- The chunk is the normal one (grilled_corn.draw_chunk, identical pixels underneath).
- Fuse burnt down to a short stub with its ember.
- Kernels, by stage: intact; bursting (hull split, white starch bulging out); popped (a growing puff,
  ~1.5-2.2x a kernel, still on the cob with its amber hull flake), more of them along the silhouette so
  the puffs break the outline. Puffs use the popcorn projectiles' painter, so they match exactly.

Usage: python3 popping.py  -> out/MainHand_GrilledCornDynamite_Popping.png
"""
import math
import os
import random
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "Popcorn"))
import grilled_corn as g          # noqa: E402
import popcorn as pc              # noqa: E402

SEED = 41
STUB_LEN = 18.0          # fuse left after burning down (px along the cord; ~13 of it hidden by the rim)
P_POPPED_EDGE = 0.5      # chance a silhouette-edge kernel has popped
P_POPPED_FRONT = 0.42    # chance a front-facing kernel has popped
P_BURST = 0.3           # chance a remaining front kernel is bursting
POPPED_SIZE = (14.0, 20.0)
BURST_SIZE = (7.0, 9.0)


def stub_points():
    pts = FULL_FUSE()
    acc = 0.0
    for i in range(1, len(pts)):
        acc += math.hypot(pts[i][0] - pts[i - 1][0], pts[i][1] - pts[i - 1][1])
        if acc >= STUB_LEN:
            return pts[:i + 1]
    return pts


FULL_FUSE = g.fuse_points


def draw_popping(kernels):
    rnd = random.Random(SEED)
    s, c = g.new_layer()
    shapes = []
    placed = []
    for i, k in enumerate(sorted(kernels, key=lambda k: k["z"])):
        n = k["n"]
        if n[2] < -0.05 or k["sv"] < 1.0 or k["sv"] > g.LEN - 1.0:
            continue
        edge = n[2] < 0.35
        roll = rnd.random()
        nxy = math.hypot(n[0], n[1]) or 1.0
        ox, oy = n[0] / nxy, n[1] / nxy                     # outward on screen
        if roll < (P_POPPED_EDGE if edge else P_POPPED_FRONT):
            size = rnd.uniform(*POPPED_SIZE) * (1.1 if edge else 1.0)
            push = 2.5 + 3.0 * (1 - max(0.0, n[2]))       # edge puffs stick out of the silhouette
            cx, cy = k["cx"] + ox * push * nxy, k["cy"] + oy * push * nxy
            if any(math.hypot(cx - px, cy - py) < 0.45 * (size + ps) for px, py, ps in placed):
                continue
            if cx - size * 0.6 < 1.0:                       # keep inside the sprite's left edge
                cx = 1.0 + size * 0.6
            placed.append((cx, cy, size))
            pc.render_piece(size, rnd.choice(("butterfly", "butterfly", "mushroom")), SEED * 1000 + i, 0.9,
                            c=c, center=(cx, cy), shapes=shapes)
        elif not edge and rnd.random() < P_BURST:
            size = rnd.uniform(*BURST_SIZE)
            cx, cy = k["cx"] - 0.3 + ox * 1.2 * nxy, k["cy"] - 0.4 + oy * 1.2 * nxy
            if any(math.hypot(cx - px, cy - py) < 0.55 * (size + ps) for px, py, ps in placed):
                continue
            # split hull: two amber petals peeled back on either side of the bulge
            ang = math.atan2(k["vecs"][1][1], k["vecs"][1][0])
            for side in (-1, 1):
                hx = cx + math.cos(ang) * side * size * 0.42
                hy = cy + math.sin(ang) * side * size * 0.42
                pc.draw_hull(c, hx, hy, ang + (0 if side > 0 else math.pi), size * 0.42, rnd)
            placed.append((cx, cy, size * 0.8))
            pc.render_piece(size, "mushroom", SEED * 1000 + i, 0.9, c=c, center=(cx, cy), shapes=shapes,
                            hull_ok=False)
    return pc.outlined(g.to_pil(s), pc.P_LINE, SEED, 0.7)


def main():
    out = os.path.join(HERE, "out", "MainHand_GrilledCornDynamite_Popping.png")
    W, H, SS = g.W, g.H, g.SS
    # same draw order as grilled_corn.main (fuse, chunk), so the chunk's ink seed and pixels are identical
    spark = g.draw_spark()
    fuse_full, chunk = g.draw_fuse(), g.draw_chunk()
    kernels = list(g.KERNEL_LOG)
    full = Image.new("RGBA", (W * SS, H * SS), (0, 0, 0, 0))
    for layer in (fuse_full, chunk, spark):
        full.alpha_composite(layer)
    x0, y0, x1, y1 = full.resize((W, H), Image.LANCZOS).getbbox()
    box = (max(0, x0 - 2), max(0, y0 - 2), min(W, x1 + 2), min(H, y1 + 2))

    g.fuse_points = stub_points
    stub = g.draw_fuse()
    g.fuse_points = FULL_FUSE
    popping = draw_popping(kernels)

    big = Image.new("RGBA", (W * SS, H * SS), (0, 0, 0, 0))
    for layer in (stub, chunk, popping):
        big.alpha_composite(layer)
    small = big.resize((W, H), Image.LANCZOS)
    clipped = small.getbbox()
    small = small.crop(box)
    small.save(out)
    print(out, small.size, "content bbox (uncropped)", clipped, "box", box)


if __name__ == "__main__":
    main()
