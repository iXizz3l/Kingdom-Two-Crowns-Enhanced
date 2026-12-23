# Installs Kingdom Two Crowns Enhanced (BepInEx 6 + the mod) into the game folder.
# Never touches your save games. Creates the game-specific interop files on THIS PC from your own copy of the game,
# because they are derived from the game's code and are therefore not part of the download.
param([string]$Game = '')
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
. "$here\FindGame.ps1"
$Game = Resolve-Game $Game
"Game folder: $Game"
if (Get-Process KingdomTwoCrowns -ErrorAction SilentlyContinue) { throw 'Close the game first.' }
if ((Test-Path "$Game\winhttp.dll") -and -not (Test-Path "$Game\BepInEx\plugins\WorkerCounter.dll")) {
  throw 'Another mod loader is already installed in the game folder; stopping so nothing is overwritten.'
}

# 1. BepInEx and the mod
Copy-Item "$here\game\*" $Game -Recurse -Force
Copy-Item "$here\game\.doorstop_version" $Game -Force -ErrorAction SilentlyContinue
'Copied BepInEx and the mod.'

# 2. Unity's reference libraries for the game's Unity version (the same files BepInEx itself would download)
$unity = ((Get-Item "$Game\UnityPlayer.dll").VersionInfo.ProductVersion -split ' ')[0]   # e.g. 6000.3.8f1
$short = $unity -replace '[a-z]\d+$', ''                                                 # e.g. 6000.3.8
$tmp = Join-Path $env:TEMP ("ktc-enhanced-" + [guid]::NewGuid())
New-Item -ItemType Directory -Force "$tmp\unity" | Out-Null
try {
  "Downloading Unity $short reference libraries from unity.bepinex.dev ..."
  $ProgressPreference = 'SilentlyContinue'
  Invoke-WebRequest "https://unity.bepinex.dev/libraries/$short.zip" -OutFile "$tmp\unity.zip" -UseBasicParsing
  Expand-Archive "$tmp\unity.zip" "$tmp\unity" -Force

  # 3. Interop files from the player's own game (takes a few minutes)
  'Generating the interop files from your game (this takes a few minutes) ...'
  $interop = "$Game\BepInEx\interop"
  if (Test-Path $interop) { Remove-Item $interop -Recurse -Force }
  New-Item -ItemType Directory -Force $interop | Out-Null
  $env:DOTNET_ROOT = "$here\generator"; $env:DOTNET_MULTILEVEL_LOOKUP = '0'; $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
  & "$here\generator\dotnet.exe" "$here\generator\gen.dll" "$Game\GameAssembly.dll" `
      "$Game\KingdomTwoCrowns_Data\il2cpp_data\Metadata\global-metadata.dat" "$tmp\unity" $interop '-' $unity
  if ($LASTEXITCODE) { throw "Generating the interop files failed ($LASTEXITCODE)." }
} finally {
  Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
}
''
'Installed. Start the game normally through Steam. In the pause menu you find the button "Mod Settings".'
'After a game update, run install.bat again.'
