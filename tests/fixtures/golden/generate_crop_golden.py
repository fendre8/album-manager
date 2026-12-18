"""Generate crop-golden.csv: the reference plan_crop on synthetic inputs (CC0, no photos).

Usage (from the repository root, Python 3.12+ with scripts/requirements.txt):
    python tests/fixtures/golden/generate_crop_golden.py

Each row: image size, merged face boxes (fractions, repr precision), an optional manual
position, and what scripts/crop/crop23.py plan_crop returns for them with EXPECT = 'allo'.
The C# CropPlanner must reproduce every row (CropPlannerGoldenTests). Re-running gives the
same file: the cases come from a fixed seed.
"""
import csv
import os
import random
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, '..', '..', '..', 'scripts', 'crop'))
import crop23  # noqa: E402

crop23.EXPECT = 'allo'
SIZES = [(3024, 4032), (4032, 3024), (3000, 3000), (2048, 1536), (1536, 2048), (1080, 2340),
         (2340, 1080), (6000, 4000), (4000, 6000), (800, 600), (1200, 1800), (1800, 1200),
         (1201, 1800), (1000, 1499), (4000, 3000), (640, 640), (1365, 2048), (100, 400)]


def random_face(rnd, big):
    h = rnd.uniform(0.15, 0.45) if big else rnd.uniform(0.02, 0.12)
    w = h * rnd.uniform(0.55, 1.0)
    return (rnd.uniform(-0.05, 1.0 - w * 0.5), rnd.uniform(-0.05, 1.0 - h * 0.5), w, h, rnd.uniform(0.7, 1.0))


def cases():
    rnd = random.Random(20261218)
    for W, H in SIZES:
        yield W, H, [], None
        for pos in ('0', '0.5', '1', '0.25'):
            yield W, H, [], pos
    for _ in range(1500):
        W, H = rnd.choice(SIZES) if rnd.random() < 0.7 else (rnd.randint(200, 6000), rnd.randint(200, 6000))
        kind = rnd.random()
        if kind < 0.35:      # one or two main faces
            faces = [random_face(rnd, True) for _ in range(rnd.randint(1, 2))]
        elif kind < 0.65:    # a group
            faces = [random_face(rnd, rnd.random() < 0.7) for _ in range(rnd.randint(3, 8))]
        elif kind < 0.85:    # faces spread wide: often not all fit
            faces = [random_face(rnd, True) for _ in range(rnd.randint(2, 4))]
            for i, f in enumerate(faces):
                faces[i] = ((i / max(1, len(faces) - 1)) * (1 - f[2]), f[1], f[2], f[3], f[4])
        else:                # background faces only, or tiny ones
            faces = [random_face(rnd, False) for _ in range(rnd.randint(1, 5))]
        faces = crop23.merge(faces)
        yield W, H, faces, None


def main():
    path = os.path.join(HERE, 'crop-golden.csv')
    rows = 0
    with open(path, 'w', newline='', encoding='utf-8') as fh:
        w = csv.writer(fh, delimiter=';', lineterminator='\n')
        w.writerow(['width', 'height', 'faces', 'position', 'x', 'y', 'w', 'h', 'axis', 'flags'])
        for W, H, faces, pos in cases():
            cx, cy, cw, ch, axis, flags = crop23.plan_crop(W, H, faces, pos)
            w.writerow([W, H, '|'.join(','.join(repr(float(v)) for v in f) for f in faces), pos or '',
                        cx, cy, cw, ch, axis, '|'.join(f.split(':')[0] for f in flags)])
            rows += 1
    print(f'{rows} rows -> {os.path.relpath(path)}')


if __name__ == '__main__':
    main()
