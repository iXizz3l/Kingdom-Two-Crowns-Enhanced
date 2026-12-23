# Removes the mod and BepInEx from the game folder. Never touches the save folder.
param([string]$Game = '')
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\installer\FindGame.ps1"; $Game = Resolve-Game $Game
if (Get-Process KingdomTwoCrowns -EA SilentlyContinue) { throw 'Close the game first.' }
$other = Get-ChildItem "$Game\BepInEx\plugins" -EA SilentlyContinue | Where-Object Name -ne 'WorkerCounter.dll'
if ($other) { Remove-Item "$Game\BepInEx\plugins\WorkerCounter.dll" -EA SilentlyContinue; 'Other plugins found: removed only Worker Counter.'; return }
foreach ($n in 'BepInEx', 'dotnet', 'winhttp.dll', 'doorstop_config.ini', '.doorstop_version', 'changelog.txt') {
  if (Test-Path "$Game\$n") { Remove-Item "$Game\$n" -Recurse -Force } }
'Removed.'
