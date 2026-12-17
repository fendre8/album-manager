# ADR-0004: Imaging and face-detection libraries

- Status: **Proposed** — to be settled by the library spike in M0
- Date: 2026-12-17

## Context

Needed: decode JPEG, PNG and HEIC with EXIF/XMP/ICC; full-resolution crop and
pad; ICC → sRGB conversion; JPEG encode with quality and 4:4:4 chroma; write
EXIF; run the YuNet ONNX model; the Windows face detector. Libraries must be
licensed for redistribution in a free app (MIT/Apache/BSD, or LGPL loaded
dynamically).

Candidates:

| Need | Candidates | Notes |
|---|---|---|
| Decode / encode / colour | **Magick.NET** (Apache-2.0; bundles libheif, lcms) · WIC via `Windows.Graphics.Imaging` | WIC HEIC needs the HEIF + HEVC extensions on the user's machine; Magick.NET decodes HEIC itself. SixLabors.ImageSharp is excluded (split licence). |
| Metadata | Magick.NET · MetadataExtractor (Apache-2.0) | MetadataExtractor is read-only but thorough. |
| YuNet | **OpenCvSharp4** (`FaceDetectorYN`, if exposed in the current version) · ONNX Runtime + own pre/post-processing | ONNX Runtime is lighter but the YuNet output decoding must be ported. |
| Second detector | `Windows.Media.FaceAnalysis.FaceDetector` | Built in, no dependency. |
| Perceptual hash | own implementation (dHash/pHash) on a small decoded image | trivial |

## Decision (proposed)

Magick.NET for decode, colour management and encode; MetadataExtractor for
reading metadata; OpenCvSharp4 for YuNet if `FaceDetectorYN` is available,
otherwise ONNX Runtime; the Windows face detector as the second opinion.
Each behind an interface in `AlbumManager.Imaging`.

The spike must confirm, on real iPhone HEIC and JPEG files:
HEIC decode without system extensions; Display P3 → sRGB conversion;
4:4:4 JPEG at chosen quality with EXIF kept; YuNet boxes equal to the Python
run; package size and Arm64 availability of the native parts.

## Consequences

To be filled in when accepted.
