# Requirements

Numbered so that issues, pull requests and tests can refer to them
(`REQ-CROP-02`). Priorities: **Must** (MVP), **Should** (first release),
**Could** (later). Where a requirement comes from a lesson of the reference
scripts, the source is noted.

## Project (`PRJ`)

| ID | Requirement | Priority |
|---|---|---|
| REQ-PRJ-01 | A project is one source folder plus a project file (JSON). The user chooses where the project file is saved; the default is a `_album-manager` subfolder of the source folder. | Must |
| REQ-PRJ-02 | Source images are never modified, moved, renamed or deleted. All edits (crop, rotation, fit mode, date, name, exclusion) are stored in the project file. | Must |
| REQ-PRJ-03 | Re-opening a project rescans the folder: new images are added and analysed; images that disappeared are marked *removed*, not reported as errors and not regenerated. (Lesson: the user deletes duplicates on purpose.) | Must |
| REQ-PRJ-04 | The user can exclude an image from export without deleting it, and include it again. | Must |
| REQ-PRJ-05 | Edits are saved automatically; undo/redo covers every manual edit. | Should |
| REQ-PRJ-06 | Analysis results (faces, hashes, metadata) are cached in the project, so re-opening a large project is fast. Cache entries are invalidated when the source file changes (size + modification time). | Should |

## Import and analysis (`IMP`)

| ID | Requirement | Priority |
|---|---|---|
| REQ-IMP-01 | Supported inputs: JPEG, PNG, HEIC/HEIF. Other files are listed as unsupported. | Must |
| REQ-IMP-02 | EXIF orientation is applied for analysis, display and export ("upright" coordinates everywhere). (Lesson: half of the iPhone photos are stored rotated.) | Must |
| REQ-IMP-03 | Metadata read per image: pixel size, orientation, camera make/model, software, EXIF dates (DateTimeOriginal, DateTimeDigitized, DateTime, OffsetTime*), XMP dates, embedded ICC profile. | Must |
| REQ-IMP-04 | Each image gets a source category shown as a filter: camera/phone photo (make/model present), screenshot, downloaded/messaging (no camera metadata), unknown. | Should |
| REQ-IMP-05 | File names are compared after Unicode NFC normalization. (Lesson: NFD names occur in Windows folders.) | Must |
| REQ-IMP-06 | Duplicate hints: byte-identical files (hash) and visually identical files (perceptual hash, e.g. a Messenger re-compression of a camera photo). The app only suggests; the user decides what to exclude. | Should |
| REQ-IMP-07 | Unreadable or corrupt files are listed with the reason and excluded from processing. | Must |
| REQ-IMP-08 | Analysis runs in the background with progress and can be cancelled; the UI stays responsive. | Must |

## Crop and fit (`CROP`)

| ID | Requirement | Priority |
|---|---|---|
| REQ-CROP-01 | The target aspect ratio comes from the export profile (default 2:3, presets such as 7:5 and 4:3, custom W:H). Portrait images get the portrait form, landscape images the landscape form. For square images the orientation is a project setting (default: landscape). | Must |
| REQ-CROP-02 | Every image gets an automatic face-aware crop as specified in [algorithms/crop.md](algorithms/crop.md): all main faces with head room are kept if possible; otherwise the crop that keeps the most face area. | Must |
| REQ-CROP-03 | Face detection uses YuNet at two scales and, where available, the Windows built-in face detector; results are merged. | Must |
| REQ-CROP-04 | Crops are taken at full resolution. The app never resamples (no upscaling or downscaling) in crop mode. (Lesson: a 512×768 downscaled output was rejected.) | Must |
| REQ-CROP-05 | Alternative fit mode per image: **pad** to the exact ratio with a border instead of cropping (nothing is lost). Optionally trim surplus border on both axes while keeping the ratio. Default for screenshots: pad. | Must |
| REQ-CROP-06 | Every image carries flags: *no face*, *main faces don't fit*, *face at the crop edge*, *wrong orientation* (where an orientation is expected), *low resolution for the selected print size*. The review view can filter by flag. | Must |
| REQ-CROP-07 | Manual crop: the frame can be moved and resized with the aspect ratio locked; "reset to automatic" restores the planned crop. A resize below the resolution needed for the print size shows a warning. | Must |
| REQ-CROP-08 | Manual rotation in 90° steps, stored in the project and applied before cropping; the automatic crop is re-planned after rotation. | Must |
| REQ-CROP-09 | Review view: a grid of thumbnails (interactive contact sheet) with the crop frame, the outside darkened, face boxes optionally shown, flags as badges. Opening an item opens the crop editor. | Must |

