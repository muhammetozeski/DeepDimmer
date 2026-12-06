# DeepDimmer

![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20x64-0078D6)
![.NET](https://img.shields.io/badge/.NET-10.0-512BD4)
![Precision](https://img.shields.io/badge/Surface-Blue--Noise%204080--Step%20%2B%20DICOM%20JND-2ea44f)

**DeepDimmer** is a lightweight, single-executable Windows 10/11 brightness and sub-zero screen filter controller. It unifies hardware backlight brightness (`0 .. +100`) and sub-zero per-pixel screen dimming (`0 .. -500` by default, configurable up to `-4080`) onto a single continuous scale without installing kernel drivers or modifying system services.

## Features

- **Unified `-500 .. +100` Brightness Axis:**
  - **`AltGr + ç` (Decrease):** Lowers Windows hardware brightness (`\\.\LCD` IOCTL + active power-scheme sync) down to `0` in `1`-unit steps by default, then smoothly deepens the sub-zero screen filter (`0 -> -500`).
  - **`AltGr + .` (Increase):** Fades the active sub-zero filter back to `0` **without** raising hardware brightness first; once the filter reaches `0`, raises Windows brightness (`0 -> +100`).
  - **System Tray Mouse Wheel:** Scrolling up or down while hovering the DeepDimmer tray icon directly triggers the same unified brightness increase (`AltGr + .`) and decrease (`AltGr + ç`) actions, using an on-demand hook active only while the cursor rests on the icon.
  - **Toggleable Hold Acceleration:** Single taps step by `1` unit for maximum precision, while holding a hotkey smoothly accelerates (`+1` over the first `3 s`, `+1` over the next `4 s`, `+2` over the next `5 s`) for as long as held and resets immediately on release.
  - All hotkeys, step sizes, hold acceleration, and the negative scale ceiling (`10 .. 4080`) are customizable via sliding toggle switches and numeric inputs in Settings.
- **Sub-Byte Blue-Noise Surface (`0 .. 4080` Units, Zero `byte` Rounding):** Replaces legacy 8-bit `SetLayeredWindowAttributes` with a reusable per-monitor 32-bit `CreateDIBSection` + `UpdateLayeredWindow` surface driven by a `256×256` 16-substep Interleaved Gradient Noise (Blue-Noise) matrix. Avoids spatial aliasing against `6-bit + FRC` IPS panel polarity grids and hides overlay surfaces completely (`SW_HIDE`) at `0` for `0%` idle CPU and GPU overhead.
- **Zero-Dead-Step Perceptual Mapping:** Maps any configured negative scale (`-500` default) through the **NEMA DICOM PS3.14 Barten human-eye JND** curve with strict isotonic monotonicity so every single `1`-point step produces a real physical pixel transition.
- **Windows 11 Native-Matching Acrylic OSD:** Displays a rounded DWM Acrylic indicator above the taskbar—standard cyan-blue (`#67BCE8`) left-to-right in `0 .. +100`, and soft neon-red (`#FF5263`) growing right-to-left in the sub-zero filter range.
- **Optically Grounded Filter Presets & Eye-Rest Reminder:** Defaults to contrast-preserving **Pure Black (`#000000`)**, with optional **Scotopic Deep Red (`#D90000`, `>620 nm`)**, **1900K / 2300K / 2700K** warm presets, custom `#RRGGBB` / `R,G,B` input, internal-panel-only targeting (`QueryDisplayConfig` eDP detection), an optional `20-20-20` eye-rest reminder, and live Turkish/English localization (`UserData/lang.tr.xml`, `UserData/lang.en.xml`).
- **Silent Background Startup:** Launching with any command-line argument (for example `DeepDimmer.exe --startup`) starts silently in the system tray without opening a window; launching with no arguments opens the Settings & Control window (or wakes the running instance).

## Installation

Download the desired single-file executable from the [Releases](../../releases) page:

- **`DeepDimmer.exe`** — Self-contained single executable (no .NET installation required).
- **`DeepDimmer-FrameworkDependent-RequiresNET10.exe`** — Compact single executable requiring the **.NET 10.0 Windows Desktop Runtime (x64)**.

Place the executable in its own portable folder (for example `DeepDimmer\DeepDimmer.exe`) and run it:

- Run `DeepDimmer.exe` (no arguments) to open the Settings & Control window.
- Run `DeepDimmer.exe --startup` in your startup list to start silently in the background.
- Settings and editable language files are saved automatically in `UserData\`, and diagnostic logs are written in `AppCache\Logs\`.

> The executables are digitally signed. To let Windows verify the signature, run `Install-Certificate.cmd` from `SignatureTrust.zip` once. The programs run without it; only the signature stays unverified.

## Documentation

Verified hardware, Win32 overlay, and perceptual curve notes are maintained in [`Docs/İçindekiler.md`](Docs/İçindekiler.md).
