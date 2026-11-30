"""Bacon Draft card art: card front/back, selection glow, pig name ribbons, prompts and the arena game mode icon.

Run: python3 ArtSource/BaconDraft/make_cards.py  (from the project root)
Writes into Assets/Resources/BaconDraft/. Names come from BalancingData (PigBalancingData + live_English loca).
"""
import json, math, os, random, sys
from PIL import Image, ImageDraw, ImageFilter, ImageFont, ImageChops

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
OUT = os.path.join(ROOT, 'Assets', 'Resources', 'BaconDraft')
FONT = os.path.join(ROOT, 'Assets', 'Font', 'AngryBirds-Regular.otf')
S = 2  # supersampling

CARD_W, CARD_H = 300, 450   # in-game card units; textures are 2x
FRAME = (160, 124, 22)       # gold-brown of the sketches
FRAME_DARK = (92, 64, 10)
OUTLINE = (40, 26, 8)


def rr(draw, box, r, **kw):
    draw.rounded_rectangle(box, radius=r, **kw)


def vgrad(w, h, top, bottom):
    img = Image.new('RGBA', (w, h))
    px = img.load()
    for y in range(h):
        t = y / max(1, h - 1)
        c = tuple(int(top[i] + (bottom[i] - top[i]) * t) for i in range(3)) + (255,)
        for x in range(w):
            px[x, y] = c
    return img


def mask_rr(w, h, box, r):
    m = Image.new('L', (w, h), 0)
    rr(ImageDraw.Draw(m), box, r, fill=255)
    return m


