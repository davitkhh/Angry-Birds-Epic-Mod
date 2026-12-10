"""Extended-needle frames of the Cactus Knight's helmet and shield: out/<name><Stage>.png for Headgear_CactusKnight
and OffHand_CactusKnight, stages Extending (part way) and Extended (full). They are Combatant Forge library art
(art_links.json -> _Forge/Pigs/Headgear|OffHand), used as extra art layers of the knight's Headgear/OffHand slots that
"Sprite change" effects show with the "It hurts an attacker" timing (ForgeRetaliation.cs).

Each needle (the light blue-green cone: CactusSpikes/spikes.py detection) is cut out and stretched along its own
axis away from its root (the wide end, where it sits in the cactus) by STAGES[stage], then drawn back over the
art. The base width stays, so a needle just gets longer and sharper. Supersampled, premultiplied alpha.
The canvas grows where needles poke out; the padding (px added left/top/right/bottom) goes into out/pads.json, from
which the Forge layer's pivot is worked out so the original art stays on the same spot of the bone. Run: python3 needles.py
"""
import json
import math
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, '..', '..'))
sys.path.insert(0, os.path.join(HERE, '..', 'CactusSpikes'))
import spikes  # noqa: E402  (needle detection shared with the main-hand spike projectiles)

BODYPARTS = os.path.join(ROOT, 'Assets', 'content', '4_Characters', '2_Pigs', '2_PigKnight', 'BodyParts')
OUT = os.path.join(HERE, 'out')
PADS = os.path.join(OUT, 'pads.json')
NAMES = ('Headgear_CactusKnight', 'OffHand_CactusKnight')
STAGES = {'Extending': 1.35, 'Extended': 1.75}   # needle length factor
SS = 4          # supersampling
MARGIN = 90     # working canvas margin (px), cropped afterwards


def needles(src):
    """[(pixels, root (x, y), angle root->tip)] of every needle."""
    out = []
    for comp in spikes.components(src):
        body = spikes.grow(src, comp)
        ang = spikes.pointing(body)
        ex, ey = math.cos(ang), math.sin(ang)
        proj = [((p[0]) * ex + (p[1]) * ey, p) for p in body]
        lo = min(v for v, _ in proj)
        # root: the middle of the needle's widest end (its first few px along the axis)
        end = [p for v, p in proj if v <= lo + 3]
        rx = sum(p[0] for p in end) / len(end)
        ry = sum(p[1] for p in end) / len(end)
        out.append((body, (rx, ry), ang))
    return out


def needle_image(src, body):
    """The needle cut out on its own, at its art position, with a 1px soft edge in the nearest needle colour (the art's
    own edge pixels can be the helmet's dark outline, which would show as specks along a stretched needle)."""
    px = src.load()
    w, h = src.size
    layer = Image.new('RGBA', src.size, (0, 0, 0, 0))
    out = layer.load()
    for p in body:
        out[p] = px[p]
    for x, y in body:
        for dx in (-1, 0, 1):
            for dy in (-1, 0, 1):
                q = (x + dx, y + dy)
                if not (0 <= q[0] < w and 0 <= q[1] < h) or q in body or out[q][3]:
                    continue
                a = px[q][3]
                if a == 0:
                    continue
                nr, ng, nb, _ = px[min(body, key=lambda p: (p[0] - q[0]) ** 2 + (p[1] - q[1]) ** 2)]
                out[q] = (nr, ng, nb, min(a, spikes.BLEND_ALPHA))
    return layer


def stretch(layer, root, ang, k):
    """layer stretched by k along ang, away from root (output -> input affine map for PIL), on the margin canvas."""
    W, H = layer.width + 2 * MARGIN, layer.height + 2 * MARGIN
    big = Image.new('RGBa', (W * SS, H * SS), (0, 0, 0, 0))
    src = layer.convert('RGBa').resize((layer.width * SS, layer.height * SS), Image.LANCZOS)
    big.paste(src, (MARGIN * SS, MARGIN * SS))
    cx, cy = (root[0] + MARGIN) * SS, (root[1] + MARGIN) * SS
    ex, ey = math.cos(ang), math.sin(ang)
    # input = c + M (out - c), M = I + (1/k - 1) e e^T
    f = 1.0 / k - 1.0
    a, b = 1 + f * ex * ex, f * ex * ey
    d, e = f * ex * ey, 1 + f * ey * ey
    c = cx - a * cx - b * cy
    ff = cy - d * cx - e * cy
    out = big.transform(big.size, Image.AFFINE, (a, b, c, d, e, ff), resample=Image.BICUBIC)
    return out.resize((W, H), Image.LANCZOS).convert('RGBA')


def render(name, k):
    src = Image.open(os.path.join(BODYPARTS, name + '.png')).convert('RGBA')
    canvas = Image.new('RGBA', (src.width + 2 * MARGIN, src.height + 2 * MARGIN), (0, 0, 0, 0))
    canvas.alpha_composite(src, (MARGIN, MARGIN))
    found = needles(src)
    for body, root, ang in found:
        canvas.alpha_composite(stretch(needle_image(src, body), root, ang, k))
    box = canvas.getchannel('A').point(lambda v: 255 if v > 3 else 0).getbbox()
    l = min(box[0], MARGIN)
    t = min(box[1], MARGIN)
    r = max(box[2], MARGIN + src.width)
    b = max(box[3], MARGIN + src.height)
    out = canvas.crop((l, t, r, b))
    pad = {'l': MARGIN - l, 't': MARGIN - t, 'r': r - MARGIN - src.width, 'b': b - MARGIN - src.height,
           'w': out.width, 'h': out.height}
    return out, pad, len(found)


def main():
    os.makedirs(OUT, exist_ok=True)
    pads = {}
    for name in NAMES:
        for stage, k in STAGES.items():
            im, pad, n = render(name, k)
            im.save(os.path.join(OUT, name + stage + '.png'))
            pads[name + stage] = pad
            print(name + stage, im.size, pad, n, 'needles')
    json.dump(pads, open(PADS, 'w'), indent=1)


if __name__ == '__main__':
    main()
