"""Bandit rogue headgear: the user's hood + mask (src/hood.png, src/mask.png, from ~/Pictures/aperetold/banditrogue.xcf)
with white hair drawn in the game's style, fitted to the user's sketch (src/hair_sketch.png).
Hair reference: src/hair_reference.png (blunt bangs, straight side locks with soft ends, few grooves).

Two variants:
  calm  -> out/Headgear_Bandit.png       (blunt-cut bangs + side locks, as sketched)
  windy -> out/Headgear_BanditWindy.png  (head-on wind from the face side (left): hair streams back to the right)

Layer order: mask (incl. dark hood inside) < hair < hood. Hair is rendered with cairo at SS x and box-downsampled.
Coordinates are in the 148x99 source canvas; each variant pads the canvas (PAD) and out/pads.json records it
so pack.py can keep the hood on the same bone point.
Run: python3 hair.py   (writes out/*.png, out/preview.png)
"""
import json
import math
import os

import cairo
from PIL import Image, ImageChops

HERE = os.path.dirname(os.path.abspath(__file__))
SS = 8
OUT_W = 2.4          # visible outer outline, px (game: ~2-3 px dark line with a soft edge)
GROOVE_W = 1.0      # inner separation lines between locks

# palette: neutral cool white, like the sketch (#E8E8E8 / #8B8B8B) and the mage beard greys
OUTLINE = (84, 80, 88)
BASE = (232, 232, 236)
SHADE = (192, 192, 202)
GROOVE = (128, 127, 140)
HILITE = (255, 255, 255)
HOOD_SHADOW = (168, 168, 180)
LIGHT = (-1.0, -0.8)   # light from the top left: the base colour is the lock shifted this way, the rest is shade

PAD = {'calm': (7, 0, 4, 28), 'windy': (4, 0, 40, 36)}   # left, top, right, bottom


def rgb(c, a=1.0):
    return (c[0] / 255.0, c[1] / 255.0, c[2] / 255.0, a)


def catmull(pts, n=80):
    """Smooth curve through pts (Catmull-Rom), n samples."""
    p = [pts[0]] + list(pts) + [pts[-1]]
    out = []
    segs = len(pts) - 1
    for i in range(n + 1):
        u = i / n * segs
        k = min(int(u), segs - 1)
        t = u - k
        p0, p1, p2, p3 = p[k], p[k + 1], p[k + 2], p[k + 3]
        t2, t3 = t * t, t * t * t
        out.append(tuple(0.5 * ((2 * p1[j]) + (-p0[j] + p2[j]) * t + (2 * p0[j] - 5 * p1[j] + 4 * p2[j] - p3[j]) * t2
                                + (-p0[j] + 3 * p1[j] - 3 * p2[j] + p3[j]) * t3) for j in (0, 1)))
    return out


def normal(c, i):
    a = c[max(i - 1, 0)]
    b = c[min(i + 1, len(c) - 1)]
    dx, dy = b[0] - a[0], b[1] - a[1]
    d = math.hypot(dx, dy) or 1
    return -dy / d, dx / d


