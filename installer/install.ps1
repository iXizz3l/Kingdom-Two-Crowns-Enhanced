# Installs Kingdom Two Crowns Enhanced into the game folder. Never touches your save games.
#
# What it downloads (official sources only, checked against known SHA-256 checksums where the file is fixed):
#   - BepInEx 6 (build 794), the mod loader                         builds.bepinex.dev
#   - .NET 8 runtime, only to run the generator, into a temp folder  builds.dotnet.microsoft.com
#   - Unity reference libraries for the game's Unity version         unity.bepinex.dev (the source BepInEx itself uses)
# Then it generates the game-specific "interop" files on THIS PC from your own copy of the game, because they are
# derived from the game's code and are therefore not part of this repository. Temp files are deleted afterwards.
param([string]$Game = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. "$PSScriptRoot\FindGame.ps1"
$Game = Resolve-Game $Game
"Game folder: $Game"
if (Get-Process KingdomTwoCrowns -ErrorAction SilentlyContinue) { throw 'Close the game first.' }
if ((Test-Path "$Game\winhttp.dll") -and -not (Test-Path "$Game\BepInEx\plugins\WorkerCounter.dll")) {
  throw 'Another mod loader is already installed in the game folder; stopping so nothing is overwritten.'
}

$BepInExUrl  = 'https://builds.bepinex.dev/projects/bepinex_be/794/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.794%2B54792c7.zip'
$BepInExSha  = '0db23e255f957d8c8e1eb5fa4c3a02487b14b9440eb2864abf30e9ec76ca1f60'
$RuntimeUrl  = 'https://builds.dotnet.microsoft.com/dotnet/Runtime/8.0.34/dotnet-runtime-8.0.34-win-x64.zip'
$RuntimeSha  = '7c605e2a187cb315d90b6b595358260443df863040d6c95597f8d8a2f2061786'

function Get-File([string]$Url, [string]$Out, [string]$Sha) {
  $ProgressPreference = 'SilentlyContinue'
  Invoke-WebRequest $Url -OutFile $Out -UseBasicParsing
  if ($Sha -and (Get-FileHash $Out -Algorithm SHA256).Hash -ne $Sha) { throw "Download has the wrong checksum: $Url" }
}

$tmp = Join-Path $env:TEMP ("ktc-enhanced-" + [guid]::NewGuid())
New-Item -ItemType Directory -Force $tmp | Out-Null
try {
  # 1. BepInEx and the mod
  'Downloading BepInEx 6 ...'
  Get-File $BepInExUrl "$tmp\bepinex.zip" $BepInExSha
  Expand-Archive "$tmp\bepinex.zip" "$tmp\bepinex" -Force
  Copy-Item "$tmp\bepinex\*" $Game -Recurse -Force
  Get-ChildItem "$tmp\bepinex" -Force -File | Where-Object Name -like '.*' | Copy-Item -Destination $Game -Force
  New-Item -ItemType Directory -Force "$Game\BepInEx\plugins", "$Game\BepInEx\config" | Out-Null
  Copy-Item "$root\prebuilt\WorkerCounter.dll" "$Game\BepInEx\plugins" -Force
  [IO.File]::WriteAllText("$Game\BepInEx\config\BepInEx.cfg", "[Logging.Console]`r`nEnabled = false`r`n")
  'Installed BepInEx and the mod.'

  # 2. What the generator needs: its .NET runtime, its libraries (ours + BepInEx's), Unity's reference libraries
  'Downloading the .NET 8 runtime for the generator ...'
  Get-File $RuntimeUrl "$tmp\runtime.zip" $RuntimeSha
  Expand-Archive "$tmp\runtime.zip" "$tmp\dotnet" -Force
  New-Item -ItemType Directory -Force "$tmp\gen" | Out-Null
  Copy-Item "$root\prebuilt\generator\*" "$tmp\gen"
  Copy-Item "$tmp\bepinex\BepInEx\core\*.dll" "$tmp\gen"

  $unity = ((Get-Item "$Game\UnityPlayer.dll").VersionInfo.ProductVersion -split ' ')[0]   # e.g. 6000.3.8f1
  $short = $unity -replace '[a-z]\d+$', ''                                                 # e.g. 6000.3.8
  "Downloading Unity $short reference libraries ..."
  Get-File "https://unity.bepinex.dev/libraries/$short.zip" "$tmp\unity.zip" ''
  Expand-Archive "$tmp\unity.zip" "$tmp\unity" -Force

  # 3. Interop files from the player's own game
  'Generating the interop files from your game (this takes a minute or two) ...'
  $interop = "$Game\BepInEx\interop"
  if (Test-Path $interop) { Remove-Item $interop -Recurse -Force }
  New-Item -ItemType Directory -Force $interop | Out-Null
  $env:DOTNET_ROOT = "$tmp\dotnet"; $env:DOTNET_MULTILEVEL_LOOKUP = '0'; $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
  & "$tmp\dotnet\dotnet.exe" "$tmp\gen\gen.dll" "$Game\GameAssembly.dll" `
      "$Game\KingdomTwoCrowns_Data\il2cpp_data\Metadata\global-metadata.dat" "$tmp\unity" $interop '-' $unity
  if ($LASTEXITCODE) { throw "Generating the interop files failed ($LASTEXITCODE)." }
} finally {
  Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
}
''
'Installed. Start the game normally through Steam. The pause menu now has a "Mod Settings" button.'
'After a game update, run install.bat again.'
