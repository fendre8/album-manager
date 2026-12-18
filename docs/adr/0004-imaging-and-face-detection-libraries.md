# ADR-0004: Imaging and face-detection libraries

- Status: Accepted
- Date: 2026-12-18 (proposed 2026-12-17)

## Context

Needed: decode JPEG, PNG and HEIC with EXIF/XMP/ICC; full-resolution crop and
pad; ICC → sRGB conversion; JPEG encode with quality and 4:4:4 chroma; write
EXIF; run the YuNet ONNX model; the Windows face detector. Libraries must be
licensed for redistribution in a free app (MIT/Apache/BSD, or LGPL loaded
dynamically), and must exist for Windows x64 and Arm64 (ADR-0002).

Candidates:

| Need | Candidates | Notes |
|---|---|---|
| Decode / encode / colour | **Magick.NET** (Apache-2.0; bundles libheif, libde265, lcms) · WIC via `Windows.Graphics.Imaging` | WIC HEIC needs the HEIF + HEVC extensions on the user's machine; Magick.NET decodes HEIC itself. SixLabors.ImageSharp is excluded (split licence). |
| Metadata | Magick.NET · **MetadataExtractor** (Apache-2.0) | MetadataExtractor is read-only but thorough. |
| YuNet | OpenCvSharp4 (`FaceDetectorYN`) · **ONNX Runtime** + own pre/post-processing | |
| Second detector | **`Windows.Media.FaceAnalysis.FaceDetector`** | Built in, no dependency. |
| Perceptual hash | own implementation (dHash/pHash) on a small decoded image | trivial |

The spike (#5) checked them on self-made images and on 107 real photos (iPhone
JPEG and HEIC, Display P3, rotated, messaging downloads); method and numbers:
[spikes/ImagingSpike/README.md](../../spikes/ImagingSpike/README.md).

## Decision

| Need | Library |
|---|---|
| Decode (JPEG, PNG, HEIC), orientation, crop, pad, ICC → sRGB, JPEG encode, EXIF write | **Magick.NET-Q16-AnyCPU** |
| Metadata read (EXIF, XMP, ICC name, JPEG sampling) | **MetadataExtractor** |
| YuNet | **Microsoft.ML.OnnxRuntime** with the pre/post-processing of OpenCV's `FaceDetectorYN` ported to C#, and the model's input/output sizes made symbolic by a reproducible script |
| Second detector | **Windows FaceDetector** |

Each sits behind an interface in `AlbumManager.Imaging` (`IImageDecoder`,
`IMetadataReader`, `IFaceDetector`, `IImageEncoder`).

Why ONNX Runtime and not OpenCvSharp4, although both gave identical boxes
(727 of 729 reference boxes, mean IoU 0.997 against the Python scripts):
OpenCvSharp4 has no Windows Arm64 runtime, its native part is ~95 MB against
~41 MB, `FaceDetectorYN` cannot change its input size (one detector per image
size), and it cannot open a model from a non-ASCII path.

## Consequences

- HEIC works without the Windows HEIF/HEVC extensions. Magick.NET cannot *write*
  HEIC (no x265 bundled) — not needed: exports are JPEG or PNG.
- libde265 and libheif are LGPL, inside Magick.NET's separate native DLL that the
  app loads dynamically; their notices ship with the app (#24).
- Rules learnt in the spike, to be kept in the implementation:
  - set `MagickImage.Orientation` together with the EXIF tag, or ImageMagick
    overwrites the tag on write;
  - Magick.NET returns no description for ICC v4 profiles (Apple's Display P3);
    identify profiles via MetadataExtractor or the profile data, never by
    description alone, and treat an unknown profile as "convert to sRGB";
  - the shipped YuNet model is the symbolic-size version, produced by a script
    kept with the model (#10).
- The YuNet path was ~2.5× slower than the Python scripts in the spike
  (unoptimised tensor filling, default session options); #10 must bring it to at
  least the Python speed (REQ-NF-04).
- The Windows detector finds a different set of faces (191 of 729 matched), so it
  is a genuine second opinion, merged as in docs/algorithms/crop.md.
- Native payload per architecture ≈ 65 MB (Magick.NET ~25 MB + ONNX Runtime
  ~41 MB on x64). Using Windows ML's shared ONNX Runtime from the Windows App SDK
  instead of the NuGet package could remove ~40 MB; worth a look in #10, not
  required.
