# AGENTS.md

Rules for anyone changing this repository, human or coding agent. The full requirements are in [docs/SPECIFICATION.md](docs/SPECIFICATION.md). Where this file is stricter, it wins.

## Current phase

**Phase 0: technical proof of concept.** Do not add Raw Input capture, mapping, profiles, WPF or packaging until the Phase 0 gate in [docs/PHASE0-TEST-PLAN.md](docs/PHASE0-TEST-PLAN.md) has recorded results.

## Build and test

```powershell
dotnet build AnyKBtoPS.slnx -c Release     # warnings are errors
dotnet test --solution AnyKBtoPS.slnx -c Release
```

Tests use xUnit v3 on Microsoft.Testing.Platform (`global.json` → `test.runner`).

## Hard rules

1. **Physical controllers are read-only.** Open HID devices only with access mask `0` (see `InputBridge.Coexistence`). Never take exclusive access, never filter or hide devices (no HidHide), never write output reports to a physical pad.
2. **Never impersonate a DualSense.** Virtual devices must not use VID/PID `054C:0CE6` or `054C:0DF2`; Chiaki-ng would route trigger effects and haptics to them.
3. **Neutral is the safe state.** Every path that stops input (disconnect, dispose, emergency release, errors, capture off) must end with a neutral report. Go through `VirtualControllerSession`, not `IVirtualController` directly.
4. **Core stays clean.** `InputBridge.Core` must not reference Windows APIs, WPF or any backend package.
5. **Float until the edge.** Analog values stay normalized floats; only `AxisQuantizer` (or a backend) converts them to report integers.
6. **No unsupported features faked.** If a backend cannot represent something, declare it in `ControllerCapabilities` and mask it out.
7. **Security (spec §14).** No network, no telemetry, no elevation, no injection, no other-process memory access, no driver installation, no startup registration, and no logging of raw keys or typed text.
8. **Dependencies.** Add versions only in `Directory.Packages.props`, commit the updated `packages.lock.json`, and document the package in `docs/DEPENDENCIES.md` (purpose, license, network and privilege behaviour).
9. **No invented APIs, no invented results.** Check library APIs against their source or docs. Never mark a hardware test as passed unless someone observed it.

## When you fix a defect

Find the root cause, fix it, and add a regression test. Add an analyzer rule if one applies. Then add a **specific, enforceable** preventive rule to the list below. Only add rules for defects that actually happened.

## Preventive rules from real defects

- **PR-1 (2026-12-05):** xUnit `InlineData(-0f)` and `InlineData(0f)` count as duplicates (`xUnit1025`). Test negative zero in a separate `[Fact]`.
- **PR-2 (2026-12-05):** On .NET 10, `dotnet test` with xUnit v3 needs `global.json` → `"test": { "runner": "Microsoft.Testing.Platform" }`. Run it as `dotnet test --solution …`.
- **PR-4 (2026-12-05):** Do not set `IsAotCompatible`/`IsTrimmable`/`PublishAot` in libraries without pinning the SDK: they add an implicit `Microsoft.NET.ILLink.Tasks` reference versioned to the SDK's runtime patch, which breaks locked-mode restore (NU1004) when CI installs a different SDK. `global.json` pins the exact SDK (`rollForward: latestPatch`).
- **PR-3 (2026-12-05):** Do not set `SupportedOSPlatformVersion` higher than the TFM's platform version (NETSDK1135). Use plain `net10.0-windows` unless a versioned TFM is really required.
