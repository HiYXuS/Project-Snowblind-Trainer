# Project: Snowblind +11 Trainer

A modern, single-file trainer for **Project: Snowblind** (Steam, v1.0.0.1). It has 10 hotkey cheats plus object highlighting, and a **Tweaks** tab that adds a widescreen fix, a mouse fix and the game's hidden video settings. Single-player only.

![Cheats tab](docs/cheats.png)

> **Download:** grab the exe from the [latest release](../../releases/latest). It's one small file (about 130 KB) with nothing to install. It uses .NET Framework 4.7.2, which is already part of Windows 10 and 11.

---

## Features

**Cheats** (toggle with a click, or a hotkey while in game)

| Key | Cheat | What it does |
|---|---|---|
| NUM 1 / F1 | Unlimited Health | Health stays locked at 999 |
| NUM 2 / F2 | Unlimited Energy | Augmentation energy never drains |
| NUM 3 / F3 | No Cooldown | Augmentations recharge instantly |
| NUM 4 / F4 | No Reload | Keep firing without reloading |
| NUM 5 / F5 | Unlimited Ammo | Ammo count stays full |
| NUM 6 / F6 | Unlimited Items | Grenades and items never run out |
| NUM 7 / F7 | Unlimited Vehicle Health | Vehicle health stays locked at 2000 |
| NUM 8 / F8 | One-Hit Kills | Enemies go down in a single hit |
| NUM 9 / F9 | Vehicle Weapon: No Overheat | Minigun never overheats |
| NUM 0 / F10 | Rapid Fire | Faster firing |
| click | Object Highlight | Recolours some objects green or purple |

- **Hotkeys**: choose Numpad or F1–F10, with optional chirp sounds so you can hear a toggle in game.
- **Auto-attach**: start the trainer before or after the game, and it attaches by itself once a mission loads.
- **Version check**: before patching, it checks the game's original bytes. On a different game version it warns you and leaves those cheats off.
- **Turn all off** restores every patched spot. The trainer also cleans up when you close it.
- Only one instance can run, so two trainers can't fight over the same code.

**Tweaks**

![Tweaks tab](docs/tweaks.png)

- **Display mode**: exclusive fullscreen or borderless window.
- **Resolution, refresh rate and texture filtering**: the game's own video settings, saved to its registry key.
- **Widescreen fix**: installs a real 16:9 mode with a wider field of view, using Felix Krull's `d3d9.dll` wrapper (bundled, see Credits).
- **Mouse fix**: makes the menu crosshair sit exactly on your real mouse pointer instead of drifting.
- **VSync, shadows, fullscreen effects, depth of field**: on/off.
- **FPS counter**: the engine's own frame-rate display, through `game.ini`.
- **Game folder**: finds your Steam install, including extra Steam library folders, and opens it.

---

## What it can't do

- **Other game versions.** The cheat tables match **Project: Snowblind 1.0.0.1 (Steam)**. On other versions (retail disc, other patches) the byte check fails, and those cheats show *"Not supported by this game version"*.
- **Multiplayer.** It's for the single-player campaign only. Don't use it online.
- **Turn some cheats off cleanly.** Rapid Fire and Object Highlight change values the game keeps, so reload a save after switching them off.
- **Fix the HUD or cutscenes in widescreen.** With the widescreen fix, the HUD stays in the centre 4:3 area and the cutscene black bars don't stretch. These are limits of the fix itself.
- **Install the Visual C++ runtime.** The widescreen fix needs the *Microsoft Visual C++ 2013 x86 Redistributable*. The trainer tells you if it's missing, but doesn't install it.
- **Change the widescreen fix while the game is running.** Close the game first. Video settings in Tweaks apply the next time the game starts.
- **Replace another `d3d9.dll`.** If a different `d3d9.dll` is already in the game folder, the trainer won't overwrite it.

**Antivirus note:** trainers work by writing into another program's memory, so some antivirus tools flag them on sight. The full source is here, so you can read it or build it yourself.

---

## Usage

1. Run the trainer exe. Admin rights aren't needed, because Steam runs the game unelevated.
2. Start Project: Snowblind and load a mission. The status turns to *"Attached"*.
3. Click a card or press its hotkey in game.

Settings are kept in `%AppData%\SnowblindTrainer\settings.ini`.

## Build from source

You need the [.NET SDK](https://dotnet.microsoft.com/download) (any recent version) on Windows.

```powershell
git clone https://github.com/HiYXuS/Project-Snowblind-Trainer.git
cd Project-Snowblind-Trainer
dotnet build SnowblindTrainer.csproj -c Release -o out
```

The exe ends up in `out\Snowblind Trainer.exe`. It's 32-bit (x86), because the game is.

| File | What it does |
|---|---|
| `Cheats.cs` | Cheat tables: patch sites, original bytes and code caves |
| `GameMemory.cs` | Attaching to `Snowblind.SP`, byte checks, hooking and unhooking |
| `CursorFix.cs` | The mouse fix hook |
| `GameConfig.cs` | Game registry settings, Steam library lookup, widescreen fix install |
| `MainForm.cs`, `MainForm.Tweaks.cs` | The UI |
| `Controls.cs`, `Theme.cs`, `Logo.cs` | Custom controls, colours and the A1 logo |
| `Support.cs` | Settings and hotkey sounds |
| `tools/IconGen` | Builds `app.ico` from the logo |

## Credits

- **Cheat tables** come from **SeryogaSK**'s original *Project: Snowblind +11 Trainer* (v1.1.0.2). This project is a rebuilt trainer around those tables. It has a new UI, version checks, the Tweaks tab, and a fix for a hard-coded jump in One-Hit Kills that could crash on other PCs.
- **Widescreen fix 1.0** by **Felix Krull** is MIT-licensed and bundled in `assets/widescreen/`. Its full license is in [`assets/widescreen/Readme.txt`](assets/widescreen/Readme.txt). Original source: https://bitbucket.org/fk/snowblind-widescreen-fix

## Disclaimer

This is an unofficial fan tool. It is not affiliated with or endorsed by Crystal Dynamics, Eidos or Square Enix. *Project: Snowblind* is a trademark of its owners. Use it at your own risk.

## License

[MIT](LICENSE) © 2026 A1 Services. Bundled third-party files keep their own licenses (see Credits).
