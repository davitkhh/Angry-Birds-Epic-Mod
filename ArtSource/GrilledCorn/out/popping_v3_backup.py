#!/usr/bin/env python3
"""Transition sprite for the grilled-corn dynamite: the kernels turning into popcorn as it goes off
(2026-11-28). Swapped in at the explosion, before the popcorn projectiles (ArtSource/Popcorn) fly out.

- Same canvas, crop box and pivot as MainHand_GrilledCornDynamite.png, so the swap lines up exactly.
- The chunk is the normal one (grilled_corn.draw_chunk, identical pixels underneath).
- Fuse burnt down to a short stub with its ember.
- Kernels, by stage: intact; bursting (hull split, white starch bulging out; most unpopped kernels, edge ones
  breaking the outline); popped (a growing puff,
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
P_BURST = 0.65          # chance a kernel that hasn't popped is caught bursting (edge ones too; more bursting, user 2026-11-28)
POPPED_SIZE = (14.0, 20.0)
BURST_SIZE = (6.5, 8.5)   # the white bulge poking out of a kernel (~7.5x9.5) between its split skin


def stub_points():
    pts = FULL_FUSE()
    acc = 0.0
    for i in range(1, len(pts)):
        acc += math.hypot(pts[i][0] - pts[i - 1][0], pts[i][1] - pts[i - 1][1])
        if acc >= STUB_LEN:
            return pts[:i + 1]
    return pts


FULL_FUSE = g.fuse_points


def skin_half(c, bx, by, out_ang, side, size, rnd):
    """One half of a bursting kernel's split skin, in the kernel's own yellows: a curled sliver from the bulge's
    base, peeled out to one side (side = -1 / 1)."""
    px, py = -math.sin(out_ang), math.cos(out_ang)
    ang = out_ang + side * rnd.uniform(0.75, 1.0)          # peeled back from the bulge
    L, Wd = size * rnd.uniform(0.62, 0.72), size * 0.26
    x0, y0 = bx + px * side * size * 0.18, by + py * side * size * 0.18
    dx, dy = math.cos(ang), math.sin(ang)
    nx, ny = -dy * side, dx * side                          # toward the bulge
    tipx, tipy = x0 + dx * L, y0 + dy * L
    c.new_path()
    c.move_to(x0 - nx * Wd * 0.5, y0 - ny * Wd * 0.5)
    c.curve_to(x0 + dx * L * 0.5 - nx * Wd * 0.7, y0 + dy * L * 0.5 - ny * Wd * 0.7,
               tipx - nx * Wd * 0.2, tipy - ny * Wd * 0.2, tipx, tipy)            # outer (rounded) side
    c.curve_to(x0 + dx * L * 0.6 + nx * Wd * 0.15, y0 + dy * L * 0.6 + ny * Wd * 0.15,
               x0 + dx * L * 0.2 + nx * Wd * 0.5, y0 + dy * L * 0.2 + ny * Wd * 0.5,
               x0 + nx * Wd * 0.5, y0 + ny * Wd * 0.5)                             # torn inner edge
    c.close_path()
    grad = g.cairo.LinearGradient(x0 - nx * Wd, y0 - ny * Wd, x0 + nx * Wd, y0 + ny * Wd)
    grad.add_color_stop_rgba(0.0, *g.rgb(g.K_SHADE))
    grad.add_color_stop_rgba(0.55, *g.rgb(g.K_BASE))
    grad.add_color_stop_rgba(1.0, *g.rgb(g.K_LIGHT))
    c.set_source(grad)
    c.fill_preserve()
    c.set_source_rgba(*g.rgb(g.K_LINE, 0.9))
    c.set_line_width(0.45)
    c.stroke()


def draw_popping(kernels):
    """Popped puffs exactly as in v1 (its random stream replayed, v1's small bursts included so the puffs land
    where they did), then bursting kernels on their own stream among the kernels that haven't popped. Painted
    back to front."""
    rnd = random.Random(SEED)
    placed = []          # v1's crowding list (puffs + its old bursts): keeps the puffs identical
    plan = {}
    ks = [k for k in sorted(kernels, key=lambda k: k["z"])]
    for i, k in enumerate(ks):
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
            plan[i] = ("popped", cx, cy, size, rnd.choice(("butterfly", "butterfly", "mushroom")))
        elif not edge and rnd.random() < 0.3:              # v1's small bursts: replayed only for the stream
            size = rnd.uniform(7.0, 9.0)
            cx, cy = k["cx"] - 0.3 + ox * 1.2 * nxy, k["cy"] - 0.4 + oy * 1.2 * nxy
            if any(math.hypot(cx - px, cy - py) < 0.55 * (size + ps) for px, py, ps in placed):
                continue
            rnd.uniform(-0.5, 0.5); rnd.uniform(-0.5, 0.5)  # its two hull petals' turns
            placed.append((cx, cy, size * 0.8))

    # bursting: the hull splits at the kernel's outer end, white starch bulges out between the two halves
    brnd = random.Random(SEED + 101)
    puffs = [(v[1], v[2], v[3]) for v in plan.values()]
    bursts = []
    for i, k in enumerate(ks):
        n = k["n"]
        if i in plan or n[2] < -0.05 or k["sv"] < 1.0 or k["sv"] > g.LEN - 1.0:
            continue
        edge = n[2] < 0.35
        if brnd.random() >= P_BURST:
            continue
        size = brnd.uniform(*BURST_SIZE)
        nxy = math.hypot(n[0], n[1]) or 1.0
        ox, oy = n[0] / nxy, n[1] / nxy
        push = 1.4 + (1.8 if edge else 0.0)               # on the silhouette the bulge breaks the outline
        cx, cy = k["cx"] + ox * push * nxy, k["cy"] + oy * push * nxy
        if any(math.hypot(cx - px, cy - py) < 0.36 * (size + ps) for px, py, ps in puffs) or \
           any(math.hypot(cx - px, cy - py) < 0.5 * (size + ps) for px, py, ps in bursts):
            continue
        bursts.append((cx, cy, size))
        plan[i] = ("burst", cx, cy, size, (ox, oy, brnd.uniform(-0.25, 0.25)))

    s, c = g.new_layer()
    shapes = []
    for i in sorted(plan):
        kind, cx, cy, size, extra = plan[i]
        if kind == "popped":
            pc.render_piece(size, extra, SEED * 1000 + i, 0.9, c=c, center=(cx, cy), shapes=shapes)
            continue
        ox, oy, tilt = extra
        out_ang = math.atan2(oy, ox) + tilt
        # the kernel's skin split in two golden halves peeled back to either side, the white bulge between them
        bx, by = cx - math.cos(out_ang) * size * 0.32, cy - math.sin(out_ang) * size * 0.32
        for side in (-1, 1):
            skin_half(c, bx, by, out_ang, side, size, brnd)
        pc.render_piece(size, "mushroom", SEED * 1000 + i, 0.9, c=c, center=(cx, cy), shapes=shapes, hull_ok=False)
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
