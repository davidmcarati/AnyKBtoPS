# AnyKBtoPS

Play PlayStation Remote Play / cloud play with **keyboard and mouse**, while your **physical DualSense stays connected and fully native**. You can pick the pad up at any moment, use its adaptive triggers and haptics, put it down and go back to keyboard and mouse. You never switch modes or reconnect.

![Dashboard](docs/screenshots/1-dashboard.png)

AnyKBtoPS creates a **separate virtual game controller** on Windows. A remote play client such as the unmodified [Chiaki-ng](https://github.com/chiaki-ng/chiaki-ng) sees both controllers and merges them:

```text
Path A:  Keyboard + Mouse ─► AnyKBtoPS ─► virtual controller ─┐
                                                              ├─► Chiaki-ng ─► PlayStation 5
Path B:  Physical DualSense ──────────────────────────────────┘   (direct, untouched)
```

The physical controller never passes through AnyKBtoPS. It is not hidden, wrapped, filtered or opened exclusively. AnyKBtoPS only *watches* it, read-only, so that it can step aside the moment you pick it up.

The app is game-independent. Game-specific behaviour lives in JSON profiles. The first built-in profile is **GTA VI**: the game's default PS5 scheme (per community guides) on familiar PC keys. Shift = run (L3), Space = jump, E = interact (△), C = crouch (○), F = melee (□), Q = cover (R1), Tab = weapon wheel (L1), CapsLock = Focus (L3+R3), M = map. It has 7 layers: on foot, aiming, sniper, driving, mini-games, menu, fine analog control.

## Features

- **Mouse aiming** from Raw Input (no Windows pointer acceleration). Mouse speed in inches/s is converted to stick deflection and does not depend on the mouse polling rate. Includes an averaging window, response curves (linear, power, exponential, draggable custom curve), anti-deadzone, max deflection, smoothing, jitter filter, optional acceleration, per-axis sensitivity, inversion, a context multiplier (e.g. ADS), a **saturation indicator** and **DPI calibration**.
- **Analog triggers and movement from keys**:
  - **fixed** value, with modifier variants (`Mouse` = 100 %, `Alt+Mouse` = 50 %, `Ctrl+Mouse` = 25 %, `Alt+Ctrl+Mouse` = 75 %)
  - **progressive** press (0 → 100 % over e.g. 800 ms)
  - **incremental** (wheel ±5 %)
  - **toggle** (0/25/50/75/100 %)
  - **reset**
  - walk modifier
  - ramped steering
- **Play page**: pick the game from tiles (GTA VI, GTA V, Generic or your own), switch modes with the number row (1 on foot, 2 driving, 3 sniper, 4 mini-games, 5 menu), see the key for every button on the controller picture, and double-click any button, stick or mode to re-bind it. The mouse settings for the current game are on the same page and are saved right away.
- **Layers**: base plus hold, toggle and number-row select layers, with inheritance and per-layer mouse settings. One key can press several buttons, e.g. `CapsLock` → L3 + R3 for Focus in GTA VI.
- **Coexistence with the DualSense**: Chiaki-ng merges both pads. AnyKBtoPS watches the DualSense read-only, with drift thresholds and hysteresis. When you use it, all virtual input is released, including persistent trigger values. Keyboard and mouse resume on your next deliberate key press or mouse movement.
- **Safety**:
  - capture is never started automatically, and works only while the Chiaki window has focus (global capture must be chosen explicitly)
  - `F8` toggles capture, `Ctrl+Alt+F12` is the emergency release
  - capture stops automatically on session lock and on sleep
  - the cursor is locked in the game window and mapped keys are hidden from other apps, only while capturing
- **UI**: live DualShock 4 view, click-to-bind editor with conflict warnings, mouse curve editor, trigger editor, layer and profile management (import/export), diagnostics (loop rate, latency P50/P95/P99, missed deadlines, CPU/RAM, all controllers, live DualSense values), system tray.

| Controller & bindings | Mouse aiming |
|---|---|
| ![Controller](docs/screenshots/2-controller.png) | ![Mouse](docs/screenshots/3-mouse.png) |
| **Triggers** | **Diagnostics** |
| ![Triggers](docs/screenshots/4-triggers.png) | ![Diagnostics](docs/screenshots/6-diagnostics.png) |

## Why the virtual pad is a DualShock 4 (not a DualSense)

1. ViGEmBus can only emulate a DualShock 4 or an Xbox 360 controller.
2. It makes no difference to the console. Chiaki-ng merges all pads and sends the result to the PS5 as Remote Play input, so the game sees a DualSense.
3. A fake DualSense would be **harmful**. Chiaki-ng sends adaptive-trigger effects and haptics only to devices with the DualSense VID/PID, so a fake one could pull that feedback away from your real pad.

The touchpad **click** is supported, because the DS4 has a touchpad button too. Touch coordinates and swipes are not emulated yet. You can switch the virtual pad to Xbox 360 in the profile settings.

## Install and run

1. Windows 10/11 x64.
2. Install the **ViGEmBus 1.22.0** driver yourself from the [official release](https://github.com/nefarius/ViGEmBus/releases/tag/v1.22.0). Check its signature first (see [SECURITY.md](docs/SECURITY.md#driver)). AnyKBtoPS never installs drivers.
3. Build and run (needs the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)):

```powershell
dotnet run --project src/InputBridge.App -c Release
```

   Or install it for your user, with Desktop and Start menu shortcuts (no admin rights, nothing added to Windows startup):

```powershell
.\scripts\Install-AnyKBtoPS.ps1 -Launch
```

   This publishes to `%LOCALAPPDATA%\Programs\AnyKBtoPS`. Run it again after pulling changes to update; your profiles in its `data\` folder are kept. To uninstall, delete that folder and the two shortcuts.

4. Start Chiaki-ng (1.10.0 or newer), connect to the console, focus its window and press **F8**.

Profiles and settings are stored in `data\` next to the executable (portable). If that folder is not writable, they go to `%LOCALAPPDATA%\AnyKBtoPS`.

## Build and test

```powershell
dotnet build AnyKBtoPS.slnx -c Release
dotnet test --solution AnyKBtoPS.slnx -c Release
```

## Project layout

| Project | Role |
|---|---|
| `InputBridge.Core` | Controller state, quantization, backend interfaces, input frames, latency histogram |
| `InputBridge.Analog` | Response curves, mouse-to-stick pipeline |
| `InputBridge.Profiles` | JSON profiles, defaults, validation, migration, atomic storage |
| `InputBridge.Mapping` | Layers, modifiers, analog modes → controller state |
| `InputBridge.Input` | Raw Input, low-level hooks while capture is on, hotkeys, focus, lock/sleep notices |
| `InputBridge.Coexistence` | Read-only controller listing, DualSense report parsing, activity monitor |
| `InputBridge.Controllers` | 250 Hz loop on a high-resolution timer, arbitration, telemetry |
| `InputBridge.Backend.ViGEm` | Virtual DS4 / X360 through ViGEmBus |
| `InputBridge.App` | WPF desktop app (Fluent dark theme, tray) |
| `InputBridge.PoC` | Console probe for hardware tests |

## Documentation

[Specification](docs/SPECIFICATION.md) · [Architecture & decisions](docs/ARCHITECTURE.md) · [Controller coexistence](docs/CONTROLLER-COEXISTENCE.md) · [Hardware test plan](docs/PHASE0-TEST-PLAN.md) · [Security](docs/SECURITY.md) · [Dependencies](docs/DEPENDENCIES.md) · [Compatibility](docs/COMPATIBILITY.md) · [Performance](docs/PERFORMANCE.md) · [Calibration](docs/CALIBRATION.md) · [AGENTS.md](AGENTS.md)

## Status

Everything above is implemented. Verified on real hardware (Windows 11, unmodified Chiaki-ng 1.10.1, PS5):

- keyboard and mouse control the game
- DualSense haptics and adaptive triggers keep working next to the virtual controller

Not verified yet: DualSense gyro next to the virtual controller, and older Windows versions. Every result, including reports from users, is in [COMPATIBILITY.md](docs/COMPATIBILITY.md). Reports from other setups are welcome as [issues](https://github.com/davidmcarati/AnyKBtoPS/issues).

## License

[MIT](LICENSE). AnyKBtoPS is not affiliated with Sony Interactive Entertainment, Microsoft, Rockstar Games or the Chiaki-ng project. "PlayStation", "DualSense" and "DualShock" are trademarks of Sony Interactive Entertainment.
