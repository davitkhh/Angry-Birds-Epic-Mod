"""Fuse spark: a lit fuse's spark (the PigBomb's own red/yellow stars) on a slot's art, animated as the PigBomb's Idle
clip animates it (game: FuseSpark.cs; the grilled corn dynamite's config comes from ArtSource/GrilledCorn/grilled_corn.py).

In the Forge the spark is a layer of its own kind in a slot's stack ({'kind': 'spark', ...}); it is never baked into the
slot's texture. Upload writes it to Assets/Resources/FuseSparkConfig.json as an entry matched by the slot's texture name,
with the tip in the slot sprite's local space ("local", the way bells write ringCentre). The game draws the spark in front
of the whole character, so its own art never hides it; the slot's layers above the spark are baked into a "cover"
(Assets/Resources/ForgeSparks/) drawn only over the spark's pixels (stencil), as bells do. One spark per slot: the game
keeps one FuseSpark per slot.

The file's other entries (art with a hand-made spark, like MainHand_GrilledCornDynamite_NoSpark) are the presets the
Forge gives a spark layer that follows that art; a "_NoSpark" texture also matches the same art without that suffix.

A spark layer:
  uid, kind 'spark', src 'spark:icon' (the library tile's picture), name, hidden,
  follow    uid of the art layer in the same slot the spark sits on (the tip is in its space); none = the spark layer's
            own tx/ty/rot/sx/sy/shear (w/h/pivot of the tile picture)
  tip       [x, y] the fuse tip in that art's space (from its centre, y up)
  scale     the spark's size: sprite units per pixel of the PigBomb's FX textures (the corn dynamite's is 0.42)
"""
import json
import os
import re

from PIL import Image

import gamedata as g

CONFIG = os.path.join(g.ASSETS, 'Resources', 'FuseSparkConfig.json')
SCRIPT = os.path.join(g.ASSETS, 'Scripts', 'Assembly-CSharp', 'FuseSpark.cs')
COVER_DIR = os.path.join(g.ASSETS, 'Resources', 'ForgeSparks')
SPRITE_KEY = 'spark:icon'
DEFAULT_SCALE = 0.42
KEY_ARRAYS = ('OuterScaleKeys', 'OuterRotationKeys', 'InnerImageScaleKeys')


def is_spark(layer):
    return (layer or {}).get('kind') == 'spark'


def _read():
    try:
        with open(CONFIG, encoding='utf-8') as f:
            return json.load(f)
    except (OSError, ValueError):
        return {}


def _fx_path(which):
    data = _read()
    rel = data.get(which) or ('FuseSpark/FX_Outer' if which == 'outer' else 'FuseSpark/FX_Inner')
    return os.path.join(g.ASSETS, 'Resources', rel + '.png')


def _clip():
    """PigBomb's Idle keys, read from FuseSpark.cs so the preview always matches the game."""
    with open(SCRIPT, encoding='utf-8') as f:
        text = f.read()
    out = {}
    for name in KEY_ARRAYS:
        m = re.search(r'\b%s\s*=\s*\{([^}]*)\}' % name, text)
        out[name] = [float(v.strip().rstrip('fF')) for v in m.group(1).split(',') if v.strip()] if m else []
    fps = re.search(r'ClipFps\s*=\s*([\d.]+)', text)
    frames = re.search(r'ClipFrames\s*=\s*([\d.]+)', text)
    return {'fps': float(fps.group(1)) if fps else 24.0, 'frames': float(frames.group(1)) if frames else 59.0,
            'outerScale': out['OuterScaleKeys'], 'outerRotation': out['OuterRotationKeys'], 'innerScale': out['InnerImageScaleKeys']}


def presets():
    """Art with a spark the game already knows (non-Forge entries): [{art, tip (texture px, y down), size, scale}]."""
    out = []
    for e in _read().get('entries') or []:
        if e.get('forge') or not e.get('texture') or not e.get('tip') or not e.get('size'):
            continue
        names = {e['texture'], re.sub(r'_NoSpark$', '', e['texture'])}
        for art in sorted(names):
            out.append({'art': art, 'slot': e.get('slot', 'MainHand'), 'tip': e['tip'], 'size': e['size'], 'scale': e.get('scale', DEFAULT_SCALE)})
    return out


def preview_config():
    """What the Forge's preview needs to draw the spark as the game does."""
    sizes = {}
    for which in ('outer', 'inner'):
        try:
            with Image.open(_fx_path(which)) as im:
                sizes[which] = list(im.size)
        except OSError:
            sizes[which] = [0, 0]
    return {'clip': _clip(), 'outer': sizes['outer'], 'inner': sizes['inner'], 'presets': presets(), 'scale': DEFAULT_SCALE}


def sprite_image(name):
    if name in ('outer', 'inner'):
        return Image.open(_fx_path(name)).convert('RGBA')
    return icon_image()


