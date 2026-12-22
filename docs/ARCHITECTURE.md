# Architecture

Status: **initial design**, to be refined as M0/M1 land. Decisions with
alternatives are recorded in the [ADRs](adr/README.md).

## Overview

```text
 Source folder (read-only)                    Output folder
        │                                           ▲
        ▼                                           │
 ┌─────────────┐   ┌──────────────┐   ┌─────────────┴──┐
 │  Analysis   │──▶│   Planning   │──▶│     Export     │
 │ decode, EXIF│   │ crop, naming │   │ render, encode │
 │ faces, hash │   │ (pure logic) │   │ report, verify │
 └─────┬───────┘   └──────┬───────┘   └────────────────┘
       │                  │  ▲
       ▼                  ▼  │ manual edits
 ┌──────────────────────────────────┐
 │  Project file (JSON): settings,  │◀── WinUI 3 app (review grid,
 │  analysis cache, per-image edits │    crop editor, naming, export)
 └──────────────────────────────────┘
```

The images are only ever *read* until export. Everything in between is data
in the project.

## Solution layout

```text
AlbumManager.slnx              solution; global.json pins the .NET 10 SDK
src/
  AlbumManager.Core/            net10.0 — no Windows, no UI, no I/O-heavy libs
    Model/                      Project, ProjectImage, ExportProfile, FaceBox, CropRect, Flags
    Planning/                   CropPlanner, PadPlanner, NamePlanner, DateResolver
    Persistence/                project JSON (de)serialization, schema versioning, migrations
  AlbumManager.Imaging/         net10.0-windows10.0.26100.0 (min. Windows 10.0.22000 = Windows 11)
    Decoding/                   JPEG/PNG/HEIC decode, EXIF/XMP/ICC read, orientation
    Faces/                      YuNet detector, Windows FaceDetector, merge
    Hashing/                    file hash, perceptual hash
    Export/                     crop/pad render, colour conversion, encode, metadata write
    Analysis/                   background analysis queue (progress, cancellation, cache)
  AlbumManager.App/             WinUI 3 (Windows App SDK 2.x), MVVM (CommunityToolkit.Mvvm)
                                runs unpackaged in development; MSIX for releases (ADR-0007)
    Assets/                     app icons (drawn by build/assets/New-AppIcons.py)
    Views/ ViewModels/ Services/ Strings/hu-HU, Strings/en-US (.resw)
tests/
  AlbumManager.Core.Tests/      unit + golden tests of the planners
  AlbumManager.Imaging.Tests/   decode/orientation/export tests on small fixture images
  fixtures/                     tiny, license-clean test images; golden CSVs from scripts/
scripts/                        reference implementation (Python/PowerShell), not shipped
```

Why the split:

- **Core** holds the logic that decides things (where to crop, what to name)
  as pure functions of plain data (`width, height, faces, settings → crop`).
  It is fast to test and is where the golden tests against the Python scripts
  live (REQ-NF-07).
- **Imaging** holds everything that touches pixels, native libraries or WinRT.
  Library choices are isolated behind small interfaces (`IImageDecoder`,
  `IFaceDetector`, `IImageEncoder`) so a library can be swapped
  (see [ADR-0004](adr/0004-imaging-and-face-detection-libraries.md)).
- **App** is only UI and orchestration.

## Reading images

`AlbumManager.Imaging.Decoding.IImageReader` (implemented by `MagickImageReader`,
[ADR-0004](adr/0004-imaging-and-face-detection-libraries.md)) has two calls:

- `ReadMetadata(path)`: format (by content), stored size, orientation, camera,
  EXIF/XMP dates as `CaptureDate` (local time + offset + precision), ICC profile
  name, alpha. No pixel decode.
- `Decode(path, maxLongSide?)`: an `UprightImage` (orientation applied,
  transparency flattened onto white, 8-bit). With a working size, JPEGs are
  decoded directly at 1/2, 1/4 or 1/8 by libjpeg and then resized (Triangle filter),
  never upscaled.

Neither throws for a bad file: `ImageReadResult` carries `NotFound`,
`AccessDenied`, `Unsupported` or `Corrupt` with a message (REQ-IMP-07).
HEIC containers rotate their pixels themselves, so their EXIF orientation is
ignored (otherwise they would be turned twice).

