# Security

AnyKBtoPS is meant to run on a developer workstation that may hold sensitive credentials. Security is a primary requirement (spec §14).

## What the Phase 0 binaries do

| Behaviour | Detail |
|---|---|
| Network | **None.** No sockets, HTTP clients, update checks or telemetry. No package in the dependency graph is used for networking. |
| Privileges | Runs as the normal user (`asInvoker` manifest). Never requests elevation. |
| Files read | `HKLM\SYSTEM\CurrentControlSet\Services\ViGEmBus\ImagePath` (read-only), then the version resource of that driver file. |
| Files written | None. Nothing is logged to disk. |
| Registry written | None. |
| Child processes | None. |
| Devices opened | (1) The ViGEmBus control device, through ViGEm.NET, to create and remove the virtual pad. (2) HID game controllers, opened with **access mask 0** (query-only): VID/PID, product string, HID caps, PnP parents. |
| Keyboard/mouse | **Not captured** in Phase 0. The probe reads keys only from its own console window (`Console.ReadKey`). |
| Startup registration | None. |

## Windows APIs used

- `setupapi.dll`: `SetupDiGetClassDevsW`, `SetupDiEnumDeviceInterfaces`, `SetupDiGetDeviceInterfaceDetailW`, `SetupDiDestroyDeviceInfoList`
- `cfgmgr32.dll`: `CM_Get_Parent`, `CM_Get_Device_IDW`, `CM_Get_DevNode_Registry_PropertyW` (`CM_DRP_SERVICE`)
- `hid.dll`: `HidD_GetHidGuid`, `HidD_GetAttributes`, `HidD_GetProductString`, `HidD_GetPreparsedData`, `HidD_FreePreparsedData`, `HidP_GetCaps`
- `kernel32.dll`: `CreateFileW` with `dwDesiredAccess = 0`
- `ViGEmClient.dll` (bundled in the NuGet package): `vigem_alloc`, `vigem_connect`, `vigem_target_*`

All of these are documented user-mode APIs. No undocumented or kernel APIs are used.

## Driver

- AnyKBtoPS **never** installs, updates or configures drivers. It **never** asks you to disable driver signature enforcement or antivirus.
- ViGEmBus is **retired upstream** (README: "THIS PROJECT HAS BEEN RETIRED"). The final release is **v1.22.0**, which removed the old updater. Older ViGEmBus updaters contact `updates.vigem.org`, a domain the author no longer controls ([end-of-life statement](https://docs.nefarius.at/projects/ViGEm/End-of-Life/)). **If an older ViGEmBus is installed, upgrade to 1.22.0.**
- Before installing, verify the installer signature and hash (see PHASE0-TEST-PLAN.md, P0-0) and record the result in COMPATIBILITY.md.
- No CVEs or GitHub security advisories for ViGEmBus were found on 2026-12-05. That is not proof of safety. A kernel-mode driver always increases attack surface. Uninstall it (Settings → Apps → "ViGEm Bus Driver") when you no longer need it.
- HIDMaestro was evaluated and rejected for now because its installer adds a self-signed certificate to the machine's Trusted Root store (ARCHITECTURE.md, ADR-003).

## Explicitly prohibited in this codebase

DLL/process injection; reading or writing other processes' memory; anti-debugging; sandbox detection; obfuscation; packers; downloading or executing code; silent driver installation; privilege escalation; changing antivirus or security policy; startup registration without an explicit user request; logging raw keystrokes, typed text or credentials; hiding or exclusively opening physical controllers; intercepting network or Remote Play traffic.

## Reporting a vulnerability

Please open a GitHub security advisory ("Report a vulnerability" on the repository's Security tab) rather than a public issue.

## Release transparency (planned, Phase 4)

SHA-256 checksums, SBOM (CycloneDX), source commit id, build configuration and dependency versions will be published with every release. Builds are deterministic (`Deterministic`, `PathMap`, `ContinuousIntegrationBuild` in CI). Dependencies are pinned through lock files.
