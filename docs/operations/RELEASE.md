# Install the Windows preview

[Icon Replacer v1.0.0-rc.2](https://github.com/gvastethecreator/icon-replacer/releases/tag/v1.0.0-rc.2) is a Windows x64 preview (MSIX 1.0.0.7) with .NET 11 included. Installation, upgrades and the menu in an installed File Explorer have not been tested for this package.

The preview uses a new self-signed development certificate. Even if you trusted an earlier build, verify the new certificate. Trusting it lets Windows accept other software signed with the same key on this computer. Only proceed if you trust this publisher.

The MSIX requires the x64 Windows App Runtime 2 framework (minimum 2.7.2.0). If it is missing, get the matching runtime from [Microsoft](https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/downloads) before installing.

## 1. Verify the files

Download these three files from the [GitHub prerelease](https://github.com/gvastethecreator/icon-replacer/releases/tag/v1.0.0-rc.2) into the same folder.

- [IconReplacer_1.0.0.7_x64.msix](https://github.com/gvastethecreator/icon-replacer/releases/download/v1.0.0-rc.2/IconReplacer_1.0.0.7_x64.msix)
- [IconReplacer.Dev.cer](https://github.com/gvastethecreator/icon-replacer/releases/download/v1.0.0-rc.2/IconReplacer.Dev.cer)
- [SHA256SUMS.txt](https://github.com/gvastethecreator/icon-replacer/releases/download/v1.0.0-rc.2/SHA256SUMS.txt)

Open PowerShell in that folder. Stop if any check fails. Before trust is granted, Windows may report an untrusted signature.

```powershell
$thumbprint = '3E2CB125C24FBE744A23C486AA010B9EA147213B'
$package = '.\IconReplacer_1.0.0.7_x64.msix'
$sums = Get-Content .\SHA256SUMS.txt
if ((Get-FileHash .\SHA256SUMS.txt -Algorithm SHA256).Hash -ne '4B143BC5C015D46CEE4AA6FAEC896E9064E344828537E9F91C936ADD42C8C24E') {
    throw 'Unexpected checksum file'
}
foreach ($name in 'IconReplacer_1.0.0.7_x64.msix', 'IconReplacer.Dev.cer') {
    $hash = (Get-FileHash -LiteralPath $name -Algorithm SHA256).Hash
    if ($sums -notcontains "$hash  $name") { throw "Wrong SHA-256 for $name" }
}
$cert = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new(
    (Resolve-Path .\IconReplacer.Dev.cer).Path
)
$signer = (Get-AuthenticodeSignature -LiteralPath $package).SignerCertificate
if ($cert.Subject -ne 'CN=IconReplacerDev' -or $cert.Thumbprint -ne $thumbprint -or
    $signer.Thumbprint -ne $thumbprint) { throw 'Unexpected certificate or signer' }
'Hashes, publisher and thumbprints match.'
```

## 2. Trust the verified certificate

In an administrator PowerShell window in the same folder, check the thumbprint again and import only this certificate into **Local Computer → Trusted People**.

```powershell
$path = (Resolve-Path .\IconReplacer.Dev.cer).Path
$cert = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($path)
if ($cert.Thumbprint -ne '3E2CB125C24FBE744A23C486AA010B9EA147213B') { throw 'Unexpected certificate' }
Import-Certificate -FilePath $path -CertStoreLocation Cert:\LocalMachine\TrustedPeople
```

## 3. Check trust and install

Return to the original PowerShell window. Close any running copy of Icon Replacer. Install for your account only after Windows reports a valid signature from the expected signer.

```powershell
$signature = Get-AuthenticodeSignature -LiteralPath $package
if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Thumbprint -ne $thumbprint) {
    throw 'Stop and check certificate trust and the package signature.'
}
Add-AppxPackage -Path $package
```

From Start, open Icon Replacer. In Explorer, right-click a test folder, choose **Change icon**, enlarge and shrink the panel, move two icons to another collection and undo.

## Uninstall

Remove Icon Replacer from **Settings → Apps → Installed apps**. To remove trust for this preview, first check that no other installed build uses its certificate. Then run the following in administrator PowerShell.

```powershell
Remove-Item -LiteralPath Cert:\LocalMachine\TrustedPeople\3E2CB125C24FBE744A23C486AA010B9EA147213B
```

## Maintainer build

Use the Windows SDK signing tools and the existing signing pair in the ignored `artifacts\package` directory. The build reads `ICON_REPLACER_CERT_PASSWORD` or, if empty, the current Windows user's DPAPI-protected `%LOCALAPPDATA%\IconReplacer-signing\password.dpapi`. It signs from the personal store, removes the temporary key and verifies package integrity separately from trust.

```powershell
.\scripts\New-ReleaseBundle.ps1 -ReleaseTag v1.0.0-rc.2
```

Only the three files in `artifacts\release\v1.0.0-rc.2` are for publication. Keep build evidence and signing material private.
