#!/usr/bin/env python3
"""Transition sprite for the grilled-corn dynamite: the kernels turning into popcorn as it goes off
(2026-11-28). Swapped in at the explosion, before the popcorn projectiles (ArtSource/Popcorn) fly out.

- Same canvas, crop box and pivot as MainHand_GrilledCornDynamite.png, so the swap lines up exactly.
- The chunk is the normal one (grilled_corn.draw_chunk, identical pixels underneath).
- Fuse burnt down to a short stub with its ember.
- Kernels, by stage: intact; halfway (kernel swollen, white starch bursting out of its outer side); popped (a growing puff,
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
P_POPPED_EDGE = 0.7      # chance a silhouette-edge kernel has popped
P_POPPED_FRONT = 0.5    # chance a front-facing kernel has popped (more popped, user 2026-11-28)
P_HALF = 0.6            # chance a kernel that hasn't popped is caught halfway (crowded pops land here too)
POPPED_SIZE = (14.0, 20.0)
HALF_SIZE = (6.5, 8.5)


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
    """Decide first (popped puffs claim their space before anything else, then halfway kernels fill the
    gaps), then paint back to front."""
    rnd = random.Random(SEED)
    placed = []

    def crowded(cx, cy, size, k):
        return any(math.hypot(cx - px, cy - py) < k * (size + ps) for px, py, ps in placed)

    ks = [k for k in sorted(kernels, key=lambda k: k["z"])
          if k["n"][2] >= -0.05 and 1.0 <= k["sv"] <= g.LEN - 1.0]
    plan = {}
    rolls = [(rnd.random(), rnd.random(), rnd.uniform(*POPPED_SIZE), rnd.uniform(*HALF_SIZE),
              rnd.choice(("butterfly", "butterfly", "mushroom"))) for _ in ks]
    for want in ("popped", "half"):
        for i, k in enumerate(ks):
            if i in plan:
                continue
            n = k["n"]
            edge = n[2] < 0.35
            r1, r2, psize, hsize, kind = rolls[i]
            nxy = math.hypot(n[0], n[1]) or 1.0
            ox, oy = n[0] / nxy, n[1] / nxy
            if want == "popped":
                if r1 >= (P_POPPED_EDGE if edge else P_POPPED_FRONT):
                    continue
                size = psize * (1.1 if edge else 1.0)
                push = 2.5 + 3.0 * (1 - max(0.0, n[2]))   # edge puffs stick out of the silhouette
                cx, cy = k["cx"] + ox * push * nxy, k["cy"] + oy * push * nxy
                cx = max(cx, 1.0 + size * 0.6)             # keep inside the sprite's left edge
                if crowded(cx, cy, size, 0.42):
                    continue
                placed.append((cx, cy, size))
                plan[i] = ("popped", cx, cy, size, kind)
            else:
                if r2 >= P_HALF:
                    continue
                if crowded(k["cx"], k["cy"], hsize, 0.42):
                    continue
                placed.append((k["cx"], k["cy"], hsize))
                plan[i] = ("half", ox, oy, hsize, None)

    s, c = g.new_layer()
    shapes = []
    for i, k in enumerate(ks):
        if i not in plan:
            continue
        stage, a1, a2, size, kind = plan[i]
        if stage == "popped":
            pc.render_piece(size, kind, SEED * 1000 + i, 0.9, c=c, center=(a1, a2), shapes=shapes)
            continue
        # halfway: the kernel has swollen and its hull split; white starch bursts out of its outer side
        ox, oy = a1, a2
        e = [g.mul(v, 1.25) for v in k["vecs"]]
        g.ellipse_from_vectors(c, k["cx"] + 0.25, k["cy"] + 0.25, [g.mul(v, 1.06) for v in e])
        c.set_source_rgba(*g.rgb(g.K_LINE, 0.9))
        c.fill()
        g.ellipse_from_vectors(c, k["cx"], k["cy"], e)
        c.set_source_rgba(*g.rgb(g.lerp(g.K_BASE, g.K_SHADE, 0.35)))
        c.fill()
        g.ellipse_from_vectors(c, k["cx"] - 0.3, k["cy"] - 0.4, [g.mul(v, 0.75) for v in e])
        c.set_source_rgba(*g.rgb(g.K_BASE))
        c.fill()
        pc.render_piece(size, "mushroom", SEED * 1000 + i, 0.9, c=c,
                        center=(k["cx"] + ox * size * 0.3, k["cy"] + oy * size * 0.3 - 0.4), shapes=shapes,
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
