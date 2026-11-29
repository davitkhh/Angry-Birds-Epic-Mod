#!/usr/bin/env python3
"""Papers targeting style (TargetingStyle.Papers / PaperTargeting.cs): the options-strip icon and the in-game reticle.

  Assets/Resources/UI/TargetingStyle_Papers.png  Red (GenericElements 'RedBird' as a white strip-style
                                                 silhouette, facing right) holding a little
                                                 tap-and-hold paper (the blank InfoOverlay_* 9-slice) over his face; to his right the selection reticle in the
                                                 strip style (white, brown outline, brown drop shadow).
  Assets/Resources/UI/PaperTargeting_Close.png   the red X above a bird's papers.
  Assets/Resources/UI/TargetReticle_Wedge.png    one reticle piece, white with a soft grey rim (tinted in game),
                                                 its narrow end pointing right (+x). The game puts 4 of them on the
                                                 diagonals, narrow ends inwards, and spins / spreads them.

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
    """The tap-and-hold paper (InfoOverlay 9-slice) at w x h, blank."""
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


def wedge_texture():
    n = 64 * 4
    mask = wedge_mask((n, n), n * 0.08, n / 2, n * 0.86, 0)
    rim = mask.filter(ImageFilter.MinFilter(17))
    out = Image.new("RGBA", (n, n), (150, 150, 150, 255))
    out.paste(Image.new("RGBA", (n, n), (255, 255, 255, 255)), (0, 0), rim.filter(ImageFilter.GaussianBlur(3)))
    out.putalpha(mask)
    return out.resize((64, 64), Image.LANCZOS)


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


def close_x():
    """The papers' red X (hides a bird's papers): two rounded red bars, dark red outline, white rim."""
    n = 64 * SS
    bars = Image.new("L", (n, n), 0)
    d = ImageDraw.Draw(bars)
    m, w = 14 * SS, 11 * SS
    d.line([(m, m), (n - m, n - m)], fill=255, width=w)
    d.line([(m, n - m), (n - m, m)], fill=255, width=w)
    for x, y in ((m, m), (n - m, n - m), (m, n - m), (n - m, m)):
        d.ellipse([x - w / 2, y - w / 2, x + w / 2, y + w / 2], fill=255)
    out = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    for grow, colour in ((7, (255, 255, 255, 255)), (4, (110, 10, 10, 255)), (0, (225, 35, 35, 255))):
        layer = Image.new("RGBA", (n, n), colour)
        layer.putalpha(bars.filter(ImageFilter.MaxFilter(2 * grow * SS + 1)) if grow else bars)
        out.alpha_composite(layer)
    return out.resize((64, 64), Image.LANCZOS)


if __name__ == "__main__":
    path = os.path.join(ts.OUT_DIR, "PaperTargeting_Close.png")
    close_x().save(path)
    print("wrote", path)
    save_padded(papers_icon(), "TargetingStyle_Papers.png")
    path = os.path.join(ts.OUT_DIR, "TargetReticle_Wedge.png")
    wedge_texture().save(path)
    print("wrote", path)
    if len(sys.argv) > 1:
        button = sprite("Button_Round_SubSmall")
        sheet = Image.new("RGBA", (300, 100), (60, 60, 60, 255))
        for i, name in enumerate(("TargetingStyle_Drag.png", "TargetingStyle_Slingshot.png", "TargetingStyle_Papers.png")):
            sheet.alpha_composite(button, (i * 100 + 8, 8))
            icon = Image.open(os.path.join(ts.OUT_DIR, name)).resize((66, 66), Image.LANCZOS)
            sheet.alpha_composite(icon, (i * 100 + 17, 17))
        big = sheet.resize((900, 300), Image.LANCZOS)
        w = Image.open(path)
        big.alpha_composite(w.resize((128, 128)), (0, 0))
        big.save(sys.argv[1])
