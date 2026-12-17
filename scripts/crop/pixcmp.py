"""Compare pixel sizes: source (EXIF-rotated) vs Meretezett_2 output; flag degraded outputs."""
import os, sys, csv
from PIL import Image, ImageOps
import pillow_heif
pillow_heif.register_heif_opener()
sys.stdout.reconfigure(encoding='utf-8', errors='replace')

src, out, csv_path = sys.argv[1:4]
srcs = sorted(f for f in os.listdir(src) if os.path.isfile(os.path.join(src, f)))
outs = {f.lower(): f for f in os.listdir(out)}
bases = {}
for f in srcs:
    bases.setdefault(os.path.splitext(f)[0].lower(), []).append(f)
coll = {b for b, l in bases.items() if len(l) > 1}

def out_name(n):
    base, ext = os.path.splitext(n); e = ext.lower()
    ne = '.png' if e == '.png' else '.jpg'
    if base.lower() in coll and e != '.jpg':
        return f'{base}_{e[1:]}{ne}'
    return base + ne

rows, missing = [], []
for f in srcs:
    with Image.open(os.path.join(src, f)) as im:
        raw = im.size
        sw, sh = ImageOps.exif_transpose(im).size if hasattr(im, 'getexif') else raw
    o = outs.get(out_name(f).lower())
    if not o:
        missing.append(f); continue
    with Image.open(os.path.join(out, o)) as im:
        ow, oh = im.size
    # largest 3:2 landscape crop that fits in source
    mw, mh = (sw, round(sw * 2 / 3)) if sw * 2 <= sh * 3 else (round(sh * 3 / 2), sh)
    issues = []
    if ow > sw or oh > sh:
        issues.append('FELNAGYITVA')
    if ow < mw - 3 or oh < mh - 3:
        issues.append(f'KISEBB A LEHETSEGESNEL ({mw}x{mh})')
    if abs(ow * 2 - oh * 3) > 3:
        issues.append('NEM 3:2')
    if oh > ow:
        issues.append('ALLO')
    keep = ow * oh / (sw * sh) * 100
    rows.append([f, o, f'{sw}x{sh}', f'{ow}x{oh}', f'{mw}x{mh}', f'{keep:.0f}', '; '.join(issues)])

with open(csv_path, 'w', newline='', encoding='utf-8-sig') as fh:
    w = csv.writer(fh, delimiter=';')
    w.writerow(['Forras', 'Kimenet', 'Forras_px', 'Kimenet_px', 'Max_3x2_px', 'Megtartott_%', 'Problema'])
    w.writerows(rows)

print('forras:', len(srcs), 'parositva:', len(rows), 'kimenet:', len(outs))
print('kimenet nelkuli forras:', missing)
matched = {r[1].lower() for r in rows}
print('forras nelkuli kimenet:', sorted(v for k, v in outs.items() if k not in matched))
bad = [r for r in rows if r[6]]
print('problemas:', len(bad))
for r in bad:
    print('  ', r)
keeps = sorted(int(r[5]) for r in rows)
print('megtartott pixel %: min', keeps[0], 'median', keeps[len(keeps)//2], 'max', keeps[-1])
print('<60% megtartva:', [(r[0], r[2], r[3], r[5]) for r in rows if int(r[5]) < 60])
small = [(r[0], r[3]) for r in rows if min(map(int, r[3].split('x'))) < 768]
print('kis kimenet (rovid oldal < 768 px):', len(small), small)
