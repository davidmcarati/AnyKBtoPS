# Architecture

Status: **functional application** (phases 1–3 implemented; hardware/gameplay verification pending). This document describes the modules, the runtime data flow and the architectural decision log.

## Module map

```text
                         InputBridge.Core (net10.0)  ── no Windows / WPF / backend
                         ControllerState, AxisQuantizer, backend interfaces,
                         InputFrame + InputStateBuffer, LatencyHistogram
                                   ▲
        ┌──────────────┬───────────┼──────────────┬───────────────────────┐
  Analog (net10.0)  Profiles (net10.0)  Backend.ViGEm      Coexistence (windows)
  curves, mouse→    model, JSON,        DS4 / X360         HID listing (access 0),
  stick pipeline    validation, store                      DualSense parser + monitor
        ▲              ▲                     ▲                       ▲
        └──── Mapping (net10.0) ─────┐       │                       │
              layers, modifiers,     │       │     Input (windows)   │
              analog modes           │       │     Raw Input, hooks, │
                                     ▼       │     hotkeys, focus    │
                           Controllers (windows): BridgeEngine ◄─────┘
                           250 Hz loop, arbitration, telemetry
                                     ▲
                           App (WPF)  ·  PoC (console probe)
```

Dependency rules (enforced by project references):

- `Core`, `Analog`, `Profiles` and `Mapping` target plain `net10.0`: no Windows APIs, no WPF, no backend. They are fully unit-testable.
- Only `Backend.*` references a virtual-controller library.
- Only `Coexistence` touches physical controllers, read-only.
- Only `Input` installs hooks or registers Raw Input.
- `App` and `PoC` compose; libraries never reference applications.

## Runtime data flow

```text
input thread (STA, message loop)          loop thread (250 Hz, high-res waitable timer)
  WM_INPUT (raw mouse)  ──► InputStateBuffer ──► ReadInto(frame)   (deltas consumed once)
  LL hooks (keys/buttons, only while armed) ┘        │
  hotkeys, focus, lock/suspend                       ▼
                                             MappingEngine.Evaluate(frame)
DualSense monitor (async HID reads) ──► AnyActive ─► arbitration ──► Submit if changed
                                                                       │
UI thread (30 Hz) ◄── Snapshot() ◄──────────── telemetry ◄─────────────┘
```

- The hot path (`ReadInto` → `Evaluate` → `Submit`) allocates nothing per tick. Profiles are compiled to arrays when they are applied.
- The UI never touches the loop: it polls `Snapshot()` at 15/30/60 Hz. Profile edits are validated, compiled on the UI thread and swapped in at the next tick.
## Data model

- **`ControllerState`** is an immutable value type holding a full controller snapshot: buttons, D-pad, two `StickPosition`s and two triggers. Analog values are normalized `float`s: sticks in [-1, 1] with Y positive up, triggers in [0, 1]. Non-finite values are sanitized to neutral.
- **`StickPosition.Create`** clamps the vector to the unit circle, so diagonals can never exceed full deflection.
- **`AxisQuantizer`** is the only float-to-integer boundary. It produces the DS4 byte axes (center 128, Y inverted), trigger bytes (0..255) and XInput shorts.
- **`ControllerCapabilities`** lets each backend declare what it can represent. `ControllerState.MaskTo` strips anything unsupported, so nothing is silently faked.

## Neutral-state guarantees (`VirtualControllerSession`)

| Event | Guarantee | Test |
|---|---|---|
| Connect | the first report is neutral | `Connect_immediately_reports_neutral` |
| Emergency release | `Neutralize()` sends a neutral report | `Neutralize_releases_everything` |
| Disconnect | neutral is sent, then the device is unplugged | `Disconnect_sends_neutral_before_unplugging` |
| Dispose / process exit | neutral, unplug, dispose; best-effort even if the driver throws | `Dispose_still_unplugs_when_driver_fails` |
| Repeated cycles | every connection starts and ends neutral | `Repeated_connect_cycles_always_start_neutral` |
| Submit while disconnected | ignored | `Submit_while_disconnected_is_ignored` |

The probe also hooks `ProcessExit`, `UnhandledException` and `Ctrl+C`. A hard kill (Task Manager, crash in native code) skips managed cleanup. In that case the driver removes the virtual device when its handle closes; see the Phase 0 test plan step P0-14.

## Physical controller observation (`InputBridge.Coexistence`)

`HidControllerEnumerator` lists HID collections with usage page Generic Desktop and usage Joystick or Gamepad. Each device:

