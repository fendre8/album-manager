# Contributing

Thanks for helping! The language of the repository is **English**
([ADR-0008](docs/adr/0008-english-repository.md)).

## Before you start

- Read [docs/VISION.md](docs/VISION.md) (what the app is and is not) and
  [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).
- Every change starts from an **issue**. Pick one from the
  [project board](https://github.com/users/fendre8/projects/2) or open one with
  the templates. Larger ideas: open a feature issue first and discuss.
- Significant design decisions get an ADR in `docs/adr/`.

## Building

Requirements (once the solution exists, milestone M0):

- Windows 11, Visual Studio 2026 (or later) with the *WinUI application
  development* workload, or the .NET 10 SDK + Windows App SDK;
- `dotnet build` and `dotnet test` from the repository root.

The reference scripts in `scripts/` need Python 3.12 — see
[scripts/README.md](scripts/README.md).

## Workflow

1. Branch from `main`:
   `feature/<issue>-short-name`, `fix/<issue>-short-name`, `docs/<short-name>`,
   `chore/<short-name>`.
2. Commit with [Conventional Commits](https://www.conventionalcommits.org/):
   `feat(crop): port the best-cover search`, `fix(naming): …`, `docs: …`,
   `test: …`, `ci: …`, `chore: …`. Scopes follow the `area:` labels.
3. Open a pull request into `main`, fill in the template, and link the issue
   (`Closes #12`).
4. CI must be green. `main` is protected: no direct pushes, no force pushes.
5. Pull requests are **squash-merged**; the PR title becomes the commit
   message, so make it a good Conventional Commit.

## Definition of done

- The issue's acceptance criteria are met.
- Tests added or updated; planner changes keep the golden tests green.
- User-visible strings are in both `hu-HU` and `en-US` resources
  ([ADR-0005](docs/adr/0005-localization-from-day-one.md)).
- Docs updated where behaviour changed (requirements, architecture, algorithm
  spec, `CHANGELOG.md` under *Unreleased*).

## Test images

Never commit personal photos. Test fixtures go in `tests/fixtures/`, must be
small, and must be self-made or clearly licensed for redistribution.
The root `.gitignore` ignores images everywhere else.

## Labels

| Label | Meaning |
|---|---|
| `bug`, `enhancement`, `documentation`, `question` | Type |
| `area:*` | Part of the app: `import`, `faces`, `crop`, `rename`, `export`, `project`, `ui`, `i18n`, `ci` |
| `spike` | Time-boxed investigation that ends in a decision (often an ADR) |
| `good first issue` | Small and well-described |
