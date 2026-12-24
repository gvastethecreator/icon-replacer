#Requires -Version 5.1

# Builds a development-identity x64 Release MSIX on a clean machine without Developer Mode.

[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$appProject = Join-Path $repoRoot 'src\IconReplacer.App\IconReplacer.App.csproj'

& msbuild $appProject /restore /p:Configuration=Release /p:Platform=x64 /p:RuntimeIdentifier=win-x64 /nologo /verbosity:minimal
if ($LASTEXITCODE -ne 0) {
    throw "MSBuild failed with exit code $LASTEXITCODE."
}

$winappRoot = Join-Path $env:USERPROFILE '.nuget\packages\microsoft.windows.sdk.buildtools.winapp'
$winapp = Get-ChildItem -LiteralPath $winappRoot -Recurse -File -Filter 'winapp.exe' |
    Where-Object { $_.FullName -like '*\tools\win-x64\winapp.exe' } |
    Sort-Object FullName -Descending |
    Select-Object -First 1
if (-not $winapp) {
    throw "winapp.exe was not restored under $winappRoot."
}
$env:PATH = "$($winapp.DirectoryName);$env:PATH"

$bytes = New-Object byte[] 32
$generator = [System.Security.Cryptography.RandomNumberGenerator]::Create()
try { $generator.GetBytes($bytes) } finally { $generator.Dispose() }

& (Join-Path $PSScriptRoot 'Build-MsixPackage.ps1') -Configuration Release -Platform x64 -CertificatePassword ([Convert]::ToBase64String($bytes)) -SkipBuild
exit 0
