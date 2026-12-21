# Changelog

All notable changes to this project are documented here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and the project uses [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added

- Duplicate comparison (#62): a **Duplicate?** label in the grid (or U, or the context menu)
  opens the copies of its group side by side, with pixel size, file size, format, source,
  capture date and whether EXIF is present. **Review duplicates** steps through every group
  that still needs a decision. A suggested keeper is highlighted: the most pixels, then a
  capture date in the file, then camera metadata over a chat or downloaded copy. **Keep**
  (K, or 1–9 for a chosen copy) excludes the other copies; **Not duplicates** (N) is stored in
  the project (`notDuplicates`) and survives a rescan. Each decision is one undo step. The
  previews zoom and pan together (Ctrl+wheel, + / −, 0, arrows). A group where all copies but
  one are excluded no longer counts under *Needs a look*; its label says *Duplicate (decided)*.
- Batch actions in the review grid (#61): with several images selected (Ctrl/Shift
  click, Ctrl+A), the **Selection** button and the grid's context menu exclude or
  include them, switch them to crop or pad, reset them to automatic, rotate them,
  set or shift their dates, or open them in the naming view. Keys: X, C, P,
  Ctrl+0, Ctrl+L, Ctrl+R, D, Shift+D, N. The number selected is shown (and read
  out by screen readers). Each action is one undo step and is saved right away.
- Incremental re-export (#64): the export remembers what it wrote into the
  folder (`export-manifest.json`), with a fingerprint of each output's inputs
  (source file, crop, rotation, fit, name and the profile settings that change
  the file). Exporting into the same folder again writes only new and changed
  images, and outputs changed or deleted by hand; unchanged files are not
  touched. The Export page shows the plan (new, changed, unchanged, obsolete)
  and, before it runs, asks whether to write the changes or rewrite all, what
  to do with outputs of excluded, renamed or removed images (keep, move to an
  `obsolete-<date>` subfolder, or delete), and whether to copy the new and
  changed files to a dated `changes-<date>` subfolder for the lab. Files of the
  same name that no export recorded are still replaced only on a yes. The
  verification and the report cover the whole folder.
- The crop editor shows the largest print the crop is sharp for at the export
  profile's DPI, and the DPI it gets at the profile's print size (#63).
- The Export page says how many included images are below the profile's DPI at
  its print size, with a link that opens the grid filtered to them; the grid has
  a new *Low resolution* filter (#63).
- The export report has a *DPI at print size* column (#63).

### Changed

- The crop editor's low-resolution warning names the export profile's print size
  and DPI instead of always saying 10×15 cm at 300 DPI (#63).

## [0.2.0] - 2026-12-21

### Added

- User guide in English and Hungarian (`docs/user-guide/`), with screenshots of
  demo photos: install, first project, checking the crops, names and dates,
  export to a lab.
- About section in Settings: the app version and links to the user guide (in
  the app's language), new versions and the issue tracker.
- Image previews in the naming view: a thumbnail in every row (loaded only for
  the rows shown), a larger preview of the selection in the editor panel, and a
  large view opened with Space, a double click or a click on the preview, with
  the arrow keys stepping through the list and Esc closing it. The manual
  rotation is applied, so the images look as they will be exported.

## [0.1.0] - 2026-12-21

### Added

- Updates: every release carries an App Installer file per architecture;
  installed from it, the app offers each new version by itself. The release
  notes are the version's section of this changelog.
- MSIX packages for x64 and Arm64 with app identity and icons, built and
  signed by a release workflow on version tags and published on GitHub
  Releases (self-signed for now; see `docs/INSTALL.md`). ADR-0007 accepted.
- Export report and verification: every export writes `export-report.csv`
  (Excel-ready) and checks each output for its ratio, orientation and planned
  size; the Export page shows the summary, checks the folder again on
  request and opens the report.
- Export: the Export page writes the final files into an output folder
  (default `_album-manager\export` in the photo folder). Full-resolution
  decode, orientation and rotation, crop or pad, sRGB conversion, EXIF kept
  with orientation reset (GPS optionally removed), source modification time
  kept. Existing files are kept or replaced only on request. Runs in the
  background with progress and cancel; a cancelled export leaves no
  half-written files.
- Export profiles on a new Export page: presets 10×15 (3:2), 13×18 (7:5) and
  15×20 (4:3) at 300 DPI, or a custom print size, ratio and DPI; JPEG quality,
  chroma subsampling, colour space, padding colour and EXIF/GPS options. The
  profile is saved in the project; the crops follow its ratio and the
  low-resolution warning its print size. A new ratio asks what to do with
  manual crops (fit or reset to automatic). Profiles can be saved for the
  user and picked in any project.
- Undo and redo of every manual edit (crop, rotation, fit, reset, exclusion,
  date, name, camera clock correction) with Ctrl+Z / Ctrl+Y (or
  Ctrl+Shift+Z) and buttons on the review, naming and crop editor pages;
  quick keyboard nudges of a crop are one step. The history lasts while the
  project is open. Autosave always writes the newest state.
- Naming view: every exported image with its planned name, date and date
  source; filters for undated, manual and invalid names; a date for one or
  more images (the day alone gives `_000000`, the file modification time is
  offered, never used silently); per-camera clock corrections
  (`±[d.]hh:mm[:ss]`); a manual name checked live for Windows rules and
  clashes. Names end in `.jpg` until export profiles.
- The main window reopens with its last size and maximized state; the
  Faces toggle of the review grid is remembered.
- Crop editor (Enter or double click in the grid): move and resize the
  frame with the ratio locked, by mouse and keyboard; rotate left/right;
  fit mode; reset to automatic; low-resolution warning (10×15 cm at
  300 DPI until export profiles); previous/next image.
- Review grid: virtualized thumbnails with the print window, the outside
  darkened, face boxes on demand and flag badges; filters by flag, source,
  excluded, undated and possible duplicates; exclude/include with X.
  Screenshots default to pad. Thumbnails are cached per user.
- App shell: new project from a folder, open a project, recent projects;
  background analysis (faces + hash) with progress and cancel, saved as it
  goes; unreadable files and open errors shown; Hungarian and English.
- Project file (`.albumproj`): model, JSON load/save with schema version and
  migrations, source folder relative to the project file, analysis cache
  invalidated by size + modification time, rescan that adds new images and
  marks missing ones removed; only manual edits are stored.
- Capture date resolution (manual > file name > EXIF > XMP, with the source
  shown), built-in and user file-name patterns, per-camera clock offsets, and
  the naming planner (`YYYYMMdd_HHmmss`, `_2`/`_3`, case-insensitive
  uniqueness, manual names validated, undated policy).
- Pad fit mode (`PadPlanner`): exact-ratio canvas for any aspect with the image
  centred, and trimming of surplus padding on both axes; 4400 golden cases
  from the reference scripts.
- Crop planner (`CropPlanner`): face-aware crop for any aspect ratio, square
  orientation setting, flags, manual position and free manual frame
  (`CropFrame` move/resize with the ratio locked); 1590 golden cases from the
  reference script.
- Windows built-in face detector as a second opinion and the merge step
  (largest first, IoU < 0.3); degrades to YuNet alone where Windows has no
  detector or it fails.
- Face detection with YuNet on ONNX Runtime at two scales (1280 and 2560 px),
  boxes as fractions of the upright image; the model ships with the app (MIT).
- Duplicate hints: SHA-256 for identical files, a 64-bit perceptual hash
  (pHash) for re-compressed or resized copies, `DuplicateFinder` groups
  (default threshold 10).
- Folder scan (`FolderScanner`): NFC relative paths, file identity (size,
  time, SHA-256 on demand), source category (camera, screenshot, downloaded,
  unknown), unsupported and unreadable files listed with the reason.
- Image reading (`IImageReader`): JPEG, PNG and HEIC metadata and upright
  pixels at full or working size, EXIF/XMP capture dates with offsets, ICC
  profile names, errors as results; self-made test fixtures.
- Localization: `ILocalizer`, a Settings page to choose the UI language
  (Windows setting, Magyar, English) with restart, user settings stored in
  `%LOCALAPPDATA%\AlbumManager\settings.json`, navigation shell with Home and
  Settings.
- Imaging libraries decided after a spike on real photos (ADR-0004):
  Magick.NET, MetadataExtractor, ONNX Runtime for YuNet, Windows FaceDetector.
- CI: GitHub Actions build and test on Windows for every pull request and
  push to `main`, with a check that all locales have the same resource keys.
- Solution skeleton: `AlbumManager.Core`, `AlbumManager.Imaging`, the WinUI 3
  app with an empty localized (hu-HU, en-US) main window, and xUnit v3 test
  projects; central package management, pinned SDK, `.editorconfig`.
- Project documentation: vision, requirements, architecture, crop algorithm
  specification, architecture decision records, contributing guide.
- GitHub issue and pull request templates, Dependabot configuration.
- Reference implementation: Python/PowerShell scripts for sorting, face-aware
  2:3 cropping, padding, date-based renaming and PNG/HEIC conversion
  (`scripts/`).

[Unreleased]: https://github.com/fendre8/album-manager/compare/v0.2.0...HEAD
[0.2.0]: https://github.com/fendre8/album-manager/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/fendre8/album-manager/releases/tag/v0.1.0
