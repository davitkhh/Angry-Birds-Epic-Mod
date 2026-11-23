"""Gold-tooth beak variants for the 5 birds (gold tooth trinket, GoldTeeth.cs / GoldTeethVisual.cs).

For every open beak sprite X and N = 1..6 writes X + "Gold<N>".png next to X: the bird's first N gold teeth.
Slots (bird facing right, the user's sketch): upper row back->front = 4, 5, 1; lower row back->front = 2, 3, 6.

Three kinds of sprite (CONFIG):
  natural  - the beak already has white teeth: tooth k of the natural set is gilded with ArtSource/GoldTeeth
             gold_tooth.gild (the approved recipe). Teeth are found as pale connected components, split into upper /
             lower row by their centre, ordered back->front; `upper`/`lower` pick which natural teeth fill slots
             (back->front order of the slot row).
  slab     - Black's Angry teeth are one lavender slab: a 3x2 grid of teeth is drawn over it, then gilded.
  open     - toothless open beak: only the worn gold teeth appear. A white tooth with a dark outline is drawn
             between the jaws, then gilded with gild() (so the colours, light, shine and edge fade are the approved
             ones). Geometry: an axis from the mouth's back corner to its front opening; rays perpendicular to it
             find the upper and lower jaw (beak-coloured pixels). Teeth hang from the upper jaw / rise from the lower
             one, never paint on beak pixels (+1px lip line), so their roots sit under the lip.

python3 -B ArtSource/BirdGoldTeeth/bird_gold_teeth.py [--debug <dir>] [--only Bird|Bird/Beak_X] [--write | --ship]
  --write  writes the Gold<N> PNGs (+ .meta) into each bird's BodyParts
  --ship   --write, then rebuilds <Rig>_Atlas_GoldTeeth(_low) with EditSheets/variant_atlas.py (appended to the rig prefabs)
"""
import math
import re
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, '..', 'GoldTeeth'))
from gold_tooth import gild, is_core  # noqa: E402

ROOT = os.path.abspath(os.path.join(HERE, '..', '..'))
BIRDS = os.path.join(ROOT, 'Assets', 'content', '4_Characters', '1_Birds')
RIGS = {'Red': 'RedBird', 'Yellow': 'YellowBird', 'White': 'WhiteBird', 'Black': 'BlackBird', 'Blue': 'BlueBirds'}
ATLAS = '%s_Atlas_GoldTeeth'   # swap-only atlas per rig, owned by this script
DIRS = {'Red': '1_RedBird', 'Yellow': '2_YellowBird', 'White': '3_WhiteBird', 'Black': '4_BlackBird', 'Blue': '5_BlueBird'}

UPPER_SLOTS = (4, 5, 1)   # back -> front
LOWER_SLOTS = (2, 3, 6)
PALE = (246, 244, 238)
LINE = (48, 14, 14)       # gold_tooth.DARK: the outline gild() measures paleness against
SS = 6                    # supersampling for the drawn teeth

