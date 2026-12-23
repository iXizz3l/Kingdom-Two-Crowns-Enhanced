<p align="center"><img src="docs/images/icon.png" width="200" alt="Kingdom Two Crowns Enhanced icon"></p>

# Kingdom Two Crowns Enhanced

I finished the main game and the first DLC of Kingdom Two Crowns and loved them. Over time, though, a few things grew
into real frustrations for me: counting units by hand, guessing when the next red moon comes, and riding back and
forth across the island just to collect gold, because the coin bag fills up so fast.

For the rest of the game, I wanted to play the way I enjoy it most: in a **cozy mode**. This mod gives you the
information the game keeps hidden and takes the tedious parts down a notch, without making it easy. Your coin bag
holds a few bags' worth instead of one, so you spend less time collecting and more time building, but there's still a
limit. And if a long campaign gets too intense, attacks can ease off again.

![At the boat: unit counts at the top, the boat crew check underneath (Boat full), red moon and winter countdown top left, coin counter top right, weapon and mount bar at the bottom](docs/images/overview.jpg)

## Features

### 👀 See at a glance

| Feature | What it does |
|---|---|
| **Unit counter** | A row at the top with every unit type (archers, workers, farmers, knights, pikemen, …) and how many you have. Optionally beggars too. |
| **Red moon countdown** | Days until the next red moon, read from the island's real calendar. |
| **Winter countdown** | Days until winter, and during winter the days left. |
| **Coin counter** | The exact number of coins next to your coin bag. |
| **Stamina & cooldown bar** | Your mount's stamina, plus when your weapon and mount abilities are ready again. |
| **Portal health bars** | A small health bar above every Greed portal, so you see how close it is to breaking. |
| **Boat crew check** | At the sailing point: every unit type as *have/seats*, plus the coins to bring (a full bag plus the sailing price). Says **Boat full** when everything is ready. |

![Attacking a Greed portal: its health bar above it, weapon ready in 7 s and mount ability in 11 s at the bottom](docs/images/portal.jpg)

### ☕ Cozy mode (optional, each can be switched off)

| Feature | What it does |
|---|---|
| **Bigger coin bag** | Hold up to N full bags of coins (default 3) on an island, so you spend less time riding around to collect gold. When you sail to another island, you only take one normal full bag along, just like in the normal game; the rest stays behind. Setting 1 = the normal game. |
| **Greed cycle** | Attacks grow as usual until day 128, then fall back to the size of day 64 and grow again. Long campaigns stay playable. There is also a "Reset now" button. |
| **Time skip** | On islands where the Greed is defeated, tap **T** four times to skip to midnight; every further tap adds a day. |

### ⚙️ Comfortable

- **Mod Settings** button right in the pause menu, usable with mouse, keyboard or controller.
- **F8** hides or shows everything the mod draws.
- Your save games are never touched by the installer. All cozy features are switched off automatically in online games.

![The Mod Settings button in the pause menu](docs/images/settings.jpg)

## Install

1. On this page, click **Code → Download ZIP** and extract it anywhere.
2. Close the game and double-click **`install.bat`**. It finds the game in your Steam libraries
   (other folder: `install.bat "D:\Games\Kingdom Two Crowns"`).
3. Wait a minute or two, then start the game through Steam. The pause menu now has a **Mod Settings** button.

To remove it, run **`uninstall.bat`**. After a game update, run `install.bat` again.

**What the installer does:** it downloads BepInEx 6 (the mod loader), a temporary .NET 8 runtime and Unity's reference
libraries from their official sites (the fixed downloads are checked against known checksums), installs BepInEx and the
mod, and generates the files the mod needs from your own copy of the game. Temporary files are deleted afterwards.

Requirements: Windows, Steam version of Kingdom Two Crowns, an internet connection while installing.

## For developers

Everything you need to build, research and continue the mod is in [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).
Contributions and forks are welcome.

## Legal

The mod's code is licensed under the [GNU GPL v3](LICENSE). Third-party software is listed in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

Nothing from the game is included in this repository: the installer generates the files the mod needs from your own
copy of the game, on your PC.

Kingdom Two Crowns is © Raw Fury / Noio / Coatsink. This is a fan-made mod, not affiliated with or endorsed by them.
