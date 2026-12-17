"""Plan the YYYYMMdd_hhmmss renames from the scan_dates.py CSV (nothing is renamed here).

Usage: plan.py <folder> <dates.csv> <plan.csv> [name_regex]

Date source, in order: name_regex (optional; two groups: YYYYMMDD and hhmmss,
matched against the NFC file name, wins over EXIF, e.g. for photos whose EXIF
date is an edit/export date), then EXIF DateTimeOriginal. Same-second clashes
get _2, _3; a file already named exactly <base> keeps the plain name.
Files without a date keep their name (src = none).
"""
import sys, os, re, csv, unicodedata
from collections import defaultdict

d, src_csv, out_csv = sys.argv[1], sys.argv[2], sys.argv[3]
NAME_RE = re.compile(sys.argv[4]) if len(sys.argv) > 4 else None
rows = list(csv.DictReader(open(src_csv, encoding="utf-8")))

plan = []
for r in rows:
    name = r["name"]
    stem, ext = os.path.splitext(name)
    nfc = unicodedata.normalize("NFC", name)
    m = NAME_RE.search(nfc) if NAME_RE else None
    if m:
        base, src = f"{m.group(1)}_{m.group(2)}", "filename"
    elif r["DateTimeOriginal"]:
        v = r["DateTimeOriginal"]
        base = v[0:4] + v[5:7] + v[8:10] + "_" + v[11:13] + v[14:16] + v[17:19]
        src = "exif"
    else:
        base, src = None, "none"
    plan.append({"old": name, "base": base, "ext": ext.lower(), "src": src})

# assign unique names; files already named exactly base keep it first
groups = defaultdict(list)
for p in plan:
    if p["base"]:
        groups[p["base"]].append(p)
for base, items in groups.items():
    items.sort(key=lambda p: (os.path.splitext(p["old"])[0] != base, p["old"]))
    for i, p in enumerate(items):
        p["new"] = base + ("" if i == 0 else f"_{i+1}") + p["ext"]
for p in plan:
    if not p["base"]:
        p["new"] = p["old"]

# check final uniqueness (case-insensitive) including untouched names
finals = defaultdict(list)
for p in plan:
    finals[p["new"].lower()].append(p["old"])
clash = {k: v for k, v in finals.items() if len(v) > 1}
print("clashes:", clash)

ren = [p for p in plan if p["new"] != p["old"]]
same = [p for p in plan if p["base"] and p["new"] == p["old"]]
dup = [p for p in plan if p["base"] and p["new"] != p["base"] + p["ext"]]
print("to rename:", len(ren), "already correct:", len(same), "no date:", sum(1 for p in plan if not p["base"]))
print("with collision suffix:", len(dup))
for p in sorted(dup, key=lambda p: p["new"]):
    print("  ", p["old"], "->", p["new"])
years = defaultdict(int)
for p in plan:
    if p["base"]:
        years[p["base"][:4]] += 1
print("years:", dict(sorted(years.items())))
with open(out_csv, "w", newline="", encoding="utf-8-sig") as f:
    w = csv.DictWriter(f, fieldnames=["old", "new", "src"], extrasaction="ignore")
    w.writeheader(); w.writerows(plan)