class Strand:
    """A lock of hair along a smooth centerline.
    width: number or f(t); tip: 'square' (cut flat across), 'round', 'point' or 'soft';
    hi: (t0, t1) of the white streak or None; hi_side: which side of the centre it sits (-1 / +1);
    groove: (t0, t1) where the side lines between locks are drawn; wave: (amp, cycles, phase) flutter."""

    def __init__(self, pts, width, tip='soft', hi=(0.5, 0.85), hi_side=-1, groove=(0.0, 1.0), wave=None,
                 tip_len=0.2, root_w=1.0, sides=(True, True), taper=1.0, curl=0.3):
        c = catmull(pts)
        if wave:
            amp, cyc, ph = wave
            c = [(x + normal(c, i)[0] * amp * (i / len(c)) * math.sin(cyc * 2 * math.pi * i / len(c) + ph),
                  y + normal(c, i)[1] * amp * (i / len(c)) * math.sin(cyc * 2 * math.pi * i / len(c) + ph))
                 for i, (x, y) in enumerate(c)]
        self.c = c
        self.length = sum(math.hypot(c[i + 1][0] - c[i][0], c[i + 1][1] - c[i][1]) for i in range(len(c) - 1))
        self.width, self.tip, self.hi, self.hi_side = width, tip, hi, hi_side
        self.groove, self.tip_len, self.root_w, self.sides_on = groove, tip_len, root_w, sides
        self.taper, self.curl = taper, curl
        self.back = False

    def moved(self, dx, dy):
        s = Strand.__new__(Strand)
        s.__dict__.update(self.__dict__)
        s.c = [(x + dx, y + dy) for x, y in self.c]
        return s

    def w(self, t):
        w = self.width(t) if callable(self.width) else self.width
        w *= self.root_w + (1 - self.root_w) * min(1.0, t / 0.3)
        if self.tip == 'square':
            # cut straight across: full width to the end (only the overall taper)
            w *= 1 - (1 - self.taper) * t
        elif self.tip == 'round':
            # tube with a rounded end: a half-disc of the end width
            wb = (self.width(1.0) if callable(self.width) else self.width) * self.taper
            r = wb / 2 / self.length
            w *= 1 - (1 - self.taper) * t
            u = max(0.0, (t - (1 - r)) / r)
            w *= math.sqrt(max(0.0, 1 - u * u))
        elif self.tip == 'point':
            u = max(0.0, (t - (1 - self.tip_len * 2.2)) / (self.tip_len * 2.2))
            w *= (1 - u) ** 0.9
        else:
            u = max(0.0, (t - (1 - self.tip_len)) / self.tip_len)
            w *= 0.18 + 0.82 * math.sqrt(max(0.0, 1 - u * u))
        return w

    def outline_pts(self):
        L, R = [], []
        n = len(self.c)
        for i, (x, y) in enumerate(self.c):
            nx, ny = normal(self.c, i)
            h = self.w(i / (n - 1)) / 2
            L.append((x + nx * h, y + ny * h))
            R.append((x - nx * h, y - ny * h))
        return L, R

    def path(self, cr, dx=0.0, dy=0.0):
        L, R = self.outline_pts()
        pts = L + R[::-1]
        cr.move_to((pts[0][0] + dx) * SS, (pts[0][1] + dy) * SS)
        for x, y in pts[1:]:
            cr.line_to((x + dx) * SS, (y + dy) * SS)
        cr.close_path()

    def ribbon(self, cr, t0, t1, off, wmax):
        """Fill a thin lens-shaped ribbon along the centerline (streaks and grooves)."""
        n = len(self.c)
        i0, i1 = int(t0 * (n - 1)), int(t1 * (n - 1))
        if i1 - i0 < 3:
            return
        A, B = [], []
        for i in range(i0, i1 + 1):
            u = (i - i0) / (i1 - i0)
            x, y = self.c[i]
            nx, ny = normal(self.c, i)
            h = self.w(i / (n - 1)) / 2
            cx, cy = x + nx * h * off, y + ny * h * off
            ww = wmax * math.sin(math.pi * u) ** 0.6 / 2
            A.append((cx + nx * ww, cy + ny * ww))
            B.append((cx - nx * ww, cy - ny * ww))
        pts = A + B[::-1]
        cr.move_to(pts[0][0] * SS, pts[0][1] * SS)
        for x, y in pts[1:]:
            cr.line_to(x * SS, y * SS)
        cr.close_path()
        cr.fill()

    def side_lines(self, cr):
        L, R = self.outline_pts()
        n = len(L)
        g0, g1 = int(self.groove[0] * (n - 1)), int(self.groove[1] * (n - 1))
        for side, on in zip((L, R), self.sides_on):
            if not on or g1 - g0 < 2:
                continue
            # tapered: thin at the start, full width toward the tip
            for i in range(g0, g1):
                u = (i - g0) / max(1, g1 - g0)
                cr.set_line_width(GROOVE_W * SS * (0.35 + 0.65 * min(1.0, u * 2.5)))
                cr.move_to(side[i][0] * SS, side[i][1] * SS)
                cr.line_to(side[i + 1][0] * SS, side[i + 1][1] * SS)
                cr.stroke()


