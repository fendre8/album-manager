"""Check Meretezett_2 against the report: every source has an output, outputs are 2:3, full-res."""
import csv, os, sys
from collections import Counter
from PIL import Image

sys.stdout.reconfigure(encoding='utf-8', errors='replace')
src, out, report = sys.argv[1:4]
expect = sys.argv[4] if len(sys.argv) > 4 else 'allo'
rows = list(csv.DictReader(open(report, encoding='utf-8-sig'), delimiter=';'))
srcs = sorted(f for f in os.listdir(src) if os.path.isfile(os.path.join(src, f)))
outs = sorted(os.listdir(out))
print('forras:', len(srcs), 'riport sor:', len(rows), 'kimenet:', len(outs))
missing = [f for f in srcs if f not in {r['Forras'] for r in rows}]
print('riportbol hianyzo forras:', missing)
errs = [r for r in rows if 'HIBA' in (r['Megjegyzes'] or '')]
print('hibas:', [(r['Forras'], r['Megjegyzes']) for r in errs])
dup = [k for k, c in Counter(r['Kimenet'] for r in rows).items() if c > 1]
print('kimenet-nev utkozes:', dup)
extra = set(outs) - {r['Kimenet'] for r in rows}
print('riportban nem szereplo kimenet:', sorted(extra))
bad, small = [], 0
for r in rows:
    p = os.path.join(out, r['Kimenet'])
    if not os.path.exists(p):
        bad.append((r['Kimenet'], 'NINCS FAJL')); continue
    w, h = Image.open(p).size
    if f'{w}x{h}' != r['Vagott']:
        bad.append((r['Kimenet'], f'meret {w}x{h} != {r["Vagott"]}'))
    if abs(max(w, h) * 2 - min(w, h) * 3) > 3:
        bad.append((r['Kimenet'], f'arany {w}x{h}'))
    if (expect == 'allo' and w > h) or (expect == 'fekvo' and h > w):
        bad.append((r['Kimenet'], 'rossz tajolas'))
    ow, oh = map(int, r['Eredeti'].split('x'))
    if max(w, h) < max(ow, oh) * 0.8 and min(w, h) < min(ow, oh) * 0.8:
        small += 1; bad.append((r['Kimenet'], f'tul kicsi {w}x{h} vs {ow}x{oh}'))
print('problemak:', bad)
print('tengely:', dict(Counter(r['Tengely'] for r in rows)))
flags = Counter()
for r in rows:
    for f in filter(None, (r['Megjegyzes'] or '').split(', ')):
        flags[f.split(':')[0]] += 1
print('jelzesek:', dict(flags))
print('meret: forras {:.0f} MB, kimenet {:.0f} MB'.format(
    sum(os.path.getsize(os.path.join(src, f)) for f in srcs) / 2**20,
    sum(os.path.getsize(os.path.join(out, f)) for f in outs) / 2**20))
