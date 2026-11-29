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

Fiery bits (2026-11-28): flame tongues in the game's FX style (SmallFlame/Flame: no outline, red, orange, yellow
core) rising out of the crevices between kernels on the top and sides and out of bursting kernels' splits, with a
soft orange glow behind; glowing embers drifting above. All kept inside the crop box.
Worked into the corn (v5): soot on the kernels round each flame's root, the crevices between kernels near a flame
glowing like coals (under the popcorn), and the flames' light on the kernels and puffs around them (only on the
corn's own pixels).

Usage: python3 popping.py  -> out/MainHand_GrilledCornDynamite_Popping.png
"""
import math
import os
import random
import sys

from PIL import Image, ImageChops, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "Popcorn"))
import grilled_corn as g          # noqa: E402
import popcorn as pc              # noqa: E402

SEED = 41
STUB_LEN = 18.0          # fuse left after burning down (px along the cord; ~13 of it hidden by the rim)
P_POPPED_EDGE = 0.5      # chance a silhouette-edge kernel has popped
P_POPPED_FRONT = 0.42    # chance a front-facing kernel has popped
P_BURST = 0.65          # chance a kernel that hasn't popped is caught bursting (edge ones too; more bursting, user 2026-11-28)
FIRE_SEED = 77
GLOW_RED = (236, 30, 22)        # the flames' and embers' glow (red glows, user 2026-11-28)
FIRELIGHT = (246, 76, 30)       # their light on the corn: red-orange
N_FLAMES = 7             # flame tongues licking off the silhouette's top and sides (fiery bits, user 2026-11-28)
FLAME_H = (10.0, 18.0)   # px tall, like the game's SmallFlame / Flame FX at this scale
N_FRONT_FLAMES = 4       # small ones licking out between the puffs, in front of them
FRONT_FLAME_H = (6.0, 9.0)
N_EMBERS = 14            # glowing specks drifting up around it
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

    global LAST_PLAN
    LAST_PLAN = plan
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


LAST_PLAN = {}
FIRE = {}                      # draw_fire's soot / heat / light layers, masked onto the corn by main
CROP_TOP, CROP_RIGHT = 8, 83   # set by main from the crop box

def flame(c, x, y, ang, h, w, curl, alpha=1.0):
    """One flame tongue in the game's FX style (SmallFlame_01/02, Flame): no outline, red outside, orange, then a
    yellow core, each a smaller copy nearer the base; the tip curls to one side."""
    def tongue(k, colour, a):
        hh, ww = h * k, w * k
        dx, dy = math.cos(ang), math.sin(ang)
        nx, ny = -dy, dx
        bx, by = x + dx * h * (1 - k) * 0.15, y + dy * h * (1 - k) * 0.15
        tx, ty = bx + dx * hh + nx * curl * hh * 0.35, by + dy * hh + ny * curl * hh * 0.35
        c.new_path()
        c.move_to(bx - nx * ww * 0.5, by - ny * ww * 0.5)
        c.curve_to(bx - nx * ww * 0.75 + dx * hh * 0.35, by - ny * ww * 0.75 + dy * hh * 0.35,
                   tx - nx * ww * 0.05 - dx * hh * 0.3 + nx * curl * hh * 0.1, ty - ny * ww * 0.05 - dy * hh * 0.3 + ny * curl * hh * 0.1,
                   tx, ty)
        c.curve_to(bx + nx * ww * 0.25 + dx * hh * 0.55, by + ny * ww * 0.25 + dy * hh * 0.55,
                   bx + nx * ww * 0.8 + dx * hh * 0.2, by + ny * ww * 0.8 + dy * hh * 0.2,
                   bx + nx * ww * 0.5, by + ny * ww * 0.5)
        c.curve_to(bx + nx * ww * 0.2 - dx * ww * 0.35, by + ny * ww * 0.2 - dy * ww * 0.35,
                   bx - nx * ww * 0.2 - dx * ww * 0.35, by - ny * ww * 0.2 - dy * ww * 0.35,
                   bx - nx * ww * 0.5, by - ny * ww * 0.5)
        c.close_path()
        grad = g.cairo.LinearGradient(bx, by, tx, ty)
        grad.add_color_stop_rgba(0.0, *g.rgb(colour, a))
        grad.add_color_stop_rgba(0.75, *g.rgb(colour, a))
        grad.add_color_stop_rgba(1.0, *g.rgb(colour, a * 0.55))
        c.set_source(grad)
        c.fill()
    tongue(1.0, g.SPARK_RED, alpha)
    tongue(0.72, g.SPARK_ORANGE, alpha)
    tongue(0.42, g.SPARK_YELLOW, alpha)
    tongue(0.2, (255, 252, 220), alpha)


def draw_fire(kernels):
    """Fiery bits: flame tongues (behind the popcorn, so puffs sit in front of their bases) and glowing embers
    (in front). Flames rise: each leans from straight up toward the way its kernel faces."""
    rnd = random.Random(FIRE_SEED)
    ks = sorted(kernels, key=lambda k: k["z"])
    seen = [k for k in ks if k["n"][2] > -0.05]

    def gap(k):
        """Where a flame comes out of the cob next to kernel k: the crevice between it and its nearest neighbour."""
        best = min((m for m in seen if m is not k), key=lambda m: math.hypot(m["cx"] - k["cx"], m["cy"] - k["cy"]))
        return (k["cx"] + best["cx"]) / 2, (k["cy"] + best["cy"]) / 2

    sources = []
    for k in ks:                                           # the silhouette's top and sides: fire licking up out of it
        n = k["n"]
        nxy = math.hypot(n[0], n[1]) or 1.0
        if n[2] < 0.35 and n[1] / nxy < 0.3 and 1.0 <= k["sv"] <= g.LEN - 1.0:
            gx, gy = gap(k)
            sources.append((gx, gy, n[0] / nxy, n[1] / nxy, 1.0))
    rnd.shuffle(sources)
    # the sprite's frame (canvas px): grilled_corn's crop box, so nothing is cut off at its edges
    fx0, fy0, fx1 = 1.5, CROP_TOP + 1.5, CROP_RIGHT - 1.5
    chosen = []
    for x, y, ox, oy, big in sources:
        if len(chosen) >= N_FLAMES:
            break
        if any(math.hypot(x - cx, y - cy) < 11.0 for cx, cy, *_ in chosen):
            continue
        up = -math.pi / 2
        d = math.atan2(math.sin(math.atan2(oy, ox) - up), math.cos(math.atan2(oy, ox) - up))
        ang = up + d * 0.22 + rnd.uniform(-0.18, 0.18)    # rising, leaning outward a little
        h = rnd.uniform(*FLAME_H) * big
        w = h * rnd.uniform(0.42, 0.55)
        tipx, tipy = x + math.cos(ang) * h, y + math.sin(ang) * h
        if min(x - w, tipx - w * 0.6) < fx0 or max(x + w, tipx + w * 0.6) > fx1 or tipy < fy0:
            continue
        chosen.append((x, y, ang, h, w))
    # small ones out of the bursting kernels' split, at the bulge's base
    bursts = [(cx - e[0] * size * 0.25, cy - e[1] * size * 0.25, e[0], e[1]) for kind, cx, cy, size, e in LAST_PLAN.values() if kind == "burst"]
    rnd.shuffle(bursts)
    front_src = []
    for b in bursts:
        if len(front_src) < N_FRONT_FLAMES and not any(math.hypot(b[0] - x, b[1] - y) < 10.0 for x, y, *_ in front_src):
            front_src.append(b)
    back_s, back = g.new_layer()
    glow_s, glow = g.new_layer()
    front_s, front = g.new_layer()
    global FLAME_COUNT
    FLAME_COUNT = (len(chosen), len(front_src))
    for x, y, ang, h, w in chosen:
        curl = rnd.choice((-1, 1)) * rnd.uniform(0.4, 0.9)
        glow.set_source_rgba(*g.rgb(GLOW_RED, 0.7))
        glow.arc(x + math.cos(ang) * h * 0.35, y + math.sin(ang) * h * 0.35, h * 0.65, 0, 2 * math.pi)
        glow.fill()
        flame(front, x, y, ang, h, w, curl)      # in front: the puffs spill past the outline and would hide them
    for x, y, ox, oy in front_src:                       # small ones out between the puffs, in front
        ang = -math.pi / 2 + math.atan2(ox, -oy) * 0.3 + rnd.uniform(-0.2, 0.2)
        h = rnd.uniform(*FRONT_FLAME_H)
        glow.set_source_rgba(*g.rgb(GLOW_RED, 0.6))
        glow.arc(x, y - h * 0.3, h * 0.6, 0, 2 * math.pi)
        glow.fill()
        flame(front, x, y, ang, h, h * 0.5, rnd.choice((-1, 1)) * rnd.uniform(0.4, 0.8))
    halo = g.to_pil(glow_s).filter(ImageFilter.GaussianBlur(g.SS * 2.2))

    # the fire in the cob: soot on the kernels round each flame's root, the crevices between kernels near a flame
    # glowing like coals, and the flames' light on the kernels and puffs around them
    roots = [(x, y, h) for x, y, ang, h, w in chosen] + [(x, y, FRONT_FLAME_H[1] * 0.8) for x, y, ox, oy in front_src]
    soot_s, soot = g.new_layer()
    for x, y, h in roots:
        r = 2.2 + h * 0.22
        grad = g.cairo.RadialGradient(x, y, 0, x, y, r)
        grad.add_color_stop_rgba(0.0, *g.rgb(g.K_CHAR, 0.75))
        grad.add_color_stop_rgba(0.6, *g.rgb(g.K_TOAST, 0.45))
        grad.add_color_stop_rgba(1.0, *g.rgb(g.K_TOAST, 0.0))
        soot.set_source(grad)
        soot.arc(x, y, r, 0, 2 * math.pi)
        soot.fill()
    heat_s, heat = g.new_layer()
    pairs = set()
    for a in seen:
        for b in seen:
            if a is not b and math.hypot(a["cx"] - b["cx"], a["cy"] - b["cy"]) < 8.0:
                pairs.add(tuple(sorted((id(a), id(b)))))
    by_id = {id(k): k for k in seen}
    for ia, ib in pairs:
        a, b = by_id[ia], by_id[ib]
        mx, my = (a["cx"] + b["cx"]) / 2, (a["cy"] + b["cy"]) / 2
        near = max((1.0 - math.hypot(mx - x, my - y) / (6.0 + h * 0.9) for x, y, h in roots), default=0.0)
        if near <= 0.0:
            continue
        ang = math.atan2(b["cy"] - a["cy"], b["cx"] - a["cx"]) + math.pi / 2   # along the crevice
        heat.save()
        heat.translate(mx, my)
        heat.rotate(ang)
        heat.scale(2.6, 0.9)
        grad = g.cairo.RadialGradient(0, 0, 0, 0, 0, 1.0)
        grad.add_color_stop_rgba(0.0, *g.rgb(g.SPARK_YELLOW, 0.95 * near))
        grad.add_color_stop_rgba(0.45, *g.rgb(g.SPARK_ORANGE, 0.8 * near))
        grad.add_color_stop_rgba(1.0, *g.rgb(g.SPARK_RED, 0.0))
        heat.set_source(grad)
        heat.arc(0, 0, 1.0, 0, 2 * math.pi)
        heat.fill()
        heat.restore()
    light_s, light = g.new_layer()
    for x, y, h in roots:
        r = h * 1.25
        cy_ = y - h * 0.35
        grad = g.cairo.RadialGradient(x, cy_, 0, x, cy_, r)
        grad.add_color_stop_rgba(0.0, *g.rgb(FIRELIGHT, 0.55))
        grad.add_color_stop_rgba(0.5, *g.rgb(FIRELIGHT, 0.25))
        grad.add_color_stop_rgba(1.0, *g.rgb(FIRELIGHT, 0.0))
        light.set_source(grad)
        light.arc(x, cy_, r, 0, 2 * math.pi)
        light.fill()
    FIRE["soot"] = g.to_pil(soot_s).filter(ImageFilter.GaussianBlur(g.SS * 0.6))
    FIRE["heat"] = g.to_pil(heat_s).filter(ImageFilter.GaussianBlur(g.SS * 0.35))
    FIRE["light"] = g.to_pil(light_s)
    under = halo

    # embers: tiny bright specks with a soft orange glow, mostly above and around the top
    eglow_s, eglow = g.new_layer()
    xs = [k["cx"] for k in ks]
    ys = [k["cy"] for k in ks]
    x0, x1, ytop = min(xs) - 4, max(xs) + 4, min(ys)
    placed = []
    tries = 0
    while len(placed) < N_EMBERS and tries < 500:
        tries += 1
        ex = rnd.uniform(max(2.0, x0), min(CROP_RIGHT - 2.0, x1))
        ey = rnd.uniform(max(CROP_TOP + 2.0, ytop - 26.0), ytop + 34.0)
        if any(math.hypot(ex - a, ey - b) < 4.5 for a, b in placed):
            continue
        placed.append((ex, ey))
        r = rnd.uniform(0.55, 1.05)
        eglow.set_source_rgba(*g.rgb(GLOW_RED, 0.8))
        eglow.arc(ex, ey, r * 3.0, 0, 2 * math.pi)
        eglow.fill()
        front.set_source_rgba(*g.rgb(g.SPARK_ORANGE))
        front.arc(ex, ey, r, 0, 2 * math.pi)
        front.fill()
        front.set_source_rgba(*g.rgb(g.SPARK_YELLOW))
        front.arc(ex - r * 0.15, ey - r * 0.15, r * 0.55, 0, 2 * math.pi)
        front.fill()
    over = g.to_pil(eglow_s).filter(ImageFilter.GaussianBlur(g.SS * 1.0))
    over.alpha_composite(g.to_pil(front_s))
    return under, over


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

    global CROP_TOP, CROP_RIGHT
    CROP_TOP, CROP_RIGHT = box[1], box[2]
    g.fuse_points = stub_points
    stub = g.draw_fuse()
    g.fuse_points = FULL_FUSE
    popping = draw_popping(kernels)
    flames, embers = draw_fire(kernels)

    def on(layer, *masks):
        """layer, only where the masks (the corn's own pixels) are"""
        alpha = masks[0].getchannel("A")
        for m in masks[1:]:
            alpha = ImageChops.lighter(alpha, m.getchannel("A"))
        out = layer.copy()
        out.putalpha(ImageChops.multiply(layer.getchannel("A"), alpha))
        return out

    big = Image.new("RGBA", (W * SS, H * SS), (0, 0, 0, 0))
    for layer in (stub, chunk, on(FIRE["soot"], chunk), on(FIRE["heat"], chunk), popping,
                  on(FIRE["light"], chunk, popping), flames, embers):
        big.alpha_composite(layer)
    small = big.resize((W, H), Image.LANCZOS)
    clipped = small.getbbox()
    small = small.crop(box)
    small.save(out)
    print("flames", FLAME_COUNT)
    print(out, small.size, "content bbox (uncropped)", clipped, "box", box)


if __name__ == "__main__":
    main()
