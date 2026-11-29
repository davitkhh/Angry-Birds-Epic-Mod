#!/usr/bin/env python3
"""MainHand_GrilledCornDynamite: a grilled corn chunk (both ends cut) used as dynamite by a
future dynamite rogue minion pig. A fuse comes out of the far cut end, topped with a spark.

Layout follows the game's vertical bomb main hands (MainHand_Bomb_0X, MainHand_Pyrobolist):
the object at the bottom, the fuse and spark on top.

The chunk is modelled as a 3D cylinder and projected orthographically. The near cut face looks
at the camera (lower left) and shows the cross-section: cut kernels around a cream cob. Kernels
are ellipsoids on the surface, painted back to front. Grill marks are bands in (axis, angle)
space that char the kernels they cover.

Style matches the main-story items: flat cel tones, a hand-drawn outline (thin on the lit side,
heavier in shadow) in a mid-dark shade of each part's colour. The spark copies the PigBomb
FX_Outer/FX_Inner look: red star, yellow star inside, no outline.

usage: grilled_corn.py [--no-spark] [out.png]
       (default: out/MainHand_GrilledCornDynamite.png, or out/MainHand_GrilledCornDynamite_NoSpark.png)
"""
import math
import os
import random
import sys

import cairo
from PIL import Image, ImageChops, ImageFilter

W, H = 92, 134
SS = 4

# ---- 3D chunk ----
R_CORE = 20.0          # cob + kernel base
PROT = 5.0             # kernel height above the core
LEN = 52.0             # chunk length along its axis
NEAR = (30.0, 107.0)   # screen centre of the near cut face
AXIS = (0.30, -0.86, -0.42)   # from near end to far end (x right, y down, z toward viewer)
LIGHT = (-0.55, -0.7, 0.45)   # toward the light: top left, a bit in front
ROWS = 16
PITCH = 7.2            # kernel pitch along the axis

# ---- palette ----
K_LIGHT = (255, 240, 140)
K_BASE = (255, 206, 36)
K_SHADE = (232, 146, 16)
K_GAP = (190, 104, 8)
K_TOAST = (196, 112, 30)
K_CHAR = (38, 22, 14)
K_LINE = (178, 90, 18)

F_KERNEL = (255, 232, 140)    # cut face
F_KERNEL_EDGE = (236, 178, 52)
F_COB = (250, 238, 200)
F_COB_RING = (232, 208, 150)
F_PITH = (240, 224, 178)

# near-black cord (user: keep the colour), twisted like the game's bomb fuses (Headgear_DudBomb etc.), 2026-11-27
FUSE = (50, 45, 45)              # between the near-black (36) and the lighter try (66), user 2026-11-27
FUSE_LIGHT = (134, 126, 124)
FUSE_GROOVE = (20, 17, 17)
FUSE_LINE = (25, 21, 21)          # ~0.5x the fill, like the game's outlines
EMBER = (255, 150, 40)

SPARK_RED = (232, 34, 24)
SPARK_ORANGE = (255, 140, 30)
SPARK_YELLOW = (255, 236, 60)

INK_LEVELS = [(0.8, 0.0), (1.25, 0.25), (1.7, 0.5), (2.2, 0.8)]


# ---------------------------------------------------------------- vector helpers
def norm(v):
    l = math.sqrt(sum(c * c for c in v))
    return tuple(c / l for c in v)


def dot(a, b):
    return sum(x * y for x, y in zip(a, b))


def cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def add(*vs):
    return tuple(sum(c) for c in zip(*vs))


def mul(v, s):
    return tuple(c * s for c in v)


A = norm(AXIS)
L_DIR = norm(LIGHT)
U = norm(cross(A, (0, 0, 1)))
V = norm(cross(A, U))
P0 = (NEAR[0], NEAR[1], 0.0)


def surf(s, phi, r):
    n = add(mul(U, math.cos(phi)), mul(V, math.sin(phi)))
    return add(P0, mul(A, s), mul(n, r)), n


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


def ellipse_from_vectors(c, cx, cy, vecs):
    """Draw the outline of the projection of an ellipsoid with semi-axis vectors `vecs` (3D)."""
    a = sum(v[0] * v[0] for v in vecs)
    b = sum(v[0] * v[1] for v in vecs)
    d = sum(v[1] * v[1] for v in vecs)
    # square root of [[a,b],[b,d]] via eigen decomposition
    tr, det = a + d, a * d - b * b
    disc = math.sqrt(max(0.0, tr * tr / 4 - det))
    l1, l2 = tr / 2 + disc, tr / 2 - disc
    if abs(b) > 1e-9:
        e1 = norm((l1 - d, b))
    else:
        e1 = (1.0, 0.0) if a >= d else (0.0, 1.0)
        if a < d:
            l1, l2 = l2, l1
            l1, l2 = max(a, d), min(a, d)
    ang = math.atan2(e1[1], e1[0])
    c.save()
    c.translate(cx, cy)
    c.rotate(ang)
    c.scale(max(0.05, math.sqrt(max(l1, 0))), max(0.05, math.sqrt(max(l2, 0))))
    c.new_path()
    c.arc(0, 0, 1, 0, 2 * math.pi)
    c.restore()


