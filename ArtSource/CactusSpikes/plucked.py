"""The Cactus Knight's main hand with every spike pulled out (the spikes are the projectile sprites spikes.py
cuts): out/MainHand_CactusKnightPlucked.png, same size and pivot pixel as MainHand_CactusKnight.png.

- spike pixels outside the cactus silhouette (and their anti-aliased fringe) -> transparent
- spike pixels inside it -> filled from the surrounding cactus (cactus_fruit.inpaint), so the outline closes again
- the dark streak each spike cast down-left on the cactus -> filled the same way
- a dark socket where each spike was rooted
Run: python3 plucked.py
"""
import math
import os
import sys
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, '..', 'CactusFruit'))
sys.path.insert(0, HERE)
import cactus_fruit as cf  # noqa: E402
import spikes as sk  # noqa: E402

OUT = os.path.join(HERE, 'out', 'MainHand_CactusKnightPlucked.png')
CLOSE_RADIUS = 4   # px: silhouette closing that bridges the gap each spike root leaves in the outline
SS = 8             # supersampling for the sockets
SOCKET_DARK = 0.30  # socket core = local skin colour times this
STREAK_DIR = (-0.78, 0.63)  # the spikes' cast shadows fall down-left
CLEAR_REACH = 3    # px around a spike where loose spike-coloured pixels outside the cactus are cleared too


def dark(p):
    """Cast-shadow dark green (the grooves between pads are the same colour)."""
    r,g,b,a=p
    return a>200 and r<0x40 and g<0x80 and b<0x30 and g>r