## Scanning the source folder

`AlbumManager.Imaging.Import.FolderScanner` lists the folder (subfolders only
on request), reads each file's metadata in parallel with progress and
cancellation, and returns a `ScanResult`: usable images and skipped files with
their reason. It only reads. OS leftovers (`Thumbs.db`, `desktop.ini`,
`.DS_Store`, `._*`, hidden and system files) are ignored, not listed.

- **Paths** (`SourcePath`): relative to the folder, `/` separated, Unicode NFC;
  `SourcePath.Comparer` compares like Windows does (NFC, case-insensitive)
  (REQ-IMP-05).
- **Identity** (`FileIdentity`): size + last-write time in whole seconds; a
  SHA-256 is added on demand and then decides on its own.
- **Category** (`SourceClassifier`, REQ-IMP-04), first rule that fits:
  1. screenshot file name (`Screenshot_…`, `Képernyőkép …`, …) → screenshot,
     even with camera metadata (phone screenshots carry it);
  2. EXIF make or model → camera;
  3. PNG → screenshot;
  4. messaging name (`received_…`, `FB_IMG_…`, `IMG-…-WA…`, long hex or digit
     names, …) → downloaded;
  5. no capture date at all → downloaded;
  6. otherwise unknown (e.g. an edited export that kept its dates).

## Faces

`IFaceDetector.Detect(UprightImage)` returns `FaceBox`es (Core): fractions of
the upright image, score, source.

