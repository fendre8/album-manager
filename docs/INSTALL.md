# Installing Album Manager

Album Manager is distributed as an MSIX package on
[GitHub Releases](https://github.com/fendre8/album-manager/releases).
It needs Windows 11 (build 22000 or later).

## 1. Download

From the latest release, download:

- `AlbumManager_<version>_x64.msix` for most PCs (Intel or AMD), or
  `AlbumManager_<version>_arm64.msix` for Arm PCs (e.g. Snapdragon);
- `AlbumManager.cer`, the project's public signing certificate.

Not sure which PC you have? *Settings → System → About → System type*.

## 2. Trust the certificate (once)

The packages are signed with the project's own certificate
([ADR-0007](adr/0007-distribution-msix-github-releases.md)), which Windows does
not know yet. Trust it once per PC; this needs an administrator.

Either in Explorer:

1. Double-click `AlbumManager.cer` → **Install Certificate…**
2. Choose **Local Machine** → Next (confirm the administrator prompt).
3. **Place all certificates in the following store** → **Browse…** →
   **Trusted People** → OK → Next → Finish.

Or in PowerShell started as administrator, in the download folder:

```powershell
Import-Certificate -FilePath .\AlbumManager.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople
```

Check that the certificate's subject is `CN=Album Manager contributors` before
trusting it, and only use the `.cer` from the project's release page.

## 3. Install

Double-click the `.msix` file and choose **Install**. Album Manager then is in
the Start menu. Or in PowerShell:

```powershell
Add-AppxPackage -Path .\AlbumManager_<version>_x64.msix
```

A newer version installs the same way, over the old one; projects and
settings are kept.

## Uninstall

*Settings → Apps → Installed apps → Album Manager → Uninstall*. This removes
the app; your photos, project files (`_album-manager` folders) and exports are
never touched.

To remove the certificate too: `certlm.msc` → *Trusted People* →
*Certificates* → *Album Manager contributors* → Delete.

## Troubleshooting

- **"The publisher certificate could not be verified"** or error 0x800B0109:
  the certificate is not trusted yet, or it went into *Current User* or the
  wrong store. Repeat step 2 with *Local Machine* and *Trusted People*.
- **"This app package is not supported for installation"**: the package is for
  the other architecture (x64 vs Arm64).
- SmartScreen may warn about the download, because the certificate is not
  from a public authority.