1. is opened with `CreateFile(path, desiredAccess: 0, FILE_SHARE_READ | FILE_SHARE_WRITE, …)`. That is a query-only handle: it cannot read input reports, write output reports, or block other openers.
2. is queried for VID, PID, product string and HID caps.
3. is classified by walking its PnP ancestry with `CM_Get_Parent`. If any ancestor is served by the `ViGEmBus` service, the device is **virtual**. Otherwise a `BTH…` or HID-over-Bluetooth ancestor means **Bluetooth**, and a `USB\…` ancestor means **USB**.

VID/PID is deliberately **not** used to decide virtual vs physical, because the virtual DS4 uses Sony's real VID/PID `054C:05C4`.

---|---|---|
| `InputBridge.Input` | 1 | Raw Input keyboard/mouse; hooks only while capture is active |
| `InputBridge.Mapping` | 1–2 | layers, modifiers, deterministic binding evaluation |
| `InputBridge.Analog` | 1–2 | mouse-to-stick, digital-to-analog, curves |
| `InputBridge.Controllers` | 1 | update loop (250 Hz default), arbitration hook-up |
| `InputBridge.Profiles` | 1 | versioned JSON, atomic writes, migration |
| `InputBridge.App` | 3 | WPF / MVVM |
| `InputBridge.Benchmarks` | 1+ | BenchmarkDotNet + runtime latency histograms |

These projects are **not** created yet. Empty placeholder projects would add noise without adding any guarantees.

---

## Architectural decision log

### ADR-001: Phase 0 builds only what the coexistence gate needs
*Accepted, 2026-12-05.* The spec makes native DualSense coexistence a hard gate (§19, Phase 0). Phase 0 ships: core state and neutral rules, one backend, read-only controller listing, and a console probe. It does not include Raw Input, mapping, profiles or WPF.

### ADR-002: ViGEmBus is the initial backend despite being retired
*Accepted with conditions, 2026-12-05.*
Facts, verified on 2026-12-05:
- The ViGEmBus repository is archived and its README says "THIS PROJECT HAS BEEN RETIRED". The final release is v1.22.0 (2023-11-02), BSD-3-Clause.
- The ViGEm.NET client is also retired. The NuGet package `Nefarius.ViGEm.Client` 1.21.256 (2023-02-05) is MIT and netstandard2.0, and it bundles native `ViGEmClient.dll` via Costura.
- No CVEs or GitHub security advisories were found for ViGEmBus. That is an absence of evidence, not proof of safety.
- The old built-in updater contacted a domain the author no longer controls. v1.22.0 removed the updater. **Only v1.22.0 should be installed.**

Why ViGEmBus anyway: it is the only widely deployed, Microsoft-signed (to be verified per P0-0) virtual gamepad bus that is installed by its own official installer and needs no extra trust changes. It is also the backend Chiaki-ng users already run, per issue #753.

Conditions:
1. Every ViGEm call goes through `IVirtualControllerBackend`, so the backend can be replaced.
2. Before Phase 1, the installer signature must be checked by hand and recorded in COMPATIBILITY.md.
3. The backend must be re-evaluated if a Windows update breaks it or a vulnerability is published.

### ADR-003: HIDMaestro is rejected for now
*Accepted, 2026-12-05.* HIDMaestro (MIT, user-mode UMDF2 driver, .NET 10 SDK, first release 2026-04) is technically attractive: it offers DualSense profiles and has no kernel driver. But its installer **creates a self-signed certificate and adds it to the machine's Trusted Root and Trusted Publishers stores**, and it requires admin rights. That is a system-wide trust change, which conflicts with spec §14 (no modification of Windows security policies, and the driver must come from a verified, documented origin). It will be revisited if it ships with a properly signed driver.

### ADR-004: feedback uses the deprecated DS4 event for Phase 0 diagnostics
*Accepted, 2026-12-05.* `IDualShock4Controller.FeedbackReceived` is marked `[Obsolete]` upstream in favour of `AwaitRawOutputReport()`, which needs a dedicated blocking thread and raw report parsing. Phase 0 only needs to know whether the host sends rumble or light-bar data to the virtual pad, so the event (with `#pragma warning disable CS0618`, scoped to two lines) is enough. Phase 1 must switch to `AwaitRawOutputReport` if feedback becomes functional.

### ADR-005: DS4 is the default target, X360 is a first-class alternative
*Accepted, 2026-12-05.* Code reading suggests the virtual DS4 may compete with the DualSense for **motion data** in Chiaki-ng (see CONTROLLER-COEXISTENCE.md, risk R1). An Xbox 360 virtual pad has no motion sensors and cannot do that. The probe therefore supports `--x360` from day one, and Phase 0 tests both types. The production default will be chosen from measured results, not assumed.

