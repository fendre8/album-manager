"""Face-aware 2:3 crop at full resolution.

Reads images from --src (never modified), writes cropped copies to --out
(never overwrites unless the name is listed in --redo), plus a CSV report and
contact sheets showing the crop frame and the detected faces.
"""
import argparse, csv, json, math, os, shutil, sys
from collections import Counter

import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageOps
import pillow_heif

pillow_heif.register_heif_opener()
sys.stdout.reconfigure(encoding='utf-8', errors='replace')
Image.MAX_IMAGE_PIXELS = None

JPEG_EXT = {'.jpg', '.jpeg'}
EXPECT = 'allo'
THUMB = 260


def load_upright(path):
    img = Image.open(path)
    img.load()
    icc = img.info.get('icc_profile')
    up = ImageOps.exif_transpose(img)
    exif = up.getexif()
    if 0x0112 in exif:
        exif[0x0112] = 1
    return up, exif, icc


def yunet_faces(detector, img):
    """Run YuNet at two scales; return boxes (x, y, w, h, score) as fractions."""
    W, H = img.size
    rgb = img.convert('RGB')
    found = []
    for side in (1280, 2560):
        s = min(1.0, side / max(W, H))
        w, h = max(1, round(W * s)), max(1, round(H * s))
        arr = np.asarray(rgb.resize((w, h), Image.BILINEAR))[:, :, ::-1].copy()
        detector.setInputSize((w, h))
        _, faces = detector.detect(arr)
        if faces is not None:
            for f in faces:
                found.append((f[0] / w, f[1] / h, f[2] / w, f[3] / h, float(f[14])))
        if s == 1.0:
            break
    return found


def iou(a, b):
    ax2, ay2, bx2, by2 = a[0] + a[2], a[1] + a[3], b[0] + b[2], b[1] + b[3]
    iw = max(0.0, min(ax2, bx2) - max(a[0], b[0]))
    ih = max(0.0, min(ay2, by2) - max(a[1], b[1]))
    inter = iw * ih
    return inter / (a[2] * a[3] + b[2] * b[3] - inter + 1e-9)


def merge(boxes):
    out = []
    for b in sorted(boxes, key=lambda b: -b[2] * b[3]):
        if all(iou(b, o) < 0.3 for o in out):
            out.append(b)
    return out


def feasible(L, S, iv):
    """Range of offsets [lo, hi] of a window S on axis L containing all intervals, or None."""
    lo = max(0.0, max(b for a, b in iv) - S)
    hi = min(L - S, min(a for a, b in iv))
    return (lo, hi) if lo <= hi else None


def best_cover(L, S, faces, W, H, axis, biggest, ideal):
    """When not every head fits: the offset that keeps the most face area visible.

    The face itself counts 10x more than the margin around it (hair, ears);
    big (main) faces count 10x more than small background ones; for the
    vertical axis the top of the head counts extra. Ties go to the centre.
    """
    def span(f, m_lo, m_hi):
        if axis == 'oldalt':
            x, w = f[0] * W, f[2] * W
        else:
            x, w = f[1] * H, f[3] * H
        return x - m_lo * w, x + (1 + m_hi) * w

    def vis(a, b, o):
        return max(0.0, min(b, o + S) - max(a, o)) / max(b - a, 1e-9)

    best, best_key = round(ideal), None
    for o in sorted(set(range(0, int(L - S) + 1, 4)) | {int(L - S)}):
        score = 0.0
        for f in faces:
            wt = f[2] * f[3] * (1.0 if f[3] >= 0.35 * biggest else 0.1)
            a, b = span(f, 0, 0)
            ma, mb = span(f, 0.3, 0.3) if axis == 'oldalt' else span(f, 0.7, 0.3)
            score += wt * (10 * vis(a, b, o) + vis(ma, mb, o))
        key = (round(score, 6), -abs(o - ideal))
        if best_key is None or key > best_key:
            best, best_key = o, key
    return best


