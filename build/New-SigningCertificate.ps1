<#
.SYNOPSIS
    Makes the self-signed code-signing certificate for the MSIX packages (ADR-0007).

.DESCRIPTION
    Creates a SHA-256 code-signing certificate whose subject matches the package manifest's
    Publisher, exports it as a password-protected .pfx (private, for signing) and a .cer
    (public, attached to every release so users can trust it), and removes it from the
    certificate store again.

    Keep the .pfx and its password out of the repository (*.pfx is ignored). For the release
    workflow, store them as the repository secrets SIGNING_CERTIFICATE (the .pfx as Base64,
    which this script prints the command for) and SIGNING_CERTIFICATE_PASSWORD.

.PARAMETER OutputDir
    Where to write AlbumManager-signing.pfx and AlbumManager.cer.

.PARAMETER Years
    How long the certificate is valid. Signatures are time stamped, so packages signed before
    it expires stay valid; a new certificate means users trust the new .cer once.

.EXAMPLE
    pwsh build/New-SigningCertificate.ps1 -OutputDir $HOME\album-manager-signing
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $OutputDir,
    [ValidateRange(1, 10)] [int] $Years = 5,
    [string] $Subject = 'CN=Album Manager contributors'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$password = Read-Host -AsSecureString -Prompt 'Password for the .pfx'
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
$pfx = Join-Path $OutputDir 'AlbumManager-signing.pfx'
$cer = Join-Path $OutputDir 'AlbumManager.cer'

$cert = New-SelfSignedCertificate -Type Custom -Subject $Subject `
    -KeyUsage DigitalSignature -KeyAlgorithm RSA -KeyLength 3072 -HashAlgorithm SHA256 `
    -FriendlyName 'Album Manager package signing' `
    -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}') `
    -NotAfter (Get-Date).AddYears($Years) `
    -CertStoreLocation 'Cert:\CurrentUser\My'
try {
    Export-PfxCertificate -Cert $cert -FilePath $pfx -Password $password | Out-Null
    Export-Certificate -Cert $cert -FilePath $cer | Out-Null
}
finally {
    Remove-Item -LiteralPath "Cert:\CurrentUser\My\$($cert.Thumbprint)"
}

Write-Host "Private (keep secret): $pfx"
Write-Host "Public (attach to releases): $cer"
Write-Host "Thumbprint: $($cert.Thumbprint), valid until $($cert.NotAfter.ToString('yyyy-MM-dd'))"
Write-Host ''
Write-Host 'Repository secrets for the release workflow:'
Write-Host "  gh secret set SIGNING_CERTIFICATE --body ([Convert]::ToBase64String([IO.File]::ReadAllBytes('$pfx')))"
Write-Host '  gh secret set SIGNING_CERTIFICATE_PASSWORD   (paste the password when asked)'
