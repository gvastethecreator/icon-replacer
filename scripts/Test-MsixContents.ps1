#Requires -Version 5.1

# Unpacks a built MSIX and checks what will actually ship.

[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $PackagePath,
    [Parameter(Mandatory)] [ValidateSet('direct', 'store')] [string] $Channel,
    [string] $ExpectedName = 'IconReplacer'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$failures = [System.Collections.Generic.List[string]]::new()
function Assert-Package {
    param([bool] $Condition, [string] $Message)
    if (-not $Condition) { $failures.Add($Message) }
}

$extractRoot = Join-Path ([System.IO.Path]::GetTempPath()) "IconReplacer.Msix.$([Guid]::NewGuid().ToString('N'))"
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::ExtractToDirectory((Resolve-Path -LiteralPath $PackagePath).Path, $extractRoot)
try {
    $manifestText = Get-Content -LiteralPath (Join-Path $extractRoot 'AppxManifest.xml') -Raw
    [xml] $manifest = $manifestText
    $identity = $manifest.Package.Identity

    Assert-Package ($identity.Name -ceq $ExpectedName) "Identity name is '$($identity.Name)', expected '$ExpectedName'."
    Assert-Package ($identity.Version -match '^[1-9]\d*\.\d+\.\d+\.0$') "Version '$($identity.Version)' is not a Store version."
    Assert-Package ($identity.ProcessorArchitecture -eq 'x64') 'Package is not x64.'
    Assert-Package ($manifestText -notmatch '\$target(nametoken|entrypoint)\$') 'Manifest still contains build tokens.'

    $families = @($manifest.SelectNodes('//*[local-name()="TargetDeviceFamily"]') | ForEach-Object { $_.Name })
    Assert-Package (($families -join ',') -ceq 'Windows.Desktop') "Target device families: $($families -join ',')."

    $capabilities = @($manifest.SelectNodes('/*[local-name()="Package"]/*[local-name()="Capabilities"]/*') | ForEach-Object { $_.Name })
    Assert-Package (($capabilities -join ',') -ceq 'runFullTrust') "Capabilities: $($capabilities -join ',')."

    $classes = @($manifest.SelectNodes('//*[local-name()="SurrogateServer"]/*[local-name()="Class"]'))
    Assert-Package ($classes.Count -eq 3) "Expected 3 COM classes, found $($classes.Count)."
    $modernVerbs = @($manifest.SelectNodes('//*[local-name()="FileExplorerContextMenus"]//*[local-name()="Verb"]'))
    Assert-Package ($modernVerbs.Count -eq 4) "Expected 4 modern verbs, found $($modernVerbs.Count)."
    $classicHandlers = @($manifest.SelectNodes('//*[local-name()="ExtensionHandler"]'))
    Assert-Package ($classicHandlers.Count -eq 2) "Expected 2 classic handlers, found $($classicHandlers.Count)."

    $required = @(
        'resources.pri',
        'LICENSE.txt',
        'IconReplacer.App.exe',
        'IconReplacer.CommandHost.exe',
        'IconReplacer.ShellExtension.dll',
        'hostfxr.dll',
        'hostpolicy.dll',
        'coreclr.dll',
        'Assets\AppIcon.ico',
        'Assets\StoreLogo.png',
        'Assets\Square44x44Logo.scale-200.png',
        'Assets\Square150x150Logo.scale-200.png',
        'Assets\Wide310x150Logo.scale-200.png',
        'Assets\SplashScreen.scale-200.png'
    )
    foreach ($size in 16, 24, 32, 48, 256) {
        foreach ($theme in 'unplated', 'lightunplated') {
            $required += "Assets\Square44x44Logo.targetsize-${size}_altform-$theme.png"
        }
    }
    foreach ($file in $required) {
        Assert-Package (Test-Path -LiteralPath (Join-Path $extractRoot $file) -PathType Leaf) "Missing $file."
    }

    $leftovers = @(Get-ChildItem -LiteralPath $extractRoot -Recurse -File | Where-Object {
        $_.Extension -in '.pdb', '.pfx', '.cer', '.key', '.appxmanifest', '.appxrecipe' -or $_.Name -like 'LockScreenLogo*'
    })
    Assert-Package ($leftovers.Count -eq 0) "Leftover files: $(($leftovers | ForEach-Object Name) -join ', ')."

    # Both executables share one folder, so every file either of them declares must be present.
    foreach ($name in 'IconReplacer.App', 'IconReplacer.CommandHost') {
        $runtimeConfig = Get-Content -LiteralPath (Join-Path $extractRoot "$name.runtimeconfig.json") -Raw
        Assert-Package ($runtimeConfig -match '"includedFrameworks"') "$name expects a machine-wide .NET runtime."

        $deps = Get-Content -LiteralPath (Join-Path $extractRoot "$name.deps.json") -Raw | ConvertFrom-Json
        $target = $deps.targets.PSObject.Properties[$deps.runtimeTarget.name].Value
        foreach ($library in $target.PSObject.Properties) {
            foreach ($group in 'runtime', 'native') {
                $assets = $library.Value.PSObject.Properties[$group]
                if (-not $assets) { continue }
                foreach ($asset in $assets.Value.PSObject.Properties.Name) {
                    $leaf = Split-Path -Leaf $asset
                    Assert-Package (Test-Path -LiteralPath (Join-Path $extractRoot $leaf) -PathType Leaf) "$name needs missing file $leaf."
                }
            }
        }
    }

    $nativeVersion = [System.Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $extractRoot 'IconReplacer.ShellExtension.dll')).FileVersion
    Assert-Package ($nativeVersion -eq $identity.Version) "Native DLL version '$nativeVersion' differs from package '$($identity.Version)'."

    $makepri = Get-ChildItem -LiteralPath (Join-Path $env:USERPROFILE '.nuget\packages\microsoft.windows.sdk.buildtools') -Recurse -File -Filter 'makepri.exe' |
        Where-Object { $_.Directory.Name -eq 'x64' } |
        Select-Object -First 1
    if (-not $makepri) { throw 'makepri.exe was not found in the restored build tools.' }
    $priDump = "$extractRoot.pri.xml"
    & $makepri.FullName dump /if (Join-Path $extractRoot 'resources.pri') /of $priDump /o | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "makepri dump failed with exit code $LASTEXITCODE." }
    $priText = Get-Content -LiteralPath $priDump -Raw
    Remove-Item -LiteralPath $priDump -Force
    foreach ($size in 16, 24, 32, 48, 256) {
        Assert-Package ($priText -match "targetsize-${size}_altform-unplated") "resources.pri does not index the $size px unplated icon."
    }

    # .NET string literals are UTF-16, so an ASCII-only scan would always pass.
    $latin1 = [System.Text.Encoding]::GetEncoding(28591)
    $ownBinaries = @(Get-ChildItem -LiteralPath $extractRoot -File -Filter 'IconReplacer.*' |
        Where-Object { $_.Extension -in '.dll', '.exe' })
    foreach ($marker in 'api.github.com', 'icon-replacer/releases') {
        $encodings = @($latin1.GetString([System.Text.Encoding]::UTF8.GetBytes($marker)),
            $latin1.GetString([System.Text.Encoding]::Unicode.GetBytes($marker)))
        $hits = @($ownBinaries | Where-Object {
            $content = $latin1.GetString([System.IO.File]::ReadAllBytes($_.FullName))
            $content.Contains($encodings[0]) -or $content.Contains($encodings[1])
        })
        if ($Channel -eq 'store') {
            Assert-Package ($hits.Count -eq 0) "Store binaries contain '$marker': $(($hits | ForEach-Object Name) -join ', ')."
        }
        else {
            # Positive control: proves the Store scan can find the updater when it is there.
            Assert-Package ($hits.Count -gt 0) "Direct binaries should contain '$marker'; the scan is not detecting it."
        }
        Write-Host "[$Channel] '$marker' found in: $(if ($hits) { ($hits | ForEach-Object Name) -join ', ' } else { 'none' })"
    }
}
finally {
    Remove-Item -LiteralPath $extractRoot -Recurse -Force
}

if ($failures.Count -gt 0) {
    $failures | ForEach-Object { Write-Host "FAIL: $_" -ForegroundColor Red }
    exit 1
}
Write-Host "MSIX contents verified ($Channel): $PackagePath" -ForegroundColor Green
exit 0