# ---------------------------------------------------------------- hand-drawn outline
_ink_seed = [200]


def _weight_field(size):
    _ink_seed[0] += 1
    rnd = random.Random(_ink_seed[0])
    w, h = size
    gw, gh = 10, 16
    noise = Image.new("L", (gw, gh))
    noise.putdata([int(255 * rnd.random()) for _ in range(gw * gh)])
    noise = noise.resize((w, h), Image.BICUBIC).filter(ImageFilter.GaussianBlur(SS * 1.2))
    # heavier on the shadow side: away from the light (bottom right)
    grad = Image.new("L", (w, h))
    cx, cy = W * 0.45, H * 0.6
    grad.putdata([max(0, min(255, int(255 * (0.5 + 0.9 * ((x / SS - cx) * 0.55 + (y / SS - cy) * 0.7) / (W * 0.8)))))
                  for y in range(h) for x in range(w)])
    return Image.blend(grad, noise, 0.5)


def outlined(fill, color, scale=1.0):
    a = fill.getchannel("A")
    hard = a.point(lambda v: 255 if v > 90 else 0)
    field = _weight_field(fill.size)
    rings = []
    for out_px, in_px in INK_LEVELS:
        ro = max(1, int(round(out_px * scale * SS)))
        grown = hard.filter(ImageFilter.MaxFilter(2 * ro + 1))
        ri = int(round(in_px * scale * SS))
        inner = hard.filter(ImageFilter.MinFilter(2 * ri + 1)) if ri > 0 else hard
        rings.append(ImageChops.subtract(grown, inner))
    ink = rings[0]
    n = len(rings)
    for i in range(1, n):
        thr = int(255 * i / n)
        m = field.point(lambda v, thr=thr: 255 if v > thr else 0).filter(ImageFilter.GaussianBlur(SS * 0.6))
        ink = Image.composite(rings[i], ink, m)
    ink = ink.filter(ImageFilter.GaussianBlur(SS * 0.22))
    base = Image.new("RGBA", fill.size, color + (255,))
    base.putalpha(ImageChops.lighter(ink, a))
    base.alpha_composite(fill)
    over = Image.new("RGBA", fill.size, color + (255,))
    over.putalpha(ImageChops.multiply(ink, hard.filter(ImageFilter.GaussianBlur(SS * 0.2))))
    base.alpha_composite(over)
    return base


# ---------------------------------------------------------------- grill marks
# Bands where the grate touched: (s centre, phi centre, half-width along s, half-span in phi, slant)
# Real grill marks: the cob lay across the grate bars and was turned a few times, so the
# contact patches sit on a loose grid: bar positions along the axis x turn angles. Each patch
# chars a small cluster of kernels (2-3 across) with a toasted fringe; edges are irregular.
BARS_S = [6.0, 18.5, 31.0, 43.5]
TURNS_PHI = [-1.0, -0.15, 0.75]
PATCH_S = 6.0      # half-size of a patch along the axis
PATCH_PHI = 0.4   # half-size around the cob (radians)
_patch_rnd = random.Random(44)
PATCHES = []
for _s in BARS_S:
    for _p in TURNS_PHI:
        if _patch_rnd.random() < 0.5:
            PATCHES.append((_s + _patch_rnd.uniform(-1.5, 1.5), _p + _patch_rnd.uniform(-0.12, 0.12),
                            PATCH_S * _patch_rnd.uniform(0.7, 1.15), PATCH_PHI * _patch_rnd.uniform(0.7, 1.2),
                            _patch_rnd.uniform(0.75, 1.0)))


def char_amount(s, phi):
    best = 0.0
    for sc, pc, hs, hp, strength in PATCHES:
        dp = (phi - pc + math.pi) % (2 * math.pi) - math.pi
        d = math.hypot((s - sc) / hs, dp / hp)
        if d < 1.4:
            best = max(best, strength * max(0.0, 1.0 - d / 1.4) ** 0.8)
    return best


def view_phi_front():
    """phi whose normal faces the camera most (for placing marks on the visible side)."""
    best, bp = -2, 0
    for i in range(360):
        p = math.radians(i)
        n = add(mul(U, math.cos(p)), mul(V, math.sin(p)))
        if n[2] > best:
            best, bp = n[2], p
    return bp


KERNEL_LOG = []   # every drawn kernel (centre, normal, light, char), for the popping transition sprite
# Hooks for popping.py (all None/False = the normal sprite, pixel-identical):
#   light(centre3d, n) -> ((r, g, b) extra light as a multiple of the kernel's own colour, soot 0..1)
#   under(c)           -> draws on the cob core before the kernels (only shows in the crevices)
#   items              -> [{"z": depth, "surface": cairo ImageSurface (canvas size)}], painted in depth order
#                         among the kernels, unclipped (puffs / flames that grow out of the cob)
#   raw                -> return (fill, items layer: the items in their colours, minus what kernels in front hide)
HOOKS = {"light": None, "under": None, "items": None, "raw": False}


