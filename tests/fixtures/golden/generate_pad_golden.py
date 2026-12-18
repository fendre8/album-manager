"""Generate pad-golden.csv and trim-golden.csv from the reference pad23.py / trim23.py (CC0).

Usage (from the repository root, Python 3.12+ with scripts/requirements.txt):
    python tests/fixtures/golden/generate_pad_golden.py

pad-golden.csv:  image size -> canvas size and image position (canvas_size + fix_exact).
trim-golden.csv: a synthetic image -> padded canvas, content box, trim window (content_box,
ratio_window and the decision in trim23.main). The image is black with filled rectangles
"x0,y0,x1,y1,v" drawn in order, colour RGB (v, v // 2, 0); the C# test draws the same.
Fixed seed: re-running gives the same files.
"""
import csv
import os
import random
import sys

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, '..', '..', '..', 'scripts', 'crop'))
from pad23 import canvas_size, fix_exact  # noqa: E402
import trim23  # noqa: E402


def pad(w, h):
    portrait = h > w
    cw, ch = fix_exact(*canvas_size(w, h), portrait)
    return cw, ch, (cw - w) // 2, (ch - h) // 2


def pad_rows(rnd):
    sizes = set()
    for n in range(1, 40):                       # tiny sizes, all combinations
        for m in range(1, 40):
            sizes.add((n, m))
    for base in (1200, 1800, 2000, 3000, 3024, 4032, 1080, 2340, 1365, 2048):
        for d in range(-3, 4):                   # 1-px rounding cases around common sizes
            sizes.add((base + d, base * 3 // 2))
            sizes.add((base * 3 // 2, base + d))
            sizes.add((base + d, base))
    while len(sizes) < 4000:
        sizes.add((rnd.randint(1, 9000), rnd.randint(1, 9000)))
    for w, h in sorted(sizes):
        yield (w, h, *pad(w, h))


def draw(w, h, shapes):
    a = np.zeros((h, w, 3), dtype=np.uint8)
    for x0, y0, x1, y1, v in shapes:
        a[y0:y1, x0:x1] = (v, v // 2, 0)
    return Image.fromarray(a, 'RGB')


def trim_case(im):
    canvas, portrait = trim23.padded(im)
    W, H = canvas.size
    box = trim23.content_box(canvas)
    win, action = (0, 0, W, H), 'keep'
    if box:
        x0, y0, x1, y1 = box
        horiz = y0 > trim23.TOL * H or (H - y1) > trim23.TOL * H
        vert = x0 > trim23.TOL * W or (W - x1) > trim23.TOL * W
        if horiz and vert:
            win = trim23.ratio_window(box, W, H, portrait)
            if (win[2] - win[0], win[3] - win[1]) != (W, H):
                action = 'trim'
    return W, H, box, win, action


def trim_shapes(rnd):
    for _ in range(400):
        w, h = rnd.randint(20, 1400), rnd.randint(20, 1400)
        kind = rnd.random()
        shapes = []
        if kind < 0.5:      # content with dark borders (a screenshot with black bars)
            x0, y0 = rnd.randint(0, w // 3), rnd.randint(0, h // 3)
            x1, y1 = rnd.randint(x0 + 1, w), rnd.randint(y0 + 1, h)
            shapes.append((x0, y0, x1, y1, rnd.choice([25, 26, 60, 200, 255])))
        elif kind < 0.65:   # full content
            shapes.append((0, 0, w, h, 180))
        elif kind < 0.75:   # dim only: no content at all
            shapes.append((0, 0, w, h, rnd.choice([0, 10, 24])))
        else:               # a main block plus thin lines around the 0.4 % threshold
            x0, y0 = rnd.randint(0, w // 2), rnd.randint(0, h // 2)
            shapes.append((x0, y0, rnd.randint(x0 + 1, w), rnd.randint(y0 + 1, h), 200))
            for _ in range(rnd.randint(1, 3)):
                y = rnd.randrange(h)
                length = rnd.randint(1, max(1, w // 50))
                x = rnd.randint(0, w - length)
                shapes.append((x, y, x + length, y + 1, 255))
                x = rnd.randrange(w)
                length = rnd.randint(1, max(1, h // 50))
                y = rnd.randint(0, h - length)
                shapes.append((x, y, x + 1, y + length, 255))
        yield w, h, shapes


def main():
    rnd = random.Random(20261218)
    with open(os.path.join(HERE, 'pad-golden.csv'), 'w', newline='', encoding='utf-8') as fh:
        w = csv.writer(fh, delimiter=';', lineterminator='\n')
        w.writerow(['width', 'height', 'canvasWidth', 'canvasHeight', 'imageX', 'imageY'])
        n = sum(1 for row in pad_rows(rnd) if w.writerow(row) or True)
    print(f'{n} rows -> pad-golden.csv')

    with open(os.path.join(HERE, 'trim-golden.csv'), 'w', newline='', encoding='utf-8') as fh:
        w = csv.writer(fh, delimiter=';', lineterminator='\n')
        w.writerow(['width', 'height', 'shapes', 'canvasWidth', 'canvasHeight', 'content', 'window', 'action'])
        n = 0
        for iw, ih, shapes in trim_shapes(rnd):
            W, H, box, win, action = trim_case(draw(iw, ih, shapes))
            w.writerow([iw, ih, '|'.join(','.join(map(str, s)) for s in shapes), W, H,
                        '' if box is None else ','.join(map(str, box)), ','.join(map(str, win)), action])
            n += 1
    print(f'{n} rows -> trim-golden.csv')


if __name__ == '__main__':
    main()
