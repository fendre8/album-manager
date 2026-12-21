<#
.SYNOPSIS
    Writes the App Installer file for one architecture, so installed copies update themselves (#25).

.DESCRIPTION
    Writes AlbumManager_<platform>.appinstaller next to the packages. It points to:

    - itself on the latest GitHub release
      (https://github.com/<repo>/releases/latest/download/AlbumManager_<platform>.appinstaller),
      which is where Windows looks for a newer version;
    - the MSIX of this release (https://github.com/<repo>/releases/download/v<version>/...).

    The package name and publisher are read from Package.appxmanifest, so they always match
    the package. Windows checks for an update when the app starts (at most once a day) and in
    the background, and offers it; only copies installed from the .appinstaller file update.

.PARAMETER Platform
    x64 or arm64.

.PARAMETER Version
    The release version: 1.2.3 or v1.2.3 (a release tag).

.PARAMETER Repository
    The GitHub repository as owner/name; in the workflow, github.repository.

.PARAMETER OutputDir
    Where to write the file; defaults to artifacts/release.

.EXAMPLE
    pwsh build/New-AppInstaller.ps1 -Platform x64 -Version v0.1.0 -Repository fendre8/album-manager
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [ValidateSet('x64', 'arm64')] [string] $Platform,
    [Parameter(Mandatory)] [string] $Version,
    [Parameter(Mandatory)] [ValidatePattern('^[\w.-]+/[\w.-]+$')] [string] $Repository,
    [string] $OutputDir = (Join-Path $PSScriptRoot '..' 'artifacts' 'release')
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if ($Version -notmatch '^v?(\d+)\.(\d+)\.(\d+)$') {
    throw "Version '$Version' is not MAJOR.MINOR.PATCH (optionally with a leading v)."
}
$semver = $Matches[1..3] -join '.'
$packageVersion = "$semver.0"

$manifestPath = Join-Path $PSScriptRoot '..' 'src' 'AlbumManager.App' 'Package.appxmanifest'
[xml] $manifest = Get-Content -LiteralPath $manifestPath -Raw
$identity = $manifest.Package.Identity

$base = "https://github.com/$Repository/releases"
$fileName = "AlbumManager_$Platform.appinstaller"
$selfUri = "$base/latest/download/$fileName"
$packageUri = "$base/download/v$semver/AlbumManager_${semver}_$Platform.msix"

$ns = 'http://schemas.microsoft.com/appx/appinstaller/2018'
$settings = [System.Xml.XmlWriterSettings]@{ Indent = $true; Encoding = [System.Text.UTF8Encoding]::new($false) }

New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
$target = Join-Path (Resolve-Path -LiteralPath $OutputDir).Path $fileName
$writer = [System.Xml.XmlWriter]::Create($target, $settings)
try {
    $writer.WriteStartDocument()
    $writer.WriteStartElement('AppInstaller', $ns)
    $writer.WriteAttributeString('Uri', $selfUri)
    $writer.WriteAttributeString('Version', $packageVersion)

    $writer.WriteStartElement('MainPackage', $ns)
    $writer.WriteAttributeString('Name', $identity.Name)
    $writer.WriteAttributeString('Publisher', $identity.Publisher)
    $writer.WriteAttributeString('Version', $packageVersion)
    $writer.WriteAttributeString('ProcessorArchitecture', $Platform)
    $writer.WriteAttributeString('Uri', $packageUri)
    $writer.WriteEndElement()

    $writer.WriteStartElement('UpdateSettings', $ns)
    # Checked when the app starts, at most once a day; the update is offered, never forced,
    # and does not hold up the start.
    $writer.WriteStartElement('OnLaunch', $ns)
    $writer.WriteAttributeString('HoursBetweenUpdateChecks', '24')
    $writer.WriteAttributeString('ShowPrompt', 'true')
    $writer.WriteAttributeString('UpdateBlocksActivation', 'false')
    $writer.WriteEndElement()
    # Also checked every eight hours in the background, so an unused app is up to date too.
    $writer.WriteElementString('AutomaticBackgroundTask', $ns, '')
    $writer.WriteEndElement()

    $writer.WriteEndElement()
    $writer.WriteEndDocument()
}
finally {
    $writer.Dispose()
}

Write-Host "App Installer: $target"
$target
