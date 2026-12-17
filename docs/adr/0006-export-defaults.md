# ADR-0006: Export defaults — sRGB JPEG, interactive profiles

- Status: Accepted
- Date: 2026-12-17

## Context

What labs accept varies; most expect sRGB JPEG and many ignore embedded ICC
profiles. iPhones write Display P3, so sending P3 to such a lab shifts the
colours. The reference scripts were inconsistent: crops were saved at quality
95 with 4:2:0 chroma, conversions at quality 100 with 4:4:4. Print size and
DPI decide whether a crop has enough pixels; the scripts used a fixed 1500 px
threshold.

## Decision

Export settings are an **export profile** chosen and edited interactively
(REQ-EXP-01), with built-in presets. Defaults:

- JPEG, quality 95, 4:4:4 chroma (no subsampling);
- convert to sRGB (option: keep the embedded profile);
- EXIF kept, orientation reset to 1, GPS kept (option: strip);
- PNG sources in pad mode: JPEG by default (option: keep PNG);
- padding colour black (options: white, custom);
- preset print sizes 10×15 (3:2), 13×18 (7:5), 15×20 (4:3) at 300 DPI, plus custom.

## Consequences

- Predictable colours at labs that ignore ICC profiles.
- Larger files than 4:2:0 — acceptable for prints.
- The low-resolution warning becomes meaningful per print size.
