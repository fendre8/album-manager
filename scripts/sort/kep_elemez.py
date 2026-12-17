"""Quick statistics of a folder before cropping (read only).

Usage: kep_elemez.py <folder>

Prints file types, orientation (EXIF applied), pixel modes, the most common
sizes, and how many images are already 2:3 / 3:2 or would need side / top-bottom cuts.
"""
import os, sys
from collections import Counter
from PIL import Image, ImageOps
import pillow_heif; pillow_heif.register_heif_opener()
sys.stdout.reconfigure(encoding='utf-8')
d = sys.argv[1]
fs = sorted(f for f in os.listdir(d) if os.path.isfile(os.path.join(d, f)))
print('fajlok:', len(fs), dict(Counter(os.path.splitext(f)[1].lower() for f in fs)))
sizes, modes, cats = Counter(), Counter(), Counter()
for f in fs:
    im = ImageOps.exif_transpose(Image.open(os.path.join(d, f)))
    w, h = im.size; sizes[f'{w}x{h}'] += 1; modes[im.mode] += 1
    r = w / h
    cats['allo' if h > w else 'fekvo' if w > h else 'negyzet'] += 1
    if abs(r - 2/3) < 0.01 or abs(r - 1.5) < 0.01: cats['mar 2:3/3:2'] += 1
    if h > w and r > 2/3 + 0.01: cats['allo, de 2:3-nal szelesebb (fent/lent csik)'] += 1
    if w > h and r < 1.5 - 0.01: cats['fekvo, de 3:2-nel keskenyebb (oldalt csik)'] += 1
print('tajolas:', dict(cats)); print('modok:', dict(modes))
print('leggyakoribb meretek:', sizes.most_common(10))
