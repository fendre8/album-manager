# ADR-0008: English in the repository, Hungarian and English in the app

- Status: Accepted
- Date: 2026-12-17

## Context

The repository is public and should be usable by contributors who do not
read Hungarian. The first users are Hungarian.

## Decision

Code, comments, commit messages, issues, pull requests and developer
documentation are in **English**. The app UI and the user guide are in
**Hungarian and English** (ADR-0005). Existing Hungarian material from the
script era (`scripts/WORKFLOW.md`, Hungarian CSV column names in the scripts)
stays as it is; it is reference material.

## Consequences

- New contributors can work from the documentation alone.
- Hungarian domain terms from the scripts (`allo` = portrait, `fekvo` =
  landscape, `kontaktlap` = contact sheet) are translated in the code.
