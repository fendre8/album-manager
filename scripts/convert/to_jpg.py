"""Convert PNG/HEIC files in a folder to JPG at maximum quality.

quality=100, no chroma subsampling (4:4:4), ICC profile + EXIF kept, EXIF
orientation baked in, file times copied. Originals are MOVED to --backup
(never deleted); an existing output is never overwritten. Writes a CSV log
with the size check and PSNR of every output against its source.
"""
import argparse, csv, math, os, shutil, sys

from PIL import Image, ImageChops, ImageOps, ImageStat
import pillow_heif

pillow_heif.register_heif_opener()
sys.stdout.reconfigure(encoding='utf-8', errors='replace')
Image.MAX_IMAGE_PIXELS = None
EXTS = ('.png', '.heic', '.heif')


def load_rgb(path):
    im = Image.open(path)
    icc = im.info.get('icc_profile')
    im = ImageOps.exif_transpose(im)
    exif = im.getexif()
    if 0x0112 in exif:
        exif[0x0112] = 1
    if im.mode in ('RGBA', 'LA', 'P', 'PA'):
        rgba = im.convert('RGBA')
        flat = Image.new('RGB', rgba.size, (255, 255, 255))
        flat.paste(rgba, mask=rgba.getchannel('A'))
        im = flat
    elif im.mode != 'RGB':
        im = im.convert('RGB')
    return im, icc, exif


def psnr(a, b):
    mse = sum(v for v in ImageStat.Stat(ImageChops.difference(a, b).point(lambda x: x * x)).mean) / 3
    return float('inf') if mse == 0 else 10 * math.log10(255 ** 2 / mse)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--dir', required=True)
    ap.add_argument('--backup', required=True)
    ap.add_argument('--log', required=True)
    a = ap.parse_args()
    os.makedirs(a.backup, exist_ok=True)

    rows = []
    for name in sorted(os.listdir(a.dir)):
        src = os.path.join(a.dir, name)
        base, ext = os.path.splitext(name)
        if not os.path.isfile(src) or ext.lower() not in EXTS:
            continue
        dst = os.path.join(a.dir, base + '.jpg')
        row = {'Eredeti': name, 'Uj': os.path.basename(dst), 'Meret': '', 'PSNR_dB': '', 'Megjegyzes': ''}
        try:
            if os.path.exists(dst) or os.path.exists(os.path.join(a.backup, name)):
                raise RuntimeError('a cel vagy a mentes mar letezik, kihagyva')
            im, icc, exif = load_rgb(src)
            kw = {'icc_profile': icc} if icc else {}
            if len(exif):
                kw['exif'] = exif.tobytes()
            im.save(dst, 'JPEG', quality=100, subsampling=0, optimize=True, **kw)
            st = os.stat(src)
            os.utime(dst, (st.st_atime, st.st_mtime))
            with Image.open(dst) as out:
                out.load()
                if out.size != im.size:
                    raise RuntimeError(f'meret elter: {out.size} != {im.size}')
                row['PSNR_dB'] = f'{psnr(im, out.convert("RGB")):.1f}'
            row['Meret'] = f'{im.size[0]}x{im.size[1]}'
            shutil.move(src, os.path.join(a.backup, name))
        except Exception as e:  # noqa: BLE001
            row['Megjegyzes'] = f'HIBA: {e}'
        rows.append(row)
        print(name, '->', row['Uj'], row['Meret'], row['PSNR_dB'], row['Megjegyzes'], flush=True)

    with open(a.log, 'w', newline='', encoding='utf-8-sig') as fh:
        w = csv.DictWriter(fh, fieldnames=list(rows[0]) if rows else ['Eredeti'], delimiter=';')
        w.writeheader()
        w.writerows(rows)
    print('KESZ', len(rows), 'fajl, hibas:', sum(1 for r in rows if r['Megjegyzes']))


if __name__ == '__main__':
    main()