# open: back/front = axis ends (sprite px); span = (t0, t1) part of the axis the teeth spread over;
#       depth = tooth length as a fraction of the jaw gap (default .42); width = fraction of a slot (default .84)
CONFIG = {
    'Red/Beak_Angry': dict(kind='open', seed=(7, 30), up=[(6, 23), (14, 22), (22, 22)], lo=[(4, 40), (12, 40), (19, 38)]),
    'Red/Beak_Damaged': dict(kind='open', seed=(20, 26), wscale=0.65, up=[(7, 22), (22, 22), (36, 24)], lo=[(8, 25), (22, 28), (38, 30)]),
    'Red/Beak_HalfOpen': dict(kind='open', seed=(22, 30), up=[(11, 21), (22, 21), (33, 22)], lo=[(13, 24), (22, 31), (32, 33)]),
    'Red/Beak_Happy': dict(kind='open', seed=(14, 25), up=[(10, 15), (18, 20), (26, 25)], lo=[(10, 19), (14, 31), (21, 40)]),
    'Yellow/Beak_Angry': dict(kind='open', seed=(8, 28), up=[(9, 22), (18, 19), (27, 19)], lo=[(5, 34), (17, 35), (29, 35)]),
    'Yellow/Beak_Damaged': dict(kind='open', seed=(30, 28), up=[(12, 22), (22, 21), (31, 21)], lo=[(14, 33), (26, 33), (38, 32)]),
    'Yellow/Beak_HalfOpen': dict(kind='open', seed=(25, 29), up=[(15, 22), (32, 22), (47, 23)], lo=[(18, 25), (33, 32), (49, 36)]),
    'Yellow/Beak_Happy': dict(kind='open', seed=(20, 28), up=[(13, 22), (26, 22), (38, 22)], lo=[(14, 25), (24, 38), (35, 46)]),
    'Yellow/Beak_Open': dict(kind='open', seed=(15, 30), up=[(12, 22), (21, 22), (30, 22)], lo=[(13, 27), (22, 38), (31, 45)]),
    'White/Beak_Angry': dict(kind='natural'),
    'White/Beak_Taunt': dict(kind='natural', rows=1, upper=(1, 2, 3)),
    'White/Beak_Attack': dict(kind='open', seed=(20, 75), up=[(12, 56), (35, 48), (62, 43)], lo=[(10, 96), (22, 102), (34, 102)]),
    'White/Beak_Defeat': dict(kind='open', seed=(20, 42), up=[(8, 46), (25, 37), (48, 37)], lo=[(6, 70), (28, 70), (48, 68)]),
    'White/Beak_Happy': dict(kind='open', seed=(25, 48), up=[(4, 27), (20, 33), (37, 36)], lo=[(5, 58), (20, 66), (36, 68)]),
    'White/Beak_Hit': dict(kind='open', seed=(30, 65), up=[(20, 62), (45, 46), (70, 40)], lo=[(5, 92), (25, 95), (45, 95)]),
    'White/Beak_Scared': dict(kind='open', seed=(30, 70), up=[(20, 60), (40, 48), (60, 42)], lo=[(8, 95), (28, 97), (44, 94)]),
    'Black/Beak_Angry': dict(kind='slab'),
    'Black/Beak_Attack': dict(kind='open', seed=(20, 40), up=[(8, 35), (28, 19), (55, 18)], lo=[(4, 50), (20, 66), (38, 71)]),
    'Black/Beak_Cheer': dict(kind='open', seed=(25, 30), up=[(8, 15), (30, 16), (55, 15)], lo=[(8, 35), (25, 50), (42, 57)]),
    'Black/Beak_Hit': dict(kind='open', seed=(20, 50), up=[(10, 38), (30, 22), (56, 18)], lo=[(5, 70), (22, 86), (38, 90)]),
    'Black/Beak_Scared': dict(kind='open', seed=(15, 35), up=[(8, 30), (25, 18), (42, 15)], lo=[(6, 52), (24, 66), (45, 65)]),
    'Blue/Beak_Angry': dict(kind='natural'),
    'Blue/Beak_Cheer': dict(kind='open', seed=(10, 20), up=[(4, 10), (14, 10), (24, 11)], lo=[(9, 39), (17, 45), (27, 47)]),
    'Blue/Beak_KO': dict(kind='open', seed=(10, 24), up=[(7, 19), (13, 16), (22, 16)], lo=[(3, 31), (11, 30), (21, 28)]),
    'Blue/Beak_Scream': dict(kind='open', seed=(10, 25), up=[(4, 19), (14, 17), (25, 17)], lo=[(5, 26), (8, 36), (11, 43)]),
}


def src_path(key):
    bird, name = key.split('/')
    return os.path.join(BIRDS, DIRS[bird], 'BodyParts', name + '.png')


def is_beak(c):
    r, g, b, a = c
    return a > 60 and r > 150 and g > 70 and b < 100 and r - b > 90


def protected(img):
    """Beak pixels plus the 1px lip line around them: teeth never paint there."""
    W, H = img.size
    px = img.load()
    beak = [[is_beak(px[x, y]) for y in range(H)] for x in range(W)]
    prot = [[False] * H for _ in range(W)]
    for x in range(W):
        for y in range(H):
            if beak[x][y]:
                for dx in (-1, 0, 1):
                    for dy in (-1, 0, 1):
                        if 0 <= x + dx < W and 0 <= y + dy < H:
                            prot[x + dx][y + dy] = True
    return beak, prot