def icon_image():
    """The library tile and layer thumbnail: the spark at rest (Idle frame 0: the outer star squashed to 1 x 0.7)."""
    outer = Image.open(_fx_path('outer')).convert('RGBA')
    inner = Image.open(_fx_path('inner')).convert('RGBA')
    w, h = 120, 120
    out = Image.new('RGBA', (w, h), (0, 0, 0, 0))
    k = 1.15
    o = outer.resize((int(outer.width * k), int(outer.height * k * 0.7)), Image.LANCZOS)
    i = inner.resize((int(inner.width * k), int(inner.height * k * 0.7)), Image.LANCZOS)
    out.alpha_composite(o, ((w - o.width) // 2, (h - o.height) // 2))
    out.alpha_composite(i, ((w - i.width) // 2, (h - i.height) // 2))
    return out


def library_items():
    return [{'id': '%s/spark/Fuse_Spark' % side, 'side': side, 'rig': '', 'name': 'Fuse_Spark', 'cat': 'Feature', 'group': 'Spark', 'spark': True,
             'parts': {'front': {'key': SPRITE_KEY, 'name': 'Fuse spark', 'w': 120, 'h': 120, 'pivot': [0, 0]}}} for side in ('bird', 'pig')]


def decorate(items):
    """Gives library art that has a lit fuse (FuseSparkConfig presets) its spark, so dropping it brings a Fuse spark."""
    known = {p['art']: p for p in presets()}
    for item in items:
        front = (item.get('parts') or {}).get('front') or {}
        if item.get('spark') is not True and front.get('name') in known:
            item['spark'] = known[front['name']]
    return items


# ------------------------------------------------------------------------------ upload

def slot_entries(texture, slot_key, slot, log):
    """[(entry, cover image or None)] for each shown spark layer in the slot, bottom first ("order" 0, 1, ...): the game
    draws each one over the ones below it, and each one's cover is the slot's art layers above it."""
    if not slot or slot.get('hidden'):
        return []
    import publish
    layers = slot.get('layers') or []
    out = []
    for n, layer in enumerate(l for l in layers if is_spark(l) and not l.get('hidden')):
        followed = next((l for l in layers if l.get('uid') == layer.get('follow') and not l.get('kind')), None)
        a, b, d, e, cx, cy = publish._layer_affine(followed or layer)
        tx, ty = (float(v) for v in (layer.get('tip') or [0, 0]))
        local = [round(a * tx + b * ty + cx, 3), round(d * tx + e * ty + cy, 3)]
        try:
            scale = float(layer.get('scale', DEFAULT_SCALE))
        except (TypeError, ValueError):
            scale = DEFAULT_SCALE
        entry = {'forge': True, 'texture': texture, 'items': [], 'slot': slot_key, 'local': local, 'scale': round(scale, 4), 'cover': '', 'coverPivot': [0, 0],
                 'order': n}
        i = layers.index(layer)
        above = [l for l in layers[i + 1:] if not l.get('kind') and not l.get('hidden')]
        cover = None
        if above:
            cover, pivot = publish.bake_layers(above)
            entry['coverPivot'] = [round(pivot[0], 6), round(pivot[1], 6)]
        out.append((entry, cover))
    return out


def project_entries(project, names, log):
    """names: slot key -> the texture name upload gives it."""
    out = []
    for key, slot in (project.get('slots') or {}).items():
        if key in names:
            out += slot_entries(names[key], key, slot, log)
    return out


def _owned(texture, base):
    import publish
    return texture == base or any(texture == base + s for s in list(publish.GEAR_TEXTURE.values()) + ['_Arrow']) or texture.startswith(base + '__')


def write(bases, entries, log):
    """Replaces every Forge entry of the textures named after these asset bases (Forge_<id>...) with entries.
    Returns whether the file changed."""
    from projectiles import _meta
    data = _read()
    if not data:
        if not entries:
            return False
        data = {'outer': 'FuseSpark/FX_Outer', 'inner': 'FuseSpark/FX_Inner', 'entries': []}
    old = data.get('entries') or []
    keep = [e for e in old if not e.get('forge') or not any(_owned(e.get('texture', ''), b) for b in bases)]
    dropped = [e for e in old if e not in keep]
    new = []
    for entry, cover in entries:
        entry = dict(entry)
        if cover is not None:
            os.makedirs(COVER_DIR, exist_ok=True)
            _meta(COVER_DIR, 'folder')
            name = '%s__%s_spark%s_cover' % (entry['texture'], entry['slot'], '' if not entry.get('order') else entry['order'] + 1)
            path = os.path.join(COVER_DIR, name + '.png')
            cover.save(path)
            _meta(path, 'image', wrap=0)
            entry['cover'] = 'ForgeSparks/' + name
        new.append(entry)
    still = {e['cover'] for e in new if e.get('cover')}
    for e in dropped:
        if e.get('cover') and e['cover'] not in still:
            path = os.path.join(g.ASSETS, 'Resources', e['cover'] + '.png')
            for f in (path, path + '.meta'):
                if os.path.exists(f):
                    os.remove(f)
    result = keep + new
    if result == old:
        return False
    data['entries'] = result
    with open(CONFIG, 'w', encoding='utf-8', newline='\n') as f:
        json.dump(data, f, indent=1)
        f.write('\n')
    _meta(CONFIG, 'text')
    for entry in new:
        log('Fuse spark on %s (%s)%s' % (entry['slot'], entry['texture'], ' with the layers above it as a cover' if entry['cover'] else ''))
    if dropped and not new:
        log('Fuse spark removed')
    return True
