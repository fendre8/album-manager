# Vision

## The problem

Photos for printing pile up in one folder from everywhere: iPhone and Android
phones (JPEG, HEIC), cameras, Messenger/WhatsApp saves and downloads (no or
stripped metadata), screenshots (PNG), duplicates. A photo lab wants something
else: every image in the print's aspect ratio, sensibly cropped, at good
resolution, in a predictable order.

Doing this by hand for hundreds of images is slow and error-prone: phone photos
are 3:4 or 9:16, so most need cropping; automatic center crops cut off heads;
EXIF rotation tricks naive tools; file names (`IMG_1234.JPG`, hash names) say
nothing about order.

The scripts in [`scripts/`](../scripts/README.md) solved this once for a
~1500-photo family folder. Album Manager turns that process into an app that
anyone can use repeatedly.

## The goal

> Open a folder → review the automatic crops, fix the few bad ones →
> export a lab-ready folder.

1. **Import**: one source folder with photos from any source. Nothing in it is
   ever changed.
2. **Analyse**: orientation, metadata, capture date, faces, duplicates,
   resolution — in the background.
3. **Plan automatically**: a face-aware crop to the target aspect ratio for
   every image, a date-based file name for every image.
4. **Review**: an interactive contact sheet showing the crop frame and the
   detected faces, with the questionable cases (no face, faces that don't fit,
   low resolution, no date) filterable.
5. **Correct by hand**: drag the crop frame, rotate, choose pad instead of crop,
   fix the date or the name, exclude an image.
6. **Export**: one step writes the finished files with the chosen export
   profile (aspect, print size, format, colour space, padding colour), plus a
   report.

## Users

- First: the author, preparing family photo prints.
- Later: anyone preparing photos for a lab or a photo book — non-technical
  users. The app must be installable, localized (Hungarian, English) and safe
  by default (never touches the originals).

## Principles

- **Originals are sacred.** Sources are read-only; every edit is stored in the
  project and applied on export. Every step is reversible.
- **Full resolution.** Crops never resample; the app never upscales or
  downscales to "fit".
- **Automatic first, manual where needed.** The automation should be right for
  most images; the UI is built around reviewing and fixing the rest quickly.
- **Deleting is intentional.** If the user removes an image, it is excluded,
  not regenerated or reported as an error.
- **Offline and private.** Family photos never leave the machine. No telemetry.

## Under consideration

- **Recognizing people**: the user names a face once and the app suggests the
  name on other photos, to filter and export by person. It would run only
  on the user's machine and be off by default. Whether it is built depends on an
  experiment ([ADR-0009](adr/0009-local-face-recognition.md)).

## Non-goals

These are deliberately out of scope (they can be revisited later):

- Image adjustments: brightness, contrast, colour, straightening, red-eye.
- Manual ordering / sequence-number prefixes (date order is enough).
- Direct import from devices (MTP), cloud services or photo-library apps —
  the input is a folder.
- Ordering prints or talking to lab APIs.
- Photo book layout.
- macOS / Linux.
