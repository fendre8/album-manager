# Album Manager

A Windows desktop app that turns a messy folder of photos — from phones, cameras,
Messenger, downloads, screenshots — into a clean, print-ready set for a photo lab:

- every image in the exact print aspect ratio (2:3 / 3:2 by default, configurable),
  cropped so that **heads are not cut off** (face detection), at full resolution;
- crop frame, rotation and file name correctable by hand;
- files named by capture date (`YYYYMMdd_HHmmss.jpg`), so they sort chronologically;
- sources are never modified: all edits live in a project file and are applied
  in a single export step.

> **Status:** first release, [0.1.0](https://github.com/fendre8/album-manager/releases).
> Install it with [docs/INSTALL.md](docs/INSTALL.md) and read the user guide in
> [English](docs/user-guide/en.md) or [Hungarian](docs/user-guide/hu.md). The app was built
> from the Python/PowerShell scripts in [`scripts/`](scripts/README.md) (the *reference
> implementation*). See the [roadmap](#roadmap).

## Documentation

| Document | What's in it |
|---|---|
| [docs/VISION.md](docs/VISION.md) | Goal, users, scope and non-goals |
| [docs/REQUIREMENTS.md](docs/REQUIREMENTS.md) | Numbered functional and non-functional requirements |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | Solution structure, project file, processing pipeline |
| [docs/algorithms/crop.md](docs/algorithms/crop.md) | The face-aware crop algorithm, language-independent |
| [docs/adr/](docs/adr/README.md) | Architecture decision records |
| [docs/user-guide/en.md](docs/user-guide/en.md), [hu.md](docs/user-guide/hu.md) | User guide in English and Hungarian |
| [docs/INSTALL.md](docs/INSTALL.md) | Installing the app from GitHub Releases |
| [docs/RELEASING.md](docs/RELEASING.md) | Signing certificate and cutting a release |
| [CONTRIBUTING.md](CONTRIBUTING.md) | Branches, commits, pull requests, building |
| [scripts/README.md](scripts/README.md) | The reference Python/PowerShell scripts |
| [scripts/WORKFLOW.md](scripts/WORKFLOW.md) | How the process ran on a real 1500-photo folder (in Hungarian) |

## Tech stack

WinUI 3 (Windows App SDK) on .NET 10, Windows 11. UI in Hungarian and English.
Details and the reasoning: [ARCHITECTURE.md](docs/ARCHITECTURE.md) and the [ADRs](docs/adr/README.md).

## Roadmap

Tracked in [GitHub milestones](https://github.com/fendre8/album-manager/milestones)
and the [project board](https://github.com/users/fendre8/projects/2):

| Milestone | Contents |
|---|---|
| M0 Foundation | Docs, solution skeleton, CI, library spike, localization setup |
| M1 Core | Image loading, face detection, crop planner, naming, project file |
| M2 MVP UI | Project handling, review grid, crop editor, naming view |
| M3 Export | Export profiles, export pipeline, report and verification |
| M4 Release | MSIX packaging, signing, release workflow, user guide |

## License

[MIT](LICENSE). The bundled YuNet face detection model is from the
[OpenCV Zoo](https://github.com/opencv/opencv_zoo/tree/main/models/face_detection_yunet) (MIT).
