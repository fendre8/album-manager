"""Carry out the renames of a plan.py CSV and write the undo log.

Usage: do_rename.py <folder> <plan.csv> <log.csv>

First reports whether each _2/_3 clash is byte-identical to the plain name
(a duplicate) or a different photo. Renames in two phases (all to temp names,
then to the final names) so swaps cannot collide; stops if a target exists.
Log columns: regi_nev, uj_nev, forras - read it backwards to undo.
"""
import sys, os, csv, hashlib
d, plan_csv, log_csv = sys.argv[1], sys.argv[2], sys.argv[3]
plan = [p for p in csv.DictReader(open(plan_csv, encoding="utf-8-sig")) if p["new"] != p["old"]]

# duplicate check for collision-suffixed names
def h(path):
    return hashlib.md5(open(path, "rb").read()).hexdigest()
byname = {p["new"]: p["old"] for p in csv.DictReader(open(plan_csv, encoding="utf-8-sig"))}
for p in plan:
    stem, ext = os.path.splitext(p["new"])
    if stem.count("_") == 2:
        first = stem.rsplit("_", 1)[0] + ext
        a, b = os.path.join(d, byname[first]), os.path.join(d, p["old"])
        print("  ", p["new"], "identical" if h(a) == h(b) else "different", "to", first, f"({byname[first]})")

# phase 1: temp names, phase 2: final names; write log as we go
with open(log_csv, "w", newline="", encoding="utf-8-sig") as f:
    w = csv.writer(f); w.writerow(["regi_nev", "uj_nev", "forras"])
    tmp = []
    for i, p in enumerate(plan):
        t = f"__tmp_rename_{i:05d}{os.path.splitext(p['old'])[1]}"
        os.rename(os.path.join(d, p["old"]), os.path.join(d, t))
        tmp.append((t, p))
    for t, p in tmp:
        dst = os.path.join(d, p["new"])
        if os.path.exists(dst):
            raise SystemExit("EXISTS: " + dst)
        os.rename(os.path.join(d, t), dst)
        w.writerow([p["old"], p["new"], p["src"]])
print("renamed", len(plan))
