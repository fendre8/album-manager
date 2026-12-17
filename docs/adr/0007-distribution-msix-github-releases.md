# ADR-0007: Distribution as signed MSIX via GitHub Releases

- Status: **Proposed** — signing method open
- Date: 2026-12-17

## Context

Others should be able to install the app without a developer setup. Options:
MSIX (clean install/uninstall, auto-update via App Installer, Store-ready),
unpackaged zip (no install, but no updates, and SmartScreen warnings), or the
Microsoft Store.

## Decision (proposed)

Build an MSIX per architecture (x64, Arm64) in a GitHub Actions release
workflow on version tags, and publish it on GitHub Releases. Later: a WinGet
manifest and possibly the Store.

Open: the signing certificate. Options are Azure Trusted Signing (paid,
trusted by SmartScreen), a self-signed certificate (users must trust it
manually — only for testing), or the Store (Microsoft signs).

## Consequences

To be filled in when accepted.