def render(strands, size):
    w, h = size
    surf = cairo.ImageSurface(cairo.FORMAT_ARGB32, w * SS, h * SS)
    cr = cairo.Context(surf)
    cr.set_line_join(cairo.LINE_JOIN_MITER)       # square tips keep sharp corners in the outline
    cr.set_miter_limit(2.0)
    cr.set_line_cap(cairo.LINE_CAP_ROUND)
    # 1. outer outline: every lock stroked at 2x the outline width underneath everything
    cr.set_source_rgba(*rgb(OUTLINE))
    cr.set_line_width(2 * OUT_W * SS)
    for s in strands:
        s.path(cr)
        cr.stroke_preserve()
        cr.fill()
    # 2. locks back to front: shade, lit part, white streak, groove lines
    for s in strands:
        cr.save()
        s.path(cr)
        cr.clip()
        cr.set_source_rgba(*rgb(SHADE))
        cr.paint()
        k = max(1.0, s.w(0.5) / 6.0)
        cr.save()
        s.path(cr, LIGHT[0] * k, LIGHT[1] * k)
        cr.clip()
        if s.curl:
            (ax, ay), (bx, by) = s.c[-6], s.c[-1]
            d = math.hypot(bx - ax, by - ay) or 1
            e = s.curl * s.w(0.5)
            s.path(cr, -(bx - ax) / d * e, -(by - ay) / d * e)
            cr.clip()
        cr.set_source_rgba(*rgb(BASE))
        cr.paint()
        cr.restore()
        if s.hi:
            cr.set_source_rgba(*rgb(HILITE))
            s.ribbon(cr, s.hi[0], s.hi[1], 0.4 * s.hi_side, max(1.2, s.w(0.5) * 0.2))
        cr.restore()
        cr.set_source_rgba(*rgb(GROOVE))
        s.side_lines(cr)
    return surf


def to_image(surf, size):
    w, h = size
    surf.flush()
    big = Image.frombuffer('RGBA', (w * SS, h * SS), bytes(surf.get_data()), 'raw', 'BGRa', 0, 1)
    return big.convert('RGBa').resize((w, h), Image.BOX).convert('RGBA')


def shift(a, dx, dy):
    out = Image.new('L', a.size, 0)
    out.paste(a, (dx, dy))
    return out


# The back layer (Headgear_Back bone, drawn behind the body) sits on the same bone as the front: a front-sprite pixel
# (x, y) of the unpadded 148x99 hood is back-sprite pixel (x + BACK_DX, y + BACK_DY) of the unpadded 148x93 back.
# (Idle: Headgear_Rogue rect x -52.54..95.46 / y 89.1..-9.9, Headgear_Rogue_Back x -51.8..96.2 / y 60.45..-32.55.)
BACK_DX, BACK_DY = -0.74, -28.65
ROGUE_PIVOT, ROGUE_SIZE = (-0.145, -0.4), (148, 99)
BACK_PIVOT, BACK_SIZE = (-0.15, -0.15), (148, 93)
BODYPARTS = os.path.join(HERE, '..', '..', 'Assets/content/4_Characters/2_Pigs/1_MinionPig/BodyParts')


def hood_bottoms():
    """{column: lowest opaque row} of the user's hood (src/hood.png), in unpadded front pixels."""
    a = Image.open(os.path.join(HERE, 'src/hood.png')).split()[3].load()
    w, h = Image.open(os.path.join(HERE, 'src/hood.png')).size
    out = {}
    for x in range(w):
        ys = [y for y in range(h) if a[x, y] > 128]
        if ys:
            out[x] = max(ys)
    return out


def behind(s):
    """Mark a lock as going on the back layer: behind the pig's head, visible only past its silhouette."""
    s.back = True
    return s


def pivot_for(pivot, size, pad, img_size):
    """Keep the bone point of a (pivot, size) sprite after padding it by pad = (l, t, r, b)."""
    l, t, _, _ = pad
    px = size[0] / 2 + pivot[0] * size[0] + l
    py = size[1] / 2 - pivot[1] * size[1] + t
    w, h = img_size
    return [round((px - w / 2) / w, 5), round((h / 2 - py) / h, 5)]


def black_back():
    """Headgear_Rogue_Back recoloured to black: the inside of the hood behind the head."""
    im = Image.open(os.path.join(BODYPARTS, 'Headgear_Rogue_Back.png')).convert('RGBA')
    px = im.load()
    for y in range(im.height):
        for x in range(im.width):
            r, g, b, a = px[x, y]
            v = int((r + g + b) / 3 * 0.85)
            px[x, y] = (v, v, v, a)
    return im


