# Test fixtures

Small test images and golden data for the test projects. Rules (CONTRIBUTING.md):

- never personal photos;
- self-made or clearly licensed for redistribution — note the source of each file below;
- keep them small (a few hundred KB at most).

All images here are drawn by [`generate_fixtures.py`](generate_fixtures.py) and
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
| `png_named_jpg.jpg` | PNG content with a `.jpg` name | `MagickImageReaderTests`, `FolderScannerTests` |
| `empty.jpg`, `not_an_image.jpg`, `notes.txt` | unreadable / unsupported files | `MagickImageReaderTests`, `FolderScannerTests` |

Real photos are never committed. `RealPhotoTests` runs against a local folder
when the `ALBUMMANAGER_REAL_PHOTOS` environment variable points to one, and is
skipped otherwise (as on CI).
