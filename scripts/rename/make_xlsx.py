"""Excel sheet for dating the photos that have no date (read only on the photos).

Usage: make_xlsx.py <folder> <out.xlsx> <thumb_tmp_dir>

One row per file not yet named YYYYMMdd_hhmmss: A = file name (NFC, link to
the file), B = yellow cell for the user's estimated date, C = thumbnail,
D = hints (date in a Windows screenshot name, byte-identical duplicates).
A second sheet ("Útmutató") explains how to fill it in. Column B is then
read back to rename the files (date only -> _000000, clashes -> _2, _3).
"""
import sys, os, re, io, hashlib, unicodedata
from collections import defaultdict
from PIL import Image, ImageOps
from openpyxl import Workbook
from openpyxl.drawing.image import Image as XLImage
from openpyxl.styles import Font, PatternFill, Alignment, Border, Side
from openpyxl.worksheet.datavalidation import DataValidation

d, out, tmpdir = sys.argv[1], sys.argv[2], sys.argv[3]
DONE = re.compile(r"^\d{8}_\d{6}(_\d+)?\.[A-Za-z]+$")
files = [f for f in os.listdir(d) if os.path.isfile(os.path.join(d, f)) and not DONE.match(f)]
files.sort(key=lambda f: unicodedata.normalize("NFC", f).casefold())
print("undated:", len(files))

# duplicate hints
hashes = defaultdict(list)
for f in files:
    hashes[hashlib.md5(open(os.path.join(d, f), "rb").read()).hexdigest()].append(f)
dup_of = {}
for fs in hashes.values():
    if len(fs) > 1:
        for f in fs:
            dup_of[f] = [g for g in fs if g != f]

ARIAL = "Arial"
thin = Side(style="thin", color="BFBFBF")
border = Border(left=thin, right=thin, top=thin, bottom=thin)
yellow = PatternFill("solid", start_color="FFFF99")
head_fill = PatternFill("solid", start_color="D9D9D9")

wb = Workbook()
ws = wb.active
ws.title = "Képek"
headers = ["Fájlnév", "Valószínű készítési dátum", "Előnézet", "Megjegyzés"]
for c, h in enumerate(headers, 1):
    cell = ws.cell(row=1, column=c, value=h)
    cell.font = Font(name=ARIAL, bold=True)
    cell.fill = head_fill
    cell.border = border
    cell.alignment = Alignment(horizontal="center", vertical="center", wrap_text=True)
ws.column_dimensions["A"].width = 48
ws.column_dimensions["B"].width = 24
ws.column_dimensions["C"].width = 20
ws.column_dimensions["D"].width = 42
ws.row_dimensions[1].height = 30
ws.freeze_panes = "A2"

THUMB = 100  # px
for i, f in enumerate(files, start=2):
    nfc = unicodedata.normalize("NFC", f)
    a = ws.cell(row=i, column=1, value=nfc)
    a.hyperlink = os.path.join(d, f)
    a.font = Font(name=ARIAL, color="0563C1", underline="single")
    b = ws.cell(row=i, column=2)
    b.fill = yellow
    b.number_format = "yyyy.mm.dd hh:mm"
    b.font = Font(name=ARIAL, color="0000FF")
    notes = []
    m = re.search(r"(\d{4})-(\d{2})-(\d{2}) (\d{2})(\d{2})(\d{2})", nfc)
    if m:
        notes.append(f"Fájlnév szerinti dátum: {m.group(1)}.{m.group(2)}.{m.group(3)} {m.group(4)}:{m.group(5)}:{m.group(6)}")
    if f in dup_of:
        notes.append("Azonos tartalmú: " + ", ".join(unicodedata.normalize("NFC", g) for g in dup_of[f]))
    dcell = ws.cell(row=i, column=4, value="\n".join(notes) or None)
    for c in range(1, 5):
        cell = ws.cell(row=i, column=c)
        cell.border = border
        cell.alignment = Alignment(vertical="center", wrap_text=(c in (1, 4)))
        if c == 4:
            cell.font = Font(name=ARIAL, size=9)
    ws.row_dimensions[i].height = 80
    try:
        with Image.open(os.path.join(d, f)) as im:
            im = ImageOps.exif_transpose(im)
            im = im.convert("RGB")
            im.thumbnail((140, THUMB))
            tp = os.path.join(tmpdir, f"thumb_{i:04d}.jpg")
            im.save(tp, "JPEG", quality=80)
        xi = XLImage(tp)
        ws.add_image(xi, f"C{i}")
    except Exception as e:
        ws.cell(row=i, column=3, value=f"(nem nyitható: {e})")

ws.auto_filter.ref = f"A1:D{len(files)+1}"

g = wb.create_sheet("Útmutató")
g.column_dimensions["A"].width = 30
g.column_dimensions["B"].width = 70
rows = [
    ("Mit kell kitölteni?", "Csak a „Képek” lap B oszlopát (sárga cellák): mikor készülhetett a kép."),
    ("Formátum", "Legalább év.hó.nap, ha tudod, az időpont is: 2025.06.14 vagy 2025.06.14 18:30"),
    ("Példa", "2025.06.14 18:30   →  új név: 20250614_183000.jpg"),
    ("Csak dátum", "2025.06.14   →  új név: 20250614_000000.jpg (több azonos napnál _2, _3 végződés)"),
    ("Ha nem tudod", "Hagyd üresen a cellát – az a kép nem lesz átnevezve."),
    ("Előnézet", "A C oszlopban kicsinyített kép; a fájlnévre kattintva megnyílik az eredeti."),
    ("Megjegyzés", "A D oszlopban tipp: dátum a fájlnévből, illetve ha két fájl tartalma azonos (duplikátum)."),
    ("Fontos", "A fájlneveket (A oszlop) ne írd át és ne töröld a sorokat, ez alapján nevezem át a képeket."),
]
for r, (k, v) in enumerate(rows, 1):
    g.cell(row=r, column=1, value=k).font = Font(name=ARIAL, bold=True)
    c = g.cell(row=r, column=2, value=v)
    c.font = Font(name=ARIAL)
    c.alignment = Alignment(wrap_text=True, vertical="top")
    g.cell(row=r, column=1).alignment = Alignment(vertical="top")
g["B3"].fill = yellow
wb.save(out)
print("saved", out, "rows", len(files), "dups", len(dup_of))