def compose_back(strands):
    """Back layer: the black hood inside with the back locks on top, padded to fit them."""
    base = black_back()
    moved = [s.moved(BACK_DX, BACK_DY) for s in strands]
    m = OUT_W + 3
    xs = [x for s in moved for side in s.outline_pts() for x, _ in side]
    ys = [y for s in moved for side in s.outline_pts() for _, y in side]
    pad = (max(0, math.ceil(m - min(xs))) if xs else 0, max(0, math.ceil(m - min(ys))) if ys else 0,
           max(0, math.ceil(max(xs) + m - BACK_SIZE[0])) if xs else 0,
           max(0, math.ceil(max(ys) + m - BACK_SIZE[1])) if ys else 0)
    l, t, r, b = pad
    W, H = BACK_SIZE[0] + l + r, BACK_SIZE[1] + t + b
    out = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    out.paste(base, (l, t))
    if moved:
        hair = to_image(render([s.moved(l, t) for s in moved], (W, H)), (W, H))
        # like the front locks, back locks only come out from UNDER the hood: drop hair above the hood's lower edge
        # that the (front) hood doesn't cover
        hood = Image.open(os.path.join(HERE, 'src/hood.png')).split()[3].load()
        bottoms = hood_bottoms()
        cols = sorted(bottoms)
        hp = hair.load()
        for x in range(W):
            fx = int(round(x - l - BACK_DX))
            inside = cols[0] <= fx <= cols[-1]
            bottom = bottoms[min(max(fx, cols[0]), cols[-1])]
            for y in range(H):
                fy = int(round(y - t - BACK_DY))
                if fy >= bottom - 2:
                    break
                if hp[x, y][3] and (fy < 0 or not inside or hood[fx, fy] < 200):
                    hp[x, y] = (0, 0, 0, 0)
        out.alpha_composite(hair)
    return out, pad


def compose(variant, strands):
    back_strands = [s for s in strands if s.back]
    strands = [s for s in strands if not s.back]
    l, t, r, b = PAD[variant]
    W, H = 148 + l + r, 99 + t + b
    hood = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    hood.paste(Image.open(os.path.join(HERE, 'src/hood.png')).convert('RGBA'), (l, t))
    mask = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    mask.paste(Image.open(os.path.join(HERE, 'src/mask.png')).convert('RGBA'), (l, t))
    hair = to_image(render([s.moved(l, t) for s in strands], (W, H)), (W, H))
    ha = hood.split()[3]
    hap, hp = ha.load(), hair.load()
    # hair only comes out from UNDER the hood, so it never changes the hood's silhouette: drop any hair above the hood's
    # lower edge that the hood doesn't cover. Left of the tip and right of the back edge, the nearest hood column's
    # lower edge applies.
    bottoms = hood_bottoms()
    cols = sorted(bottoms)
    for x in range(W):
        fx = min(max(x - l, cols[0]), cols[-1])
        bottom = bottoms[fx] + t
        for y in range(0, bottom - 2):
            if hp[x, y][3] and (hap[x, y] < 200):
                hp[x, y] = (0, 0, 0, 0)
    # the hood casts a soft shadow band onto the hair just under its brim
    band = Image.new('L', (W, H), 0)
    for dy, k in ((1, 1.0), (2, 0.85), (3, 0.55), (4, 0.25)):
        band = ImageChops.lighter(band, shift(ha, 0, dy).point(lambda v, k=k: int(v * k)))
    bp = band.load()
    for y in range(H):
        for x in range(W):
            r_, g_, b_, a_ = hp[x, y]
            k = bp[x, y] / 255.0 * 0.85
            if a_ and k and (r_ + g_ + b_) > 360:      # light hair tones only, not the outline
                hp[x, y] = (int(r_ + (HOOD_SHADOW[0] - r_) * k), int(g_ + (HOOD_SHADOW[1] - g_) * k),
                            int(b_ + (HOOD_SHADOW[2] - b_) * k), a_)
    out = mask.copy()
    out.alpha_composite(hair)
    out.alpha_composite(hood)
    back, back_pad = compose_back(back_strands)
    return out, back, back_pad


