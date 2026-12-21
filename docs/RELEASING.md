# Releasing

How a version gets from `main` to an installable package on GitHub Releases
([ADR-0007](adr/0007-distribution-msix-github-releases.md)).

## One-time setup: the signing certificate

1. On a trusted machine, make the certificate (it asks for a password):

   ```powershell
   pwsh build/New-SigningCertificate.ps1 -OutputDir $HOME\album-manager-signing
   ```

   This writes `AlbumManager-signing.pfx` (private) and `AlbumManager.cer`
   (public). Keep the `.pfx` and the password in a password manager; never
   commit them (`*.pfx` is ignored).

2. Store them as repository secrets (the script prints these commands):

   ```powershell
   gh secret set SIGNING_CERTIFICATE --body ([Convert]::ToBase64String([IO.File]::ReadAllBytes("$HOME\album-manager-signing\AlbumManager-signing.pfx")))
   ```

   ```powershell
   gh secret set SIGNING_CERTIFICATE_PASSWORD
   ```

3. Optionally check it with a manual run of the **Release** workflow
   (*Actions → Release → Run workflow*): it builds signed packages as
   workflow artifacts without making a release.

The certificate is valid for five years. A new one means every user trusts the
new `.cer` once ([INSTALL.md](INSTALL.md)).

## Cutting a release

1. Make sure `main` is green and `CHANGELOG.md` is up to date: move the
   *Unreleased* entries under a new `## [x.y.z] - YYYY-MM-DD` heading.
2. Tag the commit and push the tag:

   ```powershell
   git tag -a v0.1.0 -m "Album Manager 0.1.0"
   ```

   ```powershell
   git push origin v0.1.0
   ```

3. The **Release** workflow runs the tests, builds and signs the x64 and
   Arm64 packages, and creates the GitHub release with both packages,
   `AlbumManager.cer`, the install note and the generated change list. Edit
   the release notes on GitHub if needed.

A tag must be `vMAJOR.MINOR.PATCH` (numbers only, each at most 65535): it
becomes package version `MAJOR.MINOR.PATCH.0`, and a newer version must have a
higher number to install over an older one. Without the signing secrets a tag
build fails rather than publishing unsigned packages.

## Building a package locally

```powershell
pwsh build/New-MsixPackage.ps1 -Platform x64 -Version 0.1.0
```

The package lands in `artifacts/release/`. It is unsigned unless
`-CertificatePath` (and the password in `SIGNING_CERTIFICATE_PASSWORD`) is
given, and an unsigned package cannot be installed.