def plan_crop(W, H, faces, override):
    """Return (cx, cy, cw, ch, axis, flags)."""
    target = 2 / 3 if H >= W else 3 / 2
    flags = []
    if (EXPECT == 'allo' and W > H) or (EXPECT == 'fekvo' and H > W):
        flags.append('rossz tajolas')
    if W / H > target:
        cw, ch, axis = round(H * target), H, 'oldalt'
    else:
        cw, ch, axis = W, round(W / target), 'fent/lent'
    if abs(cw - W) <= 1 and abs(ch - H) <= 1:
        return 0, 0, W, H, 'nincs vagas', flags
    L, S = (W, cw) if axis == 'oldalt' else (H, ch)
    maxo = L - S
    ideal = maxo / 2

    def interval(f):
        x, y, w, h = f[0] * W, f[1] * H, f[2] * W, f[3] * H
        if axis == 'oldalt':
            return (x - 0.3 * w, x + 1.3 * w)
        return (y - 0.7 * h, y + 1.3 * h)

    if override is not None:
        o = {'bal': 0, 'fent': 0, 'jobb': 1, 'lent': 1, 'kozep': 0.5}.get(override)
        o = float(override) if o is None else o
        off = round(maxo * o)
        flags.append(f'kezi: {override}')
    elif not faces:
        off = round(ideal)
        flags.append('nincs arc')
    else:
        biggest = max(f[3] for f in faces)
        primary = [interval(f) for f in faces if f[3] >= 0.35 * biggest]
        allf = [interval(f) for f in faces]
        rng = feasible(L, S, primary)
        if rng is None:
            flags.append('nem fer bele minden fo arc')
            off = best_cover(L, S, faces, W, H, axis, biggest, ideal)
        else:
            rng_all = feasible(L, S, allf)
            if rng_all and rng_all[0] <= rng[1] and rng[0] <= rng_all[1]:
                rng = (max(rng[0], rng_all[0]), min(rng[1], rng_all[1]))
            off = min(max(ideal, rng[0]), rng[1])
        off = round(min(max(off, 0), maxo))
        # any main face box (without margin) cut by the frame? (tiny background faces ignored)
        for f in (f for f in faces if f[3] >= 0.35 * biggest):
            a, b = (f[0] * W, (f[0] + f[2]) * W) if axis == 'oldalt' else (f[1] * H, (f[1] + f[3]) * H)
            if a < off - 1 or b > off + S + 1:
                flags.append('arc a vagas szelen')
                break
    cx, cy = (off, 0) if axis == 'oldalt' else (0, off)
    return cx, cy, cw, ch, axis, flags


def out_name(src_name, colliding):
    base, ext = os.path.splitext(src_name)
    ext_l = ext.lower()
    new_ext = '.png' if ext_l == '.png' else '.jpg'
    if base.lower() in colliding and ext_l != '.jpg':
        return f'{base}_{ext_l[1:]}{new_ext}'
    return base + new_ext


def draw_thumb(up, crop, yfaces, wfaces, label, font):
    W, H = up.size
    s = THUMB / max(W, H)
    t = up.convert('RGB').resize((max(1, round(W * s)), max(1, round(H * s))), Image.BILINEAR)
    tw, th = t.size
    cx, cy, cw, ch = [v * s for v in crop]
    mask = Image.new('L', t.size, 255)
    ImageDraw.Draw(mask).rectangle([cx, cy, cx + cw, cy + ch], fill=0)
    dark = Image.blend(t, Image.new('RGB', t.size, (0, 0, 0)), 0.6)
    t = Image.composite(dark, t, mask)
    d = ImageDraw.Draw(t)
    for f in yfaces:
        d.rectangle([f[0] * tw, f[1] * th, (f[0] + f[2]) * tw, (f[1] + f[3]) * th], outline=(255, 230, 0), width=2)
    for f in wfaces:
        d.rectangle([f[0] * tw, f[1] * th, (f[0] + f[2]) * tw, (f[1] + f[3]) * th], outline=(0, 220, 255), width=1)
    d.rectangle([cx, cy, cx + cw - 1, cy + ch - 1], outline=(255, 0, 0), width=2)
    return t, label