### ADR-006: build hygiene
*Accepted, 2026-12-05.* The build uses central package management with transitive pinning, NuGet lock files (locked mode in CI), NuGet audit at all severities, deterministic builds with path mapping, warnings as errors, and `latest-recommended` analyzers. These settings support spec §14.2 and §14.3.

### ADR-007: Phases 1–3 implemented before the hardware gate was signed off
*Accepted, 2026-12-05, at the project owner's request.* The owner asked for the complete application instead of stopping at Phase 0. The Phase 0 hardware test plan stays mandatory and the results go to COMPATIBILITY.md. Nothing is claimed as working with Chiaki-ng, the PS5 or the DualSense until it is recorded there.

### ADR-008: keyboard via low-level hooks only while armed; mouse motion via Raw Input
*Accepted, 2026-12-05.* Raw Input gives unaccelerated mouse deltas (spec §6). Keys and mouse buttons come from `WH_KEYBOARD_LL` / `WH_MOUSE_LL`, because the hooks are needed anyway to keep mapped input away from Chiaki-ng's own keyboard and mouse-touch controls (spec §11). The rules:
- hooks are installed only while capture is armed and removed on disarm, emergency release, session lock and suspend
- the callbacks only update a lock-free key table and decide pass/block
- injected input is ignored, except keyboard input when the profile opts in (ADR-012)
- the Windows key is never blocked, and neither are Alt and Alt+Tab, so the user can always leave the game (`KeyBlocker`). Alt still works as a game key; Tab goes to the controller only while Alt is up. AnyKBtoPS does not re-send blocked keys, because it never injects input
- a key-up is blocked only if its key-down was blocked, so other apps never see a stuck key
- the foreground window is always read with `GetForegroundWindow` (on the foreground event and every 250 ms while armed), never taken from the event: after Alt+Tab the events can end with the task switcher
- hotkeys are detected inside the hook while armed (otherwise `RegisterHotKey`), so they work even while other keys are suppressed

### ADR-009: arbitration on top of Chiaki-ng's merge
*Accepted, 2026-12-05.* Chiaki-ng ORs the buttons and takes max/largest-magnitude values (CONTROLLER-COEXISTENCE.md), so a neutral virtual pad never masks the DualSense. Arbitration handles only what the merge cannot:
- held virtual keys, and persistent incremental or toggle trigger values, would mask lower physical values
- so when the DualSense is used deliberately (threshold + hysteresis + any button), the virtual output goes neutral and persistent states are cleared
- keyboard/mouse resume after the pad has been idle for `ReleaseHoldMs` *and* the next deliberate keyboard or mouse action

The DualSense is read through a shared GENERIC_READ handle (each HID reader gets its own copy of every report; nothing is consumed), and the device is never written to.

### ADR-010: one input may drive several outputs
*Accepted, 2026-12-05.* Games use button chords (GTA V special ability = L3 + R3). Among the bindings of one input, the most specific *matching modifier set* wins, and every binding with exactly that set fires together. Duplicate bindings with the same action are reported by `ProfileAnalyzer`.

### ADR-011: WPF Fluent theme, no UI packages
*Accepted, 2026-12-05.* The UI uses WPF's built-in `ThemeMode="Dark"` (Fluent; the API is marked experimental, so WPF0001 is suppressed) and two custom-drawn controls (`ControllerVisual`, `CurveVisual`). No MVVM or UI toolkit packages are used. The tray icon uses WinForms' `NotifyIcon` from the shared framework.

### ADR-012: injected keyboard input is opt-in, short taps are stretched
*Accepted, 2026-12-29* ([issue 1](https://github.com/davidmcarati/AnyKBtoPS/issues/1)). AutoHotkey, on-screen keyboards and assistive tools send keys with `SendInput`, which the hook ignored without exception.
- `CaptureSettings.AcceptInjectedKeyboard` (per profile, **off by default**) lets them through. The cost is that any program running as the user can then press controller buttons while capture is effective. Injected mouse input stays ignored.
- Turning the option off releases all keys, because the key-up of an injected key would no longer be seen.
- `VK_PACKET` events (text, not keys) are not mapped. They carry a character instead of a key, and mapping characters would need a second binding model.
- `InputStateBuffer` latches every press until the update loop has seen it and keeps it visible for at least 20 ms, a little more than one 60 fps frame. A release stays visible for at least 20 ms too, so a fast double tap is two presses. Presses of one key are counted and up to 3 wait their turn; one key can therefore show at most about 25 presses per second, and the rest of a longer burst is dropped. Emergency release and disarm are not delayed by this.