`YuNetFaceDetector` runs YuNet on ONNX Runtime exactly like `yunet_faces` in
`scripts/crop/crop23.py`: longer side 1280, then 2560, never upscaled, boxes of
both passes returned unmerged (merging with the Windows detector: #11). OpenCV's
`FaceDetectorYN` pre/post-processing is ported (ADR-0004). The model ships in
`Imaging/Faces/Models/` with its MIT licence and is copied to the output.

Give it the **full-resolution** decode: then both passes are scaled from it as
in the reference. Measured on 107 real photos against the Python run:

| Input | Boxes matched | Mean IoU | Largest corner difference | Time per photo (decode + detect) |
|---|---|---|---|---|
| full-resolution decode | 727 / 729 | 0.997 | 0.38 % | 0.29 + 0.86 s |
| 2560 px decode | 724 / 729 | 0.992 | 3.3 % | 0.62 + 0.40 s |
| Python reference | — | — | — | 0.80 s |

The detector is thread-safe (one ONNX Runtime session); per-image parallelism
belongs to the background analysis (#16).

`WindowsFaceDetector` (`Windows.Media.FaceAnalysis`) is the second opinion, as
`scripts/crop/winfaces.ps1`: grayscale, longer side ≤ 1600 px, score 1. It is
created with `TryCreate`, which returns null where Windows has no detector;
calls are serialized because the WinRT detector is not documented as
thread-safe.

`MergedFaceDetector.CreateDefault(yuNet)` runs YuNet and, where available, the
Windows detector, and merges with `FaceMerger` (Core) exactly as `merge` in
`crop23.py`: largest first, a box is kept if its IoU with every kept box is
below 0.3, ties keep input order (YuNet before Windows). A failing second
opinion is reported to a callback and skipped, so the result degrades to YuNet
alone; YuNet's own errors are not hidden.

Merged result on the same 107 photos against `crop23.merge` of the Python
YuNet boxes and `winfaces.ps1`: 400 / 405 boxes matched, mean IoU 0.970,
largest corner difference 1.9 %, same face count in 101 files. The Windows
boxes differ a little because the script scales with WinRT and the app with
ImageMagick. Cost: about 0.45 s more per photo than YuNet alone.

### Recognizing people (proposed)

Not implemented: [ADR-0009](adr/0009-local-face-recognition.md) proposes it and a
[spike](../spikes/FaceRecognitionSpike/README.md) decides. The planned steps, run
only when the user has turned the feature on:

1. YuNet's five landmarks, which the detector ignores today, align each face.
2. SFace on ONNX Runtime turns the aligned face into an embedding (Imaging).
3. Grouping and name suggestions are pure functions of the embeddings (Core).
4. People, confirmed faces and embeddings are stored in the user's local app
   data, never in the `.albumproj`.

## Duplicates

Only hints; the user decides what to exclude (REQ-IMP-06).

- **Identical files**: same SHA-256 (`FileIdentity.WithHashAsync`).
- **Same picture, different file**: `PerceptualHash` (Core), a 64-bit pHash:
  32×32 area-averaged grayscale thumbnail of the *upright* image, the 8×8
  lowest DCT frequencies, each bit = above the median (DC left out of the
  median). `ImageHasher` (Imaging) feeds it a 256 px decode.
- `DuplicateFinder.Find` links two images when their SHA-256 match or their
  Hamming distance is ≤ the threshold (default **10** of 64) and returns the
  connected groups, `Identical` or `Similar`.

Threshold, measured with copies of `tests/fixtures/scene_a.jpg` and a folder
of 107 real photos without duplicates:

| Pair | Distance |
|---|---|
| re-encoded q50, resized 50 % q75, Messenger-like (70 %, stripped, q60), PNG, grayscale | 0 |
| brightness/contrast +10 %/+5 % | 2 |
| cropped 5 % per side / 10 % per side | 4 / 10 |
| mirrored, or a different picture | 32 |
| closest pair of *different* real photos | 12 |

Distances are always even (every hash has the same number of bits set). A 10 % crop is
the limit of what is caught; mirrored copies are not.

### Comparison (#62)

`DuplicateComparePage` + `DuplicateCompareViewModel`; the logic is in Core
(`Planning/DuplicateReview`, `Duplicates/NotDuplicates`) and unit-tested.

- `ImagePlanner.PlanAll` also returns the groups (`DuplicateGroups`) and the members of
  groups that still need a decision (`OpenDuplicates`: two or more copies exported). A
  settled group keeps its badge (*Duplicate (decided)*) but leaves *Needs a look*.
- `DuplicateReview.Members` gives what the view shows of each copy: upright pixel size,
  file size, format, source category, the naming's capture date and its source, whether
  the file has a capture date of its own (EXIF original/digitized or XMP) and any EXIF.
- `SuggestKeeper` orders by: most pixels; a capture date in the file; source category
  (camera, unknown, screenshot, downloaded); any EXIF; larger file; first in the group.
- `Keep` includes the keeper and excludes the others; `MarkNotDuplicates` adds the group's
  files to `Project.NotDuplicateGroups` (folding in earlier marks it covers). Both go through
  `ProjectViewModel.Commit` with `EditKind.Duplicates`, so each is one undo step;
  `EditHistory` records the marks before and after like the settings.
- `DuplicateFinder.Find(…, notDuplicates)` never links two files of one mark, neither by
  hash nor by SHA-256. A new look-alike of a marked image still makes a group, which may
  then hold both marked images through it. Marks are kept by path, so they survive a
  rescan; a removed image's mark stays with it.
- The previews are decoded at the image's own size up to 4096 px
  (`ThumbnailCache` with a larger long side), each in a `ScrollViewer` sized to its column,
  so zoom 1 shows every copy whole in the same box. The viewer the pointer or focus is in
  leads: its zoom factor and relative scroll position are copied to the others in
  `ViewChanged`, so copies of different resolutions show the same detail.

## Capture dates and names

`AlbumManager.Core.Naming`, ported from `scripts/rename/plan.py`:

- **`DateResolver.Resolve`** picks the date by priority: manual > file-name
  pattern > EXIF DateTimeOriginal > DateTimeDigitized > XMP, and records the
  source (and the pattern's name). EXIF `DateTime` is never used (usually the
  last edit). An undated image gets the file modification time only as a
  `Suggestion`. The camera clock offset (`NamingSettings.ClockOffsets`, keyed by
  `CameraKey(make, model)`, e.g. "Canon EOS 600D") applies to every automatic
  source, not to a manual date.
- **`FileNamePattern`**: user regexes (named groups `year`…`second`, or the
  reference's two groups `YYYYMMDD`/`hhmmss`) are tried before the built-in
  ones: Android/Pixel/Samsung camera names, WhatsApp (day only), Android, macOS
  and Windows screenshots, Telegram, Viber, Signal, camera uploads. Names
  without a usable date (`received_…`, `FB_IMG_…`) are left to the metadata.
- **`NamePlanner.Plan`**: `YYYYMMdd_HHmmss` (day only → `_000000`); same
  second → `_2`, `_3` with a source already named exactly like the base first,
  then by source name. Uniqueness is case-insensitive over the whole export:
  manual names (validated by `FileNameRules`: Windows characters, reserved
  names, trailing dot/space, length) and kept original names are reserved
  first, generated names skip taken ones. Duplicate manual names are reported,
  not renamed. Undated images keep their name or are excluded
  (`UndatedPolicy`).

- **`ProjectNaming`** (Planning) runs the above over a project: the exported
  images (present, not excluded) with their dates, names and camera keys;
  `Check` plans a typed manual name before it is stored; `Cameras` lists the
  cameras with their corrections. Names end in `.jpg`, or `.png` for a padded
  PNG source when the export profile keeps PNG. `ClockOffsetText` and `ManualDate` read what the naming view types.

Golden: `tests/fixtures/golden/naming-golden.csv`, 300 synthetic folders run
through `plan.py` itself (1640 names, 559 with suffixes), all reproduced.
Folders where `plan.py` only *reports* a clash with an undated name are left
out: the app resolves those. On a local folder of 107 real photos the names
match `scan_dates.py` + `plan.py` except for 2 HEIC files, whose dates the
Python scan cannot read.

## Coordinates

All geometry is in **upright pixel coordinates** of the source: the image
after its EXIF orientation *and* the user's manual rotation are applied.
Face boxes are stored as fractions of the upright image (0..1), so they
survive a change of decode size. Crop rectangles are stored in integer
upright pixels. A manual rotation therefore invalidates the automatic crop
(it is re-planned) and transforms the stored face boxes.

## Project file

One JSON file (extension `.albumproj`), human-readable, versioned. By default
it lives in `<source>\_album-manager\<folder name>.albumproj`; the scanner
never looks inside `_album-manager`. Values that are automatic or default are
left out.

```jsonc
{
  "schemaVersion": 1,
  "sourceFolder": "..",                 // relative to the project file; absolute on another drive
  "settings": {
    "aspect": [3, 2],
    "squareOrientation": "landscape",   // landscape | portrait
    "defaultFit": "crop",               // crop | pad | padTrim
    "datePatterns": [ { "name": "Trip", "pattern": "^trip_(?<year>\\d{4})…" } ],
    "clockOffsets": { "Canon EOS 600D": "-01:00:00" },
    "undatedPolicy": "keepOriginalName", // keepOriginalName | exclude
    "export": { "name": "10×15", "aspect": [3, 2], … } // see "Export profile"
  },
  "images": [
    {
      "file": "IMG_1261.HEIC",          // NFC, '/' separated, relative to the source folder
      "identity": { "size": 2481234, "modified": "2026-11-02T10:11:12+00:00", "sha256": "…" },
      "status": "present",              // present | removed | unreadable
      "error": "corrupt", "errorMessage": "…",          // only when unreadable
      "metadata": {                     // from the last scan that could read the file
        "format": "HEIC", "storedSize": [4032, 3024], "orientation": 6,
        "make": "Apple", "model": "iPhone 13",
        "dates": { "exifOriginal": "2025-06-14T18:30:12+02:00", "exifDigitized": "…", "exifDateTime": "…", "xmp": "…" },
        "iccProfile": "Display P3", "hasIccProfile": true
      },
      "classification": { "category": "camera", "rule": "camera-metadata" },
      "analysis": {                     // cache; dropped when size or time changes
        "version": 1,
        "faces": [ { "x": 0.41, "y": 0.22, "w": 0.12, "h": 0.16, "score": 0.93, "source": "yuNet" } ],
        "phash": "f0e1d2c3b4a59687"
      },
      "edits": {                        // the user's decisions; absent = automatic
        "rotation": 90,                 // 90, 180, 270 on top of EXIF
        "fit": "pad",                   // crop | pad | padTrim; absent = settings.defaultFit
        "crop": [10, 20, 300, 450],     // x, y, w, h in rotated upright px
        "date": "2020-01-01",           // ISO 8601, precision kept
        "name": "Summer",
        "excluded": true                // REQ-PRJ-04
      }
    }
  ],
  "notDuplicates": [ ["IMG_1261.HEIC", "received_1234.jpeg"] ] // #62: never grouped together; absent when empty
}
```

Automatic results (planned crop, planned name, flags) are **not** stored: they
are recomputed from analysis + settings, so a better algorithm improves old
projects for free. Only manual edits are persisted. *Excluded* is an edit and
*removed* a scan result, so an excluded file that is deleted and restored
stays excluded.

Implementation (`AlbumManager.Core`):

- `Model/Project.cs`: `Project`, `ProjectSettings`, `ProjectImage`,
  `ImageAnalysis` (with `CurrentVersion`: raising it recomputes every cache),
  `ImageEdits`.
- `Persistence/ProjectFile`: `Load`, `Save` (temporary file, then replace),
  `Parse`, `Serialize`, `DefaultPath`. JSON through a source-generated
  `JsonSerializerContext`, so it also works trimmed. Problems come as a
  `ProjectFileException` with `NotFound`, `Unreadable`, `Corrupt` or
  `NewerVersion`. Hand edits are tolerated where it is safe: unknown
  properties are ignored, a duplicate entry keeps the first, an odd rotation
  becomes a quarter turn, an empty crop is ignored.
- `Persistence/ProjectMigrations`: upgrades the JSON tree step by step to
  `CurrentVersion` before it is read. A schema change raises the version and
  adds a step plus a test file of the old version.
- `Import/ProjectRescan.Apply(project, scan)` (REQ-PRJ-03, -06):
  - new images are added for analysis;
  - missing ones become `removed`, keeping their edits and cache;
  - images whose size or modification time changed lose their analysis, and
    a manual crop that no longer fits;
  - supported files that cannot be read are listed as `unreadable`;
  - nothing is ever dropped.

  The metadata is read again by every scan (about 0.5 s for 107 photos); only
  the faces and hashes are worth caching.

## Export profile

```jsonc
{
  "name": "10×15",
  "aspect": [3, 2],                     // long:short; applied per image orientation
  "printSize": { "longMm": 150, "shortMm": 100 }, "dpi": 300,
  "format": "jpeg",                     // jpeg | keepPng (padded PNG sources stay PNG)
  "jpegQuality": 95, "chroma": "444",   // 444 | 420
  "colorSpace": "srgb",                 // srgb | keepEmbedded
  "padColor": "#000000",
  "metadata": { "keepExif": true, "stripGps": false }
}
```

- `Export/ExportProfile` (Core) holds these values and `ExportProfileConverter`
  reads and writes them in this shape. A hand-edited value that cannot be read
  takes the default and numbers are kept in range, so a profile always loads.
  `MinimumPixels` is the print size at the DPI (1772×1181 for 10×15 cm at
  300 DPI), which drives the low-resolution warning.
- `ExportPresets.BuiltIn`: 10×15 (3:2), 13×18 (7:5) and 15×20 (4:3) at
  300 DPI (ADR-0006). The ratio of a custom size is proposed from it
  (`RatioOf`, small whole numbers within 2 %) and can be changed on its own.
- The project keeps its own copy in `settings.export`;
  `ProjectSettings.WithExport` sets it together with the crop ratio
  (`aspect`) and the minimum pixels. Project files from before profiles get
  the default profile with their own ratio.
- `Planning/ExportProfileChange`: automatic crops are planned, not saved, so a
  new ratio re-plans them by itself. A manual crop keeps its centre and is
  fitted to the new ratio; the images this affects are named first, and the
  user can fit them or reset them to automatic. Applying is one undo step.
- The user's own profiles are saved in the user settings
  (`exportProfiles`) and copied into a project when applied; deleting one
  leaves the projects' copies alone.

## Processing pipeline

1. **Scan** the folder → list of files, NFC-normalized, matched against the
   project by path + identity.
2. **Analyse** new or changed files on a background queue with bounded
   parallelism: decode once at a working size, read metadata, detect faces,
   compute hashes. Results go into the cache.
3. **Plan** (Core, synchronous, cheap): crop or pad rectangle per image,
   flags, resolved date and output name, collision suffixes.
4. **Review/edit** in the UI; every edit is a command (undo/redo) that updates
   `edits` and triggers re-planning of that image (and of naming, for
   collisions).
   - **`EditHistory`** (Core) records each edit as the changed images' `edits`
     before and after (and the settings, for a clock correction), never the
     analysis, which keeps arriving meanwhile. Undo puts the old edits back,
     redo the new ones. A new edit clears redo, crop changes of one image
     within a second merge into one step, and at most 200 steps are kept. The
     history is not saved.
   - Every edit goes through `ProjectViewModel.Commit`, which records it and
     autosaves. A save takes the project state only once the previous save
     has finished, so queued saves never write an older state over a newer
     one. `ProjectFile.Save` writes a temporary file and replaces the project
     file.
5. **Export**: for each included image, decode at full resolution, apply
   orientation + rotation, crop or pad, convert colour, encode, write to a
   temporary name, then rename into place; write the report; verify.
   - **`Export/ExportPlanner`** (Core) turns the project into an
     `ExportBatch`: one `ExportJob` per exportable image (source path, output
     name, rotation, plan, whether the output exists) and the images left out
     with the reason (undated with the exclude policy, an invalid manual name,
     no metadata).
   - The output folder is `settings.outputFolder` (stored relative to the
     project file, like the source folder), else `_album-manager\export` in
     the photo folder, which scans skip. Any other folder in the photo folder
     is refused, since a rescan would take the outputs for new photos.
   - **`Imaging/Export/ImageExporter`** writes one image with Magick.NET:
     - decode at full resolution, auto-orient, apply the manual rotation;
     - check the size against the plan (a photo changed since the scan fails);
     - cut the planned crop, or extend to the pad canvas in the padding
       colour (pad-trim decides its window from the full pixels with
       `PadPlanner.Trim`); transparency becomes white for crops and the
       padding colour for padded images;
     - convert to sRGB when the source has another ICC profile or is CMYK;
     - keep EXIF with orientation 1, the new pixel size and no thumbnail,
       remove the GPS tags on request, drop XMP (it can repeat the
       orientation and the position);
     - encode at 8 bits (JPEG quality and chroma from the profile, or PNG),
       never resampling (REQ-CROP-04);
     - write `~<name>.<random>.albumtmp`, give it the source's modification
       time, and rename it into place; an existing output is replaced only
       when the user said so (or, on a re-export, when an earlier export
       wrote it and its inputs changed).
   - **`ExportRunner`** runs the jobs in the background, a few at a time
     (full-resolution pixels are large), with progress and cancel. A
     cancelled image leaves no file, and leftover temporary files from a
     crash are swept at the next start.
   - **`Export/ExportVerifier`** (Core, ports `verify.py` and `pixcmp.py`)
     checks each output against its plan after the run: it exists and can
     be read, has no EXIF orientation left, has the planned orientation, is
     in the print ratio (up to the one pixel the planner rounds, so
     1600×1067 for 3:2 is right), and has the planned size (the crop, the
     pad canvas, or for pad-trim the written size). Included images without
     an output and other images in the folder are listed.
     `Imaging/Export/ExportVerification` reads the sizes and orientations
     from the file headers. The Export page runs it after every finished
     export, and on demand with **Verify** for the folder as it is.
   - **Incremental re-export** (#64): `Export/ExportManifest` (Core) keeps
     `export-manifest.json` in the output folder, one entry per output the
     app wrote: the output name, the source, the fingerprint of its inputs,
     the pixel size, and the file's size and modification time as written.
     - `ExportFingerprint` hashes the inputs: the source path, size and
       modification time, the output name, the rotation, the fit with its
       crop or pad (and, for pad-trim, the ratio it trims to), and the
       profile settings that change the file (JPEG quality and chroma for
       JPEG, the padding colour for padded images, the colour space, EXIF and
       GPS), plus a renderer version for encoder changes. Review flags and
       settings such as the DPI do not count.
     - `IncrementalExport.Compare` sorts each job as *new* (no output),
       *changed* (other inputs, or the output was changed or deleted by
       hand), *unchanged* (same inputs, the file as written) or *unrecorded*
       (a file of that name that no export recorded), and lists the recorded
       outputs still in the folder that the export no longer makes
       (*obsolete*: excluded, renamed or removed images).
     - The Export page shows these counts. Into a folder exported to before,
       **Start export** shows the plan and asks: write the changes or rewrite
       all; replace the unrecorded files (default: keep, REQ-EXP-02); keep,
       move (to `obsolete-<date>`) or delete the obsolete outputs (default:
       keep); and whether to copy the written files to `changes-<date>`, to
       send them to the lab on their own.
     - `IncrementalExport.Decide` turns that into an `ExportWork` for the
       runner: unchanged images get an *unchanged* outcome without being
       read, and only changed (and, on a yes, unrecorded) outputs are
       replaced. After the run `IncrementalExport.Record` records the written
       outputs; a failed image keeps its old entry, so it is tried again. A
       missing or unreadable manifest is empty, so nothing is replaced
       without a yes.
     - The verification and the report still cover every included image,
       the unchanged ones too (a pad-trim is checked against its recorded
       size).
   - **`Export/ExportReport`** writes `export-report.csv` in the output
     folder (REQ-EXP-04): `;`-separated, UTF-8 with BOM, in the app's
     language, one row per included image with the source, the output, what
     happened, the sizes, the fit, the crop or canvas, the DPI it gets at the
     profile's print size (`Planning/PrintResolution`), the flags, the date
     source and date, and what the verification found. Images left out have
     a row with the reason.
   - The Export page keeps its view model on the project
     (`ProjectViewModel.Export`), so an export goes on while other pages are
     open; closing the project cancels it and waits.

## App shell and background analysis

- **Opening a project** (`Imaging/Projects/ProjectLoader`):
  - `CreateAsync(folder)` makes the project at the default path, or opens the
    project file that is there already;
  - `OpenAsync(file)` loads it;
  - both rescan the folder and save when the scan changed something;
  - a missing photo folder is a `SourceFolderMissingException` with the
    folder, so the UI can say what is wrong.
- **Recent projects** are kept in the user settings (`RecentProjects`, at
  most 10, most recent first). `UserSettingsStore.Update` loads, changes and
  saves in one step, so the language setting and the recent list do not
  overwrite each other.
- **Analysis** (`Imaging/Analysis`), REQ-IMP-08:
  - `ImageAnalyzer` decodes each image once at full resolution, then runs
    the merged face detector and computes the perceptual hash from a 256 px
    grey copy of the same decode.
  - `AnalysisRunner` runs the images that need it (`ProjectImage.NeedsAnalysis`)
    on the thread pool, two at a time (each holds a full decode; the detector
    already uses every core), and reports each result as it is ready.
  - Cancelling lets the images in progress finish. A detector exception
    marks that one image unreadable; it does not stop the run.
- **In the app** (`ProjectViewModel`):
  - results are posted to the UI thread and stored with
    `Project.WithAnalysis`, which ignores a result for a file that changed
    meanwhile;
  - the project is saved every 10 results, at the end, on cancel, and when
    the window closes, so a long run is never lost;
  - the face model loads on first use, off the UI thread.
- **Pickers**: the Windows App SDK `Microsoft.Windows.Storage.Pickers`, which
  work unpackaged with the window's id.

## Review grid

- **Plans** (`Core/Planning/ImagePlanner`): nothing here is saved; it is
  recomputed from the analysis, the edits and the settings.
  - `Plan(image, settings)` gives the fit in effect: the image's own; else pad
    for screenshots (REQ-CROP-05); else the project default.
  - In crop mode it gives the crop window (manual or planned), the flags, and
    the faces turned with the manual rotation (`FaceBox.Rotate`).
  - In the pad modes it gives the padded canvas. The trim of `padTrim` needs
    the full pixels, so it is decided at export; the grid shows the
    untrimmed canvas.
  - Before the analysis the crop is centred, and the face flags are left
    out, so nothing says "no face" too early.
  - `PlanAll(project)` also finds the duplicate groups (perceptual hash and
    SHA-256, present images only) and the images without a capture date.
    1500 images take well under a second.
- **Thumbnails** (`Imaging/Thumbnails/ThumbnailCache`):
  - 320 px JPEGs of the working image (EXIF orientation and manual rotation
    applied), kept in `%LOCALAPPDATA%\AlbumManager\thumbnails`, never next to
    the photos;
  - the key is a hash of path + size + modification time + rotation;
  - at most 4 decodes at once (JPEGs decode at 1/8 size);
  - no clean-up yet.
- **Grid** (`ProjectPage`, `ImageTileViewModel`):
  - a virtualized `GridView`; thumbnails load only for realized tiles
    (`ContainerContentChanging`);
  - each tile is the canvas (the image, or the padded canvas) with four
    shading rectangles outside the print window, the window's border, the
    face boxes (toggled) and the badges;
  - filters: needs a look, each flag, edited by hand, excluded, no date,
    possible duplicates, not analysed yet; plus the source category;
  - **X** (or the button) excludes the selected images, or takes them back
    if all of them are excluded, and saves;
  - arrow keys, Shift/Ctrl selection and screen-reader names (file name +
    badges) come from the `GridView`.
- The *low resolution* flag uses `ProjectSettings.MinimumPixels`: the print
  size of the project's export profile at its DPI (1772×1181 px for 10×15 cm
  at 300 DPI).
- **Enter** or a double click opens the crop editor on the image. The grid
  page is cached, so going back keeps its scroll position and selection.

## Crop editor

`CropEditorPage` + `CropEditorViewModel`; the logic is in Core
(`CropFrame`, `ImageEditing`) and unit-tested.

- **Frame**: drawn over a 1600 px preview (`ThumbnailCache.PreviewLongSide`).
  - Dragging the frame moves it (`CropFrame.Move`).
  - Dragging a corner resizes it with the opposite corner anchored and the
    ratio locked (`CropFrame.ResizeFromCorner`). It never goes past the
    image, below 16 px, or above the planned window.
  - The work is done in image pixels and stored when the pointer is
    released, so a drag means one save.
- **Keyboard** (REQ-NF-06): the stage is focusable.
  - Arrows move the frame by 0.5 % of the long side (Shift: 5 %); + and −
    resize it.
  - Ctrl+←/→ rotate.
  - Page Up/Down go to the previous or next image of the list the editor
    was opened from; Esc goes back.
  - Ctrl+0 resets to automatic.
- **Rotation** (`ImageEditing.Rotate`, REQ-CROP-08): the automatic crop is
  planned again for the new orientation. A manual crop is turned with the
  image (`CropFrame.Rotate`), so the same part of the photo stays chosen.
- **Fit**: automatic, crop, pad, or pad + trim. Setting a crop by hand
  switches a padded image to crop.
- **Reset to automatic** drops the manual crop.
- **Low resolution** (REQ-CROP-07): shown while dragging, with the crop's
  pixels and the pixels the print needs in the same orientation, and the
  profile's print size and DPI. Under the file name, the largest print the
  crop is sharp for at the profile's DPI and the DPI it gets at the profile's
  print size (`Planning/PrintResolution`).

## Localization

Windows App SDK resource files (`.resw`) under `Strings/<locale>/`, accessed
through one localization service so view models never hold literal strings.
Hungarian and English from the first UI commit
([ADR-0005](adr/0005-localization-from-day-one.md)).

- `AlbumManager.Core.Localization.ILocalizer` is what view models and services
  use; `ResourceLocalizer` (App) implements it over MRT Core.
- The language is chosen in Settings and stored in the user settings
  (`%LOCALAPPDATA%\AlbumManager\settings.json`, `UserSettingsStore`). `null`
  follows the Windows display language.
- At startup, before any XAML is loaded, `LanguageService.Apply` sets
  `Microsoft.Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride`
  and the .NET cultures. A change takes effect after a restart (the Settings
  page offers one). Two pitfalls: the override rejects an empty string, so
  "follow Windows" means *not setting it*; and a `ResourceLoader` keeps the
  language of the moment it was created, so none may exist before the override.

## Testing

- **Core:** xUnit; the crop and naming planners are tested against golden
  data produced by the reference scripts (input: size + face boxes; expected:
  crop offset and flags) — see [algorithms/crop.md](algorithms/crop.md#golden-tests).
- **Imaging:** small fixture images committed under `tests/fixtures/`
  (the root `.gitignore` excludes images, with an exception for that folder).
  Fixtures must be self-made or license-clean, never personal photos.
- **CI:** GitHub Actions on a Windows runner builds and runs all tests on every
  pull request.
