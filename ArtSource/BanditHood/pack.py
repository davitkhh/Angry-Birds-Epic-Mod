"""Packs the bandit rogue headgear into the swap-only MinionPig_Atlas_05 (HR 512) / _05_low (LR) and adds the atlases
to MinionPig(_low).prefab.
  Headgear_Bandit / Headgear_BanditWindy        <- out/*.png from hair.py (hood + mask + white hair)
  Headgear_Bandit_Back / Headgear_BanditWindy_Back <- out/*_Back.png from hair.py (black hood inside + far-side locks)
Pivots come from out/pivots.json (hair.py keeps Headgear_Rogue's / Headgear_Rogue_Back's bone points through padding).
GUIDs are kept in guids.json so re-packing after art changes keeps every reference. Run: python3 hair.py && python3 pack.py
"""
import json
import math
import os
import re
import shutil
import uuid

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, '..', '..'))
BODYPARTS = 'Assets/content/4_Characters/2_Pigs/1_MinionPig/BodyParts'
ATLAS = 'MinionPig_Atlas_05'
HR_SIZE = 512
PAD = 2
def entries():
    """Front and back textures + pivots exactly as hair.py wrote them (out/*.png, out/pivots.json)."""
    pivots = json.load(open(os.path.join(HERE, 'out', 'pivots.json')))
    out = []
    for name in ('Headgear_Bandit', 'Headgear_BanditWindy'):
        for tex in (name, name + '_Back'):
            im = Image.open(os.path.join(HERE, 'out', tex + '.png')).convert('RGBA')
            out.append((tex, im, tuple(pivots[tex])))
    return out


def rp(*p):
    return os.path.join(ROOT, *p)


def read(p):
    return open(rp(p), newline='').read()


def write_crlf(p, text):
    text = text.replace('\r\n', '\n').replace('\n', '\r\n')
    with open(rp(p), 'w', newline='') as f:
        f.write(text)


def guids():
    path = os.path.join(HERE, 'guids.json')
    g = json.load(open(path)) if os.path.exists(path) else {}

    def get(key):
        if key not in g:
            g[key] = uuid.uuid4().hex
            json.dump(g, open(path, 'w'), indent=1)
        return g[key]
    return get


def pack(sizes):
    """Shelf packer, tallest first. Returns {name: (x, y)} in HR px, top-left origin."""
    order = sorted(sizes, key=lambda n: -sizes[n][1])
    x = y = shelf = 0
    pos = {}
    for n in order:
        w, h = sizes[n]
        if x + w > HR_SIZE:
            x, y, shelf = 0, y + shelf + PAD, 0
        pos[n] = (x, y)
        x += w + PAD
        shelf = max(shelf, h)
    assert y + shelf <= HR_SIZE, 'atlas overflow'
    return pos


