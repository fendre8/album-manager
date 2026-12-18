# Face-aware crop

The specification of the automatic crop, extracted from the reference
implementation [`scripts/crop/crop23.py`](../../scripts/crop/crop23.py)
(`plan_crop`, `best_cover`, `feasible`, `merge`). The C# port in
`AlbumManager.Core` must produce the same result for the same input, except
where a deliberate change is listed under [Differences from the reference](#differences-from-the-reference).

All coordinates are in upright pixels (EXIF orientation and manual rotation
applied). `W × H` is the upright image size.

## 1. Target window

The export profile gives an aspect ratio `a:b` with `a ≥ b` (default 3:2).

- Portrait (`H > W`): target ratio `r = b / a` (width / height), e.g. 2/3.
- Landscape (`W > H`): `r = a / b`, e.g. 3/2.
- Square: per project setting (default landscape).

If `W / H > r` the image is too wide: crop **sideways** — the window is
`round(H·r) × H` and slides along x. Otherwise crop **top/bottom** — the
window is `W × round(W / r)` and slides along y.

If the window equals the image (±1 px) there is nothing to crop.

Let `L` be the image length along the sliding axis, `S` the window length,
`maxOffset = L − S`, `ideal = maxOffset / 2` (centre).

## 2. Faces

Detection (`AlbumManager.Imaging`):

- **YuNet** (`face_detection_yunet_2023mar.onnx`), score threshold **0.7**,
  NMS threshold 0.3, top-k 5000. Run on the image resized so that the longer
  side is **1280** px, and again at **2560** px; never upscaled (if the image
  is smaller than a size, it runs once at its own size and stops).
  The 0.7 threshold comes from testing: real faces scored ≥ 0.74, food,
  flowers and jars mostly below.
- **Windows FaceDetector** (optional): run on a grayscale copy with the
  longer side ≤ 1600 px. Its boxes are used only if the orientation it saw
  matches the upright image.

Boxes are stored as fractions of the image `(x, y, w, h)`.

**Merge**: sort all boxes by area, largest first; keep a box only if its IoU
with every kept box is **< 0.3**.

**Main faces**: faces whose height is at least **35 %** of the tallest face's
height. The others are background faces.

## 3. Head-room interval per face

For a face box `(x, y, w, h)` in pixels, the interval that must be inside
the window along the sliding axis:

- sideways: `[x − 0.3·w, x + 1.3·w]` (30 % margin left and right);
- top/bottom: `[y − 0.7·h, y + 1.3·h]` (70 % above for hair and the top of
  the head, 30 % below).

## 4. Choosing the offset

1. **Manual override** (legacy, see below): a position `bal/fent = 0`,
   `kozep = 0.5`, `jobb/lent = 1` or a number `p ∈ [0, 1]` gives
   `offset = round(maxOffset · p)`. Flag `manual`.
2. **No faces**: `offset = round(ideal)`. Flag `no face`.
3. **All main faces fit**: the feasible range for a set of intervals is
   `lo = max(0, max(end) − S)`, `hi = min(maxOffset, min(start))`, feasible if
   `lo ≤ hi`.
   - Take the range of the main faces.
   - If the range of *all* faces (including background) is also feasible and
     overlaps it, use the intersection.
   - `offset` = the point of the range closest to `ideal`
     (`clamp(ideal, lo, hi)`).
4. **Main faces don't fit**: flag `main faces don't fit`; pick the offset
   with the highest score (`best_cover`):
   - candidate offsets: `0, 4, 8, …` up to `maxOffset`, plus `maxOffset`;
   - for every face, weight `wt = (w·h as fractions) × (1 if main else 0.1)`;
   - `vis(a, b, o)` = the fraction of the interval `[a, b]` inside `[o, o + S]`;
   - score `= Σ wt · (10 · vis(face box) + vis(face box with margin))`,
     where the margin is the head-room interval of step 3;
   - compare by `(round(score, 6), −|o − ideal|)` — ties go to the centre.
5. `offset = round(clamp(offset, 0, maxOffset))`.

**Edge check**: if any main face box (without margin) extends outside
`[offset − 1, offset + S + 1]`, flag `face at the crop edge`.

## 5. Other flags

- `wrong orientation`: only when the user stated an expected orientation for
  a batch (the reference's `--expect`); the app uses it only as a filter.
- `low resolution`: the reference flags `min(W, H) < 1500`. The app instead
  compares the *crop* size with the print size and DPI of the export profile
  (REQ-EXP-01), e.g. 10×15 cm at 300 DPI needs ≈ 1800×1200 px.

## 6. Pad mode

Instead of cropping, the image is centred on a canvas of the exact ratio:

- portrait: `cw = max(W, ⌈H · 2/3⌉)`, `ch = max(H, ⌈W · 3/2⌉)` (generalised to `r`);
- then grow `cw` or `ch` by 1 px at a time until `cw / ch` is exactly `r`
  in integers (`cw · a == ch · b` for portrait);
- the image is placed at `((cw − W) / 2, (ch − H) / 2)`, the rest is the
  padding colour.

**Trim** (`trim23.py`): on the padded canvas, find the content box (rows and
columns where at least 0.4 % of pixels have a channel > 24). If padding of
more than 1 % remains on *both* axes, crop the canvas to the smallest
exact-ratio window around the content box, centred on it.

### Pad and trim in the app

`PadPlanner` (Core) generalises the above to any ratio `a:b`, reduced by their
greatest common divisor to units `(u, v)` per orientation:

- `Plan(W, H)`: canvas `(u·k) × (v·k)` with the smallest `k` that holds the
  image. This is what `canvas_size` + `fix_exact` end at; it also avoids
  `fix_exact`'s 12-step limit, which a ratio like 7:5 could exceed. Image at
  `((cw − W) div 2, (ch − H) div 2)`.
- `FindContent` / `Trim`: the content box is computed on the image pixels with
  shares of the *canvas* side (equivalent to scanning the padded canvas, whose
  padding is dark); the trim window is `ratio_window` with `(u, v)` and the
  reference's rounding.
- The exported part is `PadPlan.Window`: the whole canvas, or the trim window.

The padding colour is an export setting (REQ-EXP-01); content detection
always looks for dark (≤ 24) pixels, as the reference does, whatever colour
the padding will be. The reference flattens transparency onto black before
detection, the app's decoder onto white; screenshots are rarely transparent.

## Differences from the reference

Deliberate changes in the app; the golden tests must account for them.

| Topic | Reference script | App |
|---|---|---|
| Aspect ratio | fixed 2:3 / 3:2 | from the export profile |
| Square images | treated as portrait (`H >= W`) | project setting, default landscape |
| Manual crop | named position or `0..1` offset along one axis | free rectangle (move + ratio-locked resize); the legacy form maps to a rectangle |
| Low-resolution flag | `min(W, H) < 1500` | crop size vs. print size × DPI |
| JPEG output | quality 95, 4:2:0 (crop) vs. 100, 4:4:4 (convert) | one setting in the export profile |

## Implementation

`AlbumManager.Core.Planning`:

- `CropPlanner.Plan(width, height, faces, settings)`: steps 1–5 above, plus the
  low-resolution flag when `CropSettings.MinimumPixels` is set. `faces` are the
  merged boxes (`FaceMerger`).
- `CropPlanner.PlanAtPosition(..., position)`: the reference's manual
  override (0..1 along the sliding axis) as a rectangle; like the reference, an
  image that needs no crop gets no `Manual` flag.
- `CropPlanner.PlanManual(..., rect)` and `CropFrame.Constrain / Move / Resize`:
  the free rectangle of the app. The frame keeps the target ratio (height =
  round(width / ratio)), is never larger than the automatic window nor smaller
  than 16 px, and is shifted, never cut, to stay inside the image.
- `CropSettings`: aspect ratio, square orientation, expected orientation,
  minimum pixels for the print size.

## Golden tests

[`tests/fixtures/golden/crop-golden.csv`](../../tests/fixtures/golden/crop-golden.csv)
holds 1590 cases (`width, height, faces, position → rectangle, axis, flags`),
generated by [`generate_crop_golden.py`](../../tests/fixtures/golden/generate_crop_golden.py)
from the reference `plan_crop` on synthetic inputs with a fixed seed: common
camera, phone and screenshot sizes plus random ones, no faces, single faces,
groups, faces spread too wide, background faces only, and manual positions.
`CropPlannerGoldenTests` reproduces every row with the reference's settings
(squares as portrait, portrait expected).

[`pad-golden.csv`](../../tests/fixtures/golden/pad-golden.csv) (4000 sizes,
every combination up to 39×39 and ±3 px around common sizes) and
[`trim-golden.csv`](../../tests/fixtures/golden/trim-golden.csv) (400
generated images: black bars, full content, dark-only images, thin lines
around the 0.4 % threshold) come from
[`generate_pad_golden.py`](../../tests/fixtures/golden/generate_pad_golden.py)
running `pad23.py` / `trim23.py`; `PadPlannerGoldenTests` reproduces every
row.

Checked once more, locally, on the merged Python face boxes of 107 real photos
(not committed): all 107 plans identical.
