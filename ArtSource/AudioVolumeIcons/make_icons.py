#!/usr/bin/env python3
"""Art for the separate music / sound volume controls (AudioVolumePopup.cs).

  Music_On.png            two beamed eighth notes (the music button, music playing)
  Music_Off.png           the notes with a cross on the left, like the atlas' Sound_Off speaker
  AudioSlider_Track.png   the slider's empty groove (dark, brown rim)
  AudioSlider_Fill.png    the same groove filled with the GUI's bar blue (XPBar_Fill); the game crops it from the left (UITexture.uvRect)
  AudioSlider_Knob.png    the round handle (white, brown outline + shadow like the strip icons)
  AudioPopup_Body.png     the popup's pill-shaped body, white: the game tints it like the options strip (black, 2/3)

The icons share the strip icons' look (ArtSource/TargetingStyleIcons/make_icons.py helpers): white shapes, a brown
(153,102,0) outline and a solid brown drop shadow down-right. The speaker icons stay the atlas' Sound_On / Sound_Off.
Slider pieces and body are drawn at twice their UI size.
Run from the project root:
    python3 ArtSource/AudioVolumeIcons/make_icons.py [preview.png]
"""
import os
import sys

from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "TargetingStyleIcons"))
import make_icons as ts  # noqa: E402

S, SS, FACE, LINE = ts.S, ts.SS, ts.FACE, ts.LINE
OUT_DIR = ts.OUT_DIR

# UI sizes (AudioVolumePopup.cs); textures are twice this
TRACK_W, TRACK_H = 200, 24
KNOB = 44
BODY_W, BODY_H = 356, 76   # AudioVolumePopup.Build: 12 + 84 + 24 + 200 + 24 + 12
SCALE = 2


