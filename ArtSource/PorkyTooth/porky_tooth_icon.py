#!/usr/bin/env python3
"""Prince Porky's tooth inventory icon (120x120, same frame as the gold tooth icon).

Sibling of ArtSource/GoldTeeth/gold_tooth_icon.py: same molar pose (--angle 45,
--tilt 30), frame, toon bands, outline and sparkles, but a flawless pearly white
tooth with a gold coronet collar and a sky-blue brooch gem (his hat's brooch),
outlined in Porky's dark-green line art. Drawn smaller in the frame (--scale):
the gold tooth is in proportion to regular combatants and Porky is smaller.

Usage: python3 -B porky_tooth_icon.py [--scale 0.66] [--out PATH]
"""
import argparse, os, subprocess, sys, tempfile
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, '..', 'GoldTeeth'))
from gold_tooth_icon import sparkle  # noqa: E402


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--size', type=int, default=120)
    ap.add_argument('--tilt', type=float, default=30)
    ap.add_argument('--angle', type=float, default=45)
    ap.add_argument('--outline', type=float, default=3.4, help='max outline width (shadow side) in final px')
    ap.add_argument('--margin', type=float, default=4)
    ap.add_argument('--scale', type=float, default=0.66, help='tooth size relative to the gold tooth icon')
    ap.add_argument('--ss', type=int, default=8)
    ap.add_argument('--glint', default='auto', help='"auto" or "none"')
    ap.add_argument('--out', default=os.path.join(HERE, 'out', 'PorkyTooth.png'))
    a = ap.parse_args()

    with tempfile.TemporaryDirectory() as tmp:
        exe = os.path.join(tmp, 'render')
        subprocess.run(['gcc', '-O2', '-o', exe, os.path.join(HERE, 'porky_tooth_icon.c'), '-lm'], check=True)
        raw = os.path.join(tmp, 'out.raw')
        res = subprocess.run([exe, raw, str(a.size), str(a.tilt), str(a.angle), str(a.outline), str(a.ss),
                              str(a.margin), str(a.scale)], check=True, capture_output=True, text=True).stdout
        n = a.size * a.ss
        with open(raw, 'rb') as fh:
            big = Image.frombytes('RGBA', (n, n), fh.read())
    img = big.convert('RGBa').resize((a.size, a.size), Image.LANCZOS).convert('RGBA')
    if a.glint != 'none':
        f = res.split()
        gx, gy, ex, ey = float(f[1]), float(f[2]), float(f[4]), float(f[5])
        k = a.size / 120
        sparkle(img, gx, gy, 9 * k, diag=0.0)                          # one glint on the crown
        sparkle(img, ex, ey, 5 * k, diag=0.0, width=0.6)               # the gem
    os.makedirs(os.path.dirname(os.path.abspath(a.out)), exist_ok=True)
    img.save(a.out)
    print(a.out)


if __name__ == '__main__':
    main()