## Naming (`NAME`)

| ID | Requirement | Priority |
|---|---|---|
| REQ-NAME-01 | Output names are `YYYYMMdd_HHmmss.<ext>` from the capture date; images with the same second get `_2`, `_3`, … in capture order. Uniqueness is checked case-insensitively over the whole export. | Must |
| REQ-NAME-02 | Date source, in priority order: manual date > date pattern in the file name (built-in patterns for common phone, messenger and screenshot names, plus user-defined regex) > EXIF DateTimeOriginal > DateTimeDigitized > XMP date. The source of every date is shown. | Must |
| REQ-NAME-03 | A per-camera clock correction (time offset by make/model) can be set and applies to all images of that camera. | Should |
| REQ-NAME-04 | Images without a date are listed; the user can type a date (date only → `_000000`). The file modification time can be offered as a suggestion but is never used silently. | Must |
| REQ-NAME-05 | The user can override the output name of any image (validated for Windows file-name rules and uniqueness). | Must |
| REQ-NAME-06 | Undated images are either exported with their original name or left out — a project setting. | Should |

## Export (`EXP`)

| ID | Requirement | Priority |
|---|---|---|
| REQ-EXP-01 | Export profiles, chosen and edited interactively, with built-in presets: target aspect ratio; print size and DPI (drive the low-resolution warning); output format (JPEG with quality and chroma subsampling, or keep PNG); colour space (convert to sRGB — default — or keep the embedded profile); padding colour (black, white, custom); metadata (keep EXIF with orientation reset, optionally strip GPS). | Must |
| REQ-EXP-02 | Export writes to a separate output folder. Existing files are never overwritten without explicit confirmation. | Must |
| REQ-EXP-03 | Output files keep the source modification time. | Should |
| REQ-EXP-04 | Export writes a report (CSV, Excel-compatible: `;`-separated, UTF-8 with BOM): source, output, sizes, fit mode, crop, DPI at the print size, flags, date source. | Must |
| REQ-EXP-05 | After export the result is verified: every included image has an output, the ratio is exact, the orientation is right, no output is smaller than the planned crop. | Should |
| REQ-EXP-06 | Export runs in the background with progress and can be cancelled; a cancelled export leaves no half-written files. | Must |

## People (`PPL`)

Proposed in [ADR-0009](adr/0009-local-face-recognition.md) and not implemented;
these apply only if its spike succeeds.

| ID | Requirement | Priority |
|---|---|---|
| REQ-PPL-01 | Recognizing people is off by default. Before it is turned on, the app explains what is computed and where it is stored; nothing is computed until then. | Could |
| REQ-PPL-02 | Similar faces are grouped, and the user can name, merge and split groups and take a face out of a group. | Could |
| REQ-PPL-03 | The app suggests names for new faces from the confirmed ones. A name counts only after the user confirms it; an uncertain face stays unnamed. | Could |
| REQ-PPL-04 | The review view can filter by person, including images with unnamed faces, and an export can be limited to chosen people. | Could |
| REQ-PPL-05 | People and face embeddings are stored only in the user's local app data, never in the project file, the export, the report or logs. | Could |
| REQ-PPL-06 | The user can delete one person or all people data, including the embeddings. | Could |
| REQ-PPL-07 | Recognition runs in the background after the normal analysis, with progress and cancel, and does not change the automatic crops. | Could |

## Non-functional (`NF`)

| ID | Requirement | Priority |
|---|---|---|
| REQ-NF-01 | Platform: Windows 11 (x64, Arm64), WinUI 3 / Windows App SDK, .NET 10. | Must |
| REQ-NF-02 | Localized from day one: every user-visible string in resources; Hungarian and English shipped; the language follows Windows and can be overridden. | Must |
| REQ-NF-03 | Fully offline; no telemetry; no network access needed at runtime. | Must |
| REQ-NF-04 | A 1500-image folder is analysed in minutes, not hours, on a typical laptop; the review grid scrolls smoothly at that size. | Should |
| REQ-NF-05 | Distributed as a signed MSIX through GitHub Releases. | Should |
| REQ-NF-06 | Keyboard navigation for the review grid and the crop editor; screen-reader names on controls. | Should |
| REQ-NF-07 | The crop planner, naming planner and project model are UI-independent and covered by unit tests, including golden tests against the reference scripts' output. | Must |
