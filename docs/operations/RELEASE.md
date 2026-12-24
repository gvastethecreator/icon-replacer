# Local package installation

No GitHub release or Microsoft Store listing has been published. This page covers building and installing a development-signed package on your own machine.

MSIX package version: `1.0.0.0`
Architecture: Windows x64

## Build

```powershell
$env:ICON_REPLACER_CERT_PASSWORD = '<local-secret>'
.\scripts\Build-MsixPackage.ps1
```

This needs Developer Mode and `winapp` on PATH. Output is written to `artifacts\package`:

- `IconReplacer_1.0.0.0_x64.msix`
- `IconReplacer.Dev.cer`
- `build-evidence.json`

## Trust and install

The package is signed with `CN=IconReplacerDev`, not a production-trusted publisher. Importing a certificate into `TrustedPeople` is a security-sensitive action; only trust a certificate you generated yourself. In an elevated PowerShell session:

```powershell
Import-Certificate `
    -FilePath .\artifacts\package\IconReplacer.Dev.cer `
    -CertStoreLocation Cert:\LocalMachine\TrustedPeople

Add-AppxPackage .\artifacts\package\IconReplacer_1.0.0.0_x64.msix
```

Explorer may need to be restarted before the commands appear. If a development package with a higher version (such as `1.0.0.6`) is installed, uninstall it first.

## Uninstall

Restore any icons you want to revert first. Windows removes the packaged app's data on uninstall, including restore history. `%USERPROFILE%\.icons` and icons already applied to folders and shortcuts stay.

Remove Icon Replacer from **Settings > Apps > Installed apps**, or run:

```powershell
Get-AppxPackage -Name IconReplacer | Remove-AppxPackage
```

Then remove the development certificate:

```powershell
Get-ChildItem Cert:\LocalMachine\TrustedPeople |
    Where-Object Subject -eq 'CN=IconReplacerDev' |
    Remove-Item
```

## Maintainer release bundle

For a future GitHub release, add notes under `.github\release-notes\` and run:

```powershell
.\scripts\New-ReleaseBundle.ps1 -ReleaseTag v1.0.0
```

The bundle is written below `artifacts\release\v1.0.0` and excludes the PFX/private key.
