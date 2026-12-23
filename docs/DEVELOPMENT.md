# Developer guide

Everything needed to continue this mod. Kingdom Two Crowns is a Unity 6 IL2CPP game; the mod is a BepInEx 6 plugin.

## The read-only rule

The mod is designed to **only read** the game. It never writes save files, calls no save/load methods, spawns
nothing and patches no behaviour. `check/` enforces this at build time: every call into game code must be a getter
(or a method listed in `pure` after verifying by disassembly that it has no side effects), and file, reflection,
process and network access are forbidden.

Three features are deliberate, documented exceptions, each allowed by `check/` only in its own place:

| Feature | File | The only change it makes |
|---|---|---|
| Bigger coin bag | `src/UnlimitedGold.cs` | `Wallet.TotalCapacity` and the wallet's coins when sailing (`CampaignSaveData.PopulateCarryForward`), plus the patches `Wallet.Awake`, `Player.CoinFellFromBag`, `CurrencyBag.AddCurrency`. Setting 1 bag = normal game. Off online. |
| Time skip | `src/TimeSkip.cs` | `Director.AdvanceTime` in small steps, only on islands where the Greed is defeated. Never `ClockSpeedModifier`/`AdjustTime` (saved) or `DebugTools.OnButtonSkipDay` (drops waves). |
| Greed cycle | `src/GreedStrength.cs` | Lowers `targetDay` in `EnemyManager.GetEnemies(Wave, int, int, int, bool)`; the real day count is untouched. Off online. |

Any new feature that changes the game needs the same treatment: an explicit exception in `check/Program.cs`,
limited to one method, plus a note here.

## Layout

| Folder / file | What it is |
|---|---|
| `src/` | The plugin (`WorkerCounter.dll`, net6.0) |
| `check/` | Build-time checker: used game methods exist natively and are read-only; also computes BepInEx's interop hash |
| `gen/` | Interop generator (Cpp2IL + Il2CppInterop). BepInEx's own generation crashes on this game (properties without accessors), so `gen` drops those first. Players run it through the installer. |
| `disasm/` | Annotated disassembler for game methods: `disasm.exe GameAssembly.dll global-metadata.dat Type.Method` or `callers <hexaddr>`. Set `ALLMOV=1` to see all `mov` instructions (stat ids etc.). |
| `dump/` | Read-only Python scripts for the asset files: list objects, render sprites, dump MonoBehaviour fields (`mb.py`), banner formations, achievement requirements |
| `install.bat`, `uninstall.bat`, `installer/` | What players run. The installer downloads BepInEx and a .NET 8 runtime (checksums pinned in `installer/install.ps1`), copies `prebuilt/WorkerCounter.dll`, and runs `prebuilt/generator` on the player's game |
| `prebuilt/` | Our built mod and generator, committed so players can install from the repository zip. `build.ps1` refreshes it: commit it with every code change |
| `build.ps1` | Developer build: generate interop locally, build, check, create `dist/` (includes interop, never publish it) and refresh `prebuilt/` |
| `dev-install.ps1` / `dev-uninstall.ps1` | Copy `dist/` into / remove it from the game folder |

## Setting up `tools/` (not in the repository)

`tools/` holds third-party binaries and local research output and is never committed. Create it with:

| Path | Content | Source |
|---|---|---|
| `tools/dotnet/` | .NET 8 SDK (portable) | `dotnet-install.ps1 -Channel 8.0 -InstallDir tools\dotnet` from https://dot.net/v1/dotnet-install.ps1 |
| `tools/bepinex/` | BepInEx 6 BE build 794, IL2CPP win-x64, extracted | https://builds.bepinex.dev/projects/bepinex_be/794/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.794%2B54792c7.zip |
| `tools/unitylibs/` | Unity reference libraries for the game's Unity version, extracted | https://unity.bepinex.dev/libraries/6000.3.8.zip |
| `tools/interop/`, `tools/dummy/` | Created by `build.ps1` | |
| `tools/nuget/` | NuGet cache, filled by the first build | |

