# Developer install: copies dist\ (with the interop files generated on this PC) into the game folder. Never touches the save folder.
param([string]$Game = '')
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\installer\FindGame.ps1"; $Game = Resolve-Game $Game
if (Get-Process KingdomTwoCrowns -EA SilentlyContinue) { throw 'Close the game first.' }
if (-not (Test-Path "$PSScriptRoot\dist\winhttp.dll")) { throw 'Run build.ps1 first.' }
if ((Test-Path "$Game\winhttp.dll") -and -not (Test-Path "$Game\BepInEx\plugins\WorkerCounter.dll")) { throw 'Another mod loader is already installed; stopping so nothing is overwritten.' }
Copy-Item "$PSScriptRoot\dist\*" $Game -Recurse -Force
'Installed.'