def main():
    gid = guids()
    ENTRIES = entries()
    images, src_guids = {}, {}
    meta_tpl = read(BODYPARTS + '/Headgear_Rogue.png.meta')
    for name, im, _ in ENTRIES:
        images[name] = im
        im.save(rp(BODYPARTS, name + '.png'))
        write_crlf(BODYPARTS + '/' + name + '.png.meta',
                   re.sub(r'guid: [0-9a-f]{32}', 'guid: ' + gid('src:' + name), meta_tpl, count=1))
        src_guids[name] = gid('src:' + name)
    sizes = {n: im.size for n, im in images.items()}
    pos = pack(sizes)
    hr = Image.new('RGBA', (HR_SIZE, HR_SIZE), (0, 0, 0, 0))
    lr = Image.new('RGBa', (HR_SIZE // 2, HR_SIZE // 2), (0, 0, 0, 0))
    for n, im in images.items():
        x, y = pos[n]
        hr.alpha_composite(im, (x, y))
        w, h = im.size
        small = im.convert('RGBa').resize((math.ceil(w / 2), math.ceil(h / 2)), Image.LANCZOS)
        lr.paste(small, (x // 2, y // 2))
    hr.save(rp('Assets/Texture2D', ATLAS + '_HR.png'))
    lr.convert('RGBA').save(rp('Assets/Texture2D', ATLAS + '_LR.png'))

    # atlas textures, materials, atlas assets (templates: the swap-only MoustachePig_Atlas_03)
    tex_meta = read('Assets/Texture2D/MoustachePig_Atlas_03_HR.png.meta')
    for res in ('HR', 'LR'):
        write_crlf('Assets/Texture2D/%s_%s.png.meta' % (ATLAS, res),
                   re.sub(r'guid: [0-9a-f]{32}', 'guid: ' + gid('tex:' + res), tex_meta, count=1))
    for mat, res, src in ((ATLAS + '_0', 'HR', 'MoustachePig_Atlas_03_0'), (ATLAS, 'LR', 'MoustachePig_Atlas_03')):
        text = read('Assets/Material/%s.mat' % src)
        text = text.replace('m_Name: ' + src, 'm_Name: ' + mat)
        text = re.sub(r'(m_Texture: \{fileID: 2800000, guid: )[0-9a-f]{32}', r'\g<1>' + gid('tex:' + res), text)
        write_crlf('Assets/Material/%s.mat' % mat, text)
        mmeta = read('Assets/Material/%s.mat.meta' % src)
        write_crlf('Assets/Material/%s.mat.meta' % mat, re.sub(r'guid: [0-9a-f]{32}', 'guid: ' + gid('mat:' + res), mmeta, count=1))

    names = [n for n, _, _ in ENTRIES]
    pivots = {n: p for n, _, p in ENTRIES}
    for asset, res, scale, src in ((ATLAS, 'HR', 1, 'MoustachePig_Atlas_03'), (ATLAS + '_low', 'LR', 2, 'MoustachePig_Atlas_03_low')):
        text = read('Assets/MonoBehaviour/%s.asset' % src).replace('\r\n', '\n')
        head = text[:text.index('  uvs:\n')]
        tail = text[text.index('  lastBuildID:'):]
        head = re.sub(r'm_Name: .*', 'm_Name: ' + asset, head)
        head = re.sub(r'(material: \{fileID: 2100000, guid: )[0-9a-f]{32}', r'\g<1>' + gid('mat:' + res), head)
        size = HR_SIZE // scale
        body = '  uvs:\n'
        for n in names:
            x, y = pos[n]
            w, h = sizes[n]
            x, y, w, h = x // scale, y // scale, math.ceil(w / scale), math.ceil(h / scale)
            body += '  - serializedVersion: 2\n    x: %s\n    y: %s\n    width: %s\n    height: %s\n' % (
                x / size, (size - y - h) / size, w / size, h / size)
        body += '  textureGUIDs:\n' + ''.join('  - %s\n' % src_guids[n] for n in names)
        body += '  textureSizes:\n' + ''.join('  - {x: %d, y: %d}\n' % sizes[n] for n in names)
        body += '  defaultPivotOffsets:\n' + ''.join('  - {x: %.7g, y: %.7g}\n' % pivots[n] for n in names)
        body += '  textureNames:\n' + ''.join('  - %s\n' % n for n in names)
        body += '  texturePaths:\n' + ''.join('  - Assets/Content/4_Characters/2_Pigs/1_MinionPig/BodyParts/%s.png\n' % n for n in names)
        write_crlf('Assets/MonoBehaviour/%s.asset' % asset, head + body + tail)
        ameta = read('Assets/MonoBehaviour/%s.asset.meta' % src)
        write_crlf('Assets/MonoBehaviour/%s.asset.meta' % asset, re.sub(r'guid: [0-9a-f]{32}', 'guid: ' + gid('atlas:' + res), ameta, count=1))

    # add the atlases to the rig prefabs' textureAtlases
    for prefab, res in (('MinionPig', 'HR'), ('MinionPig_low', 'LR')):
        p = 'Assets/Resources/Prefabs/4_Characters/8_Base/%s.prefab' % prefab
        text = read(p)
        ref = '  - {fileID: 11400000, guid: %s, type: 2}' % gid('atlas:' + res)
        if ref in text:
            continue
        nl = '\r\n' if '\r\n' in text[:2000] else '\n'
        i = text.index('  textureAtlases:' + nl)
        j = text.index('  mAnimationClips:', i)
        text = text[:j] + ref + nl + text[j:]
        with open(rp(p), 'w', newline='') as f:
            f.write(text)
    print('packed', {n: pos[n] for n in names})


if __name__ == '__main__':
    main()