Then: `build.ps1` (finds the game through Steam; or `-Game "<folder>"`), `dev-install.ps1` to test, commit `prebuilt/` for players.
When changing the BepInEx build or .NET runtime version, update the URLs and SHA-256 checksums in `installer/install.ps1`.
After a game update: rerun `build.ps1` (and update the Unity version in the links if it changed).

## Publishing rules

- Never commit anything from the game: no interop or dummy assemblies, no disassembly or dump output, no sprites,
  no asset files. `.gitignore` is an allow-list for this reason.
- Never commit save games, Steam files or logs (they contain personal paths and ids).
- There are no GitHub releases: players download the repository as a zip, so `prebuilt/` must always match `src/`.

## How the game works (verified in the disassembly)

**Units, boats**
- Unit row: `Kingdom._characters` plus `_berserkers`, `_stableKeepers`, grouped by tag.
- Boat crew row (`src/BoatCrew.cs`): seats per type = `Embarkable._slots` of the main boat and the extra boats
  (`Kingdom._fleetBoats`); before the bell only idle extra boats, after it the ones with `_boardingPermissions` open.
  Each sailing knight brings up to `Knight._maxArchers` (4) squad archers, recruited only near him
  (`Kingdom.FetchArchersForJob`, 10 units). The bell (`Boat.OnBoatSummonBellRang`) sets `HasSummonedPassengers`;
  units then get `Embarkee._embarkable` / `_slotId` (-1 for squad archers). Seat types with no unit on the island
  (e.g. knight seats on the Pharaoh boat before knights exist) are shown grey and not asked for.
- Sailing costs `BoatSailPosition.price` (10 coins), paid before the boat leaves; the gold target adds it.

**Coins**
- Two limits: `Wallet.TotalCapacity` (1000; `SetCurrency` clamps, pickups stop) and the physical bag: a coin that rolls
  out triggers `CurrencyBag.CurrencyFell` → `Player.CoinFellFromBag` → `Wallet.DropCurrency`.
- Sailing copies the wallet in `CampaignSaveData.PopulateCarryForward`; `ApplyCarryForwardCurrency` sets it on arrival.
- Full bag sizes are measured in game (median of 5 counts after an overflow) and stored per bag sprite in the config.

**Time, seasons, red moon**
- Red moon: fixed calendar per island, `LandData.GetDayTypeForDay(Director.TotalDaysInReign) == bossDay`; the boss wave
  spawns that evening. Do not call `Director.LandCycleData` (caches a value).
- Winter: `LandData.GetSeasonForDay(TotalDaysInReign).season`.
- Time skip: max 0.15 h per frame to 24:00 so `Director.Update` runs its queued events in order; refused while real
  enemies attack (`EnemyManager.IsDangerous` with `_enemies`), when the clock is held, or online.

**Attacks**
- Sizes come from `Wave` curves over the total day number (clamped after day 250); retaliation waves pass their own
  count as `targetDay`. Greed cycle: peak day 128 falls back to day 64, then grows again.

**Mounts and skills**
- `Steed.Stamina` 0..1; galloping drains it unless `WellFedTimer` > 0; at 0 either `reserveStamina` or exhausted.
- Cooldowns: `_nextActivationTime` vs `Time.time`; ruler skills: `nextActivationTime` vs `Time.timeSinceLevelLoad`.

**Portals**
- `Kingdom._portals`, `Damageable._hitPoints` / `initialHitPoints`. Bars are moved in `Canvas.willRenderCanvases`
  because the game moves its camera in `LateUpdate`.

**UI**
- Settings window opened from our "Mod Settings" button in the pause menu. Text sizes must be multiples of 16 or the
  game's pixel fonts look ragged. Input through `Menu._controllingRewired`. Only call Unity methods that exist in
  `tools/dummy` (e.g. `GUI.DrawTexture` and `GUIStyle.CalcSize` are stripped).
