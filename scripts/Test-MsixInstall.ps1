#Requires -Version 5.1

# Installs the development MSIX on a disposable CI runner, activates the Explorer COM classes,
# applies an icon through the packaged command host, launches the app, and uninstalls.
# Run elevated in Windows PowerShell. Use Test-MsixLifecycle.ps1 on a personal machine.

[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $PackagePath,
    [Parameter(Mandatory)] [string] $CertificatePath
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if ($env:CI -ne 'true') {
    throw 'Test-MsixInstall.ps1 trusts a test certificate machine-wide and only runs on disposable CI runners.'
}
if (Get-AppxPackage -Name 'IconReplacer') {
    throw 'IconReplacer is already installed on this runner.'
}

function Wait-Until {
    param([scriptblock] $Condition, [int] $Seconds, [string] $Description)
    $deadline = [DateTime]::UtcNow.AddSeconds($Seconds)
    while (-not (& $Condition)) {
        if ([DateTime]::UtcNow -gt $deadline) { throw "Timed out waiting for $Description." }
        Start-Sleep -Milliseconds 500
    }
}

$certificate = Import-Certificate -FilePath $CertificatePath -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople'
$workRoot = Join-Path $env:RUNNER_TEMP 'IconReplacerInstallSmoke'
$libraryRoot = Join-Path $env:USERPROFILE '.icons\ci-smoke'
try {
    $runtimeRoot = Join-Path $env:USERPROFILE '.nuget\packages\microsoft.windowsappsdk.runtime'
    $runtimePackage = Get-ChildItem -LiteralPath $runtimeRoot -Recurse -File -Filter 'Microsoft.WindowsAppRuntime.*.msix' |
        Where-Object { $_.FullName -match '\\win10-x64\\' -and $_.Name -match '^Microsoft\.WindowsAppRuntime\.\d+(\.\d+)*(-[A-Za-z0-9]+)?\.msix$' } |
        Select-Object -First 1
    if (-not $runtimePackage) { throw "The Windows App Runtime framework package was not found under $runtimeRoot." }

    Write-Host "Installing $PackagePath with $($runtimePackage.Name)"
    Add-AppxPackage -Path $PackagePath -DependencyPath $runtimePackage.FullName
    $package = Get-AppxPackage -Name 'IconReplacer'
    if (-not $package -or $package.Status -ne 'Ok') { throw 'The package did not register.' }
    Write-Host "Registered $($package.PackageFullName)"

    foreach ($suffix in '7D', '7E', '7F') {
        $clsid = [Guid] "B8F1A86D-4C52-4C53-BF72-30B59F7F0F$suffix"
        $instance = [Activator]::CreateInstance([Type]::GetTypeFromCLSID($clsid, $true))
        if ($null -eq $instance) { throw "COM activation returned nothing for $clsid." }
        [void] [System.Runtime.InteropServices.Marshal]::FinalReleaseComObject($instance)
        Write-Host "Activated packaged COM class $clsid"
    }

    New-Item -ItemType Directory -Force -Path $libraryRoot | Out-Null
    $iconPath = Join-Path $libraryRoot 'Smoke & Test.ico'
    Copy-Item -LiteralPath (Join-Path $package.InstallLocation 'Assets\AppIcon.ico') -Destination $iconPath
    $targetFolder = Join-Path $workRoot 'Target folder'
    New-Item -ItemType Directory -Force -Path $targetFolder | Out-Null

    Invoke-CommandInDesktopPackage -PackageFamilyName $package.PackageFamilyName -AppId 'IconReplacer.App' `
        -Command (Join-Path $package.InstallLocation 'IconReplacer.CommandHost.exe') `
        -Args "menu-apply `"$targetFolder`" `"$iconPath`""
    $desktopIni = Join-Path $targetFolder 'desktop.ini'
    Wait-Until -Seconds 60 -Description 'the command host to write desktop.ini' -Condition {
        (Test-Path -LiteralPath $desktopIni) -and
        ((Get-Content -LiteralPath $desktopIni -Raw -Force) -match 'IconResource=')
    }
    Wait-Until -Seconds 30 -Description 'the command host to exit' -Condition {
        -not (Get-Process -Name 'IconReplacer.CommandHost' -ErrorAction SilentlyContinue)
    }
    Write-Host 'The packaged command host applied an icon.'

    Start-Process "shell:AppsFolder\$($package.PackageFamilyName)!IconReplacer.App"
    Wait-Until -Seconds 60 -Description 'the app process' -Condition {
        [bool] (Get-Process -Name 'IconReplacer.App' -ErrorAction SilentlyContinue)
    }
    Start-Sleep -Seconds 15
    if (-not (Get-Process -Name 'IconReplacer.App' -ErrorAction SilentlyContinue)) {
        Get-WinEvent -FilterHashtable @{ LogName = 'Application'; Level = 2 } -MaxEvents 10 |
            Format-List TimeCreated, ProviderName, Message | Out-Host
        throw 'The app exited within 15 seconds of launch.'
    }
    Write-Host 'The packaged app launched and stayed running.'

    Get-Process -Name 'IconReplacer.App' | Stop-Process -Force
    Remove-AppxPackage -Package $package.PackageFullName
    if (Get-AppxPackage -Name 'IconReplacer') { throw 'The package is still registered after uninstall.' }
    if (-not (Test-Path -LiteralPath $iconPath)) { throw 'Uninstall removed the user icon library.' }
    if (-not (Test-Path -LiteralPath $desktopIni)) { throw 'Uninstall removed the applied folder customization.' }
    Write-Host 'Uninstall left the icon library and applied icons in place.'
}
finally {
    Get-Process -Name 'IconReplacer.App', 'IconReplacer.CommandHost' -ErrorAction SilentlyContinue | Stop-Process -Force
    Get-AppxPackage -Name 'IconReplacer' | Remove-AppxPackage
    Remove-Item -LiteralPath "Cert:\LocalMachine\TrustedPeople\$($certificate.Thumbprint)" -Force
}
exit 0