def _lit(col, fl, soot=0.0):
    if soot > 0:
        col = lerp(col, K_CHAR, soot)
    if not fl:
        return col
    return tuple(min(255.0, col[i] * (1 + fl[i])) for i in range(3))       # albedo x (1 + firelight)


def draw_chunk():
    del KERNEL_LOG[:]
    s, c = new_layer()
    rnd = random.Random(5)
    front = view_phi_front()
    step = 2 * math.pi / ROWS

    # core/gap body: hull of the two rim circles (kernel-base radius)
    rb = R_CORE + PROT * 0.35
    pts = []
    for i in range(96):
        p = 2 * math.pi * i / 96
        for sv in (0.0, LEN):
            q, _ = surf(sv, p, rb)
            pts.append((q[0], q[1]))
    hull = convex_hull(pts)
    c.new_path()
    c.move_to(*hull[0])
    for q in hull[1:]:
        c.line_to(*q)
    c.close_path()
    c.set_source_rgba(*rgb(K_GAP))
    c.fill()

    # burnt gaps under each grill patch (the kernels drawn on top char too)
    gr = random.Random(77)
    for sc, pc, hs, hp, strength in PATCHES:
        c.new_path()
        n = 20
        for i in range(n):
            a = 2 * math.pi * i / n
            k = 0.8 * gr.uniform(0.75, 1.1)
            q, nrm = surf(sc + math.cos(a) * hs * k, front + pc + math.sin(a) * hp * k, R_CORE + PROT * 0.4)
            (c.move_to if i == 0 else c.line_to)(q[0], q[1])
        c.close_path()
        c.set_source_rgba(*rgb((50, 28, 16), 0.92 * strength))
        c.fill()
    if HOOKS["under"]:
        HOOKS["under"](c)

    # kernels
    kernels = []
    for k in range(ROWS):
        phi0 = k * step + (rnd.uniform(-0.05, 0.05))
        off = PITCH * 0.5 if k % 2 else 0.0
        sv = -PITCH * 0.2 + off * 0.5 + rnd.uniform(-0.5, 0.5)
        while sv < LEN + PITCH * 0.4:
            phi = phi0 + 0.06 * math.sin(sv * 0.3 + k) + rnd.uniform(-0.03, 0.03)
            size = rnd.uniform(0.88, 1.1)
            centre, n = surf(sv, phi, R_CORE + PROT * 0.5)
            kernels.append((centre[2], sv, phi, size, n, centre))
            sv += PITCH * size * rnd.uniform(0.96, 1.04)
    kernels.sort(key=lambda k: k[0])
    nrnd = random.Random(9)
    # flat cuts: clip everything to the hull of the two end rims (outer kernel radius), so the
    # kernels stop on a crisp plane at both ends instead of rounding off
    clip_pts = []
    for i in range(120):
        p = 2 * math.pi * i / 120
        for sv_ in (0.0, LEN):
            q, _ = surf(sv_, p, R_CORE + PROT * 1.02)
            clip_pts.append((q[0], q[1]))
    ch_hull = convex_hull(clip_pts)
    c.save()
    c.new_path()
    c.move_to(*ch_hull[0])
    for q in ch_hull[1:]:
        c.line_to(*q)
    c.close_path()
    c.clip()
    items = sorted(HOOKS["items"] or [], key=lambda it: it["z"])
    vis_s, vis = new_layer()
    nxt = [0]

    def paint_items(upto):
        while nxt[0] < len(items) and items[nxt[0]]["z"] <= upto:
            it = items[nxt[0]]
            nxt[0] += 1
            for ctx in (c, vis):
                ctx.save()
                ctx.reset_clip()
                ctx.identity_matrix()
                ctx.set_source_surface(it["surface"], 0, 0)
                ctx.paint()
                ctx.restore()

    for z, sv, phi, size, n, centre in kernels:
        if n[2] < -0.25:
            continue
        paint_items(z)
        t = add(mul(U, -math.sin(phi)), mul(V, math.cos(phi)))
        e_axis = mul(A, PITCH * 0.5 * 1.04 * size)
        e_round = mul(t, (R_CORE + PROT * 0.5) * step * 0.5 * 1.07 * size)
        e_rad = mul(n, PROT * 0.55)
        # clip kernels at the cut ends: shorter along the axis near the planes
        lit = max(0.0, dot(n, L_DIR))
        if lit > 0.5:
            base = lerp(K_BASE, K_LIGHT, 0.3)
        elif lit > 0.08:
            base = K_BASE
        else:
            base = lerp(K_BASE, K_SHADE, 0.5)
        tint = nrnd.random()
        if tint < 0.2:
            base = lerp(base, K_TOAST, nrnd.uniform(0.25, 0.5))      # toasted
        elif tint > 0.88:
            base = lerp(base, K_LIGHT, nrnd.uniform(0.2, 0.4))
        ch = char_amount(sv, phi - front)
        if ch > 0:
            ch = max(0.0, min(1.0, ch + nrnd.uniform(-0.15, 0.15)))   # kernels char unevenly
            base = lerp(base, K_TOAST, min(1.0, ch * 2.0))
            base = lerp(base, K_CHAR, min(1.0, max(0.0, ch - 0.35) / 0.45))
        fl, soot = HOOKS["light"](centre, n) if HOOKS["light"] else (None, 0.0)
        cx, cy = centre[0], centre[1]
        KERNEL_LOG.append(dict(z=z, sv=sv, phi=phi, cx=cx, cy=cy, n=n, lit=lit, ch=ch,
                               vecs=(e_axis, e_round, e_rad)))   # read by popping.py; no effect on the art
        # crisp kernel: a dark seam ring (shows between kernels and on the shadow side),
        # a shaded body, then a lit two-tone face shifted toward the light
        if items:                                           # this kernel hides whatever item lies behind it
            ellipse_from_vectors(vis, cx + 0.25, cy + 0.25, (mul(e_axis, 1.04), mul(e_round, 1.04), mul(e_rad, 1.04)))
            vis.save()
            vis.set_operator(cairo.OPERATOR_CLEAR)
            vis.fill()
            vis.restore()
        ellipse_from_vectors(c, cx + 0.25, cy + 0.25, (mul(e_axis, 1.04), mul(e_round, 1.04), mul(e_rad, 1.04)))
        c.set_source_rgba(*rgb(_lit(lerp(K_GAP, K_LINE, 0.15) if ch < 0.5 else (40, 22, 14), fl, soot), 0.6))
        c.fill()
        ellipse_from_vectors(c, cx, cy, (e_axis, e_round, e_rad))
        c.set_source_rgba(*rgb(_lit(lerp(base, K_SHADE if ch < 0.5 else K_CHAR, 0.45), fl, soot)))
        c.fill()
        ellipse_from_vectors(c, cx - 0.3, cy - 0.4, (mul(e_axis, 0.77), mul(e_round, 0.75), mul(e_rad, 0.77)))
        c.set_source_rgba(*rgb(_lit(base, fl, soot)))
        c.fill()
        if False:
            # only the top of the kernel touched the bar: dark cap, kernel colour around it
            ellipse_from_vectors(c, cx + n[0] * 0.8, cy + n[1] * 0.8,
                                 (mul(e_axis, 0.55), mul(e_round, 0.5), mul(e_rad, 0.5)))
            c.set_source_rgba(*rgb(lerp(K_CHAR, K_TOAST, 0.25), 0.85))
            c.fill()
        # glint (also on charred kernels: grilled corn is glossy with butter)
        if lit > 0.3 and n[2] > 0.1 and nrnd.random() > 0.15:
            gx, gy = cx - 0.9 * (1 if L_DIR[0] < 0 else -1), cy - 1.0
            col = K_LIGHT if ch < 0.45 else (196, 166, 132)
            c.set_source_rgba(*rgb(col if ch >= 0.45 else (255, 252, 214), 0.95 if lit > 0.5 else 0.7))
            c.save()
            c.translate(gx, gy)
            c.rotate(nrnd.uniform(-0.5, 0.3))
            c.scale(nrnd.uniform(0.82, 1.2), nrnd.uniform(0.5, 0.7))
            c.arc(0, 0, 1, 0, 2 * math.pi)
            c.restore()
            c.fill()

    c.restore()
    paint_items(float("inf"))
    draw_far_rim(c)
    draw_near_face(c, rnd)
    if HOOKS["raw"]:
        return to_pil(s), to_pil(vis_s)
    return outlined(to_pil(s), K_LINE)


