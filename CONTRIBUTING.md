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

Requirements:

- Windows 11 (x64 or Arm64);
- the .NET 10 SDK (the version is pinned in `global.json`, later 10.0 feature
  bands are accepted);
- optional: Visual Studio 2026 with the *WinUI application development*
  workload, for the XAML designer and debugging.

From the repository root:

```powershell
dotnet build
dotnet test
dotnet run --project src/AlbumManager.App
```

Notes:

- Packages come only from nuget.org (`nuget.config`); versions are managed
  centrally in `Directory.Packages.props`.
- Tests use xUnit v3 on Microsoft.Testing.Platform (configured in `global.json`).
- The app runs **unpackaged** in development (the Windows App SDK is bundled
  with the build), so no package deployment is needed. Release packaging is
  MSIX ([ADR-0007](docs/adr/0007-distribution-msix-github-releases.md)):
  `pwsh build/New-MsixPackage.ps1 -Platform x64 -Version 0.1.0` builds one,
  and [docs/RELEASING.md](docs/RELEASING.md) describes signing and releases.
- Warnings are errors. Code style: `.editorconfig`.
- CI ([`.github/workflows/ci.yml`](.github/workflows/ci.yml)) runs the same
  build and tests in Release on every pull request, plus
  `pwsh build/Test-ResourceKeys.ps1`, which fails when a locale is missing a
  resource key. *Build and test* is a required check for merging into `main`.
  A second job, *Package (MSIX x64)*, builds an unsigned package so packaging
  problems show up before a release.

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

## Localization

Every user-visible string is a resource, in **both** `hu-HU` and `en-US`
(`src/AlbumManager.App/Strings/<locale>/Resources.resw`):

- In XAML, give the element an `x:Uid` and add `<Uid>.<Property>` keys, e.g.
  `SettingsTitle.Text`, `NavHome.Content`, and for attached properties
  `<Uid>.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name`.
- In code, inject `ILocalizer` and use plain keys (`Settings_LanguageSystem`);
  `Format` for placeholders (`{0}`), never string concatenation.
- File names, report column names and log messages are not localized.
- `pwsh build/Test-ResourceKeys.ps1` (also run by CI) checks that both files
  have the same keys and no empty values.
- To try the other language: Settings → Language, then restart.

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
