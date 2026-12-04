# Architecture

Status: **Phase 0 (proof of concept)**. This document describes what exists now and where the planned modules will go. It ends with the architectural decision log.

## Module map

```text
                    ┌──────────────────────────────┐
                    │ InputBridge.Core  (net10.0)  │  no Windows, no WPF, no backend
                    │  Controllers/  ControllerState, StickPosition, AxisQuantizer, …
                    │  Backends/     IVirtualControllerBackend, IVirtualController,
                    │                VirtualControllerSession (neutral guarantees)
                    └──────────────▲───────────────┘
              ┌────────────────────┼─────────────────────┐
┌─────────────┴──────────┐ ┌───────┴──────────────┐ ┌────┴─────────────────────────┐
│ Backend.ViGEm          │ │ Coexistence          │ │ (Phase 1+) Input, Mapping,   │
│ (net10.0-windows)      │ │ (net10.0-windows)    │ │ Analog, Profiles, App (WPF)  │
│ ViGEmBus DS4 / X360    │ │ read-only HID listing│ │                              │
└─────────────▲──────────┘ └───────▲──────────────┘ └──────────────────────────────┘
              └──────────┬─────────┘
             ┌───────────┴───────────┐
             │ InputBridge.PoC       │  console probe "AnyKBtoPS.Probe"
             └───────────────────────┘
```

Dependency rules, checked in code review and enforced by project references:

- `InputBridge.Core` references nothing. It has no Windows APIs, no WPF and no backend package.
- Only `InputBridge.Backend.*` projects reference a virtual-controller driver library.
- Only `InputBridge.Coexistence` touches physical-device APIs, and only in read-only mode.
- Applications (the probe now, WPF later) compose these modules. Libraries never reference applications.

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

## Planned modules (spec §4 and §15)

| Module | Phase | Notes |
|---|---|---|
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
