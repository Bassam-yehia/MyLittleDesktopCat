# My Little Desktop Cat (v5.0 — Pixel Edition)

> ⭐ **If you use or enjoy this desktop cat, please give this repository a Star!** It really helps others discover the project and supports future updates.

A lightweight 48×48 pixel-art desktop cat companion for Windows 10/11 featuring **5 coats**, **29 animations**, **parachute descents**, **safe desktop folder & icon play**, and **laptop lid-close / sleep recovery**.

![My Little Desktop Cat — 5 Coats & Animations Preview](docs/preview_coats.png)

## Features

- **5 Handcrafted 48×48 Pixel-Art Coats:**
  - **Mochi** — Orange Tabby
  - **Oreo** — Tuxedo
  - **Shadow** — Black Cat (with moonlight rim highlights)
  - **Miso** — Calico
  - **Snowball** — Cream Ragdoll
- **29 Animations:**
  - Core: `idle_sit`, `idle_blink`, `idle_ear_twitch`, `idle_look`, `walk`, `run`, `jump`, `land`, `fall`, `stretch`, `sleep_curl`, `sleep_loop`, `wake_stretch`, `paw_play`, `picked_up`, `petted_happy`, `sit_groom`
  - New in v5.0: `parachute_open`, `parachute_glide`, `parachute_land`, `pounce_crouch`, `icon_poke`, `peek_hide`, `loaf_sit`, `yawn`, `roll_belly`, `chase_butterfly`, `eat_treat`, `startle_hop`
- **Parachute Descents:** Pick up and release the cat high above a surface (or right-click → **Drop with Parachute**) to watch it float gently down under a coat-matched striped parachute that folds away on touchdown.
- **Safe Desktop Folder & Icon Play:** Detects visible desktop folders and icons (via read-only Windows Shell COM queries), crouches with a butt-wiggle, hops on top, pokes, peeks beside, loafs, chases butterflies, or naps on them — **never moving, renaming, or opening your files**.
- **Rock-Solid Laptop Lid-Close, Sleep & Multi-Monitor Support:**
  - Uses WPF `RenderMode.SoftwareOnly` to avoid D3D device-lost crashes during lid-close/GPU power transitions.
  - Listens to lid-switch, console/session display status, `WM_DISPLAYCHANGE`, `WM_DWMCOMPOSITIONCHANGED`, `TaskbarCreated`, and session lock/unlock events.
  - Runs 3-stage post-wake recovery (`+0s`, `+1.5s`, `+4.0s`) and a 10s watchdog that refreshes monitor topology/DPI, rescues off-screen cats via parachute drop, restores `HWND_TOPMOST`, and recovers the tray icon after Explorer restarts.
  - Mixed-DPI dual-monitor friendly with native physical virtual-screen coordinates.
  - Auto-repairs stale Windows Startup registry entries if you move the app folder.
- **Clean Settings Window:** Live animated 64×64 pixel-art coat preview, quick buttons (**Test Parachute**, **Play with Icon**, **Fish Treat**), parachute toggle, size presets (`48 / 72 / 96 / 120 / 144 px`), speed/activity sliders, and system tray controls.

## Quick Start

### Option 1: Download Prebuilt Windows App
1. Download **`MyLittleDesktopCat-v5.0.0-win-x64.zip`** from the [Releases](https://github.com/Bassam-yehia/MyLittleDesktopCat/releases) page.
2. Extract the zip (keep the `Assets` folder next to `MyLittleDesktopCat.exe`).
3. Run **`MyLittleDesktopCat.exe`** (requires Windows 10/11 and the free [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) — or run `build_release.bat` for a self-contained `.exe`).

### Option 2: Build From Source
Requires the free [.NET 10 SDK](https://dotnet.microsoft.com/download) (or .NET 8 SDK).

```bat
run.bat
```

To build a standalone self-contained single-file release into `publish\`:

```bat
build_release.bat
```

### Regenerate Spritesheets (Optional)
All 5 coats and 29 animation rows are generated deterministically with Python + Pillow:

```bash
python Tools/generate_sprites.py
```

## Diagnostics
Runtime lifecycle events (sleep/wake recovery, display changes, and any recovered exceptions) are written to a small rolling log at `%APPDATA%\MyLittleDesktopCat\lifecycle.log`.

## Support the Project

If you use **My Little Desktop Cat** on your desktop, please consider adding a **⭐ Star** to this repository — it takes one click and helps others find it! Bug reports, coat ideas, and animation pull requests are always welcome.
