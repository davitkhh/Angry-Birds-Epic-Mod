#!/usr/bin/env python3
"""Transition sprite for the grilled-corn dynamite: the kernels turning into popcorn as it goes off, on fire
(2026-11-28). Swapped in at the explosion, before the popcorn projectiles (ArtSource/Popcorn) fly out.

- Same canvas, crop box and pivot as MainHand_GrilledCornDynamite.png, so the swap lines up exactly.
- Fuse burnt down to a short stub with its ember.
- Kernels: intact; bursting (split golden skin, white starch bulging out); popped (a growing puff, painted by
  the popcorn projectiles' painter). Same plan as v3-v5.

v6 (2026-11-28): everything is part of the 3D cob, not stacked on the 2D image.
- Puffs, bursts and flames are items at real 3D points (a kernel's centre pushed out along its normal; a flame
  rooted in the crevice between two kernels), painted by grilled_corn.draw_chunk in depth order among the
  kernels: a kernel nearer the viewer hides the part of a puff or flame behind it. A flame's base sits at its
  root's depth (hidden by the kernels round it); the tongue rising out of the crevice comes in front.
- Firelight is real 3D lighting: each flame is a warm point light; every kernel and puff gets
  screen-blended light by its normal (n.L) with distance falloff, so faces turned to a flame light up and faces
  turned away stay dark. Soot darkens kernels by 3D distance to a flame root. The crevice glow is drawn on the
  cob's core under the kernels, so it only shows between them.
- Embers stay a free overlay (they're in the air).

Usage: python3 popping.py  -> out/MainHand_GrilledCornDynamite_Popping.png
"""
import math
import os
import random
import sys

import cairo
from PIL import Image, ImageChops, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "Popcorn"))
import grilled_corn as g          # noqa: E402
import popcorn as pc              # noqa: E402

SEED = 41
STUB_LEN = 18.0          # fuse left after burning down (px along the cord; ~13 of it hidden by the rim)
P_POPPED_EDGE = 0.5      # chance a silhouette-edge kernel has popped
P_POPPED_FRONT = 0.42    # chance a front-facing kernel has popped
P_BURST = 0.65           # chance a kernel that hasn't popped is caught bursting
P_BOTTOM_POPPED = 0.45   # bottom row (near cut): chance popped / bursting (user 2026-11-29)
P_BOTTOM_BURST = 0.5
BOTTOM_SV = 2.0          # where a cut bottom-row kernel's puff is rooted along the axis
POPPED_SIZE = (14.0, 20.0)
BURST_SIZE = (6.5, 8.5)  # the white bulge poking out of a kernel (~7.5x9.5) between its split skin
FIRE_SEED = 77
GLOW_RED = (236, 30, 22)        # the flames' and embers' glow in the air (red glows, user 2026-11-28)
FIRELIGHT = (255, 150, 52)      # the fire's light on the corn: warm orange like real flames (was a flat red blob)
LIGHT_GAIN = 1.0                # light added at full strength, as a multiple of the surface colour
SHOW_FLAMES = False      # user 2026-11-28: flames removed for now. True brings back v6 exactly: the flame tongues
                         # plus everything they cause (their firelight, soot, crevice glow); embers are separate
N_FLAMES = 7             # flame tongues licking up out of the top and sides
FLAME_H = (10.0, 18.0)
N_FRONT_FLAMES = 4       # small ones out of bursting kernels' splits
FRONT_FLAME_H = (6.0, 9.0)
N_EMBERS = 14
UP = (0.0, -1.0, 0.0)    # world up (screen y is down)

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



