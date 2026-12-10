"""Thorn shield retaliation burst: frames of the thorn ring texture with its spikes growing and flashing white.

Reads the ring textures the game uses (Blessing_ThornShield, Blessing_ThornShield_Rose) and writes, per texture, a
vertical atlas of FRAMES frames of 128x128 (frame 0 on top) to Assets/Resources/ThornShieldBurst/<name>.png. Frame f
is the texture at time f / (FRAMES - 1) of the burst; the last frame is the untouched texture. ThornShieldBurst.cs plays
them on a taller copy of the ring (its spikes reach past the original band) while it expands the ring.

Each spike is found by flood fill from its tip over spike-coloured pixels (not the vine's dark green outline, not the
rose petals). Its part beyond the base line (where it leaves the vine) is stretched along the spike's own axis, from
the base, so it keeps its curve; the part over the vine stays. The flash lerps the whole spike towards white.

    python3 ArtSource/ThornShieldBurst/burst.py          (writes the atlases + out/ previews)
"""
import math
import os
import sys

from PIL import Image

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "out")
DEST = os.path.join(ROOT, "Assets", "Resources", "ThornShieldBurst")

TEXTURES = ["Blessing_ThornShield", "Blessing_ThornShield_Rose"]

FRAMES = 16
SIZE = 128

# The burst's shape over t in [0, 1] (ThornShieldBurst.cs mirrors GROW_END / Envelope for the ring's expansion).
GROW_END = 0.30      # spikes longest here: the climax
RETURN_END = 0.90    # back to rest
MAX_STRETCH = 1.85   # spike length beyond the vine at the climax
FLASH_START = 0.12
FLASH_PEAK = 0.30
FLASH_END = 0.62
FLASH_MAX = 0.92
OUTLINE_FLASH = 0.7  # the dark outline whitens less, so the spike keeps its shape

# (tip, base centre) per spike in pixels (x right, y down). The base centre sits where the spike leaves the vine.
SPIKES = [
    ((23, 34), (25, 52)),   # top left
    ((93, 39), (90, 53)),   # top right
    ((44, 81), (44, 71)),   # bottom left
    ((116, 85), (110, 76)),  # bottom right
]


