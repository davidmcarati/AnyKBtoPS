# Dependency inventory

Every dependency needs an entry here before it is added. Exact versions are pinned in `Directory.Packages.props`, and transitive packages are pinned through `packages.lock.json`.

## Runtime (shipped)

| Package | Version | Used by | Purpose | License | Source | Notes |
|---|---|---|---|---|---|---|
| `Nefarius.ViGEm.Client` | 1.21.256 | `InputBridge.Backend.ViGEm` | .NET client for the ViGEmBus driver. Creates the virtual DS4/X360 and submits reports. | MIT | [NuGet](https://www.nuget.org/packages/Nefarius.ViGEm.Client) · [source](https://github.com/nefarius/ViGEm.NET) | **Retired upstream**, last release 2023-02-05. Targets netstandard2.0. Bundles native `ViGEmClient.dll` (x86/x64) as embedded resources via Costura.Fody, extracted and loaded at runtime. No network code. |

## External system component (installed by the user, not shipped)

| Component | Version | Purpose | License | Source | Notes |
|---|---|---|---|---|---|
| ViGEmBus | 1.22.0 | Kernel-mode virtual gamepad bus | BSD-3-Clause | [GitHub release](https://github.com/nefarius/ViGEmBus/releases/tag/v1.22.0) | Retired upstream. See SECURITY.md#driver. |

## Build and test only (never shipped)

| Package | Version | Purpose | License |
|---|---|---|---|
| `Microsoft.NET.Test.Sdk` | 18.12.0 | Test host integration | MIT |
| `xunit.v3` | 4.0.4 | Unit test framework | Apache-2.0 |
| `xunit.runner.visualstudio` | 4.0.2 | IDE test discovery | Apache-2.0 |

## Evaluated, not adopted

| Candidate | Reason |
|---|---|
| HIDMaestro (MIT) | Installer adds a self-signed root certificate and needs admin rights. See ADR-003. |
| SDL3 bindings (`ppy.SDL3-CS` MIT, `SDL3-CS` Zlib, flibitijibibo SDL3-CS zlib) | Not needed in Phase 0: Chiaki-ng's own merge may make physical activity monitoring unnecessary. Re-evaluate after the Phase 0 gate. |
