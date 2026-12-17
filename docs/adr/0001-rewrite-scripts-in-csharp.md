# ADR-0001: Rewrite the Python scripts in C#

- Status: Accepted
- Date: 2026-12-17

## Context

The whole process works today as Python and PowerShell scripts
(`scripts/`). The app will be a WinUI 3 desktop app that others should be
able to install. Two options:

1. Rewrite the logic in C# inside the app.
2. Ship an embedded Python runtime and call the scripts as a subprocess.

Option 2 would be faster to start, but means shipping and updating a Python
runtime with native wheels (OpenCV, Pillow, pillow-heif) inside an MSIX,
process orchestration and parsing CSV output for every interaction, and two
languages to maintain. Interactive features (live re-planning while dragging
a crop frame) need the logic in-process anyway.

## Decision

Rewrite the logic in C#. The scripts stay in the repository as the
**reference implementation**: they are not shipped, but they define the
expected behaviour, and their output is used for golden tests
(`docs/algorithms/crop.md`).

## Consequences

- One language and one runtime in the product; simple packaging.
- The port must be verified against the reference — golden tests are part of
  the definition of done for the crop and naming planners.
- Fixes found in the scripts after this point are ported, not left in Python.
