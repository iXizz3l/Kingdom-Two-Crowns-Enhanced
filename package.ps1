# Builds the player download: release\KTC-Enhanced-<version>.zip
# Contains BepInEx 6, the mod, the interop generator (with its own .NET runtime) and the installer.
# Contains NOTHING generated from or copied out of the game: the installer creates the interop files on the player's PC.
# Run build.ps1 first (it builds and checks the mod).
$ErrorActionPreference = 'Stop'; $r = $PSScriptRoot; $dotnet = "$r\tools\dotnet\dotnet.exe"
$env:NUGET_PACKAGES = "$r\tools\nuget"; $env:DOTNET_CLI_TELEMETRY_OPTOUT = 1
function Invoke-Step { param($exe, [string[]]$a) & $exe @a; if ($LASTEXITCODE) { throw "$exe failed ($LASTEXITCODE)" } }

$plugin = "$r\src\bin\Release\net6.0\WorkerCounter.dll"
if (-not (Test-Path $plugin)) { throw 'Run build.ps1 first.' }
$version = (Get-Item $plugin).VersionInfo.ProductVersion -replace '\+.*$', ''
$name = "KTC-Enhanced-$version"
$out = "$r\release\$name"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Force "$out\game", "$out\generator" | Out-Null

# BepInEx (LGPL-2.1) exactly as downloaded, plus the mod
Copy-Item "$r\tools\bepinex\*" "$out\game" -Recurse
Copy-Item "$r\tools\bepinex\.doorstop_version" "$out\game" -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force "$out\game\BepInEx\plugins", "$out\game\BepInEx\config" | Out-Null
Copy-Item $plugin "$out\game\BepInEx\plugins"
[IO.File]::WriteAllText("$out\game\BepInEx\config\BepInEx.cfg", "[Logging.Console]`r`nEnabled = false`r`n")

# Generator, framework-dependent, plus a private copy of the .NET 8 runtime (MIT), so players install nothing
Invoke-Step $dotnet @('publish', "$r\gen", '-c', 'Release', '-o', "$out\generator", '--self-contained', 'false', '-v', 'q')
Copy-Item "$r\tools\dotnet\dotnet.exe", "$r\tools\dotnet\LICENSE.txt", "$r\tools\dotnet\ThirdPartyNotices.txt" "$out\generator" -ErrorAction SilentlyContinue
$fx = Get-ChildItem "$r\tools\dotnet\shared\Microsoft.NETCore.App" | Sort-Object { [version]$_.Name } | Select-Object -Last 1
$hf = Get-ChildItem "$r\tools\dotnet\host\fxr" | Sort-Object { [version]$_.Name } | Select-Object -Last 1
New-Item -ItemType Directory -Force "$out\generator\shared\Microsoft.NETCore.App", "$out\generator\host\fxr" | Out-Null
Copy-Item $fx.FullName "$out\generator\shared\Microsoft.NETCore.App\" -Recurse
Copy-Item $hf.FullName "$out\generator\host\fxr\" -Recurse
Get-ChildItem "$out\generator" -Filter *.pdb -Recurse | Remove-Item

# Installer and documents
Copy-Item "$r\installer\*" $out -Recurse
Copy-Item "$r\LICENSE", "$r\THIRD-PARTY-NOTICES.md" $out
Copy-Item "$r\docs\PLAYER-README.txt" "$out\README.txt"

# Safety net: nothing from the game may be in the download
$bad = Get-ChildItem $out -Recurse -File | Where-Object { $_.Name -match '^(Assembly-CSharp|Il2Cpp(?!Interop)|UnityEngine|Rewired|global-metadata|GameAssembly)' -or $_.FullName -match '\\interop\\' }
if ($bad) { throw "Game-derived files found in the package: $($bad.FullName -join ', ')" }

$zip = "$r\release\$name.zip"
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path "$out\*" -DestinationPath $zip -CompressionLevel Optimal
"Package ready: $zip ($([math]::Round((Get-Item $zip).Length / 1MB)) MB)"