def note_layer(offset_x=0, extra_w=0):
    """Two beamed eighth notes, white, on an (S + extra_w * SS) x S layer (icon pixels * SS)."""
    u = SS
    layer = Image.new("RGBA", (S + extra_w * SS, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    stem_w = 11
    heads = [(34 + offset_x, 92), (84 + offset_x, 82)]   # head centres (icon pixels), the right one higher
    head_rx, head_ry = 18, 13
    beam_drop = 10   # the beam slopes like the heads
    beam_h = 17
    top_left = 22
    for i, (cx, cy) in enumerate(heads):
        head = Image.new("L", layer.size, 0)
        hd = ImageDraw.Draw(head)
        hd.ellipse([(cx - head_rx) * u, (cy - head_ry) * u, (cx + head_rx) * u, (cy + head_ry) * u], fill=255)
        head = head.rotate(20, resample=Image.BICUBIC, center=(cx * u, cy * u))
        layer.paste(FACE, (0, 0), head)
        # stem on the head's right side up to the beam
        sx = cx + head_rx - stem_w
        top = top_left if i == 0 else top_left - beam_drop
        d.rectangle([sx * u, top * u, (sx + stem_w) * u, (cy - 2) * u], fill=FACE)
    # the beam joins the stem tops
    x0 = heads[0][0] + head_rx - stem_w
    x1 = heads[1][0] + head_rx
    d.polygon([(x0 * u, top_left * u), (x1 * u, (top_left - beam_drop) * u),
               (x1 * u, (top_left - beam_drop + beam_h) * u), (x0 * u, (top_left + beam_h) * u)], fill=FACE)
    return layer


def music_on():
    return ts.finish(ts.outlined(note_layer(4), ts.OUTLINE_W * SS))


def music_off():
    # wider than the icon: save() shrinks the whole drawing back into it
    layer = note_layer(44, extra_w=56)
    d = ImageDraw.Draw(layer)
    # a cross on the left, the same weight as Sound_Off's
    u = SS
    cx, cy, r, w = 24, 64, 13, 11
    ts.thick_line(d, ((cx - r) * u, (cy - r) * u), ((cx + r) * u, (cy + r) * u), w * u, FACE)
    ts.thick_line(d, ((cx - r) * u, (cy + r) * u), ((cx + r) * u, (cy - r) * u), w * u, FACE)
    return ts.finish(ts.outlined(layer, ts.OUTLINE_W * SS))


def pill(w, h, fill, outline=None, outline_w=0):
    """A rounded bar of w x h texture pixels (drawn 4x supersampled)."""
    k = 4
    img = Image.new("RGBA", (w * k, h * k), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    if outline is not None:
        d.rounded_rectangle([0, 0, w * k - 1, h * k - 1], h * k / 2, fill=outline)
        o = outline_w * k
        d.rounded_rectangle([o, o, w * k - 1 - o, h * k - 1 - o], (h * k - 2 * o) / 2, fill=fill)
    else:
        d.rounded_rectangle([0, 0, w * k - 1, h * k - 1], h * k / 2, fill=fill)
    return img.resize((w, h), Image.LANCZOS)


def track():
    w, h = TRACK_W * SCALE, TRACK_H * SCALE
    img = pill(w, h, (58, 38, 6, 255), LINE, 4)
    # inner shade: darker at the top, like a groove
    shade = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    sd = ImageDraw.Draw(shade)
    sd.rounded_rectangle([6, 6, w - 7, h // 2], h // 4, fill=(0, 0, 0, 70))
    shade = shade.filter(ImageFilter.GaussianBlur(3))
    mask = img.split()[3]
    out = img.copy()
    out.alpha_composite(shade)
    out.putalpha(mask)
    return out


# the GUI's bar blue (GenericElements atlas XPBar_Fill / InfoOverlay_ChargeBar_Fill): light top half, deeper bottom half
BAR_BLUE_TOP = (136, 204, 255, 255)
BAR_BLUE_BOTTOM = (68, 187, 255, 255)


def fill():
    w, h = TRACK_W * SCALE, TRACK_H * SCALE
    img = pill(w, h, BAR_BLUE_BOTTOM, LINE, 4)
    top = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    ImageDraw.Draw(top).rectangle([0, 0, w, h // 2 - 1], fill=BAR_BLUE_TOP)
    # only inside the rim: the inner pill's alpha
    inner = pill(w, h, (255, 255, 255, 255), (0, 0, 0, 0), 4).split()[3]
    top.putalpha(Image.composite(top.split()[3], Image.new("L", (w, h), 0), inner))
    out = img.copy()
    out.alpha_composite(top)
    return out


def knob():
    """Concentric circles (shadow, brown rim, white face): a dilated outline would square off the circle's edges."""
    size = KNOB * SCALE
    k = 4
    big = size * k
    img = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    rim = ts.OUTLINE_W * SCALE * k
    sx, sy = 2 * SCALE * k, 3 * SCALE * k          # shadow offset, down-right like the icons'
    r = big / 2.0 - max(sx, sy) - 2 * k            # rim radius, leaving room for the shadow
    c = big / 2.0 - sx / 2.0
    d.ellipse([c - r + sx, c - r + sy, c + r + sx, c + r + sy], fill=LINE)
    d.ellipse([c - r, c - r, c + r, c + r], fill=LINE)
    d.ellipse([c - r + rim, c - r + rim, c + r - rim, c + r - rim], fill=FACE)
    return img.resize((size, size), Image.LANCZOS)


def body():
    return pill(BODY_W * SCALE, BODY_H * SCALE, (255, 255, 255, 255))


ICON_MARGIN = 6   # icon pixels kept clear on every side


def save_icon(img, name):
    """Like ts.save, but the drawing is fitted inside a margin instead of touching the texture's edges."""
    content = img.crop(img.getbbox())
    room = S - 2 * ICON_MARGIN * SS
    if max(content.size) > room:
        k = room / float(max(content.size))
        content = content.resize((int(content.width * k), int(content.height * k)), Image.LANCZOS)
    centred = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    centred.alpha_composite(content, ((S - content.width) // 2, (S - content.height) // 2))
    path = os.path.join(OUT_DIR, name)
    centred.resize((ts.SIZE, ts.SIZE), Image.LANCZOS).save(path)
    print("wrote", path)


def save_plain(img, name):
    path = os.path.join(OUT_DIR, name)
    img.save(path)
    print("wrote", path)


def preview(path):
    """The popup as the game lays it out (AudioVolumePopup.Build), on a grey background, at 2x."""
    k = SCALE
    sheet = Image.new("RGBA", (BODY_W * k + 80, BODY_H * k + 220), (110, 120, 90, 255))
    b = body()
    tint = Image.new("RGBA", b.size, (0, 0, 0, 0))
    tint.putalpha(b.split()[3].point(lambda v: v * 2 // 3))
    sheet.alpha_composite(tint, (40, 40))
    import re
    text = open(os.path.join(ts.ROOT, "Assets", "Prefab", "GenericElements.prefab")).read()
    m = re.search(r"- name: Button_Round_SubSmall\n\s+x: (\d+)\n\s+y: (\d+)\n\s+width: (\d+)\n\s+height: (\d+)", text)
    x, y, w, h = map(int, m.groups())
    button = Image.open(ts.ATLAS).convert("RGBA").crop((x, y, x + w, y + h)).resize((w * k, h * k), Image.LANCZOS)
    cy = 40 + BODY_H * k // 2
    left = 40 + 12 * k
    sheet.alpha_composite(button, (left, cy - button.height // 2))
    icon = Image.open(os.path.join(OUT_DIR, "Music_On.png")).resize((50 * k, 50 * k), Image.LANCZOS)
    sheet.alpha_composite(icon, (left + button.width // 2 - icon.width // 2, cy - icon.height // 2))
    tx = left + 84 * k + 14 * k
    t = track()
    f = fill()
    sheet.alpha_composite(t, (tx, cy - t.height // 2))
    value = 0.65
    fw = int(f.width * value)
    sheet.alpha_composite(f.crop((0, 0, fw, f.height)), (tx, cy - f.height // 2))
    kn = knob()
    sheet.alpha_composite(kn, (tx + fw - kn.width // 2, cy - kn.height // 2))
    # the off icon below
    off = Image.open(os.path.join(OUT_DIR, "Music_Off.png")).resize((50 * k, 50 * k), Image.LANCZOS)
    sheet.alpha_composite(button, (left, 40 + BODY_H * k + 30))
    sheet.alpha_composite(off, (left + button.width // 2 - off.width // 2, 40 + BODY_H * k + 30 + button.height // 2 - off.height // 2))
    sheet.save(path)


if __name__ == "__main__":
    save_icon(music_on(), "Music_On.png")
    save_icon(music_off(), "Music_Off.png")
    save_plain(track(), "AudioSlider_Track.png")
    save_plain(fill(), "AudioSlider_Fill.png")
    save_plain(knob(), "AudioSlider_Knob.png")
    save_plain(body(), "AudioPopup_Body.png")
    if len(sys.argv) > 1:
        preview(sys.argv[1])
