# Regenerates type info from the installed game (read-only), builds the mod and creates dist\. Run again after every game update.
# Uses only files already in tools\; downloads and installs nothing.
param([string]$Game = '', [switch]$SkipInterop)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\installer\FindGame.ps1"; $Game = Resolve-Game $Game; $r = $PSScriptRoot; $dotnet = "$r\tools\dotnet\dotnet.exe"
$env:NUGET_PACKAGES = "$r\tools\nuget"; $env:DOTNET_CLI_TELEMETRY_OPTOUT = 1
function Invoke-Step { param($exe, [string[]]$a) & $exe @a; if ($LASTEXITCODE) { throw "$exe failed ($LASTEXITCODE)" } }
$asm = "$Game\GameAssembly.dll"
if (-not $SkipInterop) {
  Invoke-Step $dotnet @('build', "$r\gen", '-c', 'Release', '-v', 'q')
  Remove-Item "$r\tools\interop\*", "$r\tools\dummy\*" -Recurse -Force
  Invoke-Step "$r\gen\bin\Release\net8.0\gen.exe" @($asm, "$Game\KingdomTwoCrowns_Data\il2cpp_data\Metadata\global-metadata.dat", "$r\tools\unitylibs", "$r\tools\interop", "$r\tools\dummy")
}
Invoke-Step $dotnet @('build', "$r\src", '-c', 'Release', '-v', 'q')
Invoke-Step $dotnet @('build', "$r\check", '-c', 'Release', '-v', 'q')
$check = "$r\check\bin\Release\net8.0\check.exe"
Invoke-Step $check @('check', "$r\src\bin\Release\net6.0\WorkerCounter.dll", "$r\tools\dummy")
$d = "$r\dist"; if (Test-Path $d) { Remove-Item $d -Recurse -Force }
Copy-Item "$r\tools\bepinex" $d -Recurse
New-Item -ItemType Directory -Force "$d\BepInEx\plugins", "$d\BepInEx\interop", "$d\BepInEx\config" | Out-Null
Copy-Item "$r\tools\interop\*" "$d\BepInEx\interop" -Recurse
Copy-Item "$r\src\bin\Release\net6.0\WorkerCounter.dll" "$d\BepInEx\plugins"
[IO.File]::WriteAllText("$d\BepInEx\interop\assembly-hash.txt", (& $check hash $asm "$r\tools\bepinex\BepInEx\core"))
[IO.File]::WriteAllText("$d\BepInEx\config\BepInEx.cfg", "[Logging.Console]`r`nEnabled = false`r`n")
"Package ready: $d"

# prebuilt\ is what players install from the repository zip: our own built files only (the installer downloads
# BepInEx and the .NET runtime itself and generates the interop files on the player's PC).
$pre = "$r\prebuilt"; $genOut = "$r\gen\bin\publish"
Invoke-Step $dotnet @('publish', "$r\gen", '-c', 'Release', '-o', $genOut, '--self-contained', 'false', '-v', 'q')
if (Test-Path "$pre\generator") { Remove-Item "$pre\generator" -Recurse -Force }
New-Item -ItemType Directory -Force "$pre\generator" | Out-Null
Copy-Item "$r\src\bin\Release\net6.0\WorkerCounter.dll" $pre -Force
Copy-Item "$genOut\gen.dll", "$genOut\gen.deps.json", "$genOut\gen.runtimeconfig.json", "$genOut\Microsoft.Extensions.*.dll" "$pre\generator"
"Prebuilt files updated: $pre"
