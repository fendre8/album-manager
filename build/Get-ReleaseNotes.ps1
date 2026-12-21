<#
.SYNOPSIS
    Prints one version's section of CHANGELOG.md, for the release notes (#25).

.DESCRIPTION
    Finds the heading "## [x.y.z]" (optionally followed by " - YYYY-MM-DD") or
    "## [Unreleased]" and returns the text up to the next "## " heading, without the heading
    itself and without the link references at the end of the file. Fails when the section is
    missing or empty, so a release cannot go out with a forgotten changelog.

.PARAMETER Version
    The release version: 1.2.3 or v1.2.3 (a release tag), or Unreleased.

.PARAMETER Path
    The changelog; defaults to CHANGELOG.md in the repository root.

.EXAMPLE
    pwsh build/Get-ReleaseNotes.ps1 -Version v0.1.0

.EXAMPLE
    pwsh build/Get-ReleaseNotes.ps1 -Version Unreleased
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Version,
    [string] $Path = (Join-Path $PSScriptRoot '..' 'CHANGELOG.md')
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if ($Version -match '^v?(\d+\.\d+\.\d+)$') { $name = $Matches[1] }
elseif ($Version -eq 'Unreleased') { $name = 'Unreleased' }
else { throw "Version '$Version' is not MAJOR.MINOR.PATCH (optionally with a leading v) or Unreleased." }

$lines = [System.IO.File]::ReadAllLines((Resolve-Path -LiteralPath $Path).Path)
$heading = '^##\s+\[' + [regex]::Escape($name) + '\](\s+-\s+\d{4}-\d{2}-\d{2})?\s*$'

$start = -1
for ($i = 0; $i -lt $lines.Length; $i++) {
    if ($lines[$i] -match $heading) { $start = $i + 1; break }
}
if ($start -lt 0) {
    throw "CHANGELOG has no '## [$name]' section. Move the Unreleased entries under '## [$name] - YYYY-MM-DD' first (docs/RELEASING.md)."
}

$end = $lines.Length
for ($i = $start; $i -lt $lines.Length; $i++) {
    # The next version, or the link references ("[1.2.3]: https://...") at the end of the file.
    if ($lines[$i] -match '^##\s' -or $lines[$i] -match '^\[[^\]]+\]:\s') { $end = $i; break }
}

$section = if ($end -gt $start) { ($lines[$start..($end - 1)] -join "`n").Trim() } else { '' }
if (-not $section) { throw "The '## [$name]' section of the CHANGELOG is empty." }
$section