def smoothstep(a, b, x):
    if b == a:
        return 1.0 if x >= b else 0.0
    t = min(1.0, max(0.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


def envelope(t):
    """0 at rest, 1 at the climax: a fast ease-out rise, then a slower settle."""
    if t <= GROW_END:
        u = t / GROW_END
        return 1 - (1 - u) ** 3
    return 1 - smoothstep(GROW_END, RETURN_END, t)


def flash(t):
    if t <= FLASH_PEAK:
        return FLASH_MAX * smoothstep(FLASH_START, FLASH_PEAK, t)
    return FLASH_MAX * (1 - smoothstep(FLASH_PEAK, FLASH_END, t))


def classify(p):
    """'R' rose petal, 'S' spike fill (yellow: red about equal to green), 'o' spike outline (dark olive), '.' other
    (the vine: greener fill, dark green outline), ' ' transparent."""
    r, g, b, a = p
    if a < 40:
        return " "
    if r > g * 1.25 and r > 60:
        return "R"
    if g > 0 and r / g >= 0.88 and r > 60:
        return "S"
    if r >= 30 and r + g + b < 150 and b < 40 and r <= g * 1.5:
        return "o"
    return "."


def is_outline(p):
    r, g, b, a = p
    return r + g + b < 200


def spike_masks(img):
    """Per spike: its outline loop (the dark olive pixels connected to the tip) and everything it encloses."""
    px = img.load()
    cls = {(x, y): classify(px[x, y]) for y in range(SIZE) for x in range(SIZE)}
    masks = []
    for tip, base in SPIKES:
        # the outline pixel nearest the given tip
        start = min((q for q in cls if cls[q] == "o"), key=lambda q: (q[0] - tip[0]) ** 2 + (q[1] - tip[1]) ** 2)
        outline = set()
        stack = [start]
        while stack:
            q = stack.pop()
            if q in outline or cls.get(q) != "o":
                continue
            outline.add(q)
            x, y = q
            stack.extend([(x + ox, y + oy) for ox in (-1, 0, 1) for oy in (-1, 0, 1) if ox or oy])
        xs = [q[0] for q in outline]
        ys = [q[1] for q in outline]
        x0, x1, y0, y1 = min(xs) - 1, max(xs) + 1, min(ys) - 1, max(ys) + 1
        # everything in the box reachable from its border without crossing the outline (or a rose) is outside
        outside = set()
        stack = [(x, y) for x in range(x0, x1 + 1) for y in (y0, y1)] + [(x, y) for y in range(y0, y1 + 1) for x in (x0, x1)]
        while stack:
            q = stack.pop()
            x, y = q
            if q in outside or not (x0 <= x <= x1 and y0 <= y <= y1) or q in outline or cls.get(q) == "R":
                continue
            outside.add(q)
            stack.extend([(x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)])
        region = set(outline)
        for y in range(max(0, y0), min(SIZE, y1 + 1)):
            for x in range(max(0, x0), min(SIZE, x1 + 1)):
                q = (x, y)
                if q not in outside and cls[q] not in ("R", " "):
                    region.add(q)
        # axis: from the middle of its vine-side edge to the tip
        dx, dy = tip[0] - base[0], tip[1] - base[1]
        length = math.hypot(dx, dy)
        d = (dx / length, dy / length)
        projs = {q: (q[0] - base[0]) * d[0] + (q[1] - base[1]) * d[1] for q in region}
        low = min(projs.values())
        edge = [q for q in region if projs[q] <= low + 1.5]
        bx = sum(q[0] for q in edge) / len(edge)
        by = sum(q[1] for q in edge) / len(edge)
        tq = max(region, key=lambda q: projs[q])
        dx, dy = tq[0] - bx, tq[1] - by
        length = math.hypot(dx, dy)
        d = (dx / length, dy / length)
        masks.append({"d": d, "base": (bx - d[0] * 0.5, by - d[1] * 0.5), "outer": region, "inner": set()})
    # what stays in front of the spikes (the roses)
    front = {q for q in cls if cls[q] == "R"}
    grown = set(front)
    for (x, y) in front:
        for ox in (-1, 0, 1):
            for oy in (-1, 0, 1):
                q = (x + ox, y + oy)
                if q in cls and cls[q] != " " and not any(q in m["outer"] for m in masks):
                    p = px[q]
                    if p[0] > p[1]:
                        grown.add(q)
    return masks, grown


def sample(px, mask, x, y):
    """Bilinear premultiplied sample of the masked pixels at (x, y) (pixel centres at integers)."""
    x0, y0 = int(math.floor(x)), int(math.floor(y))
    fx, fy = x - x0, y - y0
    acc = [0.0, 0.0, 0.0, 0.0]
    for (ix, iy, w) in ((x0, y0, (1 - fx) * (1 - fy)), (x0 + 1, y0, fx * (1 - fy)), (x0, y0 + 1, (1 - fx) * fy), (x0 + 1, y0 + 1, fx * fy)):
        if w <= 0 or (ix, iy) not in mask:
            continue
        r, g, b, a = px[ix, iy]
        a /= 255.0
        acc[0] += r * a * w
        acc[1] += g * a * w
        acc[2] += b * a * w
        acc[3] += a * w
    return acc


def over(dst, src):
    """src over dst, both straight-alpha 0..255 tuples."""
    sa = src[3] / 255.0
    da = dst[3] / 255.0
    oa = sa + da * (1 - sa)
    if oa <= 0:
        return (0, 0, 0, 0)
    c = [(src[i] * sa + dst[i] * da * (1 - sa)) / oa for i in range(3)]
    return (int(round(c[0])), int(round(c[1])), int(round(c[2])), int(round(oa * 255)))


def whiten(p, w):
    if w <= 0 or p[3] == 0:
        return p
    k = w * (OUTLINE_FLASH if is_outline(p) else 1.0)
    return tuple(int(round(p[i] + (255 - p[i]) * k)) for i in range(3)) + (p[3],)


def frame(img, masks, front, t):
    src = img.load()
    k = 1 + (MAX_STRETCH - 1) * envelope(t)
    w = flash(t)
    out = img.copy()
    o = out.load()
    # the vine without the spikes' outer parts
    for m in masks:
        for (x, y) in m["outer"]:
            o[x, y] = (0, 0, 0, 0)
    # flash the parts over the vine
    for m in masks:
        for (x, y) in m["inner"]:
            o[x, y] = whiten(o[x, y], w)
    # the stretched outer parts: inverse map each pixel beyond the base back into the spike
    for m in masks:
        bx, by = m["base"]
        d = m["d"]
        n = (-d[1], d[0])
        pts = m["outer"]
        maxp = max((x - bx) * d[0] + (y - by) * d[1] for (x, y) in pts)
        maxn = max(abs((x - bx) * n[0] + (y - by) * n[1]) for (x, y) in pts) + 1
        for y in range(SIZE):
            for x in range(SIZE):
                p = (x - bx) * d[0] + (y - by) * d[1]
                q = (x - bx) * n[0] + (y - by) * n[1]
                if p < -0.5 or p > maxp * k + 1 or abs(q) > maxn:
                    continue
                sp = p / k if p > 0 else p
                sx = bx + d[0] * sp + n[0] * q
                sy = by + d[1] * sp + n[1] * q
                acc = sample(src, pts, sx, sy)
                if acc[3] <= 0.01:
                    continue
                c = (acc[0] / acc[3], acc[1] / acc[3], acc[2] / acc[3])
                pix = (int(round(c[0])), int(round(c[1])), int(round(c[2])), int(round(min(1.0, acc[3]) * 255)))
                pix = whiten(pix, w)
                o[x % SIZE, y] = over(o[x % SIZE, y], pix)
    # the roses stay in front of the spikes
    for q in front:
        o[q] = over(o[q], src[q])
    return out


def debug_masks(img, masks, path):
    dbg = Image.new("RGBA", img.size, (255, 0, 255, 255))
    dbg.alpha_composite(img)
    d = dbg.load()
    for m in masks:
        for (x, y) in m["outer"]:
            r, g, b, a = d[x, y]
            d[x, y] = (min(255, r + 120), g // 2, b // 2, 255)
        for (x, y) in m["inner"]:
            r, g, b, a = d[x, y]
            d[x, y] = (r // 2, g // 2, min(255, b + 160), 255)
    dbg.resize((SIZE * 6, SIZE * 6), Image.NEAREST).save(path)


def main():
    os.makedirs(OUT, exist_ok=True)
    os.makedirs(DEST, exist_ok=True)
    for name in TEXTURES:
        img = Image.open(os.path.join(ROOT, "Assets", "Texture2D", name + ".png")).convert("RGBA")
        masks, front = spike_masks(img)
        debug_masks(img, masks, os.path.join(OUT, name + "_masks.png"))
        atlas = Image.new("RGBA", (SIZE, SIZE * FRAMES), (0, 0, 0, 0))
        for f in range(FRAMES):
            t = f / (FRAMES - 1)
            fr = img.copy() if f == FRAMES - 1 else frame(img, masks, front, t)
            atlas.paste(fr, (0, f * SIZE))
        atlas.save(os.path.join(DEST, name + ".png"))
        # preview: every frame side by side on a dark background, 3x
        prev = Image.new("RGBA", (SIZE * FRAMES, SIZE), (40, 40, 48, 255))
        for f in range(FRAMES):
            prev.alpha_composite(atlas.crop((0, f * SIZE, SIZE, (f + 1) * SIZE)), (f * SIZE, 0))
        prev.crop((0, 16, SIZE * FRAMES, 112)).resize((SIZE * FRAMES * 2, 96 * 2), Image.NEAREST).save(os.path.join(OUT, name + "_frames.png"))
        print("wrote", name, "spikes:", [len(m["outer"]) for m in masks])


if __name__ == "__main__":
    sys.exit(main())
