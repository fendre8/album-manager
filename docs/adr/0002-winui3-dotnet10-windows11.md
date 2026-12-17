# ADR-0002: WinUI 3 on .NET 10, Windows 11 only

- Status: Accepted
- Date: 2026-12-17

## Context

The app is Windows-only by nature: it uses the Windows face detector and WIC
codecs, and its users are Windows users. Options for the UI: WinUI 3
(Windows App SDK), WPF, a cross-platform framework (Avalonia, MAUI) or web
tech (Electron, WebView2).

## Decision

- UI: **WinUI 3** (Windows App SDK, stable channel), MVVM with
  CommunityToolkit.Mvvm.
- Runtime: **.NET 10** (LTS).
- Target: **Windows 11**, x64 and Arm64.

## Consequences

- Modern Fluent UI, native controls, MSIX packaging and WinRT APIs (face
  detection, imaging) without interop layers.
- No macOS/Linux — accepted as a non-goal (VISION.md).
- WinUI 3 has fewer third-party controls than WPF; the review grid and crop
  editor are custom-built anyway.
- The Windows-specific code is kept out of `AlbumManager.Core`, so the logic
  stays portable and testable.
