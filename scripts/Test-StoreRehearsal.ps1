#Requires -Version 5.1

# Runs Set-StoreIdentity.ps1 and Build-StoreMsix.ps1 end to end in a throwaway worktree with an
# obviously synthetic identity. Nothing here is a Partner Center value and nothing is committed.

[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$rehearsalRoot = Join-Path ([System.IO.Path]::GetTempPath()) "IconReplacer.StoreRehearsal.$([Guid]::NewGuid().ToString('N'))"
$name = 'ContosoRehearsal.NotARealIdentity'

& git -C $repoRoot worktree add --detach $rehearsalRoot HEAD
if ($LASTEXITCODE -ne 0) { throw 'git worktree add failed.' }
try {
    & (Join-Path $rehearsalRoot 'scripts\Set-StoreIdentity.ps1') `
        -Name $name `
        -Publisher 'CN=00000000-0000-0000-0000-000000000000' `
        -PublisherDisplayName 'CI rehearsal, not a real publisher' `
        -PackageFamilyName "${name}_0000000000000" `
        -PackageSid 'S-1-15-2-0-0-0-0-0-0-0' `
        -StoreId '000000000000' `
        -Confirm:$false
    if ($LASTEXITCODE -ne 0) { throw 'Set-StoreIdentity.ps1 failed.' }

    & (Join-Path $rehearsalRoot 'scripts\Build-StoreMsix.ps1')
    if ($LASTEXITCODE -ne 0) { throw 'Build-StoreMsix.ps1 failed.' }

    $package = Get-ChildItem -LiteralPath (Join-Path $rehearsalRoot 'artifacts\store\x64') -Filter '*.msix' | Select-Object -First 1
    & (Join-Path $PSScriptRoot 'Test-MsixContents.ps1') -PackagePath $package.FullName -Channel store -ExpectedName $name
    if ($LASTEXITCODE -ne 0) { throw 'Store package inspection failed.' }
}
finally {
    & git -C $repoRoot worktree remove --force $rehearsalRoot
}
exit 0
