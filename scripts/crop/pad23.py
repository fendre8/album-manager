"""Pad images onto a black canvas to exactly 2:3 (portrait) or 3:2 (landscape).

Nothing is cut and nothing is resized: the original pixels are centred on a
larger black canvas. Sources in --src are never modified; outputs go to --out
and are never overwritten. Writes a CSV report and a contact sheet.
"""
import argparse, csv, math, os, sys

from PIL import Image, ImageDraw, ImageFont, ImageOps
import pillow_heif

pillow_heif.register_heif_opener()
sys.stdout.reconfigure(encoding='utf-8', errors='replace')
Image.MAX_IMAGE_PIXELS = None


def canvas_size(w, h):
    if h > w:   # portrait -> 2:3
        return (max(w, math.ceil(h * 2 / 3)), max(h, math.ceil(w * 3 / 2)))
    return (max(w, math.ceil(h * 3 / 2)), max(h, math.ceil(w * 2 / 3)))  # landscape/square -> 3:2


def fix_exact(cw, ch, portrait):
    """ceil() can leave a 1px rounding gap; grow the canvas until the ratio is exact."""
    for _ in range(12):
        if portrait and cw * 3 == ch * 2:
            break
        if not portrait and cw * 2 == ch * 3:
            break
        if portrait:
            if cw * 3 < ch * 2:
                cw += 1
            else:
                ch += 1
        else:
            if cw * 2 < ch * 3:
                cw += 1
            else:
                ch += 1
    return cw, ch


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--src', required=True)
    ap.add_argument('--out', required=True)
    ap.add_argument('--report', required=True)
    ap.add_argument('--sheet', required=True)
    a = ap.parse_args()
    os.makedirs(a.out, exist_ok=True)

    files = sorted(f for f in os.listdir(a.src) if os.path.isfile(os.path.join(a.src, f)))
    rows, thumbs = [], []
    for name in files:
        src = os.path.join(a.src, name)
        base, ext = os.path.splitext(name)
        ext = ext.lower()
        is_png = ext == '.png'
        dst = os.path.join(a.out, base + ('.png' if is_png else '.jpg'))
        row = {'Forras': name, 'Kimenet': os.path.basename(dst)}
        try:
            if os.path.exists(dst):
                raise RuntimeError('a kimenet mar letezik, kihagyva')
            im = Image.open(src)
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
            w, h = im.size
            portrait = h > w
            cw, ch = fix_exact(*canvas_size(w, h), portrait)
            canvas = Image.new('RGB', (cw, ch), (0, 0, 0))
            x, y = (cw - w) // 2, (ch - h) // 2
            canvas.paste(im, (x, y))
            kw = {'icc_profile': icc} if icc else {}
            if is_png:
                canvas.save(dst, optimize=True, **kw)
            else:
                canvas.save(dst, quality=95, exif=exif.tobytes(), **kw)
            st = os.stat(src)
            os.utime(dst, (st.st_atime, st.st_mtime))
            row.update({'Eredeti': f'{w}x{h}', 'Uj': f'{cw}x{ch}', 'Arany': '2:3' if portrait else '3:2',
                        'Sav': 'oldalt' if cw > w else ('fent/lent' if ch > h else 'nincs'),
                        'Megjegyzes': ''})
            t = canvas.copy()
            t.thumbnail((240, 240))
            thumbs.append((t, f'{name}  {w}x{h} -> {cw}x{ch}'))
        except Exception as e:  # noqa: BLE001
            row['Megjegyzes'] = f'HIBA: {e}'
        rows.append(row)
        print(name, '->', row.get('Uj', ''), row['Megjegyzes'], flush=True)

    with open(a.report, 'w', newline='', encoding='utf-8-sig') as fh:
        w = csv.DictWriter(fh, fieldnames=['Forras', 'Kimenet', 'Eredeti', 'Uj', 'Arany', 'Sav', 'Megjegyzes'], delimiter=';')
        w.writeheader()
        w.writerows(rows)

    if thumbs:
        cols, cell, lab = 8, 250, 20
        rows_n = math.ceil(len(thumbs) / cols)
        sheet = Image.new('RGB', (cols * cell, rows_n * (cell + lab)), (128, 128, 128))
        d = ImageDraw.Draw(sheet)
        font = ImageFont.truetype('segoeui.ttf', 11)
        for i, (t, label) in enumerate(thumbs):
            x0 = (i % cols) * cell + (cell - t.size[0]) // 2
            y0 = (i // cols) * (cell + lab) + 5
            sheet.paste(t, (x0, y0))
            d.text(((i % cols) * cell + 4, (i // cols) * (cell + lab) + cell - 2), label[:44], fill='white', font=font)
        sheet.save(a.sheet, quality=88)
    print('KESZ', len(rows), 'kep, hibas:', sum(1 for r in rows if r['Megjegyzes']))


if __name__ == '__main__':
    main()
