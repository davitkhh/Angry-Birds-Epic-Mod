"""Ranked (banner) arena play button: a wide pill, 30% yellow play section + 70% preview window.

Outputs (2x resolution, shown at 278x126 by ArenaCampMenuUI.ReshapeRankedButton):
  Assets/Resources/UI/ArenaRankedPlay_Body.png       normal body (frame + preview)
  Assets/Resources/UI/ArenaRankedPlay_Body_Grey.png  loading/locked body (desaturated)
  Assets/Resources/UI/ArenaRankedPlay_Icon.png       Autobattle_Play copy (48x63 shown)
Palette sampled from GenericElements Button_Rectangle_Medium.
"""
import os
from PIL import Image, ImageDraw, ImageFilter, ImageOps, ImageEnhance

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "..", "Assets", "Resources", "UI")

W, H = 278, 126          # shown size (1x)
OUT_SCALE = 2            # texture resolution
SS = 4                   # supersampling on top of OUT_SCALE
K = OUT_SCALE * SS

OUTLINE = (187, 136, 0, 255)
RIM = (255, 255, 102, 255)
FILL = (255, 221, 51, 255)
LOWER = (255, 187, 0, 255)
GLOSS = (255, 255, 255, 255)
HALO = (255, 238, 170, 255)

SPLIT = 0.30
R = 24                   # outer corner radius
WIN = (round(W * SPLIT), 9, W - 9, H - 9)
WIN_R = 15


def s(v):
    return int(round(v * K))


def rr(draw, box, r, fill):
    x0, y0, x1, y1 = box
    draw.rounded_rectangle((s(x0), s(y0), s(x1) - 1, s(y1) - 1), radius=s(r), fill=fill)


def mask_rr(box, r):
    m = Image.new("L", (s(W), s(H)), 0)
    rr(ImageDraw.Draw(m), box, r, 255)
    return m


def frame():
    img = Image.new("RGBA", (s(W), s(H)), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    # soft drop shadow under the button
    sh = Image.new("RGBA", img.size, (0, 0, 0, 0))
    rr(ImageDraw.Draw(sh), (1, 3, W - 1, H), R, (60, 30, 0, 110))
    img.alpha_composite(sh.filter(ImageFilter.GaussianBlur(s(1.5))))
    rr(d, (0, 0, W, H - 1), R, OUTLINE)
    rr(d, (3, 3, W - 3, H - 4), R - 3, RIM)
    body = (6, 6, W - 6, H - 7)
    rr(d, body, R - 6, FILL)
    # darker lower band with a gentle wave, clipped to the body
    band = Image.new("RGBA", img.size, (0, 0, 0, 0))
    bd = ImageDraw.Draw(band)
    pts = []
    for i in range(0, 101):
        x = W * i / 100
        y = H * 0.64 - 7 * (i / 100) + 4 * ((i / 100 - 0.5) ** 2) * 4
        pts.append((s(x), s(y)))
    pts += [(s(W), s(H)), (0, s(H))]
    bd.polygon(pts, fill=LOWER)
    img.paste(band, (0, 0), Image.composite(band.getchannel("A"), Image.new("L", img.size, 0), mask_rr(body, R - 6)))
    # gloss on the play section, top right of it like the stock buttons
    gx = WIN[0] - 26
    d.ellipse((s(gx - 9), s(10), s(gx + 9), s(20)), fill=HALO)
    d.ellipse((s(gx - 5), s(11.5), s(gx + 6), s(18)), fill=GLOSS)
    return img


def window(img, preview, grey):
    x0, y0, x1, y1 = WIN
    d = ImageDraw.Draw(img)
    # light rim outside the dark window edge, so the window reads as set into the button
    rr(d, (x0 - 2, y0 - 2, x1 + 2, y1 + 2), WIN_R + 2, RIM)
    rr(d, (x0, y0, x1, y1), WIN_R, OUTLINE)
    ix0, iy0, ix1, iy1 = x0 + 3, y0 + 3, x1 - 3, y1 - 3
    iw, ih = s(ix1) - s(ix0), s(iy1) - s(iy0)
    # crop the preview to the window's aspect (cover), biased slightly down to keep the birds
    src = preview.convert("RGBA")
    target = iw / ih
    sw, sh_ = src.size
    if sw / sh_ > target:
        cw = int(sh_ * target)
        cx = (sw - cw) // 2
        src = src.crop((cx, 0, cx + cw, sh_))
    else:
        ch = int(sw / target)
        cy = int((sh_ - ch) * 0.6)
        src = src.crop((0, cy, sw, cy + ch))
    src = src.resize((iw, ih), Image.LANCZOS)
    if grey:
        src = ImageEnhance.Brightness(ImageOps.grayscale(src).convert("RGBA")).enhance(0.85)
    # inner shadow along the top edge
    shade = Image.new("RGBA", (iw, ih), (0, 0, 0, 0))
    sd = ImageDraw.Draw(shade)
    for i in range(s(6)):
        a = int(90 * (1 - i / s(6)) ** 2)
        sd.line((0, i, iw, i), fill=(40, 20, 0, a))
    src.alpha_composite(shade)
    m = Image.new("L", img.size, 0)
    rr(ImageDraw.Draw(m), (ix0, iy0, ix1, iy1), WIN_R - 3, 255)
    layer = Image.new("RGBA", img.size, (0, 0, 0, 0))
    layer.paste(src, (s(ix0), s(iy0)))
    img.paste(layer, (0, 0), m)
    # small glass glint on the window's top-left
    gl = Image.new("RGBA", img.size, (0, 0, 0, 0))
    ImageDraw.Draw(gl).rounded_rectangle((s(ix0 + 6), s(iy0 + 4), s(ix0 + 40), s(iy0 + 7)), radius=s(1.5), fill=(255, 255, 255, 70))
    img.alpha_composite(gl)


def body(preview, grey):
    img = frame()
    window(img, preview, False)
    if grey:
        alpha = img.getchannel("A")
        img = ImageEnhance.Brightness(ImageOps.grayscale(img.convert("RGB"))).enhance(0.88).convert("RGBA")
        img.putalpha(alpha)
    return img.resize((W * OUT_SCALE, H * OUT_SCALE), Image.LANCZOS)


def icon():
    # The game's own white play triangle: BattleElements atlas, sprite Autobattle_Play (32x42 at x990 y377).
    atlas = Image.open(os.path.join(HERE, "..", "..", "Assets", "Texture2D", "BattleElements.png")).convert("RGBA")
    tri = atlas.crop((990, 377, 990 + 32, 377 + 42))
    return tri.resize((32 * OUT_SCALE, 42 * OUT_SCALE), Image.LANCZOS)


def main():
    preview = Image.open(os.path.join(HERE, "preview_source.png"))
    body(preview, False).save(os.path.join(OUT, "ArenaRankedPlay_Body.png"))
    body(preview, True).save(os.path.join(OUT, "ArenaRankedPlay_Body_Grey.png"))
    icon().save(os.path.join(OUT, "ArenaRankedPlay_Icon.png"))


if __name__ == "__main__":
    main()
