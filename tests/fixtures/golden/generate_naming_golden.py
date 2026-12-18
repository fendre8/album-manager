"""Generate naming-golden.csv by running the reference scripts/rename/plan.py (CC0).

Usage (from the repository root, Python 3.12+):
    python tests/fixtures/golden/generate_naming_golden.py

Each scenario is a synthetic folder listing (names + EXIF DateTimeOriginal), planned by plan.py
with the name regex below, exactly as the reference was used. Scenarios where plan.py reports a
clash with an untouched (undated) name are left out: the app resolves those on purpose (it
takes the next free suffix) where plan.py only reports them. Fixed seed: same file every run.
"""
import csv
import os
import random
import subprocess
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
PLAN = os.path.join(HERE, '..', '..', '..', 'scripts', 'rename', 'plan.py')
NAME_REGEX = r'(\d{8})_(\d{6})'
SECONDS = ['2025:06:14 18:30:12', '2025:06:14 18:30:13', '2024:12:24 17:45:00', '2025:01:01 00:00:00']


def base(dto):
    return dto[0:4] + dto[5:7] + dto[8:10] + '_' + dto[11:13] + dto[14:16] + dto[17:19]


def scenario(rnd):
    files = {}
    for _ in range(rnd.randint(1, 10)):
        kind = rnd.random()
        dto = rnd.choice(SECONDS)
        if kind < 0.35:      # camera file with EXIF
            name, d = f'IMG_{rnd.randint(1000, 9999)}.{rnd.choice(["JPG", "jpg", "HEIC", "jpeg"])}', dto
        elif kind < 0.5:     # already named exactly like its base (keeps the plain name)
            name, d = base(dto) + rnd.choice(['.jpg', '.JPG']), dto
        elif kind < 0.6:     # already suffixed earlier
            name, d = base(dto) + f'_{rnd.randint(2, 3)}.jpg', dto
        elif kind < 0.75:    # date in the name, EXIF different or missing (the name wins)
            other = base(rnd.choice(SECONDS))
            name, d = f'IMG_{other}.jpg', rnd.choice([dto, ''])
        else:                # no date at all
            name, d = f'{rnd.choice(["received_", "x", "Photo "])}{rnd.randint(1, 99999)}.{rnd.choice(["jpg", "PNG"])}', ''
        files[name] = d
    return files


def run_plan(files):
    with tempfile.TemporaryDirectory() as tmp:
        src = os.path.join(tmp, 'dates.csv')
        out = os.path.join(tmp, 'plan.csv')
        with open(src, 'w', newline='', encoding='utf-8') as fh:
            w = csv.DictWriter(fh, fieldnames=['name', 'DateTimeOriginal', 'DateTimeDigitized', 'DateTime', 'err'])
            w.writeheader()
            for name, d in files.items():
                w.writerow({'name': name, 'DateTimeOriginal': d, 'DateTimeDigitized': '', 'DateTime': '', 'err': ''})
        res = subprocess.run([sys.executable, '-I', PLAN, tmp, src, out, NAME_REGEX], capture_output=True, text=True, check=True)
        if 'clashes: {}' not in res.stdout:
            return None
        with open(out, encoding='utf-8-sig') as fh:
            return list(csv.DictReader(fh))


def main():
    rnd = random.Random(20261218)
    rows, scenarios = [], 0
    while scenarios < 300:
        files = scenario(rnd)
        plan = run_plan(files)
        if plan is None:
            continue
        scenarios += 1
        for p in plan:
            rows.append([scenarios, p['old'], files[p['old']], p['new'], p['src']])
    with open(os.path.join(HERE, 'naming-golden.csv'), 'w', newline='', encoding='utf-8') as fh:
        w = csv.writer(fh, delimiter=';', lineterminator='\n')
        w.writerow(['scenario', 'old', 'dateTimeOriginal', 'new', 'source'])
        w.writerows(rows)
    print(f'{scenarios} scenarios, {len(rows)} rows -> naming-golden.csv (regex {NAME_REGEX})')


if __name__ == '__main__':
    main()