def plan_popping(ks):
    """Which kernels have popped / are bursting, and where their puff sits: the same plan as v3-v5 (v1's popped
    puffs via its replayed random stream, then the bursts on their own stream). Each entry also keeps its push:
    how far out along the kernel's 3D normal the puff sits, which gives its depth."""
    rnd = random.Random(SEED)
    placed = []          # v1's crowding list (puffs + its old bursts): keeps the puffs identical
    plan = {}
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
            plan[i] = ("popped", cx, cy, size, rnd.choice(("butterfly", "butterfly", "mushroom")), push)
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
        plan[i] = ("burst", cx, cy, size, (ox, oy, brnd.uniform(-0.25, 0.25)), push)
    # the bottom row (user 2026-11-29): kernels at the near cut (sv < 1), skipped above, on their own stream so
    # every other puff stays put. They're partly sliced off by the cut, so each one's puff is rooted on its
    # visible part: slid along the cob's axis to sv = BOTTOM_SV.
    rrnd = random.Random(SEED + 303)
    taken = [(v[1], v[2], v[3]) for v in plan.values()]
    for i, k in enumerate(ks):
        n = k["n"]
        if i in plan or n[2] < -0.05 or k["sv"] >= 1.0:
            continue
        roll = rrnd.random()
        shift = max(0.0, BOTTOM_SV - k["sv"])
        nxy = math.hypot(n[0], n[1]) or 1.0
        ox, oy = n[0] / nxy, n[1] / nxy
        bx, by = k["cx"] + g.A[0] * shift, k["cy"] + g.A[1] * shift
        edge = n[2] < 0.35
        if roll < P_BOTTOM_POPPED:
            size = rrnd.uniform(*POPPED_SIZE) * 0.75
            push = 2.0 + 2.5 * (1 - max(0.0, n[2]))
            cx, cy = bx + ox * push * nxy, by + oy * push * nxy
            if any(math.hypot(cx - px, cy - py) < 0.4 * (size + ps) for px, py, ps in taken):
                continue
            taken.append((cx, cy, size))
            plan[i] = ("popped", cx, cy, size, rrnd.choice(("butterfly", "mushroom")), push, shift)
        elif roll < P_BOTTOM_POPPED + P_BOTTOM_BURST:
            size = rrnd.uniform(*BURST_SIZE)
            push = 1.4 + (1.8 if edge else 0.0)
            cx, cy = bx + ox * push * nxy, by + oy * push * nxy
            if any(math.hypot(cx - px, cy - py) < 0.3 * (size + ps) for px, py, ps in taken):
                continue
            taken.append((cx, cy, size))
            plan[i] = ("burst", cx, cy, size, (ox, oy, rrnd.uniform(-0.25, 0.25)), push, shift)
    return plan


def add3(a, b, k=1.0):
    return (a[0] + b[0] * k, a[1] + b[1] * k, a[2] + b[2] * k)


def item_from(img_big, z):
    """A canvas-sized PIL layer -> a draw_chunk item at depth z."""
    surf = cairo.ImageSurface.create_for_data(bytearray(img_big.tobytes("raw", "BGRa")), cairo.FORMAT_ARGB32,
                                              img_big.width, img_big.height)
    return {"z": z, "surface": surf}


