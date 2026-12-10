#!/usr/bin/env python3
"""Installs MainHand_BaseballGlove (+ _Clenched) on Bomb's rig (BlackBird).

- copies out/*.png into 4_BlackBird/BodyParts (a .meta copied from MainHand_PunchingGlove_01's, fresh GUID,
  kept on re-runs so references survive);
- packs both into the swap-only atlas BlackBird_Atlas_Glove(_low) (created from BlackBird_Atlas_01's templates
  and appended to BlackBird(_low).prefab by EditSheets/variant_atlas.py's ensure_atlas), with the size and
  pivot from out/pivot.json (both sprites share one box, so the swap doesn't jump).

The clench swap at run time is BaseballGlove.cs (any main hand X with an X_Clenched texture).

usage: install.py   (after baseball_glove.py)
"""
import json
import os
import re
import shutil
import sys
import uuid

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(ROOT, "EditSheets"))
import variant_atlas as va  # noqa: E402

RIG = "BlackBird"
ATLAS = "BlackBird_Atlas_Glove"
PARTS = os.path.join(ROOT, "Assets", "content", "4_Characters", "1_Birds", "4_BlackBird", "BodyParts")
NAMES = ["MainHand_BaseballGlove", "MainHand_BaseballGlove_Clenched"]
META_TEMPLATE = os.path.join(PARTS, "MainHand_PunchingGlove_01.png.meta")


def main():
    pv = json.load(open(os.path.join(HERE, "out", "pivot.json")))
    w, h = pv["size"]
    ox, oy = pv["defaultPivotOffset"]
    entries = []
    for n in NAMES:
        src = os.path.join(HERE, "out", n + ".png")
        dst = os.path.join(PARTS, n + ".png")
        shutil.copyfile(src, dst)
        if not os.path.exists(dst + ".meta"):
            meta = va.rd(META_TEMPLATE)
            va.wr(dst + ".meta", re.sub(r"^guid: \w+", "guid: " + uuid.uuid4().hex, meta, count=1, flags=re.M))
        im = Image.open(dst).convert("RGBA")
        assert im.size == (w, h), (n, im.size)
        rel = os.path.relpath(dst, ROOT).replace("Assets/content/", "Assets/Content/")
        entries.append((n, im, "{x: %d, y: %d}" % (w, h), "{x: %.8g, y: %.8g}" % (ox, oy), va.guid_of(dst), rel))

    paths = va.ensure_atlas(RIG, ATLAS)
    side, pos = va.shelf([e[1].size for e in entries])
    for res, scale in (("HR", 1), ("LR", 2)):
        asset, tex = paths[res]
        W = side // scale
        sheet = Image.new("RGBA", (W, W), (0, 0, 0, 0))
        uvs, gu, sz, pvl, nm, pa = [], [], [], [], [], []
        for (name, im, size_line, piv, g, rel), (x, y) in zip(entries, pos):
            b = im if scale == 1 else im.convert("RGBa").resize(((im.width + 1) // 2, (im.height + 1) // 2), Image.LANCZOS).convert("RGBA")
            px, py = x // scale, y // scale
            sheet.paste(b, (px, py))
            uvs.append("  - serializedVersion: 2\r\n    x: %.10g\r\n    y: %.10g\r\n    width: %.10g\r\n    height: %.10g\r\n"
                       % (px / W, (W - py - b.height) / W, b.width / W, b.height / W))
            gu.append("  - %s\r\n" % g)
            sz.append("  - %s\r\n" % size_line)
            pvl.append("  - %s\r\n" % piv)
            nm.append("  - %s\r\n" % name)
            pa.append("  - %s\r\n" % rel)
        sheet.save(tex)
        t = va.rd(asset)
        head = t[:t.index("  uvs:")]
        tail = t[t.index("  lastBuildID:"):]
        body = ("  uvs:\r\n" + "".join(uvs) + "  textureGUIDs:\r\n" + "".join(gu) + "  textureSizes:\r\n" + "".join(sz)
                + "  defaultPivotOffsets:\r\n" + "".join(pvl) + "  textureNames:\r\n" + "".join(nm) + "  texturePaths:\r\n" + "".join(pa))
        va.wr(asset, head + body + tail, va.nl_of(t))
    print("%s: %d sprites, %dx%d HR" % (ATLAS, len(entries), side, side))


if __name__ == "__main__":
    main()
