# Test fixtures

Small test images and golden data for the test projects. Rules (CONTRIBUTING.md):

- never personal photos;
- self-made or clearly licensed for redistribution — note the source of each file below;
- keep them small (a few hundred KB at most).

All images here except `faces_apollo11.jpg` are drawn by [`generate_fixtures.py`](generate_fixtures.py) and
are CC0. Regenerate them with `python tests/fixtures/generate_fixtures.py`
(needs `scripts/requirements.txt`).

| File | What it is | Used by |
|---|---|---|
| `orientation_1.jpg` … `orientation_8.jpg` | 60×40 upright picture (red top-left, green top-right, blue bottom-left) stored for each EXIF orientation, with camera EXIF (make, model, software, dates, offsets) | `MagickImageReaderTests`, `FolderScannerTests` |
| `camera_srgb_icc.jpg` | camera EXIF + embedded sRGB ICC profile | `MagickImageReaderTests`, `FolderScannerTests` |
| `xmp_only.jpg` | XMP `xmp:CreateDate` / `photoshop:DateCreated`, no EXIF | `MagickImageReaderTests`, `FolderScannerTests` |
| `no_metadata.jpg` | no EXIF, XMP or ICC (like a messaging download) | `MagickImageReaderTests`, `FolderScannerTests` |
| `screenshot_alpha.png` | PNG with a transparent hole | `MagickImageReaderTests`, `FolderScannerTests` |
| `camera.heic` | HEIC with camera EXIF | `MagickImageReaderTests`, `FolderScannerTests` |
| `scene_a.jpg`, `scene_b.jpg` | two different 480×320 textured, photo-like pictures (seeded random) | `ImageHasherTests` |
| `faces_apollo11.jpg` | Apollo 11 crew portrait (NASA, S69-31739), **public domain**; from [Wikimedia Commons](https://commons.wikimedia.org/wiki/File:Apollo_11_Crew.jpg), scaled to 1600 px and saved without metadata. Three faces. | `YuNetFaceDetectorTests` |
| `faces_apollo11.yunet-python.csv` | YuNet boxes of the reference script on that image (`spikes/ImagingSpike/yunet_reference.py`, model from `scripts/crop/models/`) | `YuNetFaceDetectorTests` |
| `golden/crop-golden.csv` | 1590 crop cases from the reference `plan_crop` on synthetic inputs, made by `golden/generate_crop_golden.py` | `CropPlannerGoldenTests` |
| `golden/pad-golden.csv`, `golden/trim-golden.csv` | canvas sizes (4000) and trim decisions on generated images (400) from the reference `pad23.py` / `trim23.py`, made by `golden/generate_pad_golden.py` | `PadPlannerGoldenTests` |
| `golden/naming-golden.csv` | 300 synthetic folders planned by the reference `scripts/rename/plan.py`, made by `golden/generate_naming_golden.py` | `NamePlannerGoldenTests` |
| `png_named_jpg.jpg` | PNG content with a `.jpg` name | `MagickImageReaderTests`, `FolderScannerTests` |
| `empty.jpg`, `not_an_image.jpg`, `notes.txt` | unreadable / unsupported files | `MagickImageReaderTests`, `FolderScannerTests` |

Real photos are never committed. `RealPhotoTests` runs against a local folder
when the `ALBUMMANAGER_REAL_PHOTOS` environment variable points to one, and is
skipped otherwise (as on CI).
