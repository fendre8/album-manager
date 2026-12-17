# Fotókezelő scriptek

> **Reference implementation.** These scripts are not part of the app. They define the
> expected behaviour that the C# app is ported from ([ADR-0001](../docs/adr/0001-rewrite-scripts-in-csharp.md))
> and are used to produce golden test data. The rest of this file is in Hungarian.

Egy iPhone-ról mentett, kb. 1500 képes családi fotómappa rendbetételéhez írt
scriptek (2026. november–december). Ezek a desktop app alapjai: minden script
egy-egy lépést old meg, parancssorból, CSV-riporttal és kontaktlappal.

A teljes folyamat, a lépések sorrendje és a tanulságok: [WORKFLOW.md](WORKFLOW.md).

## Közös szabályok (minden script így működik)

- **A forrás soha nem módosul.** A kimenet külön mappába megy; ami ugyanabban
  a mappában dolgozik (átnevezés, JPG-konverzió), az naplót ír, amiből
  visszacsinálható, és az eredetit nem törli, hanem elmenti.
- **Létező kimenetet nem ír felül** (kivéve, ha kifejezetten kérik: `--redo`, `--apply`).
- **Minden futás riportot ír** (`;`-vel tagolt, UTF-8 BOM-os CSV, Excelben
  közvetlenül nyitható), a vágók kontaktlapot is (JPG), hogy szemmel ellenőrizhető legyen.
- Az EXIF-forgatás mindig „beégetődik” (a kimenet álló helyzetű, Orientation = 1),
  az EXIF, az ICC színprofil és a fájl módosítási ideje megmarad.
- A fájlnevek Unicode-normalizálása (NFC/NFD) eltérhet a mappában és a
  táblázatokban: összevetésnél mindig NFC-re kell hozni.

## Telepítés (új gépen)

```powershell
winget install --id Python.Python.3.12 -e
winget install --id Git.Git -e
py -3.12 -m pip install -r scripts\requirements.txt
```

A PowerShell-scriptek a Windows beépített képkezelőjét (WIC/WPF) és arcfelismerőjét
(`Windows.Media.FaceAnalysis`) használják, ezek Windows PowerShell 5.1-ben futnak.
HEIC-fájlokhoz a Microsoft Store-ból a **HEIF Image Extensions** kell
(a Python-scriptek a `pillow-heif` miatt enélkül is olvassák a HEIC-et).

## Scriptek

### `sort/` – felmérés és válogatás

| Script | Mit csinál |
|---|---|
| `valogat.ps1 -Source <mappa> -CsvOut <csv> [-WorkDir <mappa> -Copy]` | Képenként méret + EXIF-forgatás alapján kategóriába sorol: `1_allo`, `1_fekvo`, `1_negyzetes`, `1_kepernyokepek` (PNG), `1_hibas`. `-Copy`-val a `WorkDir` alá másolja (soha nem mozgat/töröl). |
| `elemez.ps1 -Source <mappa> -CsvOut <csv>` | Csak olvas: méret, forgatás, gyártó, modell, szoftver EXIF-ből. Ebből látszik, mi iPhone-fotó, mi letöltött / képernyőkép / Messengerről mentett kép. |
| `kep_elemez.py <mappa>` | Gyors statisztika vágás előtt: típusok, tájolás, leggyakoribb méretek, hány kép van már 2:3 / 3:2 arányban. |

### `crop/` – 2:3 / 3:2 vágás teljes felbontásban

| Script | Mit csinál |
|---|---|
| `winfaces.ps1 -Source <mappa> -CsvOut <csv>` | Windows beépített arcfelismerője, arcdobozok a kép arányában (`x,y,w,h|...`). A `crop23.py --winfaces` bemenete, a YuNet mellé második véleménynek. |
| `crop23.py` | **A fő vágó.** Álló képet 2:3-ra, fekvőt 3:2-re vág, teljes felbontásban, úgy, hogy a fejek ne vágódjanak le. Arcfelismerés: YuNet (OpenCV, `models/face_detection_yunet_2023mar.onnx`, két méretben) + opcionálisan a Windows-féle. Riport + kontaktlapok + külön „ellenőrizendő” lapok. |
| `pad23.py` | Vágás helyett fekete sávval egészít ki pontosan 2:3 / 3:2-re (semmi nem vész el, nincs átméretezés). Képernyőképekhez, négyzetes képekhez. |
| `trim23.py [--apply]` | A `pad23.py` kimenetéről levágja a felesleges feketét, ha az két irányban is van, az arány megtartásával. `--apply` nélkül csak előnézet. |
| `verify.py <forrás> <kimenet> <riport.csv> [allo\|fekvo]` | Utóellenőrzés: minden forráshoz van-e kimenet, pontos-e az arány, jó-e a tájolás, nem lett-e túl kicsi. |
| `pixcmp.py <forrás> <kimenet> <csv>` | Pixelméret-összevetés (fekvő 3:2-re): felnagyított, a lehetségesnél kisebb, nem 3:2 kimenetek keresése, megtartott pixelarány. |
| `overrides.example.json` | Minta a kézi felülbíráláshoz: `{"fájlnév": "bal\|jobb\|fent\|lent\|kozep" vagy 0..1}`. |