# ---------------------------------------------------------------- fire: roots, lights
def plan_fire(ks, plan):
    """Flame roots in 3D: big ones in crevices along the silhouette's top and sides, small ones at bursting
    kernels' splits. Returns [(root3d, angle, h, w, curl, z_front)]."""
    rnd = random.Random(FIRE_SEED)
    seen = [k for k in ks if k["n"][2] > -0.05]

    def centre3(k):
        return (k["cx"], k["cy"], k["z"])

    def crevice(k):
        best = min((m for m in seen if m is not k), key=lambda m: math.hypot(m["cx"] - k["cx"], m["cy"] - k["cy"]))
        a, b = centre3(k), centre3(best)
        mid = ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2, (a[2] + b[2]) / 2)
        n = k["n"]
        return add3(mid, n, -g.PROT * 0.35)                # sunk into the gap between the two kernels

    sources = []
    for k in ks:
        n = k["n"]
        nxy = math.hypot(n[0], n[1]) or 1.0
        if n[2] < 0.35 and n[1] / nxy < 0.3 and 1.0 <= k["sv"] <= g.LEN - 1.0 and n[2] > -0.05:
            sources.append((crevice(k), n[0] / nxy, n[1] / nxy, 1.0))
    rnd.shuffle(sources)
    fx0, fy0, fx1 = 1.5, CROP_TOP + 1.5, CROP_RIGHT - 1.5
    flames = []
    for root, ox, oy, big in sources:
        if len(flames) >= N_FLAMES:
            break
        x, y = root[0], root[1]
        if any(math.hypot(x - f[0][0], y - f[0][1]) < 11.0 for f in flames):
            continue
        up = -math.pi / 2
        d = math.atan2(math.sin(math.atan2(oy, ox) - up), math.cos(math.atan2(oy, ox) - up))
        ang = up + d * 0.22 + rnd.uniform(-0.18, 0.18)
        h = rnd.uniform(*FLAME_H) * big
        w = h * rnd.uniform(0.42, 0.55)
        tipx, tipy = x + math.cos(ang) * h, y + math.sin(ang) * h
        if min(x - w, tipx - w * 0.6) < fx0 or max(x + w, tipx + w * 0.6) > fx1 or tipy < fy0:
            continue
        flames.append((root, ang, h, w, rnd.choice((-1, 1)) * rnd.uniform(0.4, 0.9)))
    small = []
    bursts = [(i, v) for i, v in plan.items() if v[0] == "burst"]
    rnd.shuffle(bursts)
    for i, v in bursts:
        if len(small) >= N_FRONT_FLAMES:
            break
        k = ks[i]
        kind, cx, cy, size, (ox, oy, tilt), push = v[:6]
        root = add3(centre3(k), k["n"], push - size * 0.25)       # the split at the bulge's base
        if any(math.hypot(root[0] - f[0][0], root[1] - f[0][1]) < 10.0 for f in small):
            continue
        ang = -math.pi / 2 + math.atan2(ox, -oy) * 0.3 + rnd.uniform(-0.2, 0.2)
        h = rnd.uniform(*FRONT_FLAME_H)
        small.append((root, ang, h, h * 0.5, rnd.choice((-1, 1)) * rnd.uniform(0.4, 0.8)))
    return flames + small, rnd


def lights_of(flames):
    """Each flame as a warm point light a third of the way up its tongue (fire rises), strength by its size."""
    out = []
    for root, ang, h, w, curl in flames:
        pos = (root[0] + math.cos(ang) * h * 0.35, root[1] + math.sin(ang) * h * 0.35, root[2] + 1.5)
        out.append((pos, h / 14.0, 4.0 + h * 1.1))         # (position, strength, falloff radius)
    return out


def light_at(p, n, lights):
    """Firelight reaching a surface point p with normal n: sum of n.L * falloff; also its main 2D direction."""
    tot, dx, dy = 0.0, 0.0, 0.0
    for pos, s, r0 in lights:
        v = (pos[0] - p[0], pos[1] - p[1], pos[2] - p[2])
        d = math.sqrt(v[0] ** 2 + v[1] ** 2 + v[2] ** 2) or 1e-3
        lam = max(0.0, (n[0] * v[0] + n[1] * v[1] + n[2] * v[2]) / d)
        wrap = 0.25 + 0.75 * lam                         # a little wrap: flames are big, soft lights
        e = s * wrap / (1.0 + (d / r0) ** 2)
        tot += e
        dx += e * v[0] / d
        dy += e * v[1] / d
    return min(1.0, tot), (dx, dy)


def fl_rgb(amount):
    """Light added per channel, as a fraction of the surface's own colour (albedo x fire colour)."""
    return tuple(c / 255 * LIGHT_GAIN * amount for c in FIRELIGHT)


