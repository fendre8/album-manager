"""Incremental rename pass on a folder that was already renamed once.

Usage: incremental.py <folder> <log.csv> dry|run [name_regex]

Only files not yet named YYYYMMdd_hhmmss[_n].ext are touched. Reports files
that were renamed earlier but are gone now (usually deleted on purpose), then
plans renames from name_regex (optional, two groups YYYYMMDD / hhmmss) or EXIF
DateTimeOriginal. Clashes get _2, _3 and are md5-compared with the existing
file. 'dry' only prints; 'run' renames and appends to the log (regi_nev,uj_nev,forras).
"""
import sys, os, re, csv, unicodedata, hashlib
from PIL import Image

d, log_csv, mode = sys.argv[1], sys.argv[2], sys.argv[3]  # mode: dry | run
NAME_RE = re.compile(sys.argv[4]) if len(sys.argv) > 4 else None
DONE = re.compile(r"^\d{8}_\d{6}(_\d+)?\.[A-Za-z]+$")

log = list(csv.DictReader(open(log_csv, encoding="utf-8-sig")))
logged_new = {r["uj_nev"].lower() for r in log}
logged_old = {unicodedata.normalize("NFC", r["regi_nev"]) for r in log}

files = sorted(f for f in os.listdir(d) if os.path.isfile(os.path.join(d, f)))
present = {f.lower() for f in files}

missing = sorted(r["uj_nev"] for r in log if r["uj_nev"].lower() not in present)
print(f"files now: {len(files)}")
print(f"renamed earlier but now missing (deleted): {len(missing)}")
for m in missing:
    print("   ", m)

def exif_date(p):
    try:
        with Image.open(p) as im:
            v = im.getexif().get_ifd(0x8769).get(36867)
    except Exception as e:
        return None, repr(e)
    return v, ""

todo, nodate = [], []
for f in files:
    if DONE.match(f):
        continue
    nfc = unicodedata.normalize("NFC", f)
    ext = os.path.splitext(f)[1].lower()
    m = NAME_RE.search(nfc) if NAME_RE else None
    if m:
        todo.append((f, f"{m.group(1)}_{m.group(2)}", ext, "filename"))
        continue
    v, err = exif_date(os.path.join(d, f))
    if v and re.match(r"^\d{4}:\d{2}:\d{2} \d{2}:\d{2}:\d{2}$", v.strip()):
        v = v.strip()
        todo.append((f, v[0:4] + v[5:7] + v[8:10] + "_" + v[11:13] + v[14:16] + v[17:19], ext, "exif"))
    else:
        nodate.append((f, v, err))

new_nodate = [x for x in nodate if unicodedata.normalize("NFC", x[0]) not in logged_old]
print(f"\nnot yet renamed files: {len(todo) + len(nodate)}  -> with date: {len(todo)}, without date: {len(nodate)} (of which not seen last time: {len(new_nodate)})")
for x in new_nodate:
    print("   no date (new):", x[0], x[1] or "", x[2])

def md5(p):
    return hashlib.md5(open(p, "rb").read()).hexdigest()

taken = set(present)
plan = []
for f, base, ext, src in todo:
    n, cand = 1, base + ext
    while cand.lower() in taken:
        n += 1
        cand = f"{base}_{n}{ext}"
    taken.add(cand.lower())
    note = ""
    if n > 1:
        first = os.path.join(d, base + ext) if os.path.exists(os.path.join(d, base + ext)) else None
        if first:
            note = "identical to " + base + ext if md5(first) == md5(os.path.join(d, f)) else "differs from " + base + ext
        else:
            note = "clash with another new file"
    plan.append((f, cand, src, note))

print(f"\nplanned renames: {len(plan)}")
for f, new, src, note in plan:
    print(f"   {f} -> {new}  [{src}] {note}")

if mode == "run":
    with open(log_csv, "a", newline="", encoding="utf-8-sig") as fh:
        w = csv.writer(fh)
        for f, new, src, note in plan:
            dst = os.path.join(d, new)
            if os.path.exists(dst):
                raise SystemExit("EXISTS: " + dst)
            os.rename(os.path.join(d, f), dst)
            w.writerow([f, new, src])
    print("renamed", len(plan))