`crop23.py` paraméterei:

```text
--src <mappa>          forrásképek (csak olvas)
--out <mappa>          ide kerülnek a vágott képek
--model <onnx>         YuNet modell (models/face_detection_yunet_2023mar.onnx)
--winfaces <csv>       winfaces.ps1 kimenete (opcionális)
--report <csv>         riport
--sheets <mappa>       kontaktlapok (kontaktlap_NN.jpg, ellenorizendo_NN.jpg)
--expect allo|fekvo    milyen tájolású képeket vár (az eltérőt megjelöli)
--overrides <json>     kézi vágási pozíciók
--only név ...         csak ezeket a képeket
--skip név ...         ezeket hagyja ki (pl. amit a felhasználó törölt)
--redo név ... / --redo-all   létező kimenet felülírása
```

A riport `Megjegyzes` oszlopának jelzései: `nincs arc`, `nem fer bele minden fo arc`,
`arc a vagas szelen`, `rossz tajolas`, `kis felbontas`, `kezi: ...`, `MAR LETEZIK, kihagyva`, `HIBA: ...`.

### `rename/` – átnevezés dátum alapján (`YYYYMMdd_hhmmss.ext`)

Sorrendben futtatandó:

| Script | Mit csinál |
|---|---|
| `scan_dates.py <mappa> <dates.csv>` | Kiolvassa az EXIF-dátumokat (DateTimeOriginal, Digitized, DateTime), összesít. |
| `plan.py <mappa> <dates.csv> <plan.csv> [regex]` | Megtervezi az új neveket (nem nevez át). A `regex` opcionális: két csoport (`YYYYMMDD`, `hhmmss`) a fájlnévből, ez erősebb az EXIF-nél (pl. ha az EXIF-ben szerkesztési dátum van). Ütközés: `_2`, `_3`. |
| `do_rename.py <mappa> <plan.csv> <log.csv>` | Végrehajtja, két fázisban (ideiglenes nevek, majd végleges), naplóval (`regi_nev,uj_nev,forras`). Ütközésnél jelzi, hogy duplikátum-e (md5). |
| `incremental.py <mappa> <log.csv> dry\|run [regex]` | Később, ha a mappába új képek kerültek / törlődtek: csak a még át nem nevezetteket nevezi át, a naplót bővíti. |
| `check_new.py <mappa> <plan.csv>` | Az új, dátum nélküli fájlok XMP-metaadatait mutatja. |
| `make_xlsx.py <mappa> <out.xlsx> <tmp>` | Excel a dátum nélküli képekhez: bélyegkép, kitöltendő sárga dátumoszlop, tippek (dátum a fájlnévben, duplikátum). |

Példa regex egy olyan fájlnévre, mint `Eskuvo20260509143012.jpg`: `"Eskuvo(\d{8})(\d{6})"`.

### `convert/` – PNG/HEIC → JPG

| Script | Mit csinál |
|---|---|
| `to_jpg.py --dir <mappa> --backup <mappa> --log <csv>` | PNG/HEIC → JPG, 100-as minőség, 4:4:4 (nincs színalmintavételezés), EXIF/ICC/idő megtartva. Az eredetit a `--backup` mappába **mozgatja** (nem törli). A naplóban PSNR-érték az ellenőrzéshez. |

## Ami nincs benne

- A forrásfotók, a riportok és a naplók (személyes adatok) – a `.gitignore` kizárja a képeket.
- Egyszeri segédscriptek (konkrét fájlnevekre írt keresés, korai PowerShell-vágó,
  amit a `crop23.py` kiváltott).

## Licenc

A scriptek a repó MIT licence alá tartoznak. A `crop/models/face_detection_yunet_2023mar.onnx`
az [OpenCV Zoo](https://github.com/opencv/opencv_zoo/tree/main/models/face_detection_yunet)
YuNet modellje (MIT licenc).
