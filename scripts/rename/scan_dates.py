"""Read the EXIF dates of every file in a folder (read only).

Usage: scan_dates.py <folder> <dates.csv>

CSV columns: name, DateTimeOriginal, DateTimeDigitized, DateTime, err.
Prints a summary: how many files have which date, the date formats seen,
and the files with no date at all.
"""
import sys, os, re, csv
from PIL import Image

d = sys.argv[1]
out = sys.argv[2]
rows = []
for name in sorted(os.listdir(d)):
    p = os.path.join(d, name)
    if not os.path.isfile(p):
        continue
    dto = dtd = dt = None
    err = ""
    try:
        with Image.open(p) as im:
            ex = im.getexif()
            dt = ex.get(306)
            sub = ex.get_ifd(0x8769)
            dto = sub.get(36867)
            dtd = sub.get(36868)
    except Exception as e:
        err = repr(e)
    rows.append({"name": name, "DateTimeOriginal": dto or "", "DateTimeDigitized": dtd or "", "DateTime": dt or "", "err": err})

with open(out, "w", newline="", encoding="utf-8") as f:
    w = csv.DictWriter(f, fieldnames=list(rows[0].keys()))
    w.writeheader(); w.writerows(rows)

n = len(rows)
has_o = sum(1 for r in rows if r["DateTimeOriginal"])
has_d_only = sum(1 for r in rows if not r["DateTimeOriginal"] and r["DateTimeDigitized"])
has_dt_only = sum(1 for r in rows if not r["DateTimeOriginal"] and not r["DateTimeDigitized"] and r["DateTime"])
none = [r["name"] for r in rows if not (r["DateTimeOriginal"] or r["DateTimeDigitized"] or r["DateTime"])]
print("total", n, "orig", has_o, "digitized_only", has_d_only, "datetime_only", has_dt_only, "none", len(none))
print("errors", [r for r in rows if r["err"]][:5])
print("DateTime-only samples:")
for r in rows:
    if not r["DateTimeOriginal"] and not r["DateTimeDigitized"] and r["DateTime"]:
        print("  ", r["name"], r["DateTime"])
fmt = {}
for r in rows:
    v = r["DateTimeOriginal"]
    if v:
        k = re.sub(r"\d", "9", v)
        fmt[k] = fmt.get(k, 0) + 1
print("orig formats", fmt)
print("NO DATE:")
for x in none:
    print("  ", x)
