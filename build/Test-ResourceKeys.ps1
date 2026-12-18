<#
.SYNOPSIS
    Checks that every locale has the same resource keys (ADR-0005).

.DESCRIPTION
    For every Strings folder under src/, compares the keys of each .resw file
    across the locale subfolders (en-US, hu-HU, ...). Missing or extra keys are
    reported and the script exits with 1. Empty values are reported too.

.EXAMPLE
    pwsh build/Test-ResourceKeys.ps1
#>
[CmdletBinding()]
param(
    [string] $Root = (Join-Path $PSScriptRoot '..' 'src')
)

$ErrorActionPreference = 'Stop'
$problems = [System.Collections.Generic.List[string]]::new()
$checked = 0

foreach ($strings in Get-ChildItem -LiteralPath $Root -Directory -Recurse -Filter 'Strings') {
    $locales = @(Get-ChildItem -LiteralPath $strings.FullName -Directory)
    if ($locales.Count -eq 0) { continue }

    $fileNames = $locales | ForEach-Object { Get-ChildItem -LiteralPath $_.FullName -Filter '*.resw' } |
        Select-Object -ExpandProperty Name -Unique

    foreach ($fileName in $fileNames) {
        $keys = @{}
        foreach ($locale in $locales) {
            $path = Join-Path $locale.FullName $fileName
            if (-not (Test-Path -LiteralPath $path)) {
                $problems.Add("$($locale.Name)/$fileName is missing in $($strings.FullName)")
                continue
            }
            [xml] $xml = Get-Content -LiteralPath $path -Raw -Encoding utf8
            $keys[$locale.Name] = @($xml.root.data | ForEach-Object { $_.name })
            foreach ($entry in $xml.root.data) {
                if ([string]::IsNullOrWhiteSpace($entry.value)) {
                    $problems.Add("$($locale.Name)/$fileName : '$($entry.name)' has an empty value")
                }
            }
            $checked++
        }

        $all = $keys.Values | ForEach-Object { $_ } | Sort-Object -Unique
        foreach ($locale in $keys.Keys) {
            foreach ($missing in $all | Where-Object { $_ -notin $keys[$locale] }) {
                $problems.Add("$locale/$fileName : missing key '$missing'")
            }
        }
    }
}

if ($problems.Count -gt 0) {
    $problems | ForEach-Object { Write-Host "::error::$_" }
    Write-Host "Resource check failed: $($problems.Count) problem(s)."
    exit 1
}
Write-Host "Resource check passed: $checked resource file(s), all locales have the same keys."