# ---------------------------------------------------------------- calm: as sketched
# Reference (src/hair_reference*.png): chunky tube-like locks, rounded ends that curl under (shaded cap),
# dark gaps between them; bangs cut in one blunt line, side locks hanging like thick ropes.
def calm():
    S = []
    R = dict(tip='square', groove=(0.35, 1.0), curl=0.45)
    # side hair: a white blunt bob (refs src/hair_reference.png, src/bangs_ref_*.png), no longer tied to the sketch.
    # The pig faces left in 3/4, so the right side is the NEAR side: a full bell of wide locks that puffs out from under
    # the hood and hangs to about the chin, cut square on one level line. The far (left) side is narrow: one lock in
    # front over the cheek, the outer ones behind the head (back layer). Locks flare toward the cut; deep grooves.
    def lock(pts, w, hi):
        flare = lambda t, w=w: w * (0.72 + 0.28 * min(1.0, t / 0.8))
        return Strand(pts, flare, hi=hi, tip='square', groove=(0.12, 1.0), curl=0.4)
    # near (right) side, outermost/back first
    # (kept inside the hood's width: hair only comes out below the hood's rim, so the hood's silhouette is unchanged)
    S.append(lock([(137, 66), (139.5, 82), (140.5, 100), (140, 117)], 10.0, None))
    S.append(lock([(131, 64), (134, 80), (135, 99), (134.5, 118)], 11.0, (0.3, 0.6)))
    S.append(lock([(124.5, 63), (127.5, 79), (128.5, 99), (128, 119)], 11.5, (0.3, 0.6)))
    S.append(lock([(118.5, 62), (121, 78), (122, 98.5), (121.5, 119)], 11.5, (0.35, 0.65)))
    S.append(lock([(113.5, 61), (115.5, 77), (116, 97), (115.5, 117.5)], 10.5, (0.3, 0.6)))
    # far (left) side: outer locks behind the head, inner one in front over the cheek
    S.append(behind(lock([(9, 64), (5, 79), (3, 98), (3, 116.5)], 10.5, None)))
    S.append(behind(lock([(12, 62), (7.5, 78), (6.5, 98), (7.5, 117.5)], 10.5, (0.3, 0.6))))
    S.append(lock([(17, 61), (13, 77), (12.5, 97), (14, 116.5)], 10.5, (0.3, 0.6)))
    # fringe (refs src/bangs_ref_*.png): fewer, wider locks that spring from the crown, bulge out over the forehead,
    # drop straight and flare a little, split by deep grooves; cut square in an almost straight line just above
    # the eye holes (eye holes start at y~65 left / ~62 right). Back (right) to front (left).
    crown = (64, 24)
    bangs = [  # bottom x, bottom y, width
        (95.5, 59.0, 12.5), (84, 60.5, 13.5), (72.5, 61.5, 14), (61, 62, 14), (49.5, 61.5, 14), (38.5, 61, 13.5),
        (29, 60, 11.5),
    ]
    for i, (bx, by, w) in enumerate(bangs):
        side = (bx - crown[0]) / 34.0                       # -1 (front/left) .. +1 (back/right)
        top = (crown[0] + (bx - crown[0]) * 0.72, by - 32)
        bulge = (bx + side * abs(side) * 3.4, by - 17)      # rounded over the forehead (most on the outer locks)
        drop = (bx + side * 0.6, by - 7)                     # then straight down
        flare = lambda t, w=w: w * (0.72 + 0.28 * min(1.0, t / 0.7))
        S.append(Strand([top, bulge, drop, (bx, by)], flare, hi=(0.3, 0.62) if i % 2 == 0 else (0.45, 0.7),
                        hi_side=-1, tip='square', groove=(0.12, 1.0), curl=0.4))
    return S


