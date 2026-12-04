# AnyKBtoPS

Play PlayStation Remote Play / cloud play with **keyboard and mouse**, while your **physical DualSense stays connected and fully native**. You can pick the pad up at any moment, use its adaptive triggers and haptics, put it down and go back to keyboard and mouse. You never switch modes or reconnect.

AnyKBtoPS creates a **separate virtual game controller** on Windows. A remote play client such as the unmodified [Chiaki-ng](https://github.com/chiaki-ng/chiaki-ng) sees two controllers side by side:

```text
Path A:  Keyboard + Mouse ─► AnyKBtoPS ─► virtual controller ─┐
                                                              ├─► Chiaki-ng ─► PlayStation
Path B:  Physical DualSense ──────────────────────────────────┘   (direct, untouched)
```

The physical controller never passes through AnyKBtoPS. It is not hidden, wrapped, filtered or opened exclusively.

The app is game-independent. Game-specific behaviour lives in profiles only. GTA VI is the first planned calibrated profile.

> **Status: Phase 0, technical proof of concept.**
> There is no keyboard/mouse mapping yet. This phase answers one question first: can a virtual controller and a physical DualSense work together through unmodified Chiaki-ng with nothing lost on the DualSense? See [docs/PHASE0-TEST-PLAN.md](docs/PHASE0-TEST-PLAN.md).

## What is in Phase 0

| Piece | What it does |
|---|---|
| `InputBridge.Core` | Backend-independent controller state, neutral-state guarantees, quantization, backend interfaces |
| `InputBridge.Backend.ViGEm` | Virtual DualShock 4 / Xbox 360 through ViGEmBus |
| `InputBridge.Coexistence` | Read-only listing of HID game controllers. Each one is classified as physical USB, physical Bluetooth or ViGEm virtual. Devices are opened with **zero access rights**. |
| `AnyKBtoPS.Probe` (`src/InputBridge.PoC`) | Console probe. Connects the virtual pad, plays scripted button, trigger and stick tests, holds partial trigger values, performs an emergency release and shows what the host sends back. |
| `tests/InputBridge.UnitTests` | 64 unit tests: quantization, stick clamping, neutral and emergency-release guarantees, device classification |

## Requirements

- Windows 10/11 x64
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) to build
- **ViGEmBus driver**, installed by **you** from the official release: <https://github.com/nefarius/ViGEmBus/releases/tag/v1.22.0>
  ViGEmBus is retired upstream; read [docs/SECURITY.md](docs/SECURITY.md#driver) before installing. AnyKBtoPS never installs drivers.
- For the real test: a PlayStation with Remote Play, Chiaki-ng, and a DualSense

## Build and test

```powershell
dotnet build AnyKBtoPS.slnx -c Release
dotnet test --solution AnyKBtoPS.slnx -c Release
```

## Run the probe

```powershell
# Only list the driver status and the game controllers that are present (read-only)
dotnet run --project src/InputBridge.PoC -c Release -- --list

# Interactive probe with a virtual DualShock 4 (use --x360 for a virtual Xbox 360 pad)
dotnet run --project src/InputBridge.PoC -c Release
```

Probe keys (the console window must have focus):

| Key | Action |
|---|---|
| `c` / `d` | connect / disconnect the virtual controller (neutral is always sent first) |
| `l` | list game controllers (physical vs virtual) |
| `1` `2` `3` `4` `5` | button sweep, L2/R2 steps 10–100 %, left stick circle, right stick circle, D-pad sweep |
| `x` | tap Cross |
| `[` `]` / `;` `'` | lower / raise R2 or L2 by 5 % and hold it |
| `n` / `Esc` | emergency release: every button, stick and trigger back to neutral |
| `f` | feedback the host sent to the virtual pad (rumble / light bar counters) |
| `q` / `Ctrl+C` | quit: neutral, then unplug |

## Documentation

- [Specification](docs/SPECIFICATION.md): full requirements (v1.1)
- [Architecture and decision log](docs/ARCHITECTURE.md)
- [Controller coexistence](docs/CONTROLLER-COEXISTENCE.md): how Chiaki-ng merges controllers, and the known risks
- [Phase 0 manual test plan](docs/PHASE0-TEST-PLAN.md): hardware acceptance tests and a results table
- [Security](docs/SECURITY.md) · [Dependencies](docs/DEPENDENCIES.md) · [Compatibility](docs/COMPATIBILITY.md) · [Performance](docs/PERFORMANCE.md) · [Calibration](docs/CALIBRATION.md)
- [AGENTS.md](AGENTS.md): rules for contributors and coding agents

## Principles

Offline only. No telemetry. No admin rights. No injection. No reading or changing game or client memory. No hiding or exclusive capture of physical controllers. No silent driver installs. No raw keystroke logging.

## License

[MIT](LICENSE). Third-party components keep their own licenses; see [docs/DEPENDENCIES.md](docs/DEPENDENCIES.md).

AnyKBtoPS is not affiliated with Sony Interactive Entertainment, Microsoft, Rockstar Games or the Chiaki-ng project. "PlayStation", "DualSense" and "DualShock" are trademarks of Sony Interactive Entertainment.
