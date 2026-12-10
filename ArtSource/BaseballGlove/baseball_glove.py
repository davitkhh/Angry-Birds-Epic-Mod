#!/usr/bin/env python3
"""MainHand_BaseballGlove (+ _Clenched) for Bomb (bird_black), in the game's cel style.

The glove is a small 3D model raymarched by glove_sdf.c (compiled on the fly with gcc), so the view
angles are exact:
  - the palm faces the way Bomb looks, turned 25 deg downward,
  - turned 22 deg toward the camera (the tilt of the cuff ring on MainHand_Black_Set_04, Bomb's hook),
  - posed for the NON-hurt Idle: the PNG is counter-rotated by the MainHand bone's Idle rotation
    (+40 deg), so on the rig the glove shows exactly that pose. (Idle_Hurt holds the bone at -40.)
No logo. Cream leather, teal laces (from the user's reference photo).

_Clenched is the same glove closed as far as a real glove goes (taco fold: fingers curl over, the
thumb comes forward to meet them). Both sprites are cropped to one union box, so the grip pivot
(the wrist) is the same and the textures can be swapped on the MainHand bone without a jump.

Style (matched to Bomb's own gloves, MainHand_PunchingGlove_01/02/09): a bold, near-even outline
(~2.4 px, a little heavier along the bottom) in a dark saturated shade of the part's colour (laces
get a dark teal line); high-contrast hard-edged cel tones with painted, wobbly borders; leather
mottling; a pale rim light inside the lit edge; hard gloss blobs. Interior contours come from the C
renderer (occluding edges, lace and welt edges full ink; seams between finger stalls softer).
Details: H-web, rolled cuff welt, thread welt stitching on every stall, the heel seam and the web
slats, lace through the pocket, finger-tip loops, edge whip-stitch lacing and two hanging lace tails.
Size: the pocket holds one Blue bird (BlueBirds Body 86x102, same rig scale as Bomb).

usage: baseball_glove.py   -> out/MainHand_BaseballGlove.png, out/MainHand_BaseballGlove_Clenched.png,
                              out/pivot.json, out/preview_rig.png
"""
import json
import os
import subprocess
import sys

from PIL import Image, ImageChops, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(HERE, "..", "RubberChicken"))
SS = 4
W, H = 330, 300            # working canvas (1x px)
OX, OY = 50, 225           # wrist (grip pivot) in working canvas px
LEATHER_LINE = (100, 62, 28)
LACE_LINE = (12, 76, 94)
# outline width model, measured on Bomb's own main hands (PunchingGlove_01..09, Bomb_01/04/06):
# mean ~2.9 px, p10-p90 2-5 px within one sprite, smooth along the contour (neighbour jitter ~0.45 px).
# The width swells on the shadow side (outward normal away from the upper-left light), thins at tips and
# narrow parts, pools in concave notches, and drifts slowly like a brush stroke.
OUTLINE_BASE = 1.95        # px at a straight, neutral edge
OUTLINE_SHADOW = 0.28      # + / - fraction, shadow side vs lit side
OUTLINE_COVER = 1.1        # coverage term: tips/thin parts thinner, notches thicker
OUTLINE_SWELL = 0.36       # slow brush swell (fraction, peak to peak)
OUTLINE_MIN, OUTLINE_MAX = 1.0, 5.2
LIGHT_OUT = (0.6, 0.8)     # outward normal of the most shadowed edge (image coords, y down)
OUT = os.path.join(HERE, "out")
BUILD = os.path.join(HERE, "build")


def dilate(mask, px):
    """round-ish dilation by px (1x pixels) at SS: repeated 3x3 max (octagon)."""
    n = max(1, int(round(px * SS)))
    for _ in range(n):
        mask = mask.filter(ImageFilter.MaxFilter(3))
    return mask


def width_field(hard, seed=5):
    """per-pixel outline width (1x px), computed at 1x and returned upscaled to SS as a float list getter."""
    import random
    w1, h1 = hard.width // SS, hard.height // SS
    a1 = hard.resize((w1, h1), Image.BOX)
    gb = a1.filter(ImageFilter.GaussianBlur(2.5)).load()
    cov = a1.filter(ImageFilter.GaussianBlur(5)).load()
    rnd = random.Random(seed)
    gw, gh = w1 // 18 + 2, h1 // 18 + 2
    nz = Image.new("L", (gw, gh))
    nz.putdata([int(255 * rnd.random()) for _ in range(gw * gh)])
    nz = nz.resize((w1, h1), Image.BICUBIC).load()
    field = Image.new("L", (w1, h1))
    fp = field.load()
    for y in range(h1):
        for x in range(w1):
            gx = gb[min(x + 1, w1 - 1), y] - gb[max(x - 1, 0), y]
            gy = gb[x, min(y + 1, h1 - 1)] - gb[x, max(y - 1, 0)]
            m = (gx * gx + gy * gy) ** 0.5
            sh = 0.0 if m < 1e-3 else (-gx * LIGHT_OUT[0] - gy * LIGHT_OUT[1]) / m   # outward normal = -grad
            c = cov[x, y] / 255.0
            n = nz[x, y] / 255.0
            w = OUTLINE_BASE * (1 + OUTLINE_SHADOW * sh) * (1 + OUTLINE_COVER * (c - 0.5)) * (1 - OUTLINE_SWELL / 2 + OUTLINE_SWELL * n)
            w = max(OUTLINE_MIN, min(OUTLINE_MAX, w))
            fp[x, y] = int(w * 40)
    return field.resize(hard.size, Image.BICUBIC)