def draw_grill_marks(c, front):
    """Charred grate stripes painted over the kernels along each mark band (visible side only),
    with a toasted brown halo and rough, broken edges."""
    rnd = random.Random(31)
    for sc, pc, hw, hp, slant in MARKS:
        pts = []
        n = 7
        for i in range(n + 1):
            dp = -hp + 2 * hp * i / n
            sv = sc + slant * dp * 3.0
            if not (0.8 < sv < LEN - 0.8):
                pts.append(None)
                continue
            q, nrm = surf(sv, pc + front + dp, R_CORE + PROT * 0.95)
            pts.append((q[0], q[1], nrm[2]) if nrm[2] > 0.05 else None)
        # draw each visible run
        runs, cur = [], []
        for p in pts:
            if p is None:
                if len(cur) > 1:
                    runs.append(cur)
                cur = []
            else:
                cur.append(p)
        if len(cur) > 1:
            runs.append(cur)
        for run in runs:
            # toasted halo, a thick charred core stroke, then rough blob edges
            zavg = sum(p[2] for p in run) / len(run)
            for width, col, alpha in ((hw * 2.5, K_TOAST, 0.5), (hw * 1.5 * (0.7 + 0.3 * zavg), K_CHAR, 0.92)):
                c.set_line_cap(cairo.LINE_CAP_ROUND)
                c.set_line_join(cairo.LINE_JOIN_ROUND)
                c.new_path()
                for j, (x, y, z) in enumerate(run):
                    (c.move_to if j == 0 else c.line_to)(x, y)
                c.set_line_width(width)
                c.set_source_rgba(*rgb(col, alpha))
                c.stroke()
            for (x, y, z) in run:
                for _ in range(2):
                    r = hw * rnd.uniform(0.35, 0.6)
                    c.arc(x + rnd.uniform(-hw, hw) * 0.7, y + rnd.uniform(-hw, hw) * 0.7, r, 0, 2 * math.pi)
                    c.set_source_rgba(*rgb(K_CHAR, 0.9))
                    c.fill()
            # glossy fleck on the char (buttered)
            x, y, z = run[len(run) // 3]
            c.set_source_rgba(*rgb((176, 146, 116), 0.75))
            c.arc(x - 0.7, y - 0.7, 0.6, 0, 2 * math.pi)
            c.fill()


def draw_far_rim(c):
    """The far cut faces away, but its front lip shows as the top edge of the chunk: a thin pale
    line where the kernels were sliced flat."""
    c.set_line_cap(cairo.LINE_CAP_ROUND)
    c.new_path()
    first = True
    for i in range(121):
        p = 2 * math.pi * i / 120
        q, nrm = surf(LEN, p, R_CORE + PROT * 0.8)
        # front half of the rim: with the face turned away, this lip is the top edge we see
        if nrm[2] > 0.05:
            (c.move_to if first else c.line_to)(q[0], q[1])
            first = False
        else:
            first = True
    c.set_source_rgba(*rgb((255, 238, 160), 0.75))
    c.set_line_width(0.9)
    c.stroke()


def draw_near_face(c, rnd):
    """Flat cut through real corn: long tooth-shaped kernels radiate from the cob. Each is golden
    at its rounded outer end and pales to white starch toward its pointed inner tip; thin seams
    separate them. The cob is a cream chaff ring around soft white pith with a faint woody ring.
    The whole face is wet and catches a sheen."""
    step = 2 * math.pi / ROWS
    r_out = R_CORE + PROT * 0.95      # outer end of the kernels
    r_cob = R_CORE * 0.66             # where the kernel tips meet the cob
    lit = max(0.0, dot(mul(A, -1), L_DIR))
    frnd = random.Random(17)

    def fp(r, p):
        q, _ = surf(0.0, p, r)
        return q[0], q[1]

    # base disc in seam colour (shows between the kernels)
    c.new_path()
    for i in range(121):
        p = 2 * math.pi * i / 120
        (c.move_to if i == 0 else c.line_to)(*fp(r_out, p))
    c.close_path()
    c.set_source_rgba(*rgb((238, 178, 58)))
    c.fill()

    # kernels as radial teeth, one per kernel row
    teeth = ROWS
    tstep = 2 * math.pi / teeth
    for k in range(teeth):
        pc = k * tstep + frnd.uniform(-0.03, 0.03)
        half = tstep * 0.5 * frnd.uniform(0.86, 0.94)
        ro = r_out * frnd.uniform(0.96, 1.02)
        ri = r_cob * frnd.uniform(1.0, 1.06)
        mid = ri + (ro - ri) * 0.55

        def tooth(scale_w, r_in, r_o):
            c.new_path()
            c.move_to(*fp(r_in, pc))                                   # pointed tip at the cob
            c.curve_to(*fp(r_in + (r_o - r_in) * 0.3, pc - half * scale_w * 0.8),
                       *fp(r_o - (r_o - r_in) * 0.25, pc - half * scale_w),
                       *fp(r_o, pc - half * scale_w * 0.7))
            c.curve_to(*fp(r_o + 0.7, pc - half * 0.3), *fp(r_o + 0.7, pc + half * 0.3),
                       *fp(r_o, pc + half * scale_w * 0.7))                 # rounded outer end
            c.curve_to(*fp(r_o - (r_o - r_in) * 0.25, pc + half * scale_w),
                       *fp(r_in + (r_o - r_in) * 0.3, pc + half * scale_w * 0.8),
                       *fp(r_in, pc))
            c.close_path()

        tooth(1.0, ri, ro)
        c.set_source_rgba(*rgb(lerp((250, 196, 48), (255, 214, 80), 0.5 * lit)))   # golden skin
        c.fill()
        tooth(0.75, ri + 0.4, mid + (ro - mid) * 0.55)
        c.set_source_rgba(*rgb((255, 234, 140)))                                  # soft endosperm
        c.fill()
        tooth(0.45, ri + 0.3, mid)
        c.set_source_rgba(*rgb((255, 248, 218)))                                  # white starch tip
        c.fill()

    # cob: chaff ring, pith, woody ring, soft centre
    for r, col in ((r_cob * 1.04, (226, 196, 128)), (r_cob * 0.9, (244, 228, 184)),
                   (r_cob * 0.82, (252, 244, 220)), (r_cob * 0.55, (238, 222, 176)),
                   (r_cob * 0.47, (250, 240, 212)), (r_cob * 0.16, (236, 218, 170))):
        c.new_path()
        for i in range(73):
            p = 2 * math.pi * i / 72
            wob = 1 + 0.025 * math.sin(p * 7 + r)
            (c.move_to if i == 0 else c.line_to)(*fp(r * wob, p))
        c.close_path()
        c.set_source_rgba(*rgb(col))
        c.fill()
    # faint radial fibres in the pith
    c.set_line_width(0.35)
    c.set_source_rgba(*rgb((226, 204, 150), 0.6))
    for k in range(12):
        p = k * 2 * math.pi / 12 + 0.2
        c.move_to(*fp(r_cob * 0.2, p))
        c.line_to(*fp(r_cob * 0.5, p))
        c.stroke()

    # wet sheen: a broken arc on the upper-left of the face, plus a couple of glints
    c.set_source_rgba(1, 1, 0.96, 0.6)
    c.set_line_width(1.0)
    c.set_line_cap(cairo.LINE_CAP_ROUND)
    for a0, a1, rr in ((150, 185, 0.85), (195, 215, 0.85), (160, 200, 0.4)):
        c.new_path()
        for i in range(9):
            p = math.radians(a0 + (a1 - a0) * i / 8)
            (c.move_to if i == 0 else c.line_to)(*fp(r_out * rr, p))
        c.stroke()


def convex_hull(points):
    pts = sorted(set(points))
    if len(pts) < 3:
        return pts

    def cr(o, a, b):
        return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])
    lower, upper = [], []
    for p in pts:
        while len(lower) >= 2 and cr(lower[-2], lower[-1], p) <= 0:
            lower.pop()
        lower.append(p)
    for p in reversed(pts):
        while len(upper) >= 2 and cr(upper[-2], upper[-1], p) <= 0:
            upper.pop()
        upper.append(p)
    return lower[:-1] + upper[:-1]