def opening(img, cfg, beak):
    """Mouth interior: opaque non-beak pixels flood-filled from cfg['seed']. Never transparent pixels (seen through
    the beak, i.e. behind the mouth's back wall) and never the outer outline: opaque pixels within `seal` px of
    transparency (default 3) and the 1px lip line around the beak are walls."""
    W, H = img.size
    px = img.load()
    r = cfg.get('seal', 3)
    wall = [[beak[x][y] or px[x, y][3] < 200 for y in range(H)] for x in range(W)]
    trans = [(x, y) for x in range(W) for y in range(H) if px[x, y][3] < 128]
    near = [[False] * H for _ in range(W)]
    for x, y in trans:
        for dx in range(-r, r + 1):
            for dy in range(-r, r + 1):
                if 0 <= x + dx < W and 0 <= y + dy < H and dx * dx + dy * dy <= r * r:
                    near[x + dx][y + dy] = True
    seed = tuple(cfg['seed'])
    region = {seed}
    st = [seed]
    while st:
        x, y = st.pop()
        for q in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
            if 0 <= q[0] < W and 0 <= q[1] < H and q not in region and not wall[q[0]][q[1]] and not near[q[0]][q[1]]:
                region.add(q)
                st.append(q)
    if wall[seed[0]][seed[1]] or near[seed[0]][seed[1]]:
        raise ValueError('seed %s is not in the mouth interior' % (seed,))
    return region


def polyline_at(pts, f):
    """Point and unit tangent at fraction f of a polyline's length."""
    segs = [math.hypot(pts[i + 1][0] - pts[i][0], pts[i + 1][1] - pts[i][1]) for i in range(len(pts) - 1)]
    d = f * sum(segs)
    for i, sl in enumerate(segs):
        if d <= sl or i == len(segs) - 1:
            t = d / sl if sl else 0
            p = (pts[i][0] + (pts[i + 1][0] - pts[i][0]) * t, pts[i][1] + (pts[i + 1][1] - pts[i][1]) * t)
            return p, ((pts[i + 1][0] - pts[i][0]) / sl, (pts[i + 1][1] - pts[i][1]) / sl), sum(segs)
        d -= sl


def open_teeth(img, cfg):
    """Teeth hang from the upper gum line cfg['up'] and rise from the lower one cfg['lo'] (both back -> front, sprite
    px, drawn on the jaw's inner edge). Upper row 4, 5, 1 and lower row 2, 3, 6, back -> front."""
    beak, prot = protected(img)
    region = opening(img, cfg, beak)
    allowed = {q for q in region if not prot[q[0]][q[1]]} if cfg.get('lipline', True) else set(region)
    # A tooth stands in front of the mouth's back wall, so past its own lip line it may cover beak pixels too, but
    # never transparency (behind the back wall) nor the outline next to it.
    W, H = img.size
    px = img.load()
    overlap = {(x, y) for x in range(W) for y in range(H)
               if all(0 <= x + dx < W and 0 <= y + dy < H and px[x + dx, y + dy][3] >= 200
                      for dx in (-1, 0, 1) for dy in (-1, 0, 1))}
    width, depth = cfg.get('width', 0.8), cfg.get('depth', 0.5)
    lines = {'up': cfg['up'], 'lo': cfg['lo']}
    shapes = {}
    for row, slots in (('up', UPPER_SLOTS), ('lo', LOWER_SLOTS)):
        pts = lines[row]
        other = lines['lo' if row == 'up' else 'up']
        ocx = sum(p[0] for p in other) / len(other)
        ocy = sum(p[1] for p in other) / len(other)
        fr = cfg.get('f' + row, (1 / 6, 3 / 6, 5 / 6))
        for slot, f in zip(slots, fr):
            if f is None:
                continue
            (bx, by), (tx, ty), length = polyline_at(pts, f)
            n = (-ty, tx)
            if (ocx - bx) * n[0] + (ocy - by) * n[1] < 0:
                n = (ty, -tx)
            # snap the base onto the interior's edge along the growth direction (the line only needs to be close)
            def inr(k):
                return (int(math.floor(bx + n[0] * k)), int(math.floor(by + n[1] * k))) in region
            if inr(0):
                k = 0.0
                while k > -8 and inr(k - 0.5):
                    k -= 0.5
            else:
                k = 0.0
                while k < 8 and not inr(k):
                    k += 0.5
            bx, by = bx + n[0] * (k - 0.5), by + n[1] * (k - 0.5)
            gap = 0.0
            while gap < 80 and (int(bx + n[0] * (gap + 1.5)), int(by + n[1] * (gap + 1.5))) in region:
                gap += 0.5
            w = max(3.2, length / 3 * width * cfg.get('wscale', 1.0))
            h = max(cfg.get('minh', max(4.0, 0.065 * img.size[1])), min(gap * depth, w * 1.35)) * cfg.get('hscale', 1.0)
            w = min(w, max(3.2, (h + 1.0) * 1.1))       # a short tooth stays tooth-shaped, not a flat bar
            shapes[slot] = dict(base=(bx, by), grow=n, along=(tx, ty), w=w, h=h + 1.0, region=allowed,
                                over=overlap, clear=cfg.get('lipclear', 2.0))
    return shapes, prot, dict(region=region, lines=lines)


