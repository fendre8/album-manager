"""Trim surplus black around padded screenshots while keeping 2:3 / 3:2.

For every source image the black-padded canvas is rebuilt in memory (same as
pad23.py). If that canvas has black on at least one horizontal side (top or
bottom) AND at least one vertical side (left or right), it is cropped to the
smallest 2:3 / 3:2 window that still holds all non-black content, centred on
the content. Black then remains on one axis at most.

Without --apply only a preview sheet + CSV are written; with --apply the
cropped images replace the matching files in --out.
"""
import argparse, csv, math, os, sys

import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageOps
import pillow_heif

pillow_heif.register_heif_opener()
sys.stdout.reconfigure(encoding='utf-8', errors='replace')
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from pad23 import canvas_size, fix_exact  # noqa: E402

DARK = 24          # a pixel brighter than this in any channel is content
MIN_FRAC = 0.004   # a row/column is content if at least this share of it is bright
TOL = 0.01         # black margin must exceed 1% of the side to count


def load_flat(path):
    im = Image.open(path)
    icc = im.info.get('icc_profile')
    im = ImageOps.exif_transpose(im)
    exif = im.getexif()
    if 0x0112 in exif:
        exif[0x0112] = 1
    if im.mode in ('RGBA', 'LA', 'P'):
        rgba = im.convert('RGBA')
        flat = Image.new('RGB', rgba.size, (0, 0, 0))
        flat.paste(rgba, mask=rgba.getchannel('A'))
        im = flat
    elif im.mode != 'RGB':
        im = im.convert('RGB')
    return im, exif, icc


