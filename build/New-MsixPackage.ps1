<#
.SYNOPSIS
    Builds the app's MSIX package for one architecture and optionally signs it (ADR-0007).

.DESCRIPTION
    Publishes src/AlbumManager.App with -p:PackageMsix=true (self-contained .NET and Windows
    App SDK), with the package and assembly version taken from -Version, and copies the result
    to -OutputDir as AlbumManager_<version>_<platform>.msix.

    With -CertificatePath the package is signed with signtool (SHA-256, RFC 3161 time stamp).
    The certificate's subject must match the manifest's Publisher (CN=Album Manager
    contributors); New-SigningCertificate.ps1 makes a matching self-signed one.

.PARAMETER Platform
    x64 or arm64.

.PARAMETER Version
    The release version: 1.2.3 or v1.2.3 (a release tag). It becomes package version 1.2.3.0.

.PARAMETER CertificatePath
    A .pfx file to sign with. Omit for an unsigned package (it cannot be installed as is).

.PARAMETER CertificatePassword
    The .pfx password. Defaults to the SIGNING_CERTIFICATE_PASSWORD environment variable, so
    it does not have to be on the command line.

.PARAMETER TimestampUrl
    The RFC 3161 time stamp server; an empty string signs without a time stamp (then the
    signature ends with the certificate).

.EXAMPLE
    pwsh build/New-MsixPackage.ps1 -Platform x64 -Version 0.1.0

.EXAMPLE
    pwsh build/New-MsixPackage.ps1 -Platform arm64 -Version v0.1.0 -CertificatePath $env:RUNNER_TEMP\signing.pfx
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [ValidateSet('x64', 'arm64')] [string] $Platform,
    [Parameter(Mandatory)] [string] $Version,
    [string] $OutputDir = (Join-Path $PSScriptRoot '..' 'artifacts' 'release'),
    [string] $CertificatePath,
    [string] $CertificatePassword = $env:SIGNING_CERTIFICATE_PASSWORD,
    [string] $TimestampUrl = 'http://timestamp.digicert.com'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if ($Version -notmatch '^v?(\d+)\.(\d+)\.(\d+)$') {
    throw "Version '$Version' is not MAJOR.MINOR.PATCH (optionally with a leading v)."
}
$parts = $Matches[1..3] | ForEach-Object { [int]$_ }
if ($parts | Where-Object { $_ -gt 65535 }) { throw "Version parts must be at most 65535." }
$semver = $parts -join '.'
$packageVersion = "$semver.0"

$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$project = Join-Path $repo 'src' 'AlbumManager.App'
$manifest = Join-Path $project 'Package.appxmanifest'
$buildDir = Join-Path $repo 'artifacts' 'msix'
$msbuildPlatform = @{ x64 = 'x64'; arm64 = 'ARM64' }[$Platform]

# The package version lives in the manifest; set it for this build only.
$original = [System.IO.File]::ReadAllText($manifest)
$versioned = [regex]::Replace($original, '(<Identity\b[^>]*\bVersion=")[^"]*(")', "`${1}$packageVersion`${2}", 'Singleline')
if ($versioned -eq $original -and $original -notmatch "Version=`"$([regex]::Escape($packageVersion))`"") {
    throw "Could not find the Identity Version in $manifest."
}

try {
    [System.IO.File]::WriteAllText($manifest, $versioned)
    Write-Host "Building MSIX $packageVersion for $Platform..."
    dotnet publish $project -c Release -r "win-$Platform" "-p:Platform=$msbuildPlatform" -p:PackageMsix=true `
        "-p:Version=$semver" "-p:FileVersion=$packageVersion" -nologo -v minimal
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE." }
}
finally {
    [System.IO.File]::WriteAllText($manifest, $original)
}

$built = Get-ChildItem -LiteralPath $buildDir -Recurse -Filter "*_${packageVersion}_$Platform.msix" | Select-Object -First 1
if (-not $built) { throw "No MSIX for $Platform $packageVersion under $buildDir." }

New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
$OutputDir = (Resolve-Path -LiteralPath $OutputDir).Path
$target = Join-Path $OutputDir "AlbumManager_${semver}_$Platform.msix"
Copy-Item -LiteralPath $built.FullName -Destination $target -Force

if ($CertificatePath) {
    if (-not $CertificatePassword) { throw 'A certificate was given without a password (-CertificatePassword or SIGNING_CERTIFICATE_PASSWORD).' }
    $kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits' '10' 'bin'
    $signtool = Get-ChildItem -LiteralPath $kits -Directory -Filter '10.*' |
        Sort-Object { [version]$_.Name } -Descending |
        ForEach-Object { Join-Path $_.FullName 'x64' 'signtool.exe' } |
        Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $signtool) { throw "signtool.exe not found under $kits (install the Windows SDK)." }

    $arguments = @('sign', '/fd', 'SHA256', '/f', $CertificatePath, '/p', $CertificatePassword)
    if ($TimestampUrl) { $arguments += @('/tr', $TimestampUrl, '/td', 'SHA256') }
    Write-Host "Signing $target..."
    & $signtool @arguments $target | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "signtool failed with exit code $LASTEXITCODE." }
}
else {
    Write-Warning 'No certificate: the package is unsigned and cannot be installed until it is signed.'
}

Write-Host "Package: $target"
$target
