# ADR-0003: Non-destructive editing with a project file

- Status: Accepted
- Date: 2026-12-17

## Context

The scripts work folder to folder: copies into `allo/`, crops into
`Meretezett_2/`, renames in place with an undo log. Lessons from running them
(`scripts/WORKFLOW.md`): sources must never change, every step must be
reversible, the user deletes images on purpose, and re-runs must not
regenerate what the user removed.

## Decision

All user decisions are stored in one JSON project file; sources are read-only
and output files are produced only by an explicit **export**. The project
stores manual edits and an analysis cache; automatic results (planned crop,
name, flags) are recomputed, not stored. Format and fields: ARCHITECTURE.md.

## Consequences

- Undo/redo and "reset to automatic" are trivial; nothing on disk changes
  until export.
- Improvements to the automatic planners apply to existing projects.
- The project file has a schema version and needs migrations when it changes.
- In-place renaming (the scripts' `do_rename.py`) is replaced by naming on
  export; there is no undo log because nothing is renamed in place.