# ---------------------------------------------------------------- windy: head-on wind from the left
def windy():
    S = []
    R = dict(tip='square', groove=(0.3, 1.0), curl=0.4)
    # back locks: the calm side locks' length, hanging from under the hood but bent back by the wind. Each lock leaves
    # the hood nearly straight down and curves back to `end` degrees from vertical toward its tip (not a full 90:
    # gravity still wins near the root). Higher locks catch more wind. Drawn outermost/back first.
    def bent(root, length, a0, a1, w, hi, wave):
        pts = [root]
        x, y = root
        n = 6
        for i in range(1, n + 1):
            t = i / n
            ang = math.radians(a0 + (a1 - a0) * t ** 1.4)
            x += math.sin(ang) * length / n
            y += math.cos(ang) * length / n
            pts.append((x, y))
        flare = lambda t, w=w: w * (0.8 + 0.2 * min(1.0, t / 0.6))
        return Strand(pts, flare, hi=hi, tip='square', wave=wave, groove=(0.12, 1.0), taper=0.85, curl=0.35)
    back = [  # the calm bob's near-side locks (root, length to the chin, start/end angle from vertical, width, highlight),
        # outermost/back first; higher-rooted, outer locks catch more wind
        ((137, 66), 52, 26, 62, 10.0, None),
        ((131, 64), 55, 22, 58, 11.0, (0.3, 0.6)),
        ((124.5, 63), 57, 18, 54, 11.5, (0.3, 0.6)),
        ((118.5, 62), 58, 14, 50, 11.5, (0.35, 0.65)),
        ((113.5, 61), 57, 10, 46, 10.5, (0.3, 0.6)),
    ]
    for i, (root, length, a0, a1, w, hi) in enumerate(back):
        S.append(bent(root, length, a0, a1, w, hi, (1.2, 1.0, 0.7 + i * 0.9)))
    # far (left) side, as in the calm bob: outer locks behind the head, blown back round it; the inner one in front,
    # hanging with only a slight lean so it stays clear of the eye hole
    S.append(behind(bent((9, 64), 54, 4, 24, 10.5, None, (0.8, 1.0, 0.3))))
    S.append(behind(bent((12, 62), 55, 2, 20, 10.5, (0.3, 0.6), (0.8, 1.0, 0.9))))
    S.append(bent((15, 61), 55, -4, 10, 10.5, (0.3, 0.6), (0.8, 1.0, 1.4)))
    # fringe: the calm fringe's locks, leaned back by the wind (roots forward/up, ends back), square ends kept on a
    # near-level line just above the eye holes
    lean = 13.0
    bangs = [(97, 58.5, 12.5), (85.5, 60.5, 13.5), (74, 61.5, 14), (62.5, 62, 14), (51, 61.5, 14), (40, 61, 13.0),
             (30.5, 60.5, 11.0)]
    for i, (bx, by, w) in enumerate(bangs):
        top = (bx - lean * 1.6, by - 32)
        mid = (bx - lean * 0.75, by - 16)
        drop = (bx - lean * 0.25, by - 6)
        flare = lambda t, w=w: w * (0.72 + 0.28 * min(1.0, t / 0.7))
        S.append(Strand([top, mid, drop, (bx, by)], flare, hi=(0.3, 0.62) if i % 2 == 0 else (0.45, 0.7), hi_side=-1,
                        tip='square', groove=(0.12, 1.0), curl=0.4))
    return S


def main():
    pads, pivots = {}, {}
    imgs = []
    for name, fn, fname in (('calm', calm, 'Headgear_Bandit'), ('windy', windy, 'Headgear_BanditWindy')):
        img, back, back_pad = compose(name, fn())
        img.save(os.path.join(HERE, 'out', fname + '.png'))
        back.save(os.path.join(HERE, 'out', fname + '_Back.png'))
        pads[fname], pads[fname + '_Back'] = PAD[name], back_pad
        pivots[fname] = pivot_for(ROGUE_PIVOT, ROGUE_SIZE, PAD[name], img.size)
        pivots[fname + '_Back'] = pivot_for(BACK_PIVOT, BACK_SIZE, back_pad, back.size)
        imgs.append(img)
        print(fname, img.size, 'back', back.size)
    json.dump(pads, open(os.path.join(HERE, 'out', 'pads.json'), 'w'), indent=1)
    json.dump(pivots, open(os.path.join(HERE, 'out', 'pivots.json'), 'w'), indent=1)
    W = sum(i.width for i in imgs) + 20
    H = max(i.height for i in imgs)
    sheet = Image.new('RGBA', (W, H), (150, 190, 140, 255))
    x = 0
    for i in imgs:
        sheet.alpha_composite(i, (x, 0))
        x += i.width + 20
    sheet.resize((W * 4, H * 4), Image.LANCZOS).save(os.path.join(HERE, 'out', 'preview.png'))
    try:  # the whole pig wearing each version (Combatant Forge rig code)
        import rigpreview
        for fname in ('Headgear_Bandit', 'Headgear_BanditWindy'):
            rigpreview.render(fname, os.path.join(HERE, 'out', fname + '_rig.png'))
    except Exception as e:  # noqa: BLE001
        print('rig preview skipped:', e)


if __name__ == '__main__':
    main()
