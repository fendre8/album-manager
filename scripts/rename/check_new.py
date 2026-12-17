"""List files that are neither renamed nor known-undated, with any XMP dates (read only).

Usage: check_new.py <folder> <plan.csv>

Helps decide what to do with files added since the first plan: prints the
format, the metadata keys and any DateCreated/CreateDate found in XMP.
"""
import sys, os, csv, re, unicodedata
from PIL import Image
d, plan_csv = sys.argv[1], sys.argv[2]
prev_nodate = {unicodedata.normalize("NFC", p["old"]) for p in csv.DictReader(open(plan_csv, encoding="utf-8-sig")) if p["old"] == p["new"] and p["src"] == "none"}
DONE = re.compile(r"^\d{8}_\d{6}(_\d+)?\.[A-Za-z]+$")
for f in sorted(os.listdir(d)):
    if DONE.match(f) or unicodedata.normalize("NFC", f) in prev_nodate:
        continue
    info = ""
    try:
        with Image.open(os.path.join(d, f)) as im:
            keys = list(im.info.keys())
            xmp = im.info.get("XML:com.adobe.xmp") or im.info.get("xmp") or ""
            if isinstance(xmp, bytes):
                xmp = xmp.decode("utf-8", "ignore")
            dates = re.findall(r"(DateCreated|CreateDate|DateTimeOriginal)[\"=>]+([^\"<]+)", xmp)
            info = f"{im.format} keys={keys} xmpdates={dates}"
    except Exception as e:
        info = repr(e)
    print(f, "|", info)
