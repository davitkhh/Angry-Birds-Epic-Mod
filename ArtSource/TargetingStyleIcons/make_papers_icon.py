#!/usr/bin/env python3
"""Papers targeting style (TargetingStyle.Papers / PaperTargeting.cs): the options-strip icon and the in-game reticle.

  Assets/Resources/UI/TargetingStyle_Papers.png  Red (GenericElements 'RedBird' as a white strip-style
                                                 silhouette, facing right) holding a little
                                                 tap-and-hold paper (the InfoOverlay_* 9-slice with mini name strips + text) over his lower half; to his right the selection reticle in the
                                                 strip style (white, brown outline, brown drop shadow).
  Assets/Resources/UI/PaperTargeting_Close.png   the X above the papers (Button_Close's X, red fill, white outline).
  Assets/Resources/UI/PaperStripSolid.png        its silhouette in flat white (the selected paper's blue underlay).
  Assets/Resources/UI/PaperStrip.png             the papers' strip shape (whitened tap-and-hold paper, tinted in game).

The reticle is the user's sketch: four blunt, rounded wedges, all equally 45 degrees out from the centre.
Run from the project root:
    python3 ArtSource/TargetingStyleIcons/make_papers_icon.py [preview.png]
"""
import math
import os
import re
import sys

from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import make_icons as ts  # noqa: E402

ROOT = ts.ROOT
S, SS, FACE, LINE = ts.S, ts.SS, ts.FACE, ts.LINE

# wedge in its own units: outer edge (x=0) 1.0 tall, inner edge (x=LEN) INNER tall
WEDGE_LEN = 0.9
WEDGE_INNER = 0.34
WEDGE_ROUND = 0.12


def sprite(name):
    text = open(os.path.join(ROOT, "Assets", "Prefab", "GenericElements.prefab")).read()
    m = re.search(r"- name: %s\n\s+x: (\d+)\n\s+y: (\d+)\n\s+width: (\d+)\n\s+height: (\d+)" % name, text)
    x, y, w, h = map(int, m.groups())
    return Image.open(ts.ATLAS).convert("RGBA").crop((x, y, x + w, y + h))


