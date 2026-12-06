<#
.SYNOPSIS
  Mirror the mod into the local Space Engineers Mods folder for testing.

.DESCRIPTION
  Copies Data\, Models\, Textures\, metadata.mod and thumb.png or thumb.jpg into
  %APPDATA%\SpaceEngineers\Mods\<ModName>\ , deleting files there that no longer
  exist in the repo. Repo-only files (.git, README, tools, plan, etc.) are never
  copied.

  Run with either PowerShell; nothing here needs .NET Framework.

      pwsh -File tools\deploy\Deploy.ps1
#>
[CmdletBinding()]
param(
    [string] $ModName = 'Hired Hands',
    [string] $RepoRoot,
    [string] $ModsRoot = (Join-Path $env:APPDATA 'SpaceEngineers\Mods'),
    [switch] $WhatIfOnly
)

$ErrorActionPreference = 'Stop'

$here = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
if (-not $RepoRoot) { $RepoRoot = (Resolve-Path (Join-Path $here '..\..')).Path }

$include = @('Data', 'Models', 'Textures', 'metadata.mod', 'thumb.png', 'thumb.jpg')
$dest = Join-Path $ModsRoot $ModName

Write-Host "Repo : $RepoRoot"
Write-Host "Dest : $dest"
Write-Host ''

foreach ($item in $include) {
    $src = Join-Path $RepoRoot $item
    if (-not (Test-Path -LiteralPath $src)) {
        Write-Host "  skip (missing): $item" -ForegroundColor DarkYellow
        continue
    }
    $target = Join-Path $dest $item
    if (Test-Path -LiteralPath $src -PathType Container) {
        $null = New-Item -ItemType Directory -Force -Path $target
        $rc = @('robocopy', "`"$src`"", "`"$target`"", '/MIR', '/NJH', '/NJS', '/NDL', '/NP')
        if ($WhatIfOnly) { $rc += '/L' }
        Write-Host "  mirror: $item\"
        & robocopy $src $target /MIR /NJH /NJS /NDL /NP $(if ($WhatIfOnly) {'/L'}) | Out-Host
        if ($LASTEXITCODE -ge 8) { throw "robocopy failed ($LASTEXITCODE) for $item" }
    }
    else {
        $null = New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target)
        if ($WhatIfOnly) { Write-Host "  would copy: $item" }
        else { Copy-Item -LiteralPath $src -Destination $target -Force; Write-Host "  copy: $item" }
    }
}

Write-Host ''
Write-Host "Done. Enable '$ModName' in a local world to test." -ForegroundColor Green
# robocopy uses exit codes 0-7 for success; normalise so callers see 0.
if ($LASTEXITCODE -lt 8) { $global:LASTEXITCODE = 0 }
exit 0