def in_band(sh, x, y):
    region = sh.get('region')
    if region is None or (int(x), int(y)) in region:
        return True
    if 'over' in sh and (int(x), int(y)) in sh['over']:
        d = (x - sh['base'][0]) * sh['grow'][0] + (y - sh['base'][1]) * sh['grow'][1]
        return d >= sh['clear']
    return False


def tooth_cov(sh, x, y):
    """(coverage, inner coverage) of the tooth shape over sprite pixel (x, y)."""
    bx, by = sh['base']
    gx, gy = sh['grow']
    axx, axy = sh['along']
    w, h = sh['w'], sh['h']
    r = min(w / 2, h * 0.45)            # rounded free end
    lw = 0.85 if w >= 4 else 0.6        # outline width (px)
    cov = inner = 0
    for i in range(SS):
        for j in range(SS):
            px_, py_ = x + (i + 0.5) / SS, y + (j + 0.5) / SS
            rx, ry = px_ - bx, py_ - by
            s = rx * axx + ry * axy           # across the tooth
            d = rx * gx + ry * gy             # from the gum toward the free end
            if d < -6:
                continue

            def sd(e):                      # inside test of the tooth shrunk by e
                hw = w / 2 - e
                if abs(s) > hw or d > h - e:
                    return False
                if d > h - r:               # rounded corners at the free end
                    cxs = hw - (r - e) if abs(s) > hw - (r - e) else None
                    if cxs is not None:
                        return (abs(s) - cxs) ** 2 + (d - (h - r)) ** 2 <= (r - e) ** 2
                return True
            if sd(0):
                cov += 1
                if sd(lw):
                    inner += 1
    return cov / SS / SS, inner / SS / SS


def draw_teeth(img, shapes, slots, prot):
    """White teeth with a dark outline for the given slots. Returns the image and {slot: tooth mask}: the pixels the
    tooth fully covers and that no later tooth painted over (partly covered edge pixels stay as drawn outline)."""
    out = img.copy()
    px = out.load()
    W, H = out.size
    owner = {}
    for slot in slots:
        sh = shapes.get(slot)
        if sh is None:
            continue
        for x in range(W):
            for y in range(H):
                if ('over' not in sh and prot[x][y]) or not in_band(sh, x + 0.5, y + 0.5):
                    continue
                cov, inner = tooth_cov(sh, x, y)
                if cov <= 0:
                    continue
                r, g, b, a = px[x, y]
                f = min(1.0, inner / cov * 1.3)
                tooth = tuple(LINE[k] + (PALE[k] - LINE[k]) * f for k in range(3))
                na = cov + a / 255 * (1 - cov)
                col = tuple(int(round((tooth[k] * cov + (r, g, b)[k] * a / 255 * (1 - cov)) / max(na, 1e-6))) for k in range(3))
                px[x, y] = col + (int(round(na * 255)),)
                if cov >= 0.98:
                    owner[(x, y)] = slot
                else:
                    owner.pop((x, y), None)
    masks = {}
    for q, slot in owner.items():
        masks.setdefault(slot, set()).add(q)
    return out, masks


def gild_mask(target, mask, clean):
    """gold_tooth.gild (the approved recipe) on an explicit tooth mask instead of its pale flood fill."""
    import gold_tooth
    original = gold_tooth.tooth_mask
    gold_tooth.tooth_mask = lambda img, seed: set(mask)
    try:
        gild(target, next(iter(mask)), clean)
    finally:
        gold_tooth.tooth_mask = original


