"""Compare face boxes of the .NET detectors with the Python reference.

Usage: python compare_faces.py <faces_python.csv> <faces_dotnet.csv>
For every file and detector: box count vs. python, and for matched boxes (greedy,
IoU >= 0.5) the mean IoU and the largest corner difference in % of the image.
"""
import csv, sys
from collections import defaultdict


def load(path):
    out = defaultdict(dict)
    with open(path, encoding='utf-8-sig') as fh:
        for r in csv.DictReader(fh, delimiter=';'):
            boxes = [tuple(map(float, b.split(','))) for b in r['faces'].split('|') if b]
            out[r['file']][r['detector']] = (boxes, int(r['ms']))
    return out


def iou(a, b):
    iw = max(0, min(a[0] + a[2], b[0] + b[2]) - max(a[0], b[0]))
    ih = max(0, min(a[1] + a[3], b[1] + b[3]) - max(a[1], b[1]))
    i = iw * ih
    return i / (a[2] * a[3] + b[2] * b[3] - i)


py, net = load(sys.argv[1]), load(sys.argv[2])
totals = defaultdict(lambda: [0, 0, 0, 0.0, 0.0, 0])  # files, same count, matched, iou sum, max diff, ms
for f in sorted(py):
    ref, ref_ms = py[f]['python']
    totals['python'][0] += 1
    totals['python'][5] += ref_ms
    for d, (boxes, ms) in sorted(net.get(f, {}).items()):
        t = totals[d]
        t[0] += 1
        t[1] += len(boxes) == len(ref)
        t[5] += ms
        left = list(boxes)
        for r in ref:
            best = max(left, key=lambda b: iou(r, b), default=None)
            if best and iou(r, best) >= 0.5:
                left.remove(best)
                t[2] += 1
                t[3] += iou(r, best)
                t[4] = max(t[4], max(abs(r[i] - best[i]) for i in range(4)) * 100)
        print(f"{f[:40]:40} {d:12} python {len(ref):2}  this {len(boxes):2}")
print()
ref_boxes = sum(len(py[f]['python'][0]) for f in py)
print(f"python reference: {ref_boxes} boxes in {totals['python'][0]} files, {totals['python'][5]} ms")
for d, (n, same, matched, s, mx, ms) in sorted(totals.items()):
    if d == 'python':
        continue
    print(f"{d:12} files {n}, same count {same}/{n}, matched {matched}/{ref_boxes} python boxes, "
          f"mean IoU {s / matched if matched else 0:.3f}, max corner diff {mx:.2f}% , total {ms} ms")
