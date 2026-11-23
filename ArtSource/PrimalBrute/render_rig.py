#!/usr/bin/env python3
"""Pose the real PigBrute rig (prefab trigger frames + .anim curves, via the
Combatant Forge's bake_rig) and draw it, optionally with local override art.

Overrides let the Primal variant be checked on the animated rig before it is
packed into an atlas: base texture name -> PNG drawn in the base sprite's quad,
grown by the PNG's margins (manifest.json: name -> [L, T, R, B] extra pixels).

    python3 render_rig.py [--primal] [clip:frame ...] [-o out.png] [--scale 1.0]
"""
import json, math, os, sys
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, '..', '..'))
sys.path.insert(0, os.path.join(ROOT, 'Tools', 'CombatantForge'))
import gamedata as g  # noqa: E402

PARTS = os.path.join(HERE, 'out', 'parts')
_rig = None


def rig():
    global _rig
    if _rig is None:
        _rig = g.bake_rig('PigBrute')
    return _rig


def overrides():
    p = os.path.join(PARTS, 'manifest.json')
    if not os.path.exists(p):
        return {}
    man = json.load(open(p))
    return {name: (os.path.join(PARTS, e['file']), e['margins']) for name, e in man.items()}


def row_at(rows, frame):
    cur = None
    for r in rows:
        if r[0] <= frame:
            cur = r
    return cur


def val(track, frame, default):
    if track is None:
        return default
    if isinstance(track, list) and track and isinstance(track[0], list):
        return track[min(frame, len(track) - 1)]
    if isinstance(track, list) and track and not isinstance(track[0], list) and len(track) > 2:
        return track[min(frame, len(track) - 1)]
    return track


def pose(clip_name, frame, over=None, hide=('Shadow', 'MainHand', 'Headgear', 'Headgear_Back')):
    """[(depth, order, image, quad(x0,x1,y0,y1), world affine)] for the frame."""
    r = rig()
    clip = next(c for c in r['clips'] if c['name'] == clip_name)
    tracks = {int(k): v for k, v in clip['tracks'].items()}
    world = []
    for i, parent in enumerate(r['parents']):
        t = tracks.get(i, {})
        px, py = val(t.get('p'), frame, [0, 0])
        rot = t.get('r', 0)
        rot = rot[min(frame, len(rot) - 1)] if isinstance(rot, list) else rot
        sx, sy = val(t.get('s'), frame, [1, 1])
        a = math.radians(rot); c, s = math.cos(a), math.sin(a)
        local = (c * sx, s * sx, -s * sy, c * sy, px, py)
        if parent >= 0:
            m = world[parent]
            local = (m[0] * local[0] + m[2] * local[1], m[1] * local[0] + m[3] * local[1],
                     m[0] * local[2] + m[2] * local[3], m[1] * local[2] + m[3] * local[3],
                     m[0] * local[4] + m[2] * local[5] + m[4], m[1] * local[4] + m[3] * local[5] + m[5])
        world.append(local)
    parts = []
    for bone in r['bones']:
        if bone['sprite'] < 0 or bone['slot'] in hide:
            continue
        rows = clip['tex'].get(str(bone['node'])) or []
        row = row_at(rows, frame)
        if not row or not row[1]:
            continue
        key = row[1]; name = key.split(':', 1)[1]
        x0, y0, x1, y1 = row[3], row[4], row[5], row[6]
        if over and name in over:
            path, (L, T, R, B) = over[name]
            base = g.sprite_image(key)
            kx = (x1 - x0) / base.width; ky = (y0 - y1) / base.height
            x0, x1, y0, y1 = x0 - L * kx, x1 + R * kx, y0 + T * ky, y1 - B * ky
            im = Image.open(path).convert('RGBA')
        else:
            im = g.sprite_image(key).convert('RGBA')
        parts.append((row[2], -bone['node'], im, (x0, x1, y0, y1), world[bone['sprite']]))
    parts.sort(key=lambda p: (-p[0], p[1]))
    return parts


def draw(parts, out_size=(700, 640), scale=1.0, origin=(350, 600)):
    out = Image.new('RGBA', out_size, (0, 0, 0, 0))
    ox, oy = origin
    for _, _, im, (x0, x1, y0, y1), m in parts:
        iw, ih = im.size
        kx, ky = (x1 - x0) / iw, (y1 - y0) / ih
        L = (kx, 0, x0, 0, ky, y0)
        wa, wb, wc = m[0] * L[0] + m[2] * L[3], m[0] * L[1] + m[2] * L[4], m[0] * L[2] + m[2] * L[5] + m[4]
        wd, we, wf = m[1] * L[0] + m[3] * L[3], m[1] * L[1] + m[3] * L[4], m[1] * L[2] + m[3] * L[5] + m[5]
        a, b, c = scale * wa, scale * wb, ox + scale * wc
        d, e, f = -scale * wd, -scale * we, oy - scale * wf
        det = a * e - b * d
        if abs(det) < 1e-9:
            continue
        ia, ib, id_, ie = e / det, -b / det, -d / det, a / det
        layer = im.convert('RGBa').transform(out_size, Image.AFFINE, (ia, ib, -(ia * c + ib * f), id_, ie, -(id_ * c + ie * f)), Image.BICUBIC)
        out.alpha_composite(layer.convert('RGBA'))
    return out


def sheet(frames, primal, scale=1.0, cell=(700, 640), bg=(196, 200, 204, 255)):
    over = overrides() if primal else None
    out = Image.new('RGBA', (cell[0] * len(frames), cell[1]), bg)
    for i, spec in enumerate(frames):
        clip, _, fr = spec.partition(':')
        im = draw(pose(clip, int(fr or 0), over), cell, scale, (cell[0] // 2, cell[1] - 40))
        out.alpha_composite(im, (i * cell[0], 0))
    return out


if __name__ == '__main__':
    args = sys.argv[1:]
    primal = '--primal' in args
    out = os.path.join(HERE, 'out', 'rig.png')
    scale = 1.0
    if '-o' in args:
        out = args[args.index('-o') + 1]
    if '--scale' in args:
        scale = float(args[args.index('--scale') + 1])
    frames = [a for a in args if ':' in a and not a.startswith('-') and a != out]
    sheet(frames or ['Idle:0'], primal, scale).save(out)
    print(out)
