"""Berserked counter icon: the Voodoo Berserker headgear's horned skull (no grave, no rose) in two reds.
LIGHT = the attack strip red (SkillBlind m_OffensiveColor 0.898/0.357/0.357), DARK = its shade (also the counter text).
python3 make_icon.py <out.png> [size]"""
import math, sys
from PIL import Image, ImageDraw, ImageChops, ImageFilter

LIGHT = (0xE5, 0x5B, 0x5B)
DARK = (0xA8, 0x33, 0x36)
SS = 16  # supersampling


def bez(p0, p1, p2, n=24):
    return [((1 - t) ** 2 * p0[0] + 2 * (1 - t) * t * p1[0] + t * t * p2[0],
             (1 - t) ** 2 * p0[1] + 2 * (1 - t) * t * p1[1] + t * t * p2[1]) for t in (i / n for i in range(n + 1))]


def mirror(pts):
    return [(64 - x, y) for x, y in pts]


def S(pts):
    return [(x * SS, y * SS) for x, y in pts]


def layer():
    return Image.new('L', (64 * SS, 64 * SS), 0)


def ell(d, cx, cy, rx, ry, fill=255):
    d.ellipse([(cx - rx) * SS, (cy - ry) * SS, (cx + rx) * SS, (cy + ry) * SS], fill=fill)


# The game's skull (KillSkull, Chuck's OffHand_Orb_03, Headgear_ZombieBerserker): a wide dome, big round sockets set
# low and wide, a small upside-down heart nose, cheek lobes and a short row of round teeth under the face.
# horn: thick base behind the dome, sweeping out and curling up to a point (left one; right is mirrored)
HORN = bez((22, 34), (-2, 34), (7, 4)) + bez((7, 4), (6, 20), (24, 20))[1:]
RIDGES = [bez((6.6, 15), (9.5, 18), (13.5, 16.8)), bez((7.2, 23), (11.5, 26.5), (17, 24.2))]
SOCKETS = ((22.6, 35.2), (41.4, 35.2))


def skull(d):
    ell(d, 32, 28, 21, 16.5)                      # dome
    for cx in (14.6, 49.4):                       # cheek lobes
        ell(d, cx, 37.5, 6.6, 7)
    d.rounded_rectangle([14 * SS, 28 * SS, 50 * SS, 45 * SS], radius=6 * SS, fill=255)
    for x in (24.2, 29.4, 34.6, 39.8):            # teeth
        ell(d, x, 46.3, 3.1, 3.3)
    d.rectangle([21.5 * SS, 42 * SS, 42.5 * SS, 46 * SS], fill=255)


def details(dd):
    for cx, cy in SOCKETS:                        # big round sockets
        ell(dd, cx, cy, 7.4, 7.2)
    # nose: upside-down heart
    ell(dd, 30.4, 41.4, 2.1, 2.0); ell(dd, 33.6, 41.4, 2.1, 2.0)
    dd.polygon(S([(28.4, 41.8), (35.6, 41.8), (32, 45.6)]), fill=255)
    for x in (26.8, 32, 37.2):                    # gaps between the teeth
        dd.line(S([(x, 46.2), (x, 50)]), fill=255, width=int(1.3 * SS))


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else 'berserked_icon.png'
    size = int(sys.argv[2]) if len(sys.argv) > 2 else 64
    horns = layer(); hd = ImageDraw.Draw(horns)
    hd.polygon(S(HORN), fill=255); hd.polygon(S(mirror(HORN)), fill=255)
    sk = layer(); skull(ImageDraw.Draw(sk))
    shape = ImageChops.lighter(horns, sk)
    outline = shape.filter(ImageFilter.MaxFilter(2 * int(2.2 * SS) + 1))

    # shading: the lower-right rim of the skull (skull minus itself moved down-right... inverted)
    shade = ImageChops.subtract(sk, ImageChops.offset(sk, int(-2.4 * SS), int(-1.8 * SS)))
    det = layer(); details(ImageDraw.Draw(det))
    hl = layer(); hld = ImageDraw.Draw(hl)        # light ridges on the dark horns
    for r in RIDGES:
        hld.line(S(r), fill=255, width=int(1.6 * SS), joint='curve')
        hld.line(S(mirror(r)), fill=255, width=int(1.6 * SS), joint='curve')
    hl = ImageChops.multiply(hl, horns)
    hl = ImageChops.subtract(hl, sk)

    W = 64 * SS
    img = Image.new('RGBA', (W, W), (*DARK, 0))
    def put(mask, rgb):
        img.paste(Image.new('RGBA', (W, W), (*rgb, 255)), (0, 0), mask)
    put(outline, DARK)
    put(horns, DARK)
    put(hl, LIGHT)
    put(sk, LIGHT)
    put(ImageChops.multiply(shade, sk), DARK)
    put(ImageChops.multiply(det, sk), DARK)
    bbox = img.getbbox()
    img = img.crop(bbox)
    scale = size / max(img.size)
    img = img.resize((max(1, round(img.width * scale)), max(1, round(img.height * scale))), Image.LANCZOS)
    img.save(out)
    print(out, img.size)


if __name__ == '__main__':
    main()
