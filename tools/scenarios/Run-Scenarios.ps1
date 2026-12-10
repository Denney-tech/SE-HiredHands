<#
.SYNOPSIS
  Runs the Hired Hands scenarios inside the real dedicated server (SE Offline-Server, Magnetar), with this mod and
  the net48 server plugin loaded. Exit code: 0 all passed, 1..99 failed scenarios, 100 a run itself failed.
  Scenarios that need other Workshop mods run afterwards in passes of their own (mod compatibility).
.EXAMPLE
  pwsh -File tools\scenarios\Run-Scenarios.ps1
  pwsh -File tools\scenarios\Run-Scenarios.ps1 -Only PluginHandshake -Keep
#>
param(
    [string[]] $Only = @(),
    [switch] $Keep,
    [int] $Timeout = 1800
)
$ErrorActionPreference = 'Stop'
$repo = Resolve-Path "$PSScriptRoot\..\.."
$tool = Join-Path $env:USERPROFILE 'Projects\SE-Offline-Server'

foreach ($game in 'SpaceEngineers', 'SpaceEngineersDedicated', 'Interim', 'Legacy', 'MagnetarLegacy', 'MagnetarInterim') {
    if (Get-Process -Name $game -ErrorAction SilentlyContinue) {
        Write-Error "$game is running. Close it before a scenario run (the run starts its own server)."
        exit 100
    }
}

function Build($project) {
    dotnet build $project -c Release -v quiet -nologo | Out-Host
    if ($LASTEXITCODE -ne 0) { Write-Error "Build failed: $project"; exit 100 }
}
Build (Join-Path $tool 'Driver\SEOfflineServer.csproj')
Build (Join-Path $repo 'Plugin\ServerPlugin\ServerPlugin.csproj')
Build (Join-Path $repo 'tools\scenarios\HiredHands.Scenarios.csproj')

$runArgs = @(
    'run',
    '--scenarios', (Join-Path $repo 'tools\scenarios\bin\Release\net48\HiredHands.Scenarios.dll'),
    '--mod', $repo,
    '--mod', (Join-Path $repo 'tools\scenarios\HHScenarioTestMod'),
    '--plugin', ((Join-Path $repo 'Plugin\ServerPlugin\bin\Release\net48\HiredHandsPlugin.dll') + '=' + (Join-Path $repo 'Plugin\HiredHandsPluginServer.xml')),
    '--set', 'GameMode=Survival',
    # The mod's world storage is Storage\<mod folder>_<script folder>; this turns on its scenario hooks.
    '--world-file', ('Storage\' + (Split-Path $repo -Leaf) + '_HiredHands\Settings.xml=' + (Join-Path $repo 'tools\scenarios\ScenarioSettings.xml')),
    '--timeout', $Timeout
)
# Workshop character mods the crew-looks scenario dresses crew in: soft dependencies of the mod (user, 2026-11-27):
# More engineer characters, Male and Female character variety.
$workshop = 'C:\Program Files (x86)\Steam\steamapps\workshop\content\244850'
foreach ($id in '2028943594', '2198705862', '2189492499') {
    $dir = Join-Path $workshop $id
    if (Test-Path $dir) { $runArgs += '--mod', $dir }
    else { Write-Warning "Workshop mod $id is not downloaded (steam-workshop MCP workshop_download); CrewWearsSkins will fail." }
}
# Workshop blueprints the scenarios spawn as test vehicles, read in place (WorkshopVehicle.cs): a large and a small
# rover, a small fighter, two large ships (user, 2026-11-27: Workshop vehicles, small and large grid).
foreach ($id in '3596799956', '3349457616', '1643843099', '2874719190', '3537181437') {
    if (-not (Test-Path (Join-Path $workshop "$id\bp.sbc"))) { Write-Warning "Workshop blueprint $id is not downloaded (steam-workshop MCP workshop_download); the pilot scenarios will fail." }
}
# Mod compatibility (2026-12-09): scenarios that need other Workshop mods run in passes of their own, each in its own
# server with only its mods added, so those mods can't change what the other scenarios test. In the main pass these
# scenarios find their mods missing and pass with a note. Dependencies come first in each list.
$compat = [ordered]@{
    'OtherCrews' = @{ Mods = '758597413', '2336089504', '2596208372', '1521905890', '3842780236'
                      Scenarios = 'OutsideDefinitionWearsPick', 'OtherCrewsAreCrewmates' }
    'Content'    = @{ Mods = '3845997406', '3604417175'
                      Scenarios = 'CrewUseModdedKits', 'ChefUsesConvertedKitchen' }
    'Water'      = @{ Mods = '758597413', '2200451495'
                      Scenarios = 'HelmetlessCrewKeepsOutOfWater' }
    'ISurvival'  = @{ Mods = '3362875472'
                      Scenarios = 'CrewLiveUnderISurvival' }
}
$compatNames = @($compat.Values | ForEach-Object { $_.Scenarios })

# pwsh -File passes "-Only A,B" as one string, so split on commas too.
$only = @($Only -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$server = Join-Path $tool 'bin\Release\SEOfflineServer.exe'
$failed = 0
$broken = $false
function Invoke-Pass($label, $passArgs) {
    Write-Host "== Scenario pass: $label"
    & $server @passArgs
    $code = $LASTEXITCODE
    if ($code -ge 100) { $script:broken = $true } else { $script:failed += $code }
}

$mainOnly = @($only | Where-Object { $compatNames -notcontains $_ })
if ($only.Count -eq 0 -or $mainOnly.Count -gt 0) {
    $passArgs = $runArgs + @()
    foreach ($name in $mainOnly) { $passArgs += '--only', $name }
    if ($Keep) { $passArgs += '--keep' }
    Invoke-Pass 'main' $passArgs
}
foreach ($pass in $compat.GetEnumerator()) {
    $names = @($pass.Value.Scenarios | Where-Object { $only.Count -eq 0 -or $only -contains $_ })
    if ($names.Count -eq 0) { continue }
    $passArgs = $runArgs + @()
    $missing = $false
    foreach ($id in $pass.Value.Mods) {
        $dir = Join-Path $workshop $id
        if (Test-Path $dir) { $passArgs += '--mod', $dir }
        else { Write-Warning "Workshop mod $id is not downloaded (steam-workshop MCP workshop_download); the $($pass.Key) pass is skipped."; $missing = $true }
    }
    if ($missing) { $failed += $names.Count; continue }
    foreach ($name in $names) { $passArgs += '--only', $name }
    if ($Keep) { $passArgs += '--keep' }
    Invoke-Pass $pass.Key $passArgs
}
if ($broken) { exit 100 }
exit ([Math]::Min($failed, 99))
