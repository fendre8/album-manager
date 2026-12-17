# ADR-0005: Localization from day one

- Status: Accepted
- Date: 2026-12-17

## Context

The first user is Hungarian; later users may not be. Retro-fitting
localization means hunting literal strings across every view.

## Decision

Every user-visible string lives in `.resw` resources under
`AlbumManager.App/Strings/<locale>/` from the first UI commit. Hungarian
(`hu-HU`) and English (`en-US`) ship together; the language follows Windows
and can be overridden in settings. View models get strings through a
localization service, never as literals. Dates, numbers and sizes are
formatted with the current culture; file names (`YYYYMMdd_HHmmss`) are
culture-invariant.

## Consequences

- Every UI pull request adds both languages; CI can check that the resource
  files have the same keys.
- Reports (CSV) use invariant column names so they are stable across
  languages.