# ---------------------------------------------------------------- fuse + spark
# Fuse shape from the user's sketch (2026-11-27): out of the far cut heading along the cob's axis
# (nearly straight up), bowing out to the right, back up, then sweeping up and left into the spark.
# Heading keys: (fraction of the length, heading in degrees; 0 = right, -90 = up).
FUSE_HEADINGS = [(0.0, None), (0.3, -90.0), (0.5, -10.0), (0.62, -30.0), (0.8, -108.0), (1.0, -152.0)]
FUSE_STRAIGHTEN = 0.82   # 1 = the sketch's full bends (user 2026-11-27: slightly more like the game's fuses)
FUSE_MIRROR = True   # flip the sketch shape about the corn's axis
FUSE_HOLD = 0.0      # px held straight along the cob's axis (17 tried; user wanted the old 2D shape back)
FUSE_3D_LEN = 21.0   # px from the root (~13 hidden) drawn with ring-ellipse grooves: reads as tilting away like the cob
FUSE_LENGTH = 50.0   # same total length as before the shortening (60 steps + the old hook)


def fuse_points():
    """A string like the firecrackers' (MainHand_Pyrobolist), shaped after the user's sketch. Built by
    steering the heading through FUSE_HEADINGS with eased turns, so every bend is smooth."""
    p1 = add(P0, mul(A, LEN))
    x, y = p1[0], p1[1]
    ax = math.degrees(math.atan2(A[1], A[0]))
    # 2026-11-27: mirrored across the cob's axis (heading h -> 2*axis - h).
    keys = [(f, ax if h is None else (2 * ax - h if FUSE_MIRROR else h)) for f, h in FUSE_HEADINGS]
    # a touch straighter, like the game's short bomb fuses: bends pulled toward the cob's axis
    keys = [(f, ax + FUSE_STRAIGHTEN * (h - ax)) for f, h in keys]
    # the part leaving the far cut runs straight along the cob's 3D axis (user 2026-11-27): hold the axis
    # heading for the first FUSE_HOLD px, then the sketch's bends follow, remapped over the rest
    hold = FUSE_HOLD / FUSE_LENGTH
    if hold > 0:
        keys = [(0.0, ax), (hold, ax)] + [(hold + f * (1 - hold), h) for f, h in keys[1:]]
    pts = [(x, y)]
    n = 80
    ds = FUSE_LENGTH / n
    fore = math.hypot(A[0], A[1])       # along the 3D axis the cord is foreshortened on screen
    for i in range(1, n + 1):
        u = i / n
        for (f0, h0), (f1, h1) in zip(keys, keys[1:]):
            if u <= f1:
                k = (u - f0) / (f1 - f0)
                k = k * k * (3 - 2 * k)
                th = math.radians(h0 + (h1 - h0) * k)
                break
        step = ds * (fore if u <= hold else 1.0)
        x += step * math.cos(th)
        y += step * math.sin(th)
        pts.append((x, y))
    if FUSE_ROOT_ALIGN:
        pts = align_root(pts, math.radians(ax), ds, fore)
    return pts