def streak(src, body, root):
    """The dark streak a spike casts on the cactus: light comes from the upper right, so it runs down-left
    (searched within +-25 deg of STREAK_DIR). Follows the longest dark run from the root and stops when the
    run widens (it reached a groove between pads). Returns its pixels."""
    px=src.load(); w,h=src.size
    rx,ry=root
    def okp(q): return 0<=q[0]<w and 0<=q[1]<h and (q in body or dark(px[q]))
    best=None
    base=math.atan2(STREAK_DIR[1], STREAK_DIR[0])
    for k in range(-5,6):
        a=base+math.radians(5*k)
        ex,ey=math.cos(a),math.sin(a)
        t=0.0; n=0; miss=0; started=False
        while t<40:
            q=(int(math.floor(rx+ex*t)),int(math.floor(ry+ey*t)))
            if okp(q) and q not in body: n+=1; miss=0; started=True
            elif q in body: pass
            else:
                miss+=1
                if miss>(6 if not started else 2): break
            t+=0.5
        if best is None or n>best[0]: best=(n,ex,ey)
    if best[0]<6: return set(), None
    _,ex,ey=best
    got=set(); widths=[]; miss=0
    t=0.0
    while t<40:
        cx,cy=rx+ex*t,ry+ey*t
        across=[]
        for s in range(-6,7):
            q=(int(math.floor(cx-ey*s*0.5)),int(math.floor(cy+ex*s*0.5)))
            across.append((s,q))
        # contiguous dark run through the centre
        def ok(q): return 0<=q[0]<w and 0<=q[1]<h and (q in body or dark(px[q]))
        run=[q for s,q in across if s==0 and ok(q)]
        if not run:
            miss+=1
            if miss>2: break
            t+=0.5; continue
        miss=0
        lo=0
        while lo>-6 and ok(across[lo-1+6][1]): lo-=1
        hi=0
        while hi<6 and ok(across[hi+1+6][1]): hi+=1
        wd=(hi-lo+1)*0.5
        if len(widths)>=4 and wd>sorted(widths)[len(widths)//2]*1.7+0.5: break
        widths.append(wd)
        for s,q in across[lo+6:hi+7]:
            if q not in body: got.add(q)
        t+=0.5
    return got,(ex,ey)


def silhouette(src, spike_px):
    """Cactus body without spikes: opaque non-spike pixels, closed so the outline runs on under each spike root."""
    w, h = src.size
    m = Image.new('L', (w, h), 0)
    px, mp = src.load(), m.load()
    for y in range(h):
        for x in range(w):
            if px[x, y][3] > 128 and (x, y) not in spike_px:
                mp[x, y] = 255
    k = CLOSE_RADIUS * 2 + 1
    return m.filter(ImageFilter.MaxFilter(k)).filter(ImageFilter.MinFilter(k))


def root_and_width(body, inside):
    """Root (wide end, from PCA like cactus_fruit.spines) and base width of one spike."""
    n = len(body)
    mx = sum(p[0] for p in body) / n
    my = sum(p[1] for p in body) / n
    sxx = sum((p[0] - mx) ** 2 for p in body)
    syy = sum((p[1] - my) ** 2 for p in body)
    sxy = sum((p[0] - mx) * (p[1] - my) for p in body)
    th = 0.5 * math.atan2(2 * sxy, sxx - syy)
    ex, ey = math.cos(th), math.sin(th)
    proj = [((p[0] - mx) * ex + (p[1] - my) * ey, p) for p in body]
    lo, hi = min(v for v, _ in proj), max(v for v, _ in proj)
    band = (hi - lo) * 0.25
    ends = [[p for v, p in proj if v <= lo + band], [p for v, p in proj if v >= hi - band]]
    wide = max(ends, key=len)
    # the socket sits on the part of the root end that is inside the cactus
    on = [p for p in wide if inside(p)] or wide
    rx = sum(p[0] for p in on) / len(on) + 0.5
    ry = sum(p[1] for p in on) / len(on) + 0.5
    perp = [(p[0] - mx) * -ey + (p[1] - my) * ex for p in wide]
    return (rx, ry), max(perp) - min(perp) + 1, th


def main():
    src = Image.open(sk.SRC).convert('RGBA')
    w, h = src.size
    bodies = [sk.grow(src, c) for c in sk.components(src)]
    spike_px = set().union(*bodies)
    sil = silhouette(src, spike_px)
    sp = sil.load()
    inside = lambda p: sp[p] > 128  # noqa: E731

    # spike pixels plus their 1px fringe
    fringe = set()
    for x, y in spike_px:
        for dx in (-1, 0, 1):
            for dy in (-1, 0, 1):
                q = (x + dx, y + dy)
                if 0 <= q[0] < w and 0 <= q[1] < h:
                    fringe.add(q)
    out = src.copy()
    o = out.load()
    sp_src = src.load()
    for x, y in spike_px:
        for dx in range(-CLEAR_REACH, CLEAR_REACH + 1):
            for dy in range(-CLEAR_REACH, CLEAR_REACH + 1):
                q = (x + dx, y + dy)
                if 0 <= q[0] < w and 0 <= q[1] < h and not inside(q):
                    r, g, b, a = sp_src[q]
                    if g > 0x90 and g > r + 0x30:  # loose spike-coloured anti-aliasing (the teal outline is darker)
                        fringe.add(q)
    for q in fringe:
        if not inside(q):
            o[q] = (0, 0, 0, 0)
    fill = {q for q in spike_px if inside(q)}
    shadows = cf.spine_shadows(src, {'l': 0, 't': 0}, spike_px)
    for body in bodies:
        root, _, _ = root_and_width(body, inside)
        shadows |= streak(src, body, root)[0]
    fill |= {q for q in shadows if inside(q)}
    print('spikes %d, filled %d px (%d shadow px)' % (len(bodies), len(fill), len(shadows)))
    out = cf.inpaint(out, fill)
    # inpaint only reads in-image neighbours; keep the transparent outside transparent
    o = out.load()
    for q in fringe:
        if not inside(q):
            o[q] = (0, 0, 0, 0)

    # sockets, drawn supersampled then composited
    layer = Image.new('RGBA', (w * SS, h * SS), (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    for body in bodies:
        (rx, ry), width, th = root_and_width(body, inside)
        skin = cf.pad_green(src, rx, ry)
        r = max(1.3, min(2.6, width * 0.42))
        # an ellipse a bit flatter along the spike's axis, like a hole seen at an angle
        a, b = r, r * 0.8
        for scale, col in ((1.35, tuple(int(c * 0.6) for c in skin) + (150,)),
                           (1.0, tuple(int(c * SOCKET_DARK) for c in skin) + (255,))):
            pts = []
            for i in range(24):
                t = 2 * math.pi * i / 24
                u, v = a * scale * math.cos(t), b * scale * math.sin(t)
                x = rx + u * math.cos(th) - v * math.sin(th)
                y = ry + u * math.sin(th) + v * math.cos(th)
                pts.append((x * SS, y * SS))
            d.polygon(pts, fill=col)
        print('socket at (%.1f, %.1f) r %.1f' % (rx, ry, r))
    small = layer.convert('RGBa').resize((w, h), Image.LANCZOS).convert('RGBA')
    # only on the cactus
    small.putalpha(Image.composite(small.getchannel('A'), Image.new('L', (w, h), 0), sil))
    out.alpha_composite(small)
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    out.save(OUT)
    print('wrote', OUT)


if __name__ == '__main__':
    main()