def make_sheets(items, prefix, font, per_sheet=40, cols=8):
    paths = []
    cell_w, cell_h, lab = THUMB + 10, THUMB + 10, 34
    for si in range(0, len(items), per_sheet):
        chunk = items[si:si + per_sheet]
        rows = math.ceil(len(chunk) / cols)
        sheet = Image.new('RGB', (cols * cell_w, rows * (cell_h + lab)), 'white')
        d = ImageDraw.Draw(sheet)
        for i, (t, label) in enumerate(chunk):
            x0 = (i % cols) * cell_w + 5
            y0 = (i // cols) * (cell_h + lab) + 5
            sheet.paste(t, (x0 + (THUMB - t.size[0]) // 2, y0))
            for li, line in enumerate(label.split('\n')[:2]):
                d.text((x0, y0 + THUMB + 2 + li * 15), line[:40], fill=(200, 0, 0) if li == 1 else 'black', font=font)
        p = f'{prefix}_{si // per_sheet + 1:02d}.jpg'
        sheet.save(p, quality=88)
        paths.append(p)
    return paths


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--src', required=True)
    ap.add_argument('--out', required=True)
    ap.add_argument('--model', required=True)
    ap.add_argument('--winfaces')
    ap.add_argument('--report', required=True)
    ap.add_argument('--sheets', required=True, help='folder for contact sheets')
    ap.add_argument('--only', nargs='*', help='process only these source names')
    ap.add_argument('--overrides', help='JSON file: {source name: bal|jobb|fent|lent|kozep|0..1}')
    ap.add_argument('--redo', nargs='*', default=[], help='source names whose output may be replaced')
    ap.add_argument('--redo-all', action='store_true', help='replace every output this run produces')
    ap.add_argument('--skip', nargs='*', default=[], help='source names to leave out entirely (outputs the user deleted)')
    ap.add_argument('--expect', choices=['allo', 'fekvo'], default='allo', help='orientation expected in --src')
    a = ap.parse_args()
    global EXPECT
    EXPECT = a.expect

    os.makedirs(a.out, exist_ok=True)
    os.makedirs(a.sheets, exist_ok=True)
    overrides = json.load(open(a.overrides, encoding='utf-8')) if a.overrides else {}
    win = {}
    if a.winfaces:
        with open(a.winfaces, encoding='utf-8-sig') as fh:
            for r in csv.DictReader(fh, delimiter=';'):
                boxes = [tuple(float(v) for v in b.split(',')) + (1.0,) for b in r['Faces'].split('|') if b]
                win[r['Name']] = (r['Landscape'], boxes)

    files = sorted(f for f in os.listdir(a.src) if os.path.isfile(os.path.join(a.src, f)))
    counts = Counter(os.path.splitext(f)[0].lower() for f in files)
    colliding = {b for b, c in counts.items() if c > 1}
    todo = [f for f in files if (not a.only or f in a.only) and f not in a.skip]

    # 0.7: real faces scored >= 0.74 in tests; food/flowers/jars scored mostly below
    det = cv2.FaceDetectorYN.create(a.model, '', (320, 320), 0.7, 0.3, 5000)
    font = ImageFont.truetype('segoeui.ttf', 12)
    report, thumbs, flagged = [], [], []
    for n, name in enumerate(todo, 1):
        src = os.path.join(a.src, name)
        oname = out_name(name, colliding)
        dst = os.path.join(a.out, oname)
        row = {'Forras': name, 'Kimenet': oname}
        try:
            up, exif, icc = load_upright(src)
            W, H = up.size
            yf = yunet_faces(det, up)
            wf = []
            if name in win:
                land, boxes = win[name]
                if land == '' or int(land) == int(W > H):
                    wf = boxes
            faces = merge(yf + wf)
            cx, cy, cw, ch, axis, flags = plan_crop(W, H, faces, overrides.get(name))
            if min(W, H) < 1500:
                flags.append('kis felbontas')
            if os.path.exists(dst) and name not in a.redo and not a.redo_all:
                flags.append('MAR LETEZIK, kihagyva')
            else:
                ext = os.path.splitext(name)[1].lower()
                if axis == 'nincs vagas' and ext in JPEG_EXT | {'.png'}:
                    shutil.copy2(src, dst)
                else:
                    out = up.crop((cx, cy, cx + cw, cy + ch))
                    kw = {}
                    if icc:
                        kw['icc_profile'] = icc
                    if ext == '.png':
                        out.save(dst, optimize=True, **kw)
                    else:
                        if out.mode != 'RGB':
                            out = out.convert('RGB')
                        out.save(dst, quality=95, exif=exif.tobytes(), optimize=True, **kw)
                    st = os.stat(src)
                    os.utime(dst, (st.st_atime, st.st_mtime))
            row.update({'Eredeti': f'{W}x{H}', 'Vagott': f'{cw}x{ch}', 'Tengely': axis,
                        'Eltolas': cx if axis == 'oldalt' else cy,
                        'MaxEltolas': (W - cw) if axis == 'oldalt' else (H - ch),
                        'ArcYuNet': len(yf), 'ArcWindows': len(wf), 'ArcOsszes': len(faces),
                        'Megjegyzes': ', '.join(flags)})
            label = f'{name}  arc:{len(faces)}\n' + ', '.join(f for f in flags if f != 'kis felbontas')
            th = draw_thumb(up, (cx, cy, cw, ch), [f for f in yf], wf, label, font)
            thumbs.append(th)
            if any(f in ('nincs arc', 'nem fer bele minden fo arc', 'arc a vagas szelen', 'rossz tajolas') for f in flags):
                flagged.append(th)
            up.close()
        except Exception as e:  # noqa: BLE001
            row['Megjegyzes'] = f'HIBA: {e}'
        report.append(row)
        print(f'{n}/{len(todo)} {name} -> {row.get("Vagott", "")} {row.get("Megjegyzes", "")}', flush=True)

    cols = ['Forras', 'Kimenet', 'Eredeti', 'Vagott', 'Tengely', 'Eltolas', 'MaxEltolas',
            'ArcYuNet', 'ArcWindows', 'ArcOsszes', 'Megjegyzes']
    with open(a.report, 'w', newline='', encoding='utf-8-sig') as fh:
        w = csv.DictWriter(fh, fieldnames=cols, delimiter=';')
        w.writeheader()
        w.writerows(report)
    s1 = make_sheets(thumbs, os.path.join(a.sheets, 'kontaktlap'), font)
    s2 = make_sheets(flagged, os.path.join(a.sheets, 'ellenorizendo'), font)
    c = Counter()
    for r in report:
        for f in filter(None, (r.get('Megjegyzes') or '').split(', ')):
            c[f.split(':')[0]] += 1
    print('KESZ', len(report), 'kep;', dict(c))
    print('Kontaktlapok:', len(s1), 'Ellenorizendo lapok:', len(s2))


if __name__ == '__main__':
    main()