def padded(im):
    w, h = im.size
    portrait = h > w
    cw, ch = fix_exact(*canvas_size(w, h), portrait)
    canvas = Image.new('RGB', (cw, ch), (0, 0, 0))
    canvas.paste(im, ((cw - w) // 2, (ch - h) // 2))
    return canvas, portrait


def content_box(img):
    a = np.asarray(img).max(axis=2) > DARK
    rows = np.where(a.mean(axis=1) >= MIN_FRAC)[0]
    cols = np.where(a.mean(axis=0) >= MIN_FRAC)[0]
    if len(rows) == 0 or len(cols) == 0:
        return None
    return int(cols[0]), int(rows[0]), int(cols[-1]) + 1, int(rows[-1]) + 1


def ratio_window(box, W, H, portrait):
    x0, y0, x1, y1 = box
    bw, bh = x1 - x0, y1 - y0
    r = 2 / 3 if portrait else 3 / 2
    if bw / bh > r:
        w, h = bw, bw / r
    else:
        w, h = bh * r, bh
    # integer size with the exact ratio: w = 2k, h = 3k (portrait) or w = 3k, h = 2k
    k = math.ceil(w / (2 if portrait else 3))
    k = max(k, math.ceil(h / (3 if portrait else 2)))
    w, h = (2 * k, 3 * k) if portrait else (3 * k, 2 * k)
    w, h = min(w, W), min(h, H)
    cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
    left = int(round(min(max(cx - w / 2, 0), W - w)))
    top = int(round(min(max(cy - h / 2, 0), H - h)))
    return left, top, left + w, top + h


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--src', required=True)
    ap.add_argument('--out', required=True, help='folder with the padded outputs (replaced with --apply)')
    ap.add_argument('--report', required=True)
    ap.add_argument('--sheet', required=True)
    ap.add_argument('--apply', action='store_true')
    a = ap.parse_args()

    files = sorted(f for f in os.listdir(a.src) if os.path.isfile(os.path.join(a.src, f)))
    rows, thumbs = [], []
    for name in files:
        base, ext = os.path.splitext(name)
        is_png = ext.lower() == '.png'
        oname = base + ('.png' if is_png else '.jpg')
        row = {'Forras': name, 'Kimenet': oname}
        try:
            im, exif, icc = load_flat(os.path.join(a.src, name))
            canvas, portrait = padded(im)
            W, H = canvas.size
            box = content_box(canvas)
            action = 'marad'
            win = (0, 0, W, H)
            if box:
                x0, y0, x1, y1 = box
                horiz = y0 > TOL * H or (H - y1) > TOL * H
                vert = x0 > TOL * W or (W - x1) > TOL * W
                if horiz and vert:
                    win = ratio_window(box, W, H, portrait)
                    if (win[2] - win[0], win[3] - win[1]) != (W, H):
                        action = 'vagas'
            row.update({'Arany': '2:3' if portrait else '3:2', 'Vaszon': f'{W}x{H}',
                        'Tartalom': '' if not box else f'{box[0]},{box[1]}-{box[2]},{box[3]}',
                        'Uj': f'{win[2] - win[0]}x{win[3] - win[1]}', 'Muvelet': action})
            if a.apply and action == 'vagas':
                outp = os.path.join(a.out, oname)
                res = canvas.crop(win)
                kw = {'icc_profile': icc} if icc else {}
                if is_png:
                    res.save(outp, optimize=True, **kw)
                else:
                    res.save(outp, quality=95, exif=exif.tobytes(), **kw)
                st = os.stat(os.path.join(a.src, name))
                os.utime(outp, (st.st_atime, st.st_mtime))
            t = canvas.copy()
            s = 240 / max(W, H)
            t = t.resize((max(1, round(W * s)), max(1, round(H * s))))
            d = ImageDraw.Draw(t)
            if box:
                d.rectangle([box[0] * s, box[1] * s, box[2] * s - 1, box[3] * s - 1], outline=(0, 200, 255), width=1)
            if action == 'vagas':
                d.rectangle([win[0] * s, win[1] * s, win[2] * s - 1, win[3] * s - 1], outline=(255, 0, 0), width=2)
            thumbs.append((t, f'{name}', f'{action}: {row["Vaszon"]} -> {row["Uj"]}' if action == 'vagas' else 'marad'))
        except Exception as e:  # noqa: BLE001
            row['Muvelet'] = f'HIBA: {e}'
        rows.append(row)
        print(name, row.get('Muvelet'), row.get('Vaszon', ''), '->', row.get('Uj', ''), flush=True)

    with open(a.report, 'w', newline='', encoding='utf-8-sig') as fh:
        w = csv.DictWriter(fh, fieldnames=['Forras', 'Kimenet', 'Arany', 'Vaszon', 'Tartalom', 'Uj', 'Muvelet'], delimiter=';')
        w.writeheader()
        w.writerows(rows)
    cols, cell, lab = 8, 250, 34
    rn = math.ceil(len(thumbs) / cols)
    sheet = Image.new('RGB', (cols * cell, rn * (cell + lab)), (128, 128, 128))
    d = ImageDraw.Draw(sheet)
    font = ImageFont.truetype('segoeui.ttf', 11)
    for i, (t, l1, l2) in enumerate(thumbs):
        x0 = (i % cols) * cell
        y0 = (i // cols) * (cell + lab)
        sheet.paste(t, (x0 + (cell - t.size[0]) // 2, y0 + 5))
        d.text((x0 + 4, y0 + cell - 2), l1[:44], fill='white', font=font)
        d.text((x0 + 4, y0 + cell + 12), l2[:44], fill=(255, 220, 0) if l2 != 'marad' else 'white', font=font)
    sheet.save(a.sheet, quality=88)
    print('KESZ:', sum(1 for r in rows if r.get('Muvelet') == 'vagas'), 'vagando,',
          sum(1 for r in rows if r.get('Muvelet') == 'marad'), 'marad,',
          sum(1 for r in rows if str(r.get('Muvelet', '')).startswith('HIBA')), 'hiba;',
          'ALKALMAZVA' if a.apply else 'csak elonezet')


if __name__ == '__main__':
    main()
