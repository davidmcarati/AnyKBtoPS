# AGENTS.md

Rules for anyone changing this repository, human or coding agent. The full requirements are in [docs/SPECIFICATION.md](docs/SPECIFICATION.md). Where this file is stricter, it wins.

## Current phase

The full application (phases 1–3) is implemented at the owner's request (ADR-007). **The hardware tests in [docs/PHASE0-TEST-PLAN.md](docs/PHASE0-TEST-PLAN.md) are still mandatory.** Do not claim Chiaki-ng / PS5 / DualSense compatibility until results are recorded in docs/COMPATIBILITY.md.

## Build and test

```powershell
dotnet build AnyKBtoPS.slnx -c Release     # warnings are errors
dotnet test --solution AnyKBtoPS.slnx -c Release
```

Tests use xUnit v3 on Microsoft.Testing.Platform (`global.json` → `test.runner`).

## Hard rules

1. **Physical controllers are read-only.** Open HID devices only with access mask `0` (see `InputBridge.Coexistence`). Never take exclusive access, never filter or hide devices (no HidHide), never write output reports to a physical pad.
2. **Never impersonate a DualSense.** Virtual devices must not use VID/PID `054C:0CE6` or `054C:0DF2`; Chiaki-ng would route trigger effects and haptics to them.
3. **Hooks only while armed.** Low-level keyboard/mouse hooks exist only between arm and disarm (ADR-008). Hook callbacks must stay trivial: no allocation, no I/O, no locks beyond the key table.
4. **Neutral is the safe state.** Every path that stops input (disconnect, dispose, emergency release, errors, capture off) must end with a neutral report. Go through `VirtualControllerSession`, not `IVirtualController` directly.
5. **Pure libraries stay pure.** `Core`, `Analog`, `Profiles` and `Mapping` target `net10.0` and must not reference Windows APIs, WPF or any backend package.
6. **Float until the edge.** Analog values stay normalized floats; only `AxisQuantizer` (or a backend) converts them to report integers.
7. **No unsupported features faked.** If a backend cannot represent something, declare it in `ControllerCapabilities` and mask it out.
8. **Security (spec §14).** No network, no telemetry, no elevation, no injection, no other-process memory access, no driver installation, no startup registration, and no logging of raw keys or typed text.
9. **Dependencies.** Add versions only in `Directory.Packages.props`, commit the updated `packages.lock.json`, and document the package in `docs/DEPENDENCIES.md` (purpose, license, network and privilege behaviour).
10. **No invented APIs, no invented results.** Check library APIs against their source or docs. Never mark a hardware test as passed unless someone observed it.

## When you fix a defect

Find the root cause, fix it, and add a regression test. Add an analyzer rule if one applies. Then add a **specific, enforceable** preventive rule to the list below. Only add rules for defects that actually happened.

## Preventive rules from real defects

- **PR-1 (2026-12-05):** xUnit `InlineData(-0f)` and `InlineData(0f)` count as duplicates (`xUnit1025`). Test negative zero in a separate `[Fact]`.
- **PR-2 (2026-12-05):** On .NET 10, `dotnet test` with xUnit v3 needs `global.json` → `"test": { "runner": "Microsoft.Testing.Platform" }`. Run it as `dotnet test --solution …`.
- **PR-4 (2026-12-05):** Do not set `IsAotCompatible`/`IsTrimmable`/`PublishAot` in libraries without pinning the SDK: they add an implicit `Microsoft.NET.ILLink.Tasks` reference versioned to the SDK's runtime patch, which breaks locked-mode restore (NU1004) when CI installs a different SDK. `global.json` pins the exact SDK (`rollForward: latestPatch`).
- **PR-5 (2026-12-05):** WPF raises `ValueChanged`/`SelectionChanged` while `InitializeComponent()` is still creating controls, so the app crashed with a NullReferenceException in a settings handler. Page fields that guard handlers start as `_loading = true` and are cleared only after initialization.
- **PR-6 (2026-12-05):** `System.Windows.Data.Binding` and `InputBridge.Profiles.Binding` collide in WPF code. Use the alias `using Binding = InputBridge.Profiles.Binding;`.
- **PR-7 (2026-12-05):** The window silently hid itself in the tray on close/minimize, and the owner thought the app had crashed. Every hide-to-tray path goes through `MainWindow.HideToTray()`, which shows a notification. Starting the exe again restores the running instance (named event `AnyKBtoPS.ShowWindow`) instead of showing an error.
- **PR-8 (2026-12-05):** A Bluetooth DualSense in simple mode (report 0x01) keeps a report counter in bits 2..7 of byte 7. The parser read bit 2 as "mute", the pad looked permanently "in use", and the virtual pad was kept neutral. Every report layout gets a regression test built from **real captured bytes** (`AnyKBtoPS.Probe --dump-dualsense`). A pad counts as connected only while reports are arriving.
- **PR-9 (2026-12-05):** The cursor clip was a 40×40 box, so the visible cursor jittered in the middle of the game. In global mode, capture also locked the cursor inside AnyKBtoPS's own window. Now the cursor is pinned to 1 px and hidden under an invisible non-activating window, and capture is never effective while AnyKBtoPS itself has focus.
- **PR-10 (2026-12-05):** Slow mouse movement made the camera jerk. With a fixed 8 ms window, ticks with 0 counts flipped the output between 0 and the anti-deadzone. The velocity window now grows (up to 50 ms) until it holds at least 4 counts. Regression test: `Slow_movement_does_not_flicker_to_zero`.
- **PR-11 (2026-12-29):** A key pressed and released between two update ticks was lost, because the buffer only kept the current level. Any hand-off from the input thread to the update loop must latch presses until the loop has read them, and `InputFrame.Time` must be set before `ReadInto`. Regression test: `Tap_shorter_than_one_tick_is_not_lost`.
- **PR-12 (2026-12-29):** README still said PS5 gameplay was unverified weeks after COMPATIBILITY.md recorded it. When you add a hardware result to COMPATIBILITY.md, update the README "Status" section in the same commit.
- **PR-13 (2026-12-29):** `Install-AnyKBtoPS.ps1` failed under `powershell -File`: Windows PowerShell 5.1 leaves `$PSScriptRoot` empty in parameter defaults. Use it only in the script body, and test scripts both with `&` and with `powershell -File`.
- **PR-14 (2026-12-29):** Alt+Tab was swallowed while capture was effective, so a user could not leave the game with it. Which keys may be blocked is decided only in `KeyBlocker`; Windows keys, Alt and Alt+Tab must always pass. Regression test: `Alt_tab_reaches_windows_while_capture_blocks_keys`.
- **PR-15 (2026-12-29):** Stretching short taps (PR-11) merged a fast double tap into one press. Any change to key timing must keep a visible release between two presses of one key. Regression test: `Fast_double_tap_shows_a_release_between_the_presses`.
- **PR-16 (2026-12-29):** After Alt+Tab back into the game, capture stayed off: the app trusted the window handle of `EVENT_SYSTEM_FOREGROUND`, and the last event belonged to the task switcher. Treat the event only as a hint, read `GetForegroundWindow()`, and check again on the timer. Test focus changes with a real Alt+Tab there and back.
- **PR-3 (2026-12-05):** Do not set `SupportedOSPlatformVersion` higher than the TFM's platform version (NETSDK1135). Use plain `net10.0-windows` unless a versioned TFM is really required.