# ---------------------------------------------------------------- items
def lit_layer(img, amount, d2):
    """Screen-blend firelight onto a puff/burst layer, strongest on the side facing the light."""
    if amount <= 0.01:
        return img
    w, h = img.size
    bb = img.getchannel("A").getbbox()
    if not bb:
        return img
    x0, y0, x1, y1 = bb
    cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
    r = max(x1 - x0, y1 - y0) / 2 or 1
    l = math.hypot(*d2) or 1.0
    ux, uy = d2[0] / l, d2[1] / l
    s = cairo.ImageSurface(cairo.FORMAT_ARGB32, w, h)
    c = cairo.Context(s)
    grad = cairo.LinearGradient(cx - ux * r, cy - uy * r, cx + ux * r, cy + uy * r)
    col = FIRELIGHT
    grad.add_color_stop_rgba(0.0, col[0] / 255, col[1] / 255, col[2] / 255, LIGHT_GAIN * amount * 0.25)
    grad.add_color_stop_rgba(1.0, col[0] / 255, col[1] / 255, col[2] / 255, LIGHT_GAIN * amount)
    c.set_source(grad)
    c.paint()
    tint = g.to_pil(s)
    black = Image.new("RGBA", (w, h), (0, 0, 0, 255))
    black.alpha_composite(tint)
    rgb_ = img.convert("RGB")
    lit = ImageChops.add(rgb_, ImageChops.multiply(rgb_, black.convert("RGB"))).convert("RGBA")   # albedo x light
    lit.putalpha(img.getchannel("A"))
    return lit


def popcorn_items(ks, plan, lights):
    items = []
    for i in sorted(plan):
        kind, cx, cy, size, extra, push = plan[i][:6]
        shift = plan[i][6] if len(plan[i]) > 6 else 0.0
        k = ks[i]
        n = k["n"]
        p3 = add3(add3((k["cx"], k["cy"], k["z"]), g.A, shift), n, push)
        s, c = g.new_layer()
        if kind == "popped":
            pc.render_piece(size, extra, SEED * 1000 + i, 0.9, c=c, center=(cx, cy), shapes=[])
        else:
            ox, oy, tilt = extra
            out_ang = math.atan2(oy, ox) + tilt
            bx, by = cx - math.cos(out_ang) * size * 0.32, cy - math.sin(out_ang) * size * 0.32
            brnd = random.Random(SEED * 7 + i)
            for side in (-1, 1):
                skin_half(c, bx, by, out_ang, side, size, brnd)
            pc.render_piece(size, "mushroom", SEED * 1000 + i, 0.9, c=c, center=(cx, cy), shapes=[], hull_ok=False)
        img = pc.outlined(g.to_pil(s), pc.P_LINE, SEED + i, 0.7)
        amt, d2 = light_at(p3, n, lights)
        items.append(item_from(lit_layer(img, amt, d2), p3[2]))
    return items


def flame_items(flames):
    """Each flame in two depths: its base at the root (hidden by the kernels round the crevice), the tongue
    rising out of the crevice in front of the cob. A red glow in the air behind each tongue."""
    items = []
    for root, ang, h, w, curl in flames:
        x, y = root[0], root[1]
        s, c = g.new_layer()
        gs, gl = g.new_layer()
        gl.set_source_rgba(*g.rgb(GLOW_RED, 0.75))
        gl.arc(x + math.cos(ang) * h * 0.4, y + math.sin(ang) * h * 0.4, h * 0.68, 0, 2 * math.pi)
        gl.fill()
        flame(c, x, y, ang, h, w, curl)
        img = g.to_pil(gs).filter(ImageFilter.GaussianBlur(g.SS * 2.2))
        img.alpha_composite(g.to_pil(s))
        # split: a soft disc round the root = base; the rest = tongue
        ms, m = g.new_layer()
        rad = 1.6 + w * 0.35
        grad = cairo.RadialGradient(x, y, rad * 0.6, x, y, rad * 1.3)
        grad.add_color_stop_rgba(0, 1, 1, 1, 1)
        grad.add_color_stop_rgba(1, 1, 1, 1, 0)
        m.set_source(grad)
        m.paint()
        mask = g.to_pil(ms).getchannel("A")
        base = img.copy()
        base.putalpha(ImageChops.multiply(img.getchannel("A"), mask))
        tongue = img.copy()
        tongue.putalpha(ImageChops.multiply(img.getchannel("A"), ImageChops.invert(mask)))
        items.append(item_from(base, root[2]))
        items.append(item_from(tongue, 1e6))                # out of the crevice, in front of the cob
    return items