def wedge_mask(size, cx, cy, scale, angle_deg):
    """Alpha mask of one wedge whose narrow end points along angle_deg (CCW from right, image y down), outer edge
    centred scale*... away: the shape spans x in [0, WEDGE_LEN] from (cx, cy) along the angle."""
    pts = [(0, -0.5), (WEDGE_LEN, -WEDGE_INNER / 2), (WEDGE_LEN, WEDGE_INNER / 2), (0, 0.5)]
    a = math.radians(angle_deg)
    ca, sa = math.cos(a), -math.sin(a)
    poly = []
    for x, y in pts:
        rx = x * ca - y * sa
        ry = x * sa + y * ca
        poly.append((cx + rx * scale, cy + ry * scale))
    m = Image.new("L", size, 0)
    ImageDraw.Draw(m).polygon(poly, fill=255)
    # rounded corners: shrink, blur, regrow
    r = max(1, int(WEDGE_ROUND * scale))
    m = m.filter(ImageFilter.MinFilter(2 * (r // 2) + 1)).filter(ImageFilter.GaussianBlur(r * 0.6))
    m = m.point(lambda v: 255 if v > 70 else 0).filter(ImageFilter.MaxFilter(2 * (r // 2) + 1))
    return m


def reticle_layer(size, cx, cy, gap, scale):
    """Four wedges on the diagonals, narrow ends pointing at (cx, cy), their tips gap from it."""
    layer = Image.new("RGBA", size, (0, 0, 0, 0))
    for k in range(4):
        out_angle = 45 + 90 * k                      # where the wedge sits
        a = math.radians(out_angle)
        # outer edge centre: tip distance gap + wedge length out along the diagonal
        d = gap + WEDGE_LEN * scale
        ox, oy = cx + math.cos(a) * d, cy - math.sin(a) * d
        mask = wedge_mask(size, ox, oy, scale, out_angle + 180)
        white = Image.new("RGBA", size, FACE)
        white.putalpha(mask)
        layer.alpha_composite(white)
    return layer


def paper(w, h):
    """The tap-and-hold paper (InfoOverlay 9-slice) at w x h with a mini tap-and-hold on it."""
    TL, T, TR, L, R, BL, B, BR = [sprite("InfoOverlay_" + k) for k in ("TL", "T", "TR", "L", "R", "BL", "B", "BR")]
    big_w, big_h = 330, 250
    out = Image.new("RGBA", (big_w, big_h))
    mw, mh = big_w - TL.width - TR.width, big_h - TL.height - BL.height
    out.paste(TL, (0, 0))
    out.paste(TR, (big_w - TR.width, 0))
    out.paste(BL, (0, big_h - BL.height))
    out.paste(BR, (big_w - BR.width, big_h - BR.height))
    out.paste(T.resize((mw, T.height)), (TL.width, 0))
    out.paste(B.resize((mw, B.height)), (TL.width, big_h - B.height))
    out.paste(L.resize((L.width, mh)), (0, TL.height))
    out.paste(R.resize((R.width, mh)), (big_w - R.width, TL.height))
    out.paste(Image.new("RGBA", (mw, mh), L.getpixel((L.width - 2, L.height // 2))), (TL.width, TL.height))
    # a mini tap-and-hold: two name strips (attack red, support green) with a name and two lines of text under each
    d = ImageDraw.Draw(out)
    text = (90, 53, 26, 255)
    for i, colour in enumerate(((230, 91, 91, 255), (140, 203, 80, 255))):
        y = 40 + i * 104
        d.rectangle([22, y, big_w - 22, y + 40], fill=colour)
        d.rounded_rectangle([60, y + 13, 200 - i * 40, y + 27], radius=7, fill=(64, 19, 19, 255))
        for j in range(2):
            d.rounded_rectangle([40, y + 54 + j * 20, big_w - 60 - j * 70, y + 64 + j * 20], radius=5, fill=text)
    return out.resize((w, h), Image.LANCZOS)


def papers_icon():
    u = SS
    # drawn with a margin M all round so outlines and the shadow are never clipped; ts.save() crops and fits it
    M = 16 * u
    C = S + 2 * M
    colour = Image.new("RGBA", (C, C), (0, 0, 0, 0))
    # Red as a strip-style silhouette (white, brown outline), small so the paper hides most of him
    bird = sprite("RedBird").resize((58 * u, 58 * u), Image.LANCZOS)
    white = Image.new("RGBA", bird.size, FACE)
    white.putalpha(bird.split()[3].point(lambda v: 255 if v > 90 else 0))
    bx, by = M, M + 38 * u
    colour.alpha_composite(ts.outlined(white, ts.OUTLINE_W * SS), (bx - ts.OUTLINE_W * SS, by - ts.OUTLINE_W * SS))
    # the paper over his lower half, tilted a little; its own torn brown edge is its outline (no extra one)
    p = paper(44 * u, 38 * u).rotate(-8, resample=Image.BICUBIC, expand=True)
    colour.alpha_composite(p, (bx + 30 * u, by + 22 * u))
    # the reticle on his right, strip style (white + brown outline)
    ret = ts.outlined(reticle_layer((C, C), M + 104 * u, M + 46 * u, gap=8 * u, scale=14 * u), 3 * SS)
    drawing = Image.new("RGBA", (C, C), (0, 0, 0, 0))
    drawing.alpha_composite(colour)
    drawing.alpha_composite(ret)
    # solid brown drop shadow down-right of the whole drawing (behind it, so nothing shades the bird)
    a = drawing.split()[3].point(lambda v: 255 if v > 0 else 0)
    shadow_alpha = Image.new("L", (C, C), 0)
    shadow_alpha.paste(a, (ts.SHADOW[0] * SS, ts.SHADOW[1] * SS))
    out = Image.new("RGBA", (C, C), LINE)
    out.putalpha(shadow_alpha)
    out.alpha_composite(drawing)
    return out


def save_padded(img, name, pad=3):
    """Like make_icons.save, but leaves pad icon pixels clear all round so no edge touches the texture border."""
    content = img.crop(img.getbbox())
    room = S - 2 * pad * SS
    k = min(1.0, room / float(max(content.size)))
    content = content.resize((int(content.width * k), int(content.height * k)), Image.LANCZOS)
    centred = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    centred.alpha_composite(content, ((S - content.width) // 2, (S - content.height) // 2))
    path = os.path.join(ts.OUT_DIR, name)
    centred.resize((ts.SIZE, ts.SIZE), Image.LANCZOS).save(path)
    print("wrote", path)


# The strip texture: the tap-and-hold paper squashed to one strip (corners only, no middle band), its cream turned
# white so the game can tint it with the move's colour and keep the paper's blotches and torn brown edge.
# PaperTargeting draws it as 3 parts (left cap, stretched middle, right cap). Keep STRIP_* in PaperTargeting.cs in sync.
STRIP_SCALE = 0.4
STRIP_WHITE = 0.9      # the paper's own colour maps to this grey (the game brightens the tint by 1/STRIP_WHITE)


def paper_strip():
    TL, T, TR, BL, B, BR, L = [sprite("InfoOverlay_" + k) for k in ("TL", "T", "TR", "BL", "B", "BR", "L")]
    W, H = 1040, TL.height + BL.height
    out = Image.new("RGBA", (W, H))
    out.paste(TL, (0, 0))
    out.paste(TR, (W - TR.width, 0))
    out.paste(BL, (0, TL.height))
    out.paste(BR, (W - BR.width, TL.height))
    out.paste(T.resize((W - TL.width - TR.width, T.height)), (TL.width, 0))
    out.paste(B.resize((W - BL.width - BR.width, B.height)), (BL.width, TL.height))
    base = L.getpixel((L.width - 2, L.height // 2))
    base_lum = 0.299 * base[0] + 0.587 * base[1] + 0.114 * base[2]
    px = out.load()
    for y in range(H):
        for x in range(W):
            r, g, b, a = px[x, y]
            v = int(max(0, min(255, (0.299 * r + 0.587 * g + 0.114 * b) / base_lum * STRIP_WHITE * 255)))
            px[x, y] = (v, v, v, a)
    size = (int(W * STRIP_SCALE), int(H * STRIP_SCALE))
    print("strip", size, "caps", int(TL.width * STRIP_SCALE), int(TR.width * STRIP_SCALE))
    return out.resize(size, Image.LANCZOS)


def largest_component(mask):
    """Only the biggest connected (4-neighbour) area of a 0/255 mask."""
    w, h = mask.size
    src = mask.load()
    seen = [[False] * w for _ in range(h)]
    best = []
    for sy in range(h):
        for sx in range(w):
            if src[sx, sy] < 128 or seen[sy][sx]:
                continue
            area, stack = [], [(sx, sy)]
            seen[sy][sx] = True
            while stack:
                x, y = stack.pop()
                area.append((x, y))
                for nx, ny in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
                    if 0 <= nx < w and 0 <= ny < h and not seen[ny][nx] and src[nx, ny] >= 128:
                        seen[ny][nx] = True
                        stack.append((nx, ny))
            if len(area) > len(best):
                best = area
    out = Image.new("L", mask.size, 0)
    dst = out.load()
    for x, y in best:
        dst[x, y] = 255
    return out


def close_x():
    """The X above the papers: the X of the game's close button (GenericElements Button_Close) without the button.
    Its fill is the button's red, its outline (a little thicker than the X's dark one) the X's old white."""
    btn = sprite("Button_Close")
    k = 4
    big = btn.resize((btn.width * k, btn.height * k), Image.LANCZOS)
    px = big.load()
    mask = Image.new("L", big.size, 0)
    mp = mask.load()
    reds = []
    for y in range(big.height):
        for x in range(big.width):
            r, g, b, a = px[x, y]
            if a < 200:
                continue
            if min(r, g, b) > 170:          # the X's white
                mp[x, y] = 255
            elif r > 150 and g < 90 and b < 90:
                reds.append((r, g, b))
    reds.sort(key=lambda c: c[0])
    red = reds[len(reds) // 2] + (255,)
    # close the small painted streaks and smooth
    mask = mask.filter(ImageFilter.MaxFilter(5)).filter(ImageFilter.MinFilter(5)).filter(ImageFilter.GaussianBlur(1.5)).point(lambda v: 255 if v > 110 else 0)
    # the button's X has a chipped-off bit at its top-right end (cut off by a dark line): keep only the X itself
    mask = largest_component(mask)
    outline = mask.filter(ImageFilter.MaxFilter(2 * 4 * k // 2 + 1))
    out = Image.new("RGBA", big.size, (0, 0, 0, 0))
    white = Image.new("RGBA", big.size, (255, 255, 255, 255))
    out.paste(white, (0, 0), outline)
    out.paste(Image.new("RGBA", big.size, red), (0, 0), mask)
    out = out.crop(out.getbbox())
    side = max(out.size) + 4 * k
    sq = Image.new("RGBA", (side, side), (0, 0, 0, 0))
    sq.alpha_composite(out, ((side - out.width) // 2, (side - out.height) // 2))
    return sq.resize((96, 96), Image.LANCZOS)


if __name__ == "__main__":
    close_x().save(os.path.join(ts.OUT_DIR, "PaperTargeting_Close.png"))
    strip = paper_strip()
    strip.save(os.path.join(ts.OUT_DIR, "PaperStrip.png"))
    # the selected paper's underlay: only the strip's silhouette, flat white (no blotches or edge), tinted blue in game
    solid = Image.new("RGBA", strip.size, (255, 255, 255, 255))
    solid.putalpha(strip.split()[3])
    solid.save(os.path.join(ts.OUT_DIR, "PaperStripSolid.png"))
    save_padded(papers_icon(), "TargetingStyle_Papers.png")
    if len(sys.argv) > 1:
        button = sprite("Button_Round_SubSmall")
        sheet = Image.new("RGBA", (300, 100), (60, 60, 60, 255))
        for i, name in enumerate(("TargetingStyle_Drag.png", "TargetingStyle_Slingshot.png", "TargetingStyle_Papers.png")):
            sheet.alpha_composite(button, (i * 100 + 8, 8))
            icon = Image.open(os.path.join(ts.OUT_DIR, name)).resize((66, 66), Image.LANCZOS)
            sheet.alpha_composite(icon, (i * 100 + 17, 17))
        sheet.resize((900, 300), Image.LANCZOS).save(sys.argv[1])
