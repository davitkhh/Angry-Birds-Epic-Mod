#!/usr/bin/env python3
"""Side-by-side preview: crosshair vs cog, each with a target icon at in-game proportions.

The marker mesh is 85.12 units wide for the 64px texture (pulsing x1.0-1.2); the icon widget is 60x60 units in front.
usage: preview.py cog.png out.png [icon sprite name]
"""
import re
import sys

from PIL import Image

ROOT = __file__.rsplit("/ArtSource/", 1)[0] + "/Assets/"
MESH_UNITS = 85.12
ICON_UNITS = 60.0
K = 4  # output px per unit


def sprite(name):
    text = open(ROOT + "Prefab/GenericElements.prefab").read()
    m = re.search(r"- name: %s\n\s+x: (\d+)\n\s+y: (\d+)\n\s+width: (\d+)\n\s+height: (\d+)" % re.escape(name), text)
    x, y, w, h = map(int, m.groups())
    atlas = Image.open(ROOT + "Texture2D/GenericElements.png").convert("RGBA")
    return atlas.crop((x, y, x + w, y + h))


def panel(marker, icon, scale):
    size = int(MESH_UNITS * 1.3 * K)
    out = Image.new("RGBA", (size, size), (90, 120, 150, 255))
    m = marker.resize((int(MESH_UNITS * scale * K),) * 2, Image.BILINEAR)
    out.alpha_composite(m, ((size - m.width) // 2, (size - m.height) // 2))
    i = icon.resize((int(ICON_UNITS * K),) * 2, Image.BILINEAR)
    out.alpha_composite(i, ((size - i.width) // 2, (size - i.height) // 2))
    return out


def main():
    cog = Image.open(sys.argv[1]).convert("RGBA")
    cross = Image.open(ROOT + "Texture2D/Curse_ForceTarget.png").convert("RGBA")
    icon = sprite(sys.argv[3] if len(sys.argv) > 3 else "Target_RedBird")
    tiles = [panel(cross, icon, 1.0), panel(cog, icon, 1.0), panel(cog, icon, 1.2),
             panel(cog, Image.new("RGBA", icon.size), 1.0)]
    w = tiles[0].width
    sheet = Image.new("RGBA", (w * len(tiles), w))
    for n, t in enumerate(tiles):
        sheet.paste(t, (n * w, 0))
    big = cog.resize((512, 512), Image.NEAREST)
    bg = Image.new("RGBA", big.size, (60, 60, 60, 255))
    bg.alpha_composite(big)
    full = Image.new("RGBA", (sheet.width, sheet.height + 512), (30, 30, 30, 255))
    full.paste(sheet, (0, 0))
    full.paste(bg, (0, sheet.height))
    full.save(sys.argv[2])


if __name__ == "__main__":
    main()
