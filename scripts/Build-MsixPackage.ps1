[CmdletBinding()]
param(
    [ValidateSet("Release", "Debug")]
    [string]$Configuration = "Release",

    [ValidateSet("x64")]
    [string]$Platform = "x64",

    [string]$SigningDirectory,

    [switch]$StoreBuild,

    [switch]$SkipBuild,

    [switch]$Unsigned,

    [string]$PublishedDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Invoke-ExternalCommand {
    param(
        [Parameter(Mandatory)]
        [string]$FilePath,

        [Parameter(Mandatory)]
        [string[]]$Arguments
    )

    & $FilePath @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$FilePath failed with exit code $LASTEXITCODE."
    }
}

function Assert-PathInside {
    param(
        [Parameter(Mandatory)]
        [string]$Candidate,

        [Parameter(Mandatory)]
        [string]$Parent
    )

    $candidatePath = [System.IO.Path]::GetFullPath($Candidate)
    $parentPath = [System.IO.Path]::GetFullPath($Parent).TrimEnd('\') + '\'
    if (!$candidatePath.StartsWith($parentPath, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to modify a path outside $Parent`: $Candidate"
    }
}

$repoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot ".."))
$projectPath = Join-Path $repoRoot "src\IconReplacer.App\IconReplacer.App.csproj"
$sourceManifest = Join-Path $repoRoot "src\IconReplacer.App\Package.appxmanifest"
$sourceAssetsRoot = Join-Path $repoRoot "src\IconReplacer.App\Assets"
$packageRoot = Join-Path $repoRoot "artifacts\package"
if ($StoreBuild) {
    $packageRoot = Join-Path $repoRoot "artifacts\store-staging"
}
if (!$SigningDirectory) {
    $SigningDirectory = $packageRoot
}
if ($Unsigned) {
    $packageRoot = Join-Path $packageRoot "unsigned"
}
$stagingRoot = Join-Path $packageRoot "staging\$Platform"
$certificatePath = Join-Path $SigningDirectory "IconReplacer.Dev.pfx"
$certificatePublicPath = Join-Path $packageRoot "IconReplacer.Dev.cer"
$sourceManifestXml = [xml](Get-Content -LiteralPath $sourceManifest -Raw)
$sourceIdentity = $sourceManifestXml.Package.Identity
$packageName = [string]$sourceIdentity.Name
$packageVersion = [string]$sourceIdentity.Version
$parsedPackageVersion = $null
if ([string]::IsNullOrWhiteSpace($packageName) -or
    [string]::IsNullOrWhiteSpace($packageVersion) -or
    ![Version]::TryParse($packageVersion, [ref]$parsedPackageVersion)) {
    throw "Package.appxmanifest has an invalid identity name or version."
}
$packagePath = Join-Path $packageRoot "${packageName}_${packageVersion}_$Platform.msix"
$evidencePath = Join-Path $packageRoot "build-evidence.json"

if (!$Unsigned) {
    $sdk = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots').KitsRoot10
    $signTool = Get-ChildItem -Path "$sdk\bin\10.*\x64\signtool.exe" -File |
        Sort-Object { [version]$_.Directory.Parent.Name } -Descending | Select-Object -First 1
    if (!$signTool) { throw 'Install the Windows SDK signing tools.' }
    if (!$StoreBuild) {
        $password = $null
        $protectedFile = Join-Path $env:LOCALAPPDATA 'IconReplacer-signing\password.dpapi'
        if (![string]::IsNullOrWhiteSpace($env:ICON_REPLACER_CERT_PASSWORD)) {
            $password = ConvertTo-SecureString $env:ICON_REPLACER_CERT_PASSWORD -AsPlainText -Force
        } elseif (Test-Path -LiteralPath $protectedFile -PathType Leaf) {
            $password = Get-Content -Raw -LiteralPath $protectedFile | ConvertTo-SecureString
        }
        if (!$password -or !$password.Length) {
            throw "A non-empty certificate password is required. Set ICON_REPLACER_CERT_PASSWORD or configure DPAPI."
        }
        $publicPath = Join-Path $SigningDirectory "IconReplacer.Dev.cer"
        $public = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($publicPath)
        $data = Get-PfxData -FilePath $certificatePath -Password $password
        if ($data.EndEntityCertificates.Count -ne 1 -or $data.OtherCertificates -or
            $data.EndEntityCertificates[0].Thumbprint -ne $public.Thumbprint -or
            $public.Subject -cne $sourceIdentity.Publisher -or $public.NotAfter -le (Get-Date) -or
            $public.NotBefore -gt (Get-Date)) {
            throw 'Check the signing key, public certificate, validity dates and publisher.'
        }
    }
}

if (!(Get-Command winapp -ErrorAction SilentlyContinue)) {
    throw "winapp is required. Run winui-setup and retry."
}

New-Item -ItemType Directory -Path $packageRoot -Force | Out-Null

if (!$SkipBuild) {
    if ($PublishedDirectory) {
        throw "Use -PublishedDirectory only with -SkipBuild."
    }
    & (Join-Path $PSScriptRoot "Build-AppIconAssets.ps1") | Out-Host
    $PublishedDirectory = Join-Path $packageRoot "published\$Platform\$Configuration"
    Invoke-ExternalCommand -FilePath "dotnet" -Arguments @(
        "publish", $projectPath, "-c", $Configuration, "-p:Platform=$Platform",
        "-p:GenerateAppxPackageOnBuild=false", "-p:AppxPackageSigningEnabled=false",
        "-o", $PublishedDirectory
    )
}

$configurationRoot = Join-Path $repoRoot "src\IconReplacer.App\bin\$Platform\$Configuration"
$generatedManifest = Get-ChildItem -Path $configurationRoot -Filter "AppxManifest.xml" -File -Recurse |
    Where-Object { $_.DirectoryName -notmatch "\\AppX(?:\\|$)" } |
    Sort-Object LastWriteTimeUtc -Descending |
    Select-Object -First 1

if (!$generatedManifest) {
    throw "No generated AppxManifest.xml was found under $configurationRoot."
}

$layoutRoot = $generatedManifest.DirectoryName
$requiredLayoutFiles = @(
    "AppxManifest.xml",
    "App.xbf",
    "Views\IconPage.xbf",
    "resources.pri",
    "coreclr.dll",
    "hostfxr.dll",
    "hostpolicy.dll",
    "IconReplacer.App.dll",
    "IconReplacer.App.exe",
    "IconReplacer.ShellExtension.dll"
)
$requiredAssetFiles = @(
    "Assets\AppIcon.ico",
    "Assets\AppIcon.png",
    "Assets\Starter\Symbols\Star.ico",
    "Assets\LockScreenLogo.scale-200.png",
    "Assets\SplashScreen.scale-200.png",
    "Assets\Square150x150Logo.scale-200.png",
    "Assets\Square44x44Logo.scale-200.png",
    "Assets\Square44x44Logo.targetsize-24_altform-unplated.png",
    "Assets\Square44x44Logo.targetsize-24_altform-lightunplated.png",
    "Assets\Square44x44Logo.targetsize-48_altform-unplated.png",
    "Assets\Square44x44Logo.targetsize-48_altform-lightunplated.png",
    "Assets\StoreLogo.png",
    "Assets\Wide310x150Logo.scale-200.png"
)

$missingLayoutFiles = @($requiredLayoutFiles | Where-Object {
    !(Test-Path -LiteralPath (Join-Path $layoutRoot $_) -PathType Leaf)
})
if ($missingLayoutFiles.Count -gt 0) {
    throw "The Release package layout is incomplete: $($missingLayoutFiles -join ', ')"
}

Assert-PathInside -Candidate $stagingRoot -Parent $packageRoot
if (Test-Path -LiteralPath $stagingRoot) {
    Remove-Item -LiteralPath $stagingRoot -Recurse -Force
}
New-Item -ItemType Directory -Path $stagingRoot -Force | Out-Null

Get-ChildItem -LiteralPath $layoutRoot -Force | Copy-Item -Destination $stagingRoot -Recurse -Force
if ($PublishedDirectory) {
    # Publish produces ReadyToRun assemblies but omits the packaged XAML and manifest.
    # Keep the SDK layout and replace only the assemblies it includes.
    foreach ($file in Get-ChildItem -LiteralPath $stagingRoot -File -Filter "*.dll") {
        $published = Join-Path $PublishedDirectory $file.Name
        if (Test-Path -LiteralPath $published -PathType Leaf) {
            Copy-Item -LiteralPath $published -Destination $file.FullName -Force
        } elseif ($file.Name -like "IconReplacer.*" -and $file.Name -ne "IconReplacer.ShellExtension.dll") {
            throw "Missing published assembly: $published"
        }
    }
}
Copy-Item -LiteralPath $sourceAssetsRoot -Destination $stagingRoot -Recurse -Force
foreach ($notice in 'LICENSE', 'COPYRIGHT.md') {
    Copy-Item -LiteralPath (Join-Path $repoRoot $notice) -Destination $stagingRoot
}
Get-ChildItem -LiteralPath $stagingRoot -File -Recurse |
    Where-Object { $_.Extension -eq ".pdb" -or $_.Name -like "*.build.appxrecipe" } |
    Remove-Item -Force

Assert-PathInside -Candidate $packagePath -Parent $packageRoot
if (Test-Path -LiteralPath $packagePath) {
    Remove-Item -LiteralPath $packagePath -Force
}

$packageArguments = @(
    "package", $stagingRoot,
    "--manifest", (Join-Path $stagingRoot "AppxManifest.xml"),
    "--skip-pri", "--no-sign",
    "--output", $packagePath
)
Invoke-ExternalCommand -FilePath "winapp" -Arguments $packageArguments

if (!(Test-Path -LiteralPath $packagePath -PathType Leaf)) {
    throw "winapp completed without producing $packagePath."
}

if (!$Unsigned) {
    $store = 'Cert:\CurrentUser\My'
    $temporary = $null
    try {
        if ($StoreBuild) {
            $certificate = New-SelfSignedCertificate -Subject $sourceIdentity.Publisher -Type CodeSigningCert -CertStoreLocation $store -NotAfter (Get-Date).AddDays(1)
            $temporary = Join-Path $store $certificate.Thumbprint
        } else {
            $path = Join-Path $store $public.Thumbprint
            if (Test-Path -LiteralPath $path) {
                throw 'Signing certificate already in the personal store. Refusing to replace it.'
            }
            $temporary = $path
            $certificate = Import-PfxCertificate -FilePath $certificatePath -Password $password -CertStoreLocation $store
            if ($certificate.Thumbprint -ne $public.Thumbprint) { throw 'Unexpected signing certificate.' }
            if ($publicPath -ne $certificatePublicPath) {
                Copy-Item -LiteralPath $publicPath -Destination $certificatePublicPath
            }
        }
        Invoke-ExternalCommand -FilePath $signTool.FullName -Arguments @(
            'sign', '/fd', 'SHA256', '/s', 'My', '/sha1', $certificate.Thumbprint, $packagePath
        )
    } finally {
        if ($temporary -and (Test-Path -LiteralPath $temporary)) {
            Remove-Item -LiteralPath $temporary -DeleteKey -Force
        }
    }
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [System.IO.Compression.ZipFile]::OpenRead($packagePath)
try {
    $entryNames = @($archive.Entries | ForEach-Object { $_.FullName.Replace('/', '\') })
}
finally {
    $archive.Dispose()
}

$requiredPackageEntries = $requiredLayoutFiles + $requiredAssetFiles + @("LICENSE", "COPYRIGHT.md")
if (!$Unsigned) {
    $requiredPackageEntries += "AppxSignature.p7x"
}
$missingPackageEntries = @($requiredPackageEntries | Where-Object {
    $entryNames -notcontains $_
})
if ($missingPackageEntries.Count -gt 0) {
    throw "The MSIX is missing required entries: $($missingPackageEntries -join ', ')"
}

if ($Unsigned) {
    if ($entryNames -contains "AppxSignature.p7x") {
        throw "Expected an unsigned package."
    }
    Write-Host "Unsigned MSIX: $packagePath"
    return
}

$signature = Get-AuthenticodeSignature -LiteralPath $packagePath
if (!$signature.SignerCertificate -or $signature.SignerCertificate.Thumbprint -ne $certificate.Thumbprint -or
    $signature.Status -in 'HashMismatch', 'NotSigned') {
    throw "The generated MSIX signature does not match the signing certificate."
}

$manifestXml = [xml](Get-Content -LiteralPath $generatedManifest.FullName -Raw)
$identity = $manifestXml.Package.Identity
$evidence = [ordered]@{
    capturedAt = [DateTimeOffset]::UtcNow.ToString("O")
    configuration = $Configuration
    platform = $Platform
    packagePath = $packagePath
    packageLength = (Get-Item -LiteralPath $packagePath).Length
    packageSha256 = (Get-FileHash -LiteralPath $packagePath -Algorithm SHA256).Hash
    packageName = $identity.Name
    packageVersion = $identity.Version
    publisher = $identity.Publisher
    processorArchitecture = $identity.ProcessorArchitecture
    layoutRoot = $layoutRoot
    signerSubject = $signature.SignerCertificate.Subject
    signatureStatus = $signature.Status.ToString()
    requiredEntries = $requiredPackageEntries
}
$evidence | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $evidencePath -Encoding utf8

Write-Host "MSIX package built and signed."
Write-Host "Package: $packagePath"
Write-Host "Signer thumbprint: $($certificate.Thumbprint)"
Write-Host "Evidence: $evidencePath"