def pale_components(img, min_size=4):
    px = img.load()
    W, H = img.size
    seen = set()
    comps = []
    for x in range(W):
        for y in range(H):
            if (x, y) in seen or not is_core(px[x, y]):
                continue
            st, comp = [(x, y)], []
            seen.add((x, y))
            while st:
                q = st.pop()
                comp.append(q)
                for n in ((q[0] + 1, q[1]), (q[0] - 1, q[1]), (q[0], q[1] + 1), (q[0], q[1] - 1)):
                    if 0 <= n[0] < W and 0 <= n[1] < H and n not in seen and is_core(px[n]):
                        seen.add(n)
                        st.append(n)
            if len(comp) >= min_size:
                comps.append(comp)
    return comps


def natural_slots(img, cfg):
    """{slot: seed} for a beak with white teeth."""
    comps = pale_components(img)
    cs = sorted([(sum(p[0] for p in c) / len(c), sum(p[1] for p in c) / len(c), c) for c in comps], key=lambda c: c[0])
    if cfg.get('rows', 2) == 1:
        upper, lower = cs, []
    else:
        # columns of teeth (centres within 5px across), the higher one of each column is the upper tooth
        cols = []
        for c in cs:
            if cols and abs(cols[-1][-1][0] - c[0]) < 5:
                cols[-1].append(c)
            else:
                cols.append([c])
        upper = [min(col, key=lambda c: c[1]) for col in cols]
        lower = [max(col, key=lambda c: c[1]) for col in cols if len(col) > 1]
    res = {}
    for row, slots, pick in ((upper, UPPER_SLOTS, cfg.get('upper')), (lower, LOWER_SLOTS, cfg.get('lower'))):
        idx = list(pick) if pick else list(range(len(row)))[-3:]
        for slot, i in zip(slots[-len(idx):] if len(idx) < 3 else slots, idx):
            c = row[i][2]
            cx, cy = row[i][0], row[i][1]
            res[slot] = min(c, key=lambda p: (p[0] - cx) ** 2 + (p[1] - cy) ** 2)
    return res


def slab_shapes(img):
    """Black Angry: a 3x2 grid of teeth over the lavender slab (bounding box of its pale pixels)."""
    comps = pale_components(img)
    allp = [p for c in comps for p in c]
    x0, x1 = min(p[0] for p in allp), max(p[0] for p in allp) + 1
    y0, y1 = min(p[1] for p in allp), max(p[1] for p in allp) + 1
    return x0, x1, y0, y1


def all_beaks(bird):
    """Every beak texture of the bird (its Beak bone uses all of them)."""
    import glob
    d = os.path.join(BIRDS, DIRS[bird], 'BodyParts')
    return sorted('%s/%s' % (bird, os.path.basename(p)[:-4]) for p in glob.glob(os.path.join(d, 'Beak*.png'))
                  if not re.search(r'Gold\d$', os.path.basename(p)[:-4]))


def make_variants(key):
    # Closed beaks (no mouth to show) get unchanged Gold<N> copies: SmoothMoves only swaps the material on trigger
    # frames that carry a ChangeMaterial event, and mid-clip beak changes are ChangeTexture-only. If any beak
    # texture of the bone stayed in the original atlas, those frames would draw gold-atlas UVs with the original
    # atlas material (a cropped piece of the wrong atlas). So the whole Beak bone moves to the gold atlas.
    cfg = CONFIG.get(key, dict(kind='copy'))
    base = Image.open(src_path(key)).convert('RGBA')
    outs = {}
    if cfg['kind'] == 'copy':
        return {N: base.copy() for N in range(1, 7)}, {}
    if cfg['kind'] == 'natural':
        seeds = natural_slots(base, cfg)
        for N in range(1, 7):
            im = base.copy()
            for slot in range(1, N + 1):
                if slot in seeds:
                    gild(im, seeds[slot], base)
            outs[N] = im
        return outs, dict(seeds=seeds)
    if cfg['kind'] == 'slab':
        x0, x1, y0, y1 = slab_shapes(base)
        beak, prot = protected(base)
        cw, chh = (x1 - x0) / 3, (y1 - y0) / 2
        shapes = {}
        for row, slots, yy in (('up', UPPER_SLOTS, y0), ('dn', LOWER_SLOTS, y0 + chh)):
            for i, slot in enumerate(slots):
                cx = x0 + cw * (i + 0.5)
                if row == 'up':
                    shapes[slot] = dict(base=(cx, y0 - 2), grow=(0, 1), along=(1, 0), w=cw - 0.6, h=chh + 1.6)
                else:
                    shapes[slot] = dict(base=(cx, y1 + 2), grow=(0, -1), along=(1, 0), w=cw - 0.6, h=chh + 1.6)
        prot = [[prot[x][y] and not (x0 - 1 <= x <= x1 and y0 - 1 <= y <= y1) for y in range(base.height)] for x in range(base.width)]
        info = dict(shapes=shapes)
    else:
        shapes, prot, extra = open_teeth(base, cfg)
        info = dict(shapes=shapes, **extra)
    for N in range(1, 7):
        clean, seeds = draw_teeth(base, shapes, range(1, N + 1), prot)
        im = clean.copy()
        for slot, mask in seeds.items():
            gild_mask(im, mask, clean)
        outs[N] = im
    info['seeds'] = seeds
    return outs, info


