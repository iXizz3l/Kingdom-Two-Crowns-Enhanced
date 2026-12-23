# Finds the Kingdom Two Crowns folder of the Steam installation (all Steam libraries). Reads only.
function Find-Game {
  $candidates = @()
  $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
  if (-not $steam) { $steam = (Get-ItemProperty 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam' -ErrorAction SilentlyContinue).InstallPath }
  if ($steam) {
    $candidates += Join-Path $steam 'steamapps\common\Kingdom Two Crowns'
    $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
    if (Test-Path $vdf) {
      foreach ($m in (Select-String -Path $vdf -Pattern '"path"\s+"([^"]+)"')) {
        $lib = $m.Matches[0].Groups[1].Value -replace '\\\\', '\'
        $candidates += Join-Path $lib 'steamapps\common\Kingdom Two Crowns'
      }
    }
  }
  $candidates | Where-Object { Test-Path (Join-Path $_ 'KingdomTwoCrowns.exe') } | Select-Object -First 1
}

function Resolve-Game([string]$Game) {
  if (-not $Game) { $Game = Find-Game }
  if (-not $Game -or -not (Test-Path (Join-Path $Game 'KingdomTwoCrowns.exe'))) {
    throw 'Kingdom Two Crowns was not found. Run again with the game folder, e.g.: install.bat "D:\Games\Kingdom Two Crowns"'
  }
  return $Game
}
