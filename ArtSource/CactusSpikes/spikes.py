"""Cuts every spike (spine) off the Cactus Knight's main hand (MainHand_CactusKnight.png) into its own
projectile sprite for the Combatant Forge: out/Projectile_CactusSpike_NN.png, numbered left to right.

A spike = the light blue-green cone pixels (strict colour test, like cactus_fruit.spines) grown into its
darker shaded/anti-aliased pixels (relaxed test). Then a 1px ring: pixels that were already
semi-transparent in the art (outer anti-aliasing) are kept as they are; pixels that blended into
the cactus get the nearest spike colour at partial alpha, so the cut edge stays soft.
Every spike is turned to point LEFT (tip left, base right): Forge/game projectile art is drawn as a pig fires
it (toward the birds on the left), and it is mirrored for bird shooters (ForgeProjectiles m_RigScale; Forge
preview d.mirror). The turn is done supersampled in premultiplied alpha, to point right, then mirrored, so the
spikes keep their top-lit shading. Run: python3 spikes.py
"""
import math
import os
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(HERE, '..', '..', 'Assets', 'content', '4_Characters', '2_Pigs', '2_PigKnight', 'BodyParts',
                   'MainHand_CactusKnight.png')
OUT = os.path.join(HERE, 'out')
MIN_SIZE = 25          # strict components smaller than this are rim highlights...
EXTRA_SEEDS = [(134, 92)]  # ...except this spike tip poking out under the lower arm (mostly hidden)
GROW_STEPS = 2       # px the relaxed colour test may add around a spike
FACE_ANGLE = 0       # degrees every spike is turned to point at before FACE_LEFT (0 = right, image y down)
FACE_LEFT = True     # mirror after turning: projectile art points left (the way a pig fires)
TURN_SS = 8          # supersampling for the turn
BLEND_ALPHA = 120      # alpha for the ring pixels that blended into the cactus


def strict(p):
    r, g, b, a = p
    return a > 40 and g > 185 and 88 < b < 0x98 and abs(r - b) < 30  # b >= 0x98 = the rim highlight


def relaxed(p):
    r, g, b, a = p
    return a > 20 and g > 0xb0 and 0x5c < b < 0x98 and abs(r - b) < 40


def components(src):
    px = src.load()
    w, h = src.size
    on = {(x, y) for y in range(h) for x in range(w) if strict(px[x, y])}
    seen, out = set(), []
    for s in sorted(on):
        if s in seen:
            continue
        comp, stack = [], [s]
        seen.add(s)
        while stack:
            x, y = stack.pop()
            comp.append((x, y))
            for q in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
                if q in on and q not in seen:
                    seen.add(q)
                    stack.append(q)
        if len(comp) >= MIN_SIZE or any(e in comp for e in EXTRA_SEEDS):
            out.append(comp)
    return out


def grow(src, comp):
    px = src.load()
    w, h = src.size
    got = set(comp)
    edge = list(comp)
    for _ in range(GROW_STEPS):  # only a few px: further out it would run into the cactus's rim highlights
        nxt = []
        for x, y in edge:
            for q in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
                if 0 <= q[0] < w and 0 <= q[1] < h and q not in got and relaxed(px[q]):
                    got.add(q)
                    nxt.append(q)
        edge = nxt
    return got


def cut(src, body):
    px = src.load()
    w, h = src.size
    pixels = {p: px[p] for p in body}
    ring = set()
    for x, y in body:
        for dx in (-1, 0, 1):
            for dy in (-1, 0, 1):
                q = (x + dx, y + dy)
                if 0 <= q[0] < w and 0 <= q[1] < h and q not in body:
                    ring.add(q)
    for q in ring:
        r, g, b, a = px[q]
        if a == 0:
            continue
        if a < 250:
            pixels[q] = (r, g, b, a)  # the art's own anti-aliasing against the background
        else:
            nx, ny = min(body, key=lambda p: (p[0] - q[0]) ** 2 + (p[1] - q[1]) ** 2)
            nr, ng, nb, _ = px[nx, ny]
            pixels[q] = (nr, ng, nb, BLEND_ALPHA)
    xs = [p[0] for p in pixels]
    ys = [p[1] for p in pixels]
    x0, y0 = min(xs) - 1, min(ys) - 1
    im = Image.new('RGBA', (max(xs) - x0 + 2, max(ys) - y0 + 2), (0, 0, 0, 0))
    for (x, y), c in pixels.items():
        im.putpixel((x - x0, y - y0), c)
    return im, (x0, y0)


def pointing(body):
    """Angle (radians, image y down) from the spike's wide root end to its tip, by PCA like cactus_fruit.spines."""
    n = len(body)
    mx = sum(p[0] for p in body) / n
    my = sum(p[1] for p in body) / n
    sxx = sum((p[0] - mx) ** 2 for p in body)
    syy = sum((p[1] - my) ** 2 for p in body)
    sxy = sum((p[0] - mx) * (p[1] - my) for p in body)
    th = 0.5 * math.atan2(2 * sxy, sxx - syy)
    ex, ey = math.cos(th), math.sin(th)
    proj = [(p[0] - mx) * ex + (p[1] - my) * ey for p in body]
    lo, hi = min(proj), max(proj)
    band = (hi - lo) * 0.25
    n_lo = sum(1 for v in proj if v <= lo + band)
    n_hi = sum(1 for v in proj if v >= hi - band)
    return th if n_lo > n_hi else th + math.pi  # the root is the end with more pixels


def turn(im, angle):
    """Turns the sprite so a direction at `angle` (radians, image y down) ends up at FACE_ANGLE; trimmed + 1px pad."""
    deg = math.degrees(angle) - FACE_ANGLE
    big = im.convert('RGBa').resize((im.width * TURN_SS, im.height * TURN_SS), Image.LANCZOS)
    big = big.rotate(deg, resample=Image.BICUBIC, expand=True)
    small = big.resize((max(1, round(big.width / TURN_SS)), max(1, round(big.height / TURN_SS))), Image.LANCZOS).convert('RGBA')
    a = small.getchannel('A').point(lambda v: 0 if v < 6 else v)
    small.putalpha(a)
    box = a.getbbox()
    small = small.crop(box)
    out = Image.new('RGBA', (small.width + 2, small.height + 2), (0, 0, 0, 0))
    out.paste(small, (1, 1))
    return out


def main():
    src = Image.open(SRC).convert('RGBA')
    comps = sorted(components(src), key=lambda c: min(p[0] for p in c))
    os.makedirs(OUT, exist_ok=True)
    for old in os.listdir(OUT):
        if old.startswith('Projectile_CactusSpike_'):
            os.remove(os.path.join(OUT, old))
    for i, comp in enumerate(comps, 1):
        body = grow(src, comp)
        im, at = cut(src, body)
        ang = pointing(body)
        im = turn(im, ang)
        if FACE_LEFT:
            im = im.transpose(Image.FLIP_LEFT_RIGHT)
        name = 'Projectile_CactusSpike_%02d.png' % i
        im.save(os.path.join(OUT, name))
        print(name, im.size, 'from', at, 'turned from %.0f deg' % math.degrees(ang))


if __name__ == '__main__':
    main()