FUSE_ROOT_ALIGN = 17.0   # px from the root kept as-is above this; below, the cord is rebuilt to leave the cut along
FUSE_ROOT_BLEND = 4.5    # the cob's axis, turning into the old curve over FUSE_ROOT_BLEND px (emerges at ~13)


def align_root(pts, ax, ds, fore):
    """Keep the 2D curve above FUSE_ROOT_ALIGN, and rebuild the root backwards from there: the heading
    eases from the curve's own to the cob's axis, then runs straight down the axis (hidden by the rim)."""
    acc, j = 0.0, len(pts) - 1
    for i in range(1, len(pts)):
        acc += math.hypot(pts[i][0] - pts[i - 1][0], pts[i][1] - pts[i - 1][1])
        if acc >= FUSE_ROOT_ALIGN:
            j = i
            break
    hj = math.atan2(pts[j + 1][1] - pts[j - 1][1], pts[j + 1][0] - pts[j - 1][0])
    d = (ax - hj + math.pi) % (2 * math.pi) - math.pi
    back = []
    x, y = pts[j]
    nb = int(round(FUSE_ROOT_BLEND / ds))
    for k in range(1, j + 1):
        kk = min(1.0, k / nb)
        kk = kk * kk * (3 - 2 * kk)
        th = hj + d * kk
        step = ds * (1 - kk + kk * fore)
        x -= step * math.cos(th)
        y -= step * math.sin(th)
        back.append((x, y))
    return back[::-1] + pts[j:]


