#!/usr/bin/env python3
"""Installs MainHand_Baseball on Bomb's rig (BlackBird), like ArtSource/BaseballGlove/install.py.

- copies out/Baseball_72.png to 4_BlackBird/BodyParts/MainHand_Baseball.png (a .meta copied from MainHand_Bomb_08's,
  fresh GUID, kept on re-runs so references survive);
- packs it into the swap-only atlas BlackBird_Atlas_Baseball(_low) (created from BlackBird_Atlas_01's templates and
  appended to BlackBird(_low).prefab by EditSheets/variant_atlas.py's ensure_atlas). The pivot (the hand) is GRIP
  radii left of the ball's centre at its middle height, so Bomb holds the ball out from his body (his bombs' pivots
  are at their sprite's left edge);
- writes the inventory icon prefab BirdEquipment/MainHand/4_BlackBird/MainHand_Baseball.prefab (from the glove's,
  ArtSource/BaseballGlove) and registers it in Root.unity's CharacterHighResAndEquipmentAssetProvider list
  (next to MainHand_BaseballGlove), which InventoryItemSlot instantiates by the item's asset name.

usage: python3 baseball.py 72 && python3 install.py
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
ATLAS = "BlackBird_Atlas_Baseball"
PARTS = os.path.join(ROOT, "Assets", "content", "4_Characters", "1_Birds", "4_BlackBird", "BodyParts")
NAME = "MainHand_Baseball"
SRC = os.path.join(HERE, "out", "Baseball_72")
META_TEMPLATE = os.path.join(PARTS, "MainHand_Bomb_08.png.meta")
GRIP = 1.5    # pivot (the hand) this far left of the ball's centre, in radii: >1 holds it out past the hand


def main():
    info = json.load(open(SRC + ".json"))
    w, h = info["size"]
    cx, cy = info["center"]
    px, py = cx - info["radius"] * GRIP, cy
    ox, oy = px / w - 0.5, 0.5 - py / h
    dst = os.path.join(PARTS, NAME + ".png")
    shutil.copyfile(SRC + ".png", dst)
    if not os.path.exists(dst + ".meta"):
        meta = va.rd(META_TEMPLATE)
        va.wr(dst + ".meta", re.sub(r"^guid: \w+", "guid: " + uuid.uuid4().hex, meta, count=1, flags=re.M))
    im = Image.open(dst).convert("RGBA")
    rel = os.path.relpath(dst, ROOT).replace("Assets/content/", "Assets/Content/")
    entries = [(NAME, im, "{x: %d, y: %d}" % (w, h), "{x: %.8g, y: %.8g}" % (ox, oy), va.guid_of(dst), rel)]

    paths = va.ensure_atlas(RIG, ATLAS)
    side, pos = va.shelf([e[1].size for e in entries])
    for res, scale in (("HR", 1), ("LR", 2)):
        asset, tex = paths[res]
        W = side // scale
        sheet = Image.new("RGBA", (W, W), (0, 0, 0, 0))
        uvs, gu, sz, pvl, nm, pa = [], [], [], [], [], []
        for (name, img, size_line, piv, g, r), (x, y) in zip(entries, pos):
            b = img if scale == 1 else img.convert("RGBa").resize(((img.width + 1) // 2, (img.height + 1) // 2), Image.LANCZOS).convert("RGBA")
            qx, qy = x // scale, y // scale
            sheet.paste(b, (qx, qy))
            uvs.append("  - serializedVersion: 2\r\n    x: %.10g\r\n    y: %.10g\r\n    width: %.10g\r\n    height: %.10g\r\n"
                       % (qx / W, (W - qy - b.height) / W, b.width / W, b.height / W))
            gu.append("  - %s\r\n" % g)
            sz.append("  - %s\r\n" % size_line)
            pvl.append("  - %s\r\n" % piv)
            nm.append("  - %s\r\n" % name)
            pa.append("  - %s\r\n" % r)
        sheet.save(tex)
        t = va.rd(asset)
        head = t[:t.index("  uvs:")]
        tail = t[t.index("  lastBuildID:"):]
        body = ("  uvs:\r\n" + "".join(uvs) + "  textureGUIDs:\r\n" + "".join(gu) + "  textureSizes:\r\n" + "".join(sz)
                + "  defaultPivotOffsets:\r\n" + "".join(pvl) + "  textureNames:\r\n" + "".join(nm) + "  texturePaths:\r\n" + "".join(pa))
        va.wr(asset, head + body + tail, va.nl_of(t))
    print("%s: %s %dx%d, pivot offset (%.4f, %.4f), atlas %dx%d HR" % (ATLAS, NAME, w, h, ox, oy, side, side))
    icon(w, h)


ICONS = os.path.join(ROOT, "Assets", "Resources", "Prefabs", "0_Generic", "1_Interface", "BirdEquipment", "MainHand", "4_BlackBird")
ICON_TEMPLATE = "MainHand_BaseballGlove"
ICON_SCALE = 1.0      # the ball at 83 px is about the size of the bomb icons (99x118 at 0.8)
ICON_ANGLE = -20.0    # a slight tilt, like the other icons (its loose thread then points up-right)


def icon(w, h):
    """Inventory icon prefab + its asset-provider entry in Root.unity."""
    import math
    src = os.path.join(ICONS, ICON_TEMPLATE + ".prefab")
    dst = os.path.join(ICONS, NAME + ".prefab")
    t = va.rd(src)
    glove_atlas = va.guid_of(os.path.join(ROOT, "Assets", "MonoBehaviour", "BlackBird_Atlas_Glove.asset"))
    glove_mat = va.guid_of(os.path.join(ROOT, "Assets", "Material", "BlackBird_Atlas_Glove_0.mat"))
    atlas = va.guid_of(os.path.join(ROOT, "Assets", "MonoBehaviour", ATLAS + ".asset"))
    mat = va.guid_of(os.path.join(ROOT, "Assets", "Material", ATLAS + "_0.mat"))
    assert t.count(glove_atlas) == 1 and t.count(glove_mat) == 1
    t = t.replace(glove_atlas, atlas).replace(glove_mat, mat).replace(ICON_TEMPLATE, NAME)
    t = re.sub(r"m_Width: \d+", "m_Width: %d" % w, t)
    t = re.sub(r"m_Height: \d+", "m_Height: %d" % h, t)
    # the sprite's transform (the one with a z rotation hint): tilt and scale
    a = math.radians(ICON_ANGLE) / 2
    t = re.sub(r"m_LocalRotation: \{x: 0, y: 0, z: (?!0,)[-\d.e]+, w: [-\d.e]+\}",  # the sprite, not the identity root
              
               "m_LocalRotation: {x: 0, y: 0, z: %.8g, w: %.8g}" % (math.sin(a), math.cos(a)), t)
    t = re.sub(r"m_LocalScale: \{x: 0\.45, y: 0\.45, z: 1\}", "m_LocalScale: {x: %g, y: %g, z: 1}" % (ICON_SCALE, ICON_SCALE), t)
    t = re.sub(r"m_LocalEulerAnglesHint: \{x: 0, y: 0, z: [-\d.]+\}", "m_LocalEulerAnglesHint: {x: 0, y: 0, z: %g}" % ICON_ANGLE, t)
    va.wr(dst, t, va.nl_of(t))
    if not os.path.exists(dst + ".meta"):
        meta = va.rd(src + ".meta")
        va.wr(dst + ".meta", re.sub(r"^guid: \w+", "guid: " + uuid.uuid4().hex, meta, count=1, flags=re.M))
    root = os.path.join(ROOT, "Assets", "Scenes", "Root.unity")
    r = va.rd(root)
    if "  - NameId: %s\n" % NAME not in r.replace("\r\n", "\n"):
        nl = va.nl_of(r)
        anchor = "  - NameId: %s%s" % (ICON_TEMPLATE, nl)
        i = r.index(anchor)
        j = r.index("  - NameId: ", i + len(anchor))
        block = r[i:j].replace(ICON_TEMPLATE, NAME)
        va.wr(root, r[:j] + block + r[j:])
        print("registered", NAME, "in Root.unity")
    print("icon", os.path.relpath(dst, ROOT))


if __name__ == "__main__":
    main()
