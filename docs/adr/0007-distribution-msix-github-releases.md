# ADR-0007: Distribution as signed MSIX via GitHub Releases

- Status: Accepted
- Date: 2026-12-17 (proposed), 2026-12-18 (accepted)

## Context

Others should be able to install the app without a developer setup. Options:
MSIX (clean install/uninstall, auto-update via App Installer, Store-ready),
unpackaged zip (no install, but no updates, and SmartScreen warnings), or the
Microsoft Store.

An MSIX must be signed, and Windows installs it only when it trusts the
signing certificate. The signing options:

- **Azure Trusted Signing** (Artifact Signing): trusted by Windows and
  SmartScreen, so users just open the package. Paid (about USD 10 a month),
  needs an Azure subscription and an identity validation, and the package
  Publisher must match the validated name.
- **A self-signed certificate**: free and fully in the project's hands, but
  every user has to trust the public certificate once (an administrator step).
- **The Store**: Microsoft signs, but it needs a Partner Center account and a
  Store submission for every release.

## Decision

- One MSIX per architecture (**x64**, **Arm64**), self-contained (.NET and
  the Windows App SDK inside), so it needs nothing else installed.
- Built by the **Release** workflow (`.github/workflows/release.yml`) when a
  version tag `vMAJOR.MINOR.PATCH` is pushed, and published on **GitHub
  Releases** with the public certificate. The tag is the version: package
  version `MAJOR.MINOR.PATCH.0` and the assembly version.
- Signed for now with a **self-signed certificate**, subject `CN=Album
  Manager contributors` (the manifest's Publisher), kept as repository
  secrets. `build/New-SigningCertificate.ps1` makes it,
  `build/New-MsixPackage.ps1` builds and signs, [INSTALL.md](../INSTALL.md)
  tells users how to trust it, [RELEASING.md](../RELEASING.md) how to cut a
  release.
- **Azure Trusted Signing** later, when the app has users beyond the
  project: only the signing step changes (signtool with the Trusted Signing
  dlib instead of the .pfx), plus the Publisher if the validated name differs.
- Each release also carries an **App Installer file** per architecture
  (`AlbumManager_<platform>.appinstaller`, `build/New-AppInstaller.ps1`).
  It points to itself on the latest release, so a copy installed from it
  checks for a newer version when it starts (at most once a day) and in the
  background, and offers it. The release notes are the version's
  `CHANGELOG.md` section.
- Development keeps running unpackaged (`dotnet run`); `-p:PackageMsix=true`
  switches the build to the package.

## Consequences

- Installing needs one administrator step (trusting `AlbumManager.cer`) and
  SmartScreen may still warn on the download. Acceptable for a small group of
  users, not for a public audience: that is when Trusted Signing comes in.
- Changing the certificate, or the Publisher, means users trust the new one;
  a Publisher change also makes Windows see a different app (uninstall the
  old one first; the project files are unaffected).
- Signatures are time stamped, so packages stay valid after the certificate
  expires; the certificate is valid for five years.
- The packages are large (about 110 MB) because they carry .NET, the Windows
  App SDK, Magick.NET and ONNX Runtime; in return there are no runtime
  prerequisites.
- Only copies installed from the `.appinstaller` file update themselves; a
  copy installed from the `.msix` keeps its version until the next manual
  install.
- Later: a WinGet manifest, and possibly the Store.
