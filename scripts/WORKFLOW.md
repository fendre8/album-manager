# A folyamat, ahogy ténylegesen lefutott

Kiinduló helyzet: egy mappában ~1500 kép vegyesen: iPhone-fotók (JPG/HEIC),
képernyőképek (PNG), Messengerről / netről mentett képek (hash-nevű JPEG-ek),
duplikátumok. Cél: nyomtatáshoz / fotókönyvhöz 2:3 (álló) és 3:2 (fekvő)
arányú, **teljes felbontású** képek, levágott fejek nélkül, dátum szerinti nevekkel.

Mappaszerkezet, ami kialakult:

```text
<fotómappa>\                  eredeti képek (soha nem módosulnak)
  _valogatas\
    allo\                     álló képek másolatai
      Meretezett_2\           2:3 vágások (teljes felbontás)
    fekvo\                    fekvő képek másolatai
      Meretezett_2\           3:2 vágások
    vegso_YYMMDD\             a végső válogatás, dátum szerinti nevekkel
  _munka\                     riportok, kontaktlapok, naplók, kézi beállítások
```

## 1. Felmérés

1. `sort/elemez.ps1` – mi a képek eredete (EXIF gyártó/modell/szoftver), milyen méretek vannak.
2. `sort/valogat.ps1` – kategóriák: álló / fekvő / négyzetes / képernyőkép / hibás.
   **A tájolást az EXIF Orientation alapján kell nézni** (5–8 = 90°-kal elforgatva),
   különben az iPhone-fotók fele rossz kategóriába kerül.
3. A felhasználó kézzel átválogatja a `_valogatas` alatti mappákat (töröl, áthelyez).

## 2. Vágás 2:3 / 3:2-re

1. `sort/kep_elemez.py` – hány képet kell oldalról, hányat fent/lent vágni.
2. `crop/winfaces.ps1` – Windows-arcfelismerés CSV-be (opcionális, de javítja a találatokat).
3. `crop/crop23.py --expect allo` (ill. `fekvo`) – vágás, riport, kontaktlapok.
4. Az **ellenőrizendő** kontaktlapokat a felhasználó átnézi; ahol rossz a vágás,
   kézi beállítás kerül az `overrides` JSON-ba (`bal/jobb/fent/lent/kozep` vagy 0..1),
   és újrafuttatás `--only <név> --redo <név>`-vel.
5. `crop/verify.py` / `crop/pixcmp.py` – minden kimenet megvan-e, pontos-e az arány, nem lett-e kisebb.
6. Képernyőképek, négyzetes képek: `crop/pad23.py` (fekete sáv), majd `crop/trim23.py`
   (előnézet, aztán `--apply`), ha két irányban is maradt fekete.

### A vágási logika (crop23.py) röviden

- A célarány a kép tájolásából jön (álló → 2:3, fekvő → 3:2). Ha szélesebb a célnál,
  oldalt vág, ha magasabb, fent/lent.
- Arcdobozok: YuNet 1280 és 2560 px-es méretben (küszöb 0,7 – tesztben a valódi arcok
  ≥ 0,74-et kaptak, ételek/virágok alatta), plusz a Windows-felismerő; átfedésnél (IoU > 0,3) összevonva.
- Minden „fő” arc (a legnagyobb arc magasságának legalább 35%-a) köré margó:
  oldalt 30–30%, függőlegesen fölötte 70% (haj, fejtető), alatta 30%.
- Ha az összes fő arc + margó elfér: a kép közepéhez legközelebbi olyan ablak, ami mindet tartalmazza
  (ha lehet, a kis háttérarcokat is).
- Ha nem fér el: az az eltolás, ami a legtöbb arcterületet megtartja
  (az arc 10×, a margó 1×, a fő arc 10× többet ér a háttérarcnál; döntetlennél a közép).
- Arc nélkül: középre vág.

## 3. Végső válogatás átnevezése

1. `rename/scan_dates.py` → `rename/plan.py` → `rename/do_rename.py`:
   `YYYYMMdd_hhmmss.ext` az EXIF DateTimeOriginal alapján; az azonos másodpercű képek `_2`, `_3`.
   Ha egy fotósorozat EXIF-dátuma a szerkesztés/exportálás napja, a fájlnévben lévő dátum
   (regex paraméter) az erősebb.
2. Később, ha a mappa változott: `rename/incremental.py dry`, majd `run`.
3. Dátum nélküli képek (képernyőképek, letöltések, PNG-k): `rename/make_xlsx.py` Excel-t készít,
   a felhasználó beírja a becsült dátumot, ami alapján át lehet nevezni.
4. `convert/to_jpg.py` – a maradék PNG/HEIC JPG-re (100-as minőség, 4:4:4), eredetik elmentve.

## Tanulságok a desktop apphoz

- **A felhasználó szándékosan töröl** (duplikátumot a forrásból és a kimenetből is).
  Egy hiányzó kimenet tehát nem hiba: jelezni kell, nem újragenerálni. → `--skip`.
- A kontaktlap (bélyegkép + vágási keret + arcdobozok + jelzés) a legfontosabb
  visszajelzés; az appban ez legyen interaktív: a keret húzható, és az eredmény
  az overrides-ba kerül.
- Az alacsony felbontású (512×768) átméretezett kimenetet elutasította a felhasználó:
  mindig teljes felbontás, átméretezés nélkül.
- Fájlnevek: a Windows mappában NFD-s ékezetes nevek is előfordulnak, Excelben NFC –
  összevetéskor normalizálni kell.
- Minden módosító lépés legyen visszacsinálható (napló régi→új névvel, eredeti elmentve).
- HEIC: Pythonból `pillow-heif`, Windows API-ból a HEIF Image Extensions kell.
