# Removes the mod (and BepInEx, if no other mods use it) from the game folder. Never touches your save games.
param([string]$Game = '')
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\FindGame.ps1"
$Game = Resolve-Game $Game
"Game folder: $Game"
if (Get-Process KingdomTwoCrowns -ErrorAction SilentlyContinue) { throw 'Close the game first.' }
$other = Get-ChildItem "$Game\BepInEx\plugins" -ErrorAction SilentlyContinue | Where-Object Name -ne 'WorkerCounter.dll'
if ($other) { Remove-Item "$Game\BepInEx\plugins\WorkerCounter.dll" -ErrorAction SilentlyContinue; 'Other plugins found: removed only this mod.'; return }
foreach ($n in 'BepInEx', 'dotnet', 'winhttp.dll', 'doorstop_config.ini', '.doorstop_version', 'changelog.txt') {
  if (Test-Path "$Game\$n") { Remove-Item "$Game\$n" -Recurse -Force } }
'Removed. The game is back to normal.'