def under_glow(flames):
    """Hot crevices: on the cob's core under the kernels, a glow round each flame root (and soot-dark round
    that), so it only shows in the gaps between kernels."""
    def draw(c):
        for root, ang, h, w, curl in flames:
            x, y = root[0], root[1]
            r = 3.0 + h * 0.45
            grad = cairo.RadialGradient(x, y, 0, x, y, r)
            grad.add_color_stop_rgba(0.0, *g.rgb((255, 250, 200), 1.0))
            grad.add_color_stop_rgba(0.3, *g.rgb(g.SPARK_YELLOW, 1.0))
            grad.add_color_stop_rgba(0.65, *g.rgb(g.SPARK_ORANGE, 0.85))
            grad.add_color_stop_rgba(1.0, *g.rgb(g.SPARK_RED, 0.0))
            c.set_source(grad)
            c.arc(x, y, r, 0, 2 * math.pi)
            c.fill()
    return draw


def kernel_light(flames, lights):
    roots = [(f[0], f[2]) for f in flames]

    def fn(centre, n):
        amt, _ = light_at(centre, n, lights)
        soot = 0.0
        for r3, h in roots:
            d = math.dist(centre, r3)
            soot = max(soot, 0.8 * (1.0 - d / (3.0 + h * 0.3)))
        return fl_rgb(amt), max(0.0, soot)
    return fn


def embers(ks, rnd):
    eglow_s, eglow = g.new_layer()
    front_s, front = g.new_layer()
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
    return over


CROP_TOP, CROP_RIGHT = 8, 83


def main():
    global CROP_TOP, CROP_RIGHT
    out = os.path.join(HERE, "out", "MainHand_GrilledCornDynamite_Popping.png")
    W, H, SS = g.W, g.H, g.SS
    # pass A, same draw order as grilled_corn.main (fuse, chunk): crop box + the kernels
    spark = g.draw_spark()
    seed0 = g._ink_seed[0]
    fuse_full = g.draw_fuse()
    seed_chunk = g._ink_seed[0]
    g.draw_chunk()
    ks = sorted(list(g.KERNEL_LOG), key=lambda k: k["z"])
    full = Image.new("RGBA", (W * SS, H * SS), (0, 0, 0, 0))
    g._ink_seed[0] = seed_chunk
    chunk_plain = g.draw_chunk()
    for layer in (fuse_full, chunk_plain, spark):
        full.alpha_composite(layer)
    x0, y0, x1, y1 = full.resize((W, H), Image.LANCZOS).getbbox()
    box = (max(0, x0 - 2), max(0, y0 - 2), min(W, x1 + 2), min(H, y1 + 2))
    CROP_TOP, CROP_RIGHT = box[1], box[2]

    plan = plan_popping(ks)
    flames, rnd = plan_fire(ks, plan)            # always planned: keeps the random stream (embers) identical
    if not SHOW_FLAMES:
        flames = []
    lights = lights_of(flames)

    # pass B: the lit cob, outlined exactly like the normal chunk (same ink seed), no items
    g.HOOKS.update(light=kernel_light(flames, lights), under=under_glow(flames), items=None, raw=False)
    g._ink_seed[0] = seed_chunk
    chunk_lit = g.draw_chunk()
    # pass C: the same cob with the items painted in depth order; keep only the items' visible parts
    g.HOOKS.update(items=popcorn_items(ks, plan, lights) + flame_items(flames), raw=True)
    fill, items_visible = g.draw_chunk()     # the items in their own colours, minus what kernels in front cover
    g.HOOKS.update(light=None, under=None, items=None, raw=False)

    g.fuse_points = stub_points
    stub = g.draw_fuse()
    g.fuse_points = FULL_FUSE

    big = Image.new("RGBA", (W * SS, H * SS), (0, 0, 0, 0))
    for layer in (stub, chunk_lit, items_visible, embers(ks, rnd)):
        big.alpha_composite(layer)
    small = big.resize((W, H), Image.LANCZOS)
    clipped = small.getbbox()
    small = small.crop(box)
    small.save(out)
    print("flames", len(flames), "items", len(plan))
    print(out, small.size, "content bbox (uncropped)", clipped, "box", box)


if __name__ == "__main__":
    main()