def game_outline(fill, color):
    """Variable-width outline in the game's manner (see the OUTLINE_* model above)."""
    a = fill.getchannel("A")
    hard = a.point(lambda v: 255 if v > 100 else 0)
    field = width_field(hard)
    levels = [OUTLINE_MIN + 0.4 * k for k in range(int((OUTLINE_MAX - OUTLINE_MIN) / 0.4) + 1)]
    ink = Image.new("L", hard.size, 0)
    grown, done = hard, 0
    for k, lw in enumerate(levels):
        n = int(round(lw * SS))
        for _ in range(n - done):
            grown = grown.filter(ImageFilter.MaxFilter(3))
        done = n
        lo = int((lw - 0.2) * 40) if k else 0
        sel = field.point(lambda v, lo=lo: 255 if v >= lo else 0)
        ink = ImageChops.lighter(ink, ImageChops.multiply(grown, sel))
    ink = ink.filter(ImageFilter.GaussianBlur(SS * 0.35))
    base = Image.new("RGBA", fill.size, color + (255,))
    base.putalpha(ink)
    base.alpha_composite(fill)
    # a hair of the line over the fill's own edge, so the edge pixels read as line, not halo
    over = Image.new("RGBA", fill.size, color + (255,))
    edge = ImageChops.subtract(hard, hard.filter(ImageFilter.MinFilter(3))).filter(ImageFilter.GaussianBlur(SS * 0.25))
    over.putalpha(edge)
    base.alpha_composite(over)
    return base


POCKET = {}


def render(clench, name):
    exe = os.path.join(BUILD, "glove_sdf")
    pre = os.path.join(BUILD, name)
    cache = pre + "_pocket.txt"
    if os.environ.get("GLOVE_REUSE") and os.path.exists(cache):   # outline-only tweaks: reuse the raw render
        out = open(cache).read()
    else:
        out = subprocess.check_output([exe, str(clench), pre, str(W), str(H), str(SS), str(OX), str(OY)]).decode()
        open(cache, "w").write(out)
    for line in out.splitlines():
        if line.startswith("pocket"):
            POCKET[name] = tuple(float(x) for x in line.split()[1:])
    w, h = W * SS, H * SS
    fill = Image.frombytes("RGBA", (w, h), open(pre + "_fill.rgba", "rb").read())
    ink = Image.frombytes("RGBA", (w, h), open(pre + "_ink.rgba", "rb").read())
    lace = Image.frombytes("L", (w, h), open(pre + "_lace.a", "rb").read())
    # soften the interior ink a touch (it is a hard 1-SS-px decision map)
    ink_a = ink.getchannel("A").filter(ImageFilter.GaussianBlur(SS * 0.18))
    ink.putalpha(ink_a)
    fill.alpha_composite(ink)
    full = game_outline(fill, LEATHER_LINE)
    # silhouette ring next to laces -> teal line
    near_lace = lace.filter(ImageFilter.MaxFilter(2 * int(2.4 * SS) + 1))
    ring = ImageChops.subtract(full.getchannel("A"), fill.getchannel("A"))
    teal = Image.new("RGBA", full.size, LACE_LINE + (255,))
    teal.putalpha(ImageChops.multiply(ring, near_lace))
    full.alpha_composite(teal)
    return full.resize((W, H), Image.LANCZOS)


def main():
    os.makedirs(OUT, exist_ok=True)
    os.makedirs(BUILD, exist_ok=True)
    subprocess.check_call(["gcc", "-O2", "-o", os.path.join(BUILD, "glove_sdf"), os.path.join(HERE, "glove_sdf.c"), "-lm"])
    imgs = {"MainHand_BaseballGlove": render(0.0, "open"), "MainHand_BaseballGlove_Clenched": render(1.0, "clenched")}
    box = None
    for im in imgs.values():
        b = im.getchannel("A").point(lambda v: 255 if v > 3 else 0).getbbox()
        box = b if box is None else (min(box[0], b[0]), min(box[1], b[1]), max(box[2], b[2]), max(box[3], b[3]))
    box = (box[0] - 1, box[1] - 1, box[2] + 1, box[3] + 1)
    cw, ch = box[2] - box[0], box[3] - box[1]
    for n, im in imgs.items():
        im.crop(box).save(os.path.join(OUT, n + ".png"))
    px, py = OX - box[0], OY - box[1]
    # SmoothMoves defaultPivotOffset: fraction of the size from the centre, y up
    pivot = {"size": [cw, ch], "pivot_px": [px, py], "defaultPivotOffset": [(px - cw / 2) / cw, (ch / 2 - py) / ch],
             "pocket_px": {k: [v[0] - box[0], v[1] - box[1]] for k, v in POCKET.items()}}
    json.dump(pivot, open(os.path.join(OUT, "pivot.json"), "w"), indent=1)
    print(pivot)


if __name__ == "__main__":
    main()