FUSE_W = 3.4   # was 2.8; slightly thicker like the game's rope fuses
FUSE_TWIST = 3.8   # rope twist pitch (px along the fuse)


def draw_fuse():
    s, c = new_layer()
    pts = fuse_points()
    c.set_line_cap(cairo.LINE_CAP_ROUND)
    c.set_line_join(cairo.LINE_JOIN_ROUND)

    def path(offset=0.0):
        c.new_path()
        for i, (x, y) in enumerate(pts):
            j0, j1 = max(0, i - 1), min(len(pts) - 1, i + 1)
            dx, dy = pts[j1][0] - pts[j0][0], pts[j1][1] - pts[j0][1]
            l = math.hypot(dx, dy) or 1
            nx, ny = -dy / l, dx / l
            (c.move_to if i == 0 else c.line_to)(x + nx * offset, y + ny * offset)

    # rope body, a darker edge on the shadow side, a pale streak on the lit side
    path()
    c.set_source_rgba(*rgb(FUSE))
    c.set_line_width(FUSE_W)
    c.stroke()
    path(-0.75)  # shadow edge
    c.set_source_rgba(*rgb(lerp(FUSE, FUSE_GROOVE, 0.6), 0.9))
    c.set_line_width(0.9)
    c.stroke()
    path(0.6)
    c.set_source_rgba(*rgb(FUSE_LIGHT, 0.75))
    c.set_line_width(0.6)
    c.stroke()
    body = to_pil(s)

    # twist: slanted dark grooves every FUSE_TWIST px along the rope, kept inside the rope's silhouette
    gs, g = new_layer()
    g.set_line_cap(cairo.LINE_CAP_BUTT)
    acc, nxt = 0.0, FUSE_TWIST * 0.6
    for i in range(1, len(pts) - 2):
        acc += math.hypot(pts[i][0] - pts[i - 1][0], pts[i][1] - pts[i - 1][1])
        if acc < nxt:
            continue
        nxt += FUSE_TWIST
        x, y = pts[i]
        dx, dy = pts[i + 1][0] - pts[i - 1][0], pts[i + 1][1] - pts[i - 1][1]
        l = math.hypot(dx, dy) or 1
        tx_, ty_ = dx / l, dy / l
        nx, ny = -ty_, tx_
        h = FUSE_W * 0.7
        # on the straight base the cord lies along the cob's axis, so its twist grooves are arcs of the
        # same ellipse as the cob's rings (minor/major = |A.z|, bowing toward the far end); fade to slants
        w3 = max(0.0, min(1.0, 1.0 - (acc - FUSE_3D_LEN) / 6.0))
        def gp(sv, lift=0.0):
            along = 0.9 * sv * (1 - w3) + w3 * (abs(A[2]) * h * math.sqrt(max(0.0, 1 - sv * sv)) + 0.45 * sv) + lift
            return x + nx * h * sv + tx_ * along, y + ny * h * sv + ty_ * along
        for j in range(13):
            (g.move_to if j == 0 else g.line_to)(*gp(-1 + 2 * j / 12))
        g.set_source_rgba(*rgb(FUSE_GROOVE, 1.0))
        g.set_line_width(1.0)
        g.stroke()
        # broad lit strand between grooves (story fuses, Headgear_DudBomb: wide flat bands, no thin ticks),
        # brightest on the lit side and fading across
        for j in range(13):
            (g.move_to if j == 0 else g.line_to)(*gp(-1 + 2 * j / 12, FUSE_TWIST * 0.5))
        lg = cairo.LinearGradient(x + nx * h, y + ny * h, x - nx * h, y - ny * h)
        lg.add_color_stop_rgba(0, *rgb(FUSE_LIGHT, 0.75))
        lg.add_color_stop_rgba(1, *rgb(FUSE_LIGHT, 0.15))
        g.set_source(lg)
        g.set_line_width(1.4)
        g.stroke()
    grooves = to_pil(gs)
    grooves.putalpha(ImageChops.multiply(grooves.getchannel("A"), body.getchannel("A")))
    body.alpha_composite(grooves)

    # lit end: frayed, charred tip with a glowing ember
    ts, t = new_layer()
    tx, ty = pts[-1]
    rnd = random.Random(3)
    t.set_line_cap(cairo.LINE_CAP_ROUND)
    for k in range(5):
        ang = math.atan2(pts[-1][1] - pts[-4][1], pts[-1][0] - pts[-4][0]) + (k - 2) * 0.55
        ln = FUSE_W * rnd.uniform(0.6, 0.9)
        t.move_to(tx, ty)
        t.line_to(tx + ln * math.cos(ang), ty + ln * math.sin(ang))
        t.set_source_rgba(*rgb(lerp(FUSE, FUSE_LIGHT, 0.45)))
        t.set_line_width(0.85)
        t.stroke()
    t.set_source_rgba(*rgb((30, 24, 22)))
    t.arc(tx, ty, FUSE_W * 0.55, 0, 2 * math.pi)
    t.fill()
    t.set_source_rgba(*rgb(EMBER))
    t.arc(tx, ty, FUSE_W * 0.32, 0, 2 * math.pi)
    t.fill()
    body.alpha_composite(to_pil(ts))
    return outlined(body, FUSE_LINE, 0.7)


