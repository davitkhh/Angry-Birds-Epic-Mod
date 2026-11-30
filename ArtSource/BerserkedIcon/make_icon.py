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


# The game's skull (Nom Nom's AttackCurse icon in Skills_Pigs_01, KillSkull, Chuck's OffHand_Orb_03,
# Headgear_ZombieBerserker): about 1.5x wider than tall, a low dome, big oval sockets set low and slanting down
# toward a small nose, cheek lobes, and only a short row of small round teeth under the face (no jaw).
# horn: thick base behind the dome, sweeping out and curling up to a point (left one; right is mirrored)
HORN = bez((22, 31), (0, 32), (7, 5)) + bez((7, 5), (7, 19), (24, 20))[1:]
RIDGES = [bez((6.4, 14.5), (9.5, 17.5), (13.5, 16.1)), bez((7.4, 22.5), (11.5, 25.5), (17, 23.8))]
SOCKETS = ((21.8, 34.8, 14), (42.2, 34.8, -14))   # centre x, y, tilt (degrees)


def rot_ell(d, cx, cy, rx, ry, deg, fill=255):
    t = math.radians(deg)
    pts = [(cx + rx * math.cos(a) * math.cos(t) - ry * math.sin(a) * math.sin(t),
            cy + rx * math.cos(a) * math.sin(t) + ry * math.sin(a) * math.cos(t))
           for a in (i * 2 * math.pi / 72 for i in range(72))]
    d.polygon(S(pts), fill=fill)


def skull(d):
    ell(d, 32, 28.5, 22, 18)                      # wide dome
    for cx in (12.8, 51.2):                       # cheek lobes
        ell(d, cx, 37.2, 5.6, 5.6)
    d.rounded_rectangle([12 * SS, 30 * SS, 52 * SS, 42.6 * SS], radius=5.5 * SS, fill=255)
    for x in (24.9, 29.6, 34.4, 39.1):            # short row of small teeth
        ell(d, x, 43.4, 2.7, 2.6)
    d.rectangle([24 * SS, 40 * SS, 40 * SS, 43 * SS], fill=255)


def details(dd):
    for cx, cy, deg in SOCKETS:                   # big oval sockets
        rot_ell(dd, cx, cy, 8.2, 7.6, deg)
    # nose: small upside-down heart
    ell(dd, 30.7, 39.2, 1.7, 1.6); ell(dd, 33.3, 39.2, 1.7, 1.6)
    dd.polygon(S([(29.1, 39.6), (34.9, 39.6), (32, 42.4)]), fill=255)
    for x in (27.25, 32, 36.75):                    # gaps between the teeth
        dd.line(S([(x, 42.6), (x, 46)]), fill=255, width=int(1.2 * SS))


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else 'berserked_icon.png'
    size = int(sys.argv[2]) if len(sys.argv) > 2 else 64
    horns = layer(); hd = ImageDraw.Draw(horns)
    hd.polygon(S(HORN), fill=255); hd.polygon(S(mirror(HORN)), fill=255)
    sk = layer(); skull(ImageDraw.Draw(sk))
    shape = ImageChops.lighter(horns, sk)
    outline = shape.filter(ImageFilter.MaxFilter(2 * int(1.6 * SS) + 1))

    # shading: the lower-right rim of the skull (skull minus itself moved down-right... inverted)
    shade = ImageChops.subtract(sk, ImageChops.offset(sk, int(-2.2 * SS), int(-1.2 * SS)))
    teeth = layer(); td = ImageDraw.Draw(teeth)   # teeth stay light so the row reads
    for x in (24.9, 29.6, 34.4, 39.1):
        ell(td, x, 43.4, 2.7, 2.6)
    shade = ImageChops.subtract(shade, teeth)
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
