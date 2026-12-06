<#
.SYNOPSIS
  Runs the Hired Hands scenarios inside the real dedicated server (SE Offline-Server, Magnetar), with this mod and
  the net48 server plugin loaded. Exit code: 0 all passed, 1..99 failed scenarios, 100 the run itself failed.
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
# pwsh -File passes "-Only A,B" as one string, so split on commas too.
foreach ($name in ($Only -split ',')) { if ($name.Trim()) { $runArgs += '--only', $name.Trim() } }
if ($Keep) { $runArgs += '--keep' }
& (Join-Path $tool 'bin\Release\SEOfflineServer.exe') @runArgs
exit $LASTEXITCODE