def write_variant(key, N, im):
    """X + 'Gold<N>'.png next to X, with a .meta copied from X (a new GUID the first time, kept after that)."""
    import re
    import uuid
    src = src_path(key)
    dst = src[:-4] + 'Gold%d.png' % N
    im.save(dst)
    if not os.path.exists(dst + '.meta'):
        meta = open(src + '.meta', 'rb').read().decode('utf-8')
        meta = re.sub(r'^guid: \w+', 'guid: ' + uuid.uuid4().hex, meta, count=1, flags=re.M)
        open(dst + '.meta', 'wb').write(meta.encode('utf-8'))


def debug_sheet(results, path, scale=6):
    from PIL import ImageDraw
    rows = []
    for key, (outs, info) in results.items():
        ims = [Image.open(src_path(key)).convert('RGBA')] + [outs[n] for n in range(1, 7)]
        rows.append((key, ims, info))
    W = max(sum(i.width * scale + 8 for i in ims) for _, ims, _ in rows) + 8
    H = sum(max(i.height for i in ims) * scale + 18 for _, ims, _ in rows)
    sheet = Image.new('RGBA', (W, H), (110, 150, 110, 255))
    d = ImageDraw.Draw(sheet)
    y = 0
    for key, ims, info in rows:
        d.text((4, y + 2), key, fill=(0, 0, 0, 255))
        x = 4
        for k, im in enumerate(ims):
            big = im.resize((im.width * scale, im.height * scale), Image.NEAREST)
            sheet.alpha_composite(big, (x, y + 14))
            if k == 0 and 'shapes' in info:
                for slot, sh in info['shapes'].items():
                    bx, by = sh['base']
                    d.text((x + bx * scale - 3, y + 14 + by * scale - 6), str(slot), fill=(0, 0, 255, 255))
                cfg = CONFIG[key]
                if 'lines' in info:
                    for nm, col in (('up', (255, 0, 255, 255)), ('lo', (0, 255, 255, 255))):
                        d.line([(x + cx * scale, y + 14 + cy * scale) for cx, cy in info['lines'][nm]], fill=col, width=1)
            x += im.width * scale + 8
        y += max(i.height for i in ims) * scale + 18
    sheet.save(path)


def main(argv):
    debug = argv[argv.index('--debug') + 1] if '--debug' in argv else None
    only = [argv[i + 1] for i, a in enumerate(argv) if a == '--only']
    keys = [k for bird in DIRS for k in all_beaks(bird) if not only or k in only or bird in only]
    results = {}
    for key in keys:
        outs, info = make_variants(key)
        results[key] = (outs, info)
        if '--write' in argv or '--ship' in argv:
            for N, im in outs.items():
                write_variant(key, N, im)
    if '--ship' in argv:
        sys.path.insert(0, os.path.join(ROOT, 'EditSheets'))
        import variant_atlas
        for bird in sorted({k.split('/')[0] for k in keys}):
            names = ['%sGold%d=%s' % (k.split('/')[1], N, k.split('/')[1]) for k in all_beaks(bird) for N in range(1, 7)]
            variant_atlas.build(RIGS[bird], ATLAS % RIGS[bird], os.path.join(BIRDS, DIRS[bird], 'BodyParts'), '', names)
    if debug:
        os.makedirs(debug, exist_ok=True)
        by_bird = {}
        for k, v in results.items():
            by_bird.setdefault(k.split('/')[0], {})[k] = v
        for bird, res in by_bird.items():
            debug_sheet(res, os.path.join(debug, bird + '.png'))


if __name__ == '__main__':
    main(sys.argv[1:])
