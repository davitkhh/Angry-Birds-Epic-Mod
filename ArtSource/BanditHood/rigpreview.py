"""Renders the MinionPig (first Idle pose, through the Combatant Forge's rig code) wearing out/<name>.png on the Headgear
bone and out/<name>_Back.png on Headgear_Back, with the pivots from out/pivots.json (written by hair.py).
Run: python3 rigpreview.py <name> [<out.png>] [scale]"""
import inspect
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, '..', '..'))
sys.path.insert(0, os.path.join(ROOT, 'Tools', 'CombatantForge'))
import gamedata as g  # noqa: E402
from PIL import Image  # noqa: E402

_orig_sprite = g.sprite_image


def sprite_image(key):
    if key.startswith('bandit:'):
        return Image.open(os.path.join(HERE, 'out', key[7:] + '.png')).convert('RGBA')
    return _orig_sprite(key)


g.sprite_image = sprite_image


def render(name, path, size=700):
    pivots = json.load(open(os.path.join(HERE, 'out', 'pivots.json')))
    slots = {}
    for slot, tex in (('Headgear', name), ('Headgear_Back', name + '_Back')):
        im = Image.open(os.path.join(HERE, 'out', tex + '.png'))
        slots[slot] = {'layers': [{'src': 'bandit:' + tex, 'w': im.width, 'h': im.height, 'pivot': pivots[tex]}]}
    if os.path.exists(path):  # rig_icon returns an existing file newer than the rig as a cache hit
        os.remove(path)
    src = inspect.getsource(g.rig_icon).replace('size = 192', 'size = %d' % size)
    ns = dict(g.__dict__)
    exec(src, ns)
    ns['rig_icon']('MinionPig', slots=slots, path=path)


if __name__ == '__main__':
    name = sys.argv[1]
    out = sys.argv[2] if len(sys.argv) > 2 else os.path.join(HERE, 'out', name + '_rig.png')
    render(name, out, int(sys.argv[3]) if len(sys.argv) > 3 else 700)
    print(out)
