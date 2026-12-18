# Imaging library spike (#5)

A throw-away console app that checked the library candidates of
[ADR-0004](../../docs/adr/0004-imaging-and-face-detection-libraries.md) before any
product code depends on them. It is **not** part of `AlbumManager.slnx` and CI does
not build it. The conclusions are in the ADR; this page records how they were reached.

## Files

| File | Purpose |
|---|---|
| `Program.cs` | `synthetic`: self-made images only. `images`: a real photo folder (read only). |
| `make_dynamic_yunet.py` | Declares the YuNet model's input/output sizes symbolic so ONNX Runtime accepts any size. |
| `yunet_reference.py` | YuNet boxes from `scripts/crop/crop23.py` (the reference), same CSV format. |
| `compare_faces.py` | Matches the .NET boxes against the reference (IoU ≥ 0.5). |

## Running

```powershell
cd spikes/ImagingSpike
dotnet run -- synthetic <outDir>

# real photos: the model needs symbolic sizes for ONNX Runtime, and an ASCII path for OpenCvSharp
python make_dynamic_yunet.py ../../scripts/crop/models/face_detection_yunet_2023mar.onnx bin/yunet_dynamic.onnx
dotnet run -- images <photoFolder> <outDir> bin/yunet_dynamic.onnx [fileNameFilter]
python yunet_reference.py <photoFolder> ../../scripts/crop/models/face_detection_yunet_2023mar.onnx <outDir>/faces_python.csv
python compare_faces.py <outDir>/faces_python.csv <outDir>/faces_dotnet.csv
```

Python needs `scripts/requirements.txt` plus `onnx`. Never commit the output: it
contains file names and thumbnails of personal photos.

## Results (2026-12-18, Windows 11 x64, Magick.NET-Q16 15.1.2, MetadataExtractor 2.10.0, OpenCvSharp4 4.14.0, ONNX Runtime 1.32.0)

### Synthetic

| Check | Result |
|---|---|
| EXIF orientation 1–8: stored pixels + tag written, read back with `AutoOrient()` | all 8 upright, MetadataExtractor reads all 8 tags |
| ICC conversion Adobe RGB → sRGB (Magick.NET ships no Display P3 profile) | pixels converted, embedded profile becomes sRGB |
| JPEG quality 95, `sampling-factor` 4:4:4, EXIF + ICC | 1×1 sampling on all components, estimated quality 95, EXIF and ICC kept |
| HEIC | read: yes, write: no (no x265 encoder bundled) |

### Real photos

107 photos from a family print folder: 105 JPEG + 2 HEIC; iPhones of four
models, one Nikon DSLR, 12 without camera metadata (messaging/downloads).
44 stored rotated (`RightTop`), 16 upside down (`BottomRight`). ICC: Display P3 in
85, sRGB in 1, none in 20.

| Check | Result |
|---|---|
| Decode + auto-orient (Magick.NET) | all 107; median 319 ms (JPEG 12 MP), HEIC ~470 ms |
| Metadata (MetadataExtractor) | make/model, DateTimeOriginal (95), OffsetTimeOriginal (94), XMP (79), ICC name |
| ICC name from Magick.NET | **null** for ICC v4 profiles (Display P3): read it with MetadataExtractor |
| Sample export (centre 2:3, sRGB, q95 4:4:4, EXIF orientation 1) | checked with Pillow on a rotated P3 photo: upright, exact 2:3, sRGB, 1×1 sampling, EXIF date and make kept; median 0.8 s |
| YuNet via OpenCvSharp `FaceDetectorYN` vs Python | 727/729 reference boxes matched, mean IoU 0.997, max corner difference 0.38 % |
| YuNet via ONNX Runtime + ported decoding vs Python | **identical to OpenCvSharp**: 727/729, IoU 0.997, 0.38 % |
| Windows FaceDetector (.NET 10, CsWinRT) | works; finds different faces (191/729 matched) — a real second opinion |

The 3 images with a different box count differ by one box near the score threshold;
the remaining box differences come from the resize filter (ImageMagick Triangle vs.
Pillow bilinear), not from the detector.

### Problems found

- **YuNet model has a fixed 640×640 input.** OpenCV ignores it; ONNX Runtime does
  not. All internal reshapes use `-1` and the resizes use scales, so
  `make_dynamic_yunet.py` only rewrites the declared sizes (no weights change).
- **OpenCvSharp4**: no Windows Arm64 runtime (x64 only, ~95 MB native);
  `FaceDetectorYN` has no `setInputSize`, so a detector must be created per image
  size; it cannot open a model from a path with non-ASCII characters
  (e.g. a Windows user folder with accented letters).
- **ImageMagick overwrites the EXIF orientation tag** from `MagickImage.Orientation`
  when writing: set both, or the tag is lost.
- **Speed**: the ONNX Runtime path took ~1.5 s per photo (two scales) against
  ~0.6 s in Python. The spike fills the input tensor element by element through the
  indexer and runs with default session options; to be optimised in #10.

### Native package sizes

| Package | win-x64 | win-arm64 |
|---|---|---|
| Magick.NET-Q16 | ~25 MB | ~21 MB |
| ONNX Runtime | ~41 MB | ~40 MB |
| OpenCvSharp4.runtime.win | ~95 MB | — |