def star_path(c, cx, cy, r_out, r_in, n, rnd, rot=0.0, jitter=0.25):
    c.new_path()
    for i in range(2 * n):
        a = rot + math.pi * i / n
        r = (r_out if i % 2 == 0 else r_in) * (1 + rnd.uniform(-jitter, jitter))
        (c.move_to if i == 0 else c.line_to)(cx + r * math.cos(a), cy + r * math.sin(a))
    c.close_path()


FX_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..",
                      "Assets", "content", "4_Characters", "2_Pigs", "18_PigBomb", "BodyParts")
SPARK_SCALE = 0.42   # game FX textures scaled down to sit on the fuse tip


def draw_spark():
    """The game's own lit-fuse spark: PigBomb FX_Outer (red star) with FX_Inner (yellow star)
    on top, both at the same scale, centred on the fuse tip."""
    big = Image.new("RGBA", (W * SS, H * SS), (0, 0, 0, 0))
    tx, ty = fuse_points()[-1]
    for name in ("FX_Outer.png", "FX_Inner.png"):
        fx = Image.open(os.path.join(FX_DIR, name)).convert("RGBA")
        w = max(1, int(round(fx.width * SPARK_SCALE * SS)))
        # the game's spark at rest (PigBomb Idle frame 0): the outer star is squashed to 1 x 0.7 and the
        # inner star, its child, inherits that squash
        h = max(1, int(round(fx.height * SPARK_SCALE * SS * 0.7)))
        fx = fx.resize((w, h), Image.LANCZOS)
        big.alpha_composite(fx, (int(round(tx * SS - w / 2)), int(round((ty - 1.0) * SS - h / 2))))
    return big


CONFIG = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Resources", "FuseSparkConfig.json")
TEXTURE_NAME = "MainHand_GrilledCornDynamite_NoSpark"


def write_spark_config(box):
    """Where the in-game spark goes (FuseSpark.cs): the fuse tip in the NoSpark texture's pixels
    (x right, y down), the texture size, and the spark's scale. Other entries are kept."""
    import json
    tx, ty = fuse_points()[-1]
    entry = {
        "texture": TEXTURE_NAME,
        "items": [],
        "slot": "MainHand",
        "tip": [round(tx - box[0], 2), round(ty - 1.0 - box[1], 2)],
        "size": [box[2] - box[0], box[3] - box[1]],
        "scale": SPARK_SCALE,
    }
    table = {"outer": "FuseSpark/FX_Outer", "inner": "FuseSpark/FX_Inner", "entries": []}
    if os.path.exists(CONFIG):
        with open(CONFIG) as f:
            table = json.load(f)
    table["entries"] = [e for e in table.get("entries", []) if e.get("texture") != TEXTURE_NAME] + [entry]
    with open(CONFIG, "w") as f:
        json.dump(table, f, indent=1)
        f.write("\n")


def main():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    no_spark = "--no-spark" in sys.argv
    default = "MainHand_GrilledCornDynamite_NoSpark.png" if no_spark else "MainHand_GrilledCornDynamite.png"
    out = args[0] if args else os.path.join(os.path.dirname(os.path.abspath(__file__)), "out", default)
    os.makedirs(os.path.dirname(out), exist_ok=True)
    big = Image.new("RGBA", (W * SS, H * SS), (0, 0, 0, 0))
    spark = draw_spark()
    # crop box always comes from the version WITH the spark, so both versions share size/pivot
    full = Image.new("RGBA", (W * SS, H * SS), (0, 0, 0, 0))
    fuse, chunk = draw_fuse(), draw_chunk()
    for layer in (fuse, chunk, spark):
        full.alpha_composite(layer)
    x0, y0, x1, y1 = full.resize((W, H), Image.LANCZOS).getbbox()
    box = (max(0, x0 - 2), max(0, y0 - 2), min(W, x1 + 2), min(H, y1 + 2))
    layers = (fuse, chunk) if no_spark else (fuse, chunk, spark)
    for layer in layers:
        big.alpha_composite(layer)
    small = big.resize((W, H), Image.LANCZOS)
    small = small.crop(box)
    write_spark_config(box)
    small.save(out)
    print(out, small.size, "bbox", small.getbbox())


if __name__ == "__main__":
    main()