def frame_base(w, h, inner_fill):
    """Outline, gold frame with bevel, and the inner panel (an RGBA image)."""
    img = Image.new('RGBA', (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    o = 3 * S
    rr(d, (0, 0, w - 1, h - 1), 26 * S, fill=OUTLINE + (255,))
    frame = vgrad(w, h, (214, 172, 52), (138, 98, 14))
    img.paste(frame, (0, 0), mask_rr(w, h, (o, o, w - 1 - o, h - 1 - o), 23 * S))
    # bevel highlight / shadow lines
    d.rounded_rectangle((o + 3 * S, o + 3 * S, w - 1 - o - 3 * S, h - 1 - o - 3 * S), radius=20 * S, outline=(250, 222, 120, 200), width=2 * S)
    inset = 16 * S
    rr(d, (inset - 3 * S, inset - 3 * S, w - 1 - inset + 3 * S, h - 1 - inset + 3 * S), 14 * S, fill=FRAME_DARK + (255,))
    img.paste(inner_fill, (0, 0), mask_rr(w, h, (inset, inset, w - 1 - inset, h - 1 - inset), 12 * S))
    return img, inset


def card_front():
    w, h = CARD_W * S, CARD_H * S
    inner = vgrad(w, h, (255, 246, 214), (236, 210, 150))
    # soft radial light behind the pig
    light = Image.new('L', (w, h), 0)
    ImageDraw.Draw(light).ellipse((w * 0.08, h * 0.12, w * 0.92, h * 0.78), fill=150)
    light = light.filter(ImageFilter.GaussianBlur(40 * S))
    inner = Image.composite(Image.new('RGBA', (w, h), (255, 253, 240, 255)), inner, light)
    d = ImageDraw.Draw(inner)
    # ground the pig stands on
    gy = int(h * 0.80)
    shadow = Image.new('L', (w, h), 0)
    ImageDraw.Draw(shadow).ellipse((w * 0.16, gy - 22 * S, w * 0.84, gy + 22 * S), fill=110)
    shadow = shadow.filter(ImageFilter.GaussianBlur(6 * S))
    inner = Image.composite(Image.new('RGBA', (w, h), (150, 110, 50, 255)), inner, shadow)
    img, inset = frame_base(w, h, inner)
    d = ImageDraw.Draw(img)
    # corner rivets
    for cx, cy in ((inset + 2 * S, inset + 2 * S), (w - inset - 2 * S, inset + 2 * S), (inset + 2 * S, h - inset - 2 * S), (w - inset - 2 * S, h - inset - 2 * S)):
        r = 7 * S
        d.ellipse((cx - r, cy - r, cx + r, cy + r), fill=OUTLINE + (255,))
        r2 = 5 * S
        d.ellipse((cx - r2, cy - r2, cx + r2, cy + r2), fill=(232, 196, 80, 255))
        d.ellipse((cx - r2 + 2 * S, cy - r2 + 1 * S, cx, cy - 1 * S), fill=(255, 240, 170, 255))
    return img


def bacon_strip(w, h, seed):
    """A wavy bacon rasher (RGBA, w x h) lying horizontally."""
    rnd = random.Random(seed)
    img = Image.new('RGBA', (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    bands = [(0.00, 0.22, (150, 30, 34)), (0.22, 0.40, (244, 196, 170)), (0.40, 0.62, (186, 46, 46)), (0.62, 0.76, (250, 214, 190)), (0.76, 1.00, (140, 26, 30))]
    phase = rnd.random() * 6.28
    for y0, y1, col in bands:
        pts_top, pts_bot = [], []
        for x in range(0, w + 1, 4):
            wave = math.sin(x / w * 6.28 * 2 + phase) * h * 0.12
            pts_top.append((x, y0 * h * 0.8 + h * 0.1 + wave))
            pts_bot.append((x, y1 * h * 0.8 + h * 0.1 + wave))
        d.polygon(pts_top + pts_bot[::-1], fill=col + (255,))
    return img


def card_back():
    w, h = CARD_W * S, CARD_H * S
    inner = vgrad(w, h, (176, 34, 36), (108, 16, 22))
    # diagonal bacon rashers
    pattern = Image.new('RGBA', (w * 2, h * 2), (0, 0, 0, 0))
    for i in range(9):
        strip = bacon_strip(int(w * 1.9), int(46 * S), i)
        pattern.alpha_composite(strip, (int(w * 0.05), int(i * 120 * S - 40 * S)))
    pattern = pattern.rotate(-30, resample=Image.BICUBIC, center=(w, h))
    pattern = pattern.crop((w // 2, h // 2, w // 2 + w, h // 2 + h))
    faded = pattern.copy()
    faded.putalpha(pattern.getchannel('A').point(lambda a: a * 0.55))
    inner.alpha_composite(faded)
    # vignette
    vig = Image.new('L', (w, h), 0)
    ImageDraw.Draw(vig).rectangle((0, 0, w, h), fill=170)
    ImageDraw.Draw(vig).ellipse((-w * 0.2, -h * 0.1, w * 1.2, h * 1.1), fill=0)
    vig = vig.filter(ImageFilter.GaussianBlur(30 * S))
    inner = Image.composite(Image.new('RGBA', (w, h), (60, 6, 10, 255)), inner, vig)
    img, inset = frame_base(w, h, inner)
    d = ImageDraw.Draw(img)
    # emblem: gold medallion with a pig snout
    cx, cy, r = w // 2, h // 2, 78 * S
    d.ellipse((cx - r - 5 * S, cy - r - 5 * S, cx + r + 5 * S, cy + r + 5 * S), fill=OUTLINE + (255,))
    med = vgrad(w, h, (246, 210, 96), (170, 120, 20))
    m = Image.new('L', (w, h), 0)
    ImageDraw.Draw(m).ellipse((cx - r, cy - r, cx + r, cy + r), fill=255)
    img.paste(med, (0, 0), m)
    d.ellipse((cx - r + 8 * S, cy - r + 8 * S, cx + r - 8 * S, cy + r - 8 * S), outline=(255, 238, 160, 220), width=3 * S)
    # snout
    sw, sh = 62 * S, 46 * S
    d.ellipse((cx - sw - 4 * S, cy - sh - 4 * S, cx + sw + 4 * S, cy + sh + 4 * S), fill=OUTLINE + (255,))
    d.ellipse((cx - sw, cy - sh, cx + sw, cy + sh), fill=(150, 214, 64, 255))
    d.ellipse((cx - sw + 8 * S, cy - sh + 6 * S, cx + sw - 20 * S, cy - 4 * S), fill=(186, 236, 110, 255))
    for nx in (-24, 24):
        d.ellipse((cx + nx * S - 13 * S, cy - 17 * S, cx + nx * S + 13 * S, cy + 19 * S), fill=(40, 70, 14, 255))
    return img


def glow():
    w, h = (CARD_W + 60) * S, (CARD_H + 60) * S
    m = Image.new('L', (w, h), 0)
    rr(ImageDraw.Draw(m), (26 * S, 26 * S, w - 26 * S, h - 26 * S), 34 * S, fill=255)
    m = m.filter(ImageFilter.GaussianBlur(12 * S))
    img = Image.new('RGBA', (w, h), (255, 255, 255, 0))
    img.putalpha(m)
    return img


def outlined_text(text, size, fill, outline, stroke, max_w=None):
    font = ImageFont.truetype(FONT, size)
    while max_w is not None:
        bbox = font.getbbox(text, stroke_width=stroke)
        if bbox[2] - bbox[0] <= max_w or size <= 12:
            break
        size -= 2
        font = ImageFont.truetype(FONT, size)
    bbox = font.getbbox(text, stroke_width=stroke)
    tw, th = bbox[2] - bbox[0], bbox[3] - bbox[1]
    img = Image.new('RGBA', (tw + 4, th + 4), (0, 0, 0, 0))
    ImageDraw.Draw(img).text((2 - bbox[0], 2 - bbox[1]), text, font=font, fill=fill, stroke_width=stroke, stroke_fill=outline)
    return img


def name_ribbon(name):
    w, h = 270 * S, 58 * S
    img = Image.new('RGBA', (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    notch = 16 * S
    body = [(notch, 0), (w - notch, 0), (w, h // 2), (w - notch, h), (notch, h), (0, h // 2)]
    d.polygon(body, fill=OUTLINE + (255,))
    inner = [(notch + 2 * S, 3 * S), (w - notch - 2 * S, 3 * S), (w - 4 * S, h // 2), (w - notch - 2 * S, h - 3 * S), (notch + 2 * S, h - 3 * S), (4 * S, h // 2)]
    m = Image.new('L', (w, h), 0)
    ImageDraw.Draw(m).polygon(inner, fill=255)
    img.paste(vgrad(w, h, (206, 52, 44), (140, 24, 26)), (0, 0), m)
    d.line([(notch + 4 * S, 7 * S), (w - notch - 4 * S, 7 * S)], fill=(255, 140, 120, 160), width=2 * S)
    txt = outlined_text(name, 30 * S, (255, 250, 236), OUTLINE, 3 * S, max_w=w - 2 * notch - 10 * S)
    img.alpha_composite(txt, ((w - txt.width) // 2, (h - txt.height) // 2))
    return img


def prompt(text):
    txt = outlined_text(text, 46 * S, (255, 248, 226), OUTLINE, 5 * S)
    pad = 6 * S
    img = Image.new('RGBA', (txt.width + pad * 2, txt.height + pad * 2), (0, 0, 0, 0))
    img.alpha_composite(txt, (pad, pad))
    return img


def mode_icon():
    w = h = 184
    img = Image.new('RGBA', (w * S, h * S), (0, 0, 0, 0))
    back = card_back().resize((int(CARD_W * 0.34) * S, int(CARD_H * 0.34) * S), Image.LANCZOS)
    front = card_front().resize(back.size, Image.LANCZOS)
    strip = bacon_strip(back.width - 40 * S, 30 * S, 3)
    front.alpha_composite(strip, (20 * S, front.height // 2 - 15 * S))
    for card, ang, dx in ((back, 16, -26), (front, -10, 22)):
        rot = card.rotate(ang, resample=Image.BICUBIC, expand=True)
        img.alpha_composite(rot, ((w * S - rot.width) // 2 + dx * S, (h * S - rot.height) // 2))
    return img


def save(img, name, scale=1.0):
    path = os.path.join(OUT, name)
    if scale != 1.0:
        img = img.resize((max(1, int(img.width * scale)), max(1, int(img.height * scale))), Image.LANCZOS)
    img.save(path)
    print('wrote', os.path.relpath(path, ROOT), img.size)


def pig_names():
    sys.path.insert(0, os.path.dirname(__file__))
    pigs = {p['NameId']: p for p in json.load(open(os.path.join(ROOT, 'Assets/BalancingData/PigBalancingData.json')))}
    loca = json.load(open(os.path.join(ROOT, 'Assets/BalancingData/Loca/live_English.json')))['Texts']
    cs = open(os.path.join(ROOT, 'Assets/Scripts/Assembly-CSharp/BaconDraft.cs')).read()
    import re
    ids = re.findall(r'"(pig_[a-z0-9_]+)"', cs.split('PigPairs')[1].split('};')[0])
    overrides = dict(re.findall(r'\{ "(pig_[a-z0-9_]+)", "([^"]+)" \}', cs.split('CardNameOverrides')[1].split('};')[0]))
    out = {}
    for nid in ids:
        # Same as BaconDraft.IsKnownPig: a pool pig without balancing data is never dealt, so it needs no ribbon.
        p = pigs.get(nid)
        if p is None:
            print('skipped ' + nid + ': not in PigBalancingData.json', file=sys.stderr)
            continue
        out[nid] = overrides.get(nid) or loca.get(p['LocaId'] + '_name', nid)
    return out


if __name__ == '__main__':
    os.makedirs(os.path.join(OUT, 'Names'), exist_ok=True)
    save(card_front(), 'CardFront.png', 0.5 * 1.5)   # 450x675: crisp at the largest card size
    save(card_back(), 'CardBack.png', 0.5 * 1.5)
    save(glow(), 'CardGlow.png', 0.25)
    for nid, name in pig_names().items():
        save(name_ribbon(name), 'Names/' + nid + '.png', 0.5 * 1.5)
    for key, text in (('PickOne', 'Pick a card!'), ('PickThree', 'Choose 3 to fight!'), ('PickReplacement', 'Pick a replacement!'), ('OpponentPicking', 'Opponent is choosing...'), ('Moves3', '3 moves left'), ('Moves2', '2 moves left'), ('Moves1', '1 move left'), ('LastCard', 'Last Card')):
        save(prompt(text), 'Prompt_' + key + '.png', 0.5 * 1.5)
    save(mode_icon(), 'GameModesIcon.png', 0.5)
