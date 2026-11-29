#!/usr/bin/env python3
"""Options-strip icons for the battle health bar style toggle (OptionsMgr / HealthBarStyle.cs).

  HealthBarStyle_Hidden.png     a dashed outline of a health bar (no bars in battle)
  HealthBarStyle_NoChunks.png   a plain health bar (no chunk lines)
  HealthBarStyle_Minimized.png  a health bar in 2 chunks (fewest chunks per battle, the default)
  HealthBarStyle_Classic.png    a health bar in 5 chunks (the original chunks)

Same look as the other strip icons (see ArtSource/TargetingStyleIcons/make_icons.py, whose helpers this reuses):
white shapes, a brown (153,102,0) outline and a solid brown drop shadow down-right. Chunk lines are brown.
Run from the project root:
    python3 ArtSource/HealthBarStyleIcons/make_icons.py [preview.png]
"""
import os
import sys

from PIL import Image, ImageChops, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "TargetingStyleIcons"))
import make_icons as ts  # noqa: E402

S, SS, FACE, LINE = ts.S, ts.SS, ts.FACE, ts.LINE

BAR_W, BAR_H, RADIUS = 104, 34, 11   # icon pixels
DIVIDER_W = 4


def bar_box():
    x0 = (ts.SIZE - BAR_W) / 2.0
    y0 = (ts.SIZE - BAR_H) / 2.0
    return [x0 * SS, y0 * SS, (x0 + BAR_W) * SS, (y0 + BAR_H) * SS]


def bar_icon(chunks):
    layer = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    box = bar_box()
    d.rounded_rectangle(box, RADIUS * SS, fill=FACE)
    canvas = ts.outlined(layer, ts.OUTLINE_W * SS)
    d = ImageDraw.Draw(canvas)
    for i in range(1, chunks):
        x = box[0] + (box[2] - box[0]) * i / chunks
        d.rectangle([x - DIVIDER_W * SS / 2, box[1], x + DIVIDER_W * SS / 2, box[3]], fill=LINE)
    return ts.finish(canvas)


def dashed_bar_icon():
    box = bar_box()
    thick = 9 * SS
    ring = Image.new("L", (S, S), 0)
    d = ImageDraw.Draw(ring)
    d.rounded_rectangle(box, RADIUS * SS, fill=255)
    d.rounded_rectangle([box[0] + thick, box[1] + thick, box[2] - thick, box[3] - thick], max(1, RADIUS * SS - thick), fill=0)
    # gaps: 3 along the top and bottom edges, 1 in the middle of each end
    gaps = Image.new("L", (S, S), 255)
    g = ImageDraw.Draw(gaps)
    gap = 13 * SS
    for i in range(1, 4):
        x = box[0] + (box[2] - box[0]) * i / 4
        g.rectangle([x - gap / 2, 0, x + gap / 2, S], fill=0)
    ym = (box[1] + box[3]) / 2
    g.rectangle([0, ym - gap / 2, box[0] + thick + SS, ym + gap / 2], fill=0)
    g.rectangle([box[2] - thick - SS, ym - gap / 2, S, ym + gap / 2], fill=0)
    layer = Image.new("RGBA", (S, S), FACE)
    layer.putalpha(ImageChops.multiply(ring, gaps))
    return ts.finish(ts.outlined(layer, 3 * SS))


def preview(path):
    import re
    text = open(os.path.join(ts.ROOT, "Assets", "Prefab", "GenericElements.prefab")).read()
    m = re.search(r"- name: Button_Round_SubSmall\n\s+x: (\d+)\n\s+y: (\d+)\n\s+width: (\d+)\n\s+height: (\d+)", text)
    x, y, w, h = map(int, m.groups())
    button = Image.open(ts.ATLAS).convert("RGBA").crop((x, y, x + w, y + h))
    names = [n for n, _ in ICONS]
    sheet = Image.new("RGBA", (len(names) * 100, 100), (60, 60, 60, 255))
    for i, name in enumerate(names):
        sheet.alpha_composite(button, (i * 100 + 8, 8))
        icon = Image.open(os.path.join(ts.OUT_DIR, name)).resize((66, 66), Image.LANCZOS)
        sheet.alpha_composite(icon, (i * 100 + 50 - 33, 50 - 33))
    sheet.resize((sheet.width * 3, sheet.height * 3), Image.LANCZOS).save(path)


ICONS = [
    ("HealthBarStyle_Hidden.png", dashed_bar_icon),
    ("HealthBarStyle_NoChunks.png", lambda: bar_icon(1)),
    ("HealthBarStyle_Minimized.png", lambda: bar_icon(2)),
    ("HealthBarStyle_Classic.png", lambda: bar_icon(5)),
]

if __name__ == "__main__":
    for name, make in ICONS:
        ts.save(make(), name)
    if len(sys.argv) > 1:
        preview(sys.argv[1])
