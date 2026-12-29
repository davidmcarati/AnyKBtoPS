# Security

AnyKBtoPS is meant to run on a developer workstation that may hold sensitive credentials. Security is a primary requirement (spec §14).

## What the application does

| Behaviour | Detail |
|---|---|
| Network | **None.** No sockets, HTTP clients, update checks or telemetry. No package is used for networking. |
| Privileges | Runs as the normal user (`asInvoker`). Never requests elevation. |
| Files written | Only `data\profiles\*.json` and `data\settings.json` next to the exe (or `%LOCALAPPDATA%\AnyKBtoPS`). Writes are atomic (temp file + rename). Corrupt files are renamed `*.corrupt-<time>`. Import/Export only touch the file the user picks. |
| Files read | The above, plus the ViGEmBus service `ImagePath` (registry, read-only) and that driver file's version resource. |
| Registry written | None. No startup registration. |
| Child processes | None. |
| Keyboard | `WH_KEYBOARD_LL` is installed **only while capture is armed** (F8 or the button), never automatically. The callback updates an in-memory key table and decides pass/block. Keys are blocked only while capture is *effective* (target window focused, or global mode chosen explicitly). The Windows key, Alt and Alt+Tab are never blocked. Ctrl+Alt+Del cannot be hooked. Keys injected by other programs are ignored unless the profile option `AcceptInjectedKeyboard` is turned on (off by default); with it on, any program running as the user can press controller buttons while capture is effective. AnyKBtoPS itself never injects input. |
| Mouse | Raw Input (relative motion only) while armed, or while the Mouse page shows statistics. `WH_MOUSE_LL` only while armed, for buttons and wheel. Pointer movement is never blocked. The cursor is clipped to the game window only while capture is effective, and released on disarm, focus loss, lock and suspend. |
| Keystroke data | Never logged, never written, never sent. The diagnostics log holds state changes only ("Capture armed"). Statistics are aggregate counts. |
| Physical DualSense | Listed with access mask 0. Its input reports are read through a **shared, read-only** handle to detect use. Each HID reader gets its own copy of every report, so nothing is consumed. Nothing is ever written to it, and it is never hidden or opened exclusively. |
| Virtual controller | Created through ViGEmBus. Feedback the host sends to it (rumble/LED) is counted and discarded, never forwarded. |
| Other processes | Only the foreground window's process **name** is read (`QueryFullProcessImageNameW`, limited-query access) to decide target focus. No memory access, no injection. |
| Session lock / sleep | Capture is disarmed, the cursor is released, the virtual pad is set to neutral. |

## Windows APIs used

- Input: `RegisterRawInputDevices`, `GetRawInputData`, `SetWindowsHookExW` (`WH_KEYBOARD_LL`, `WH_MOUSE_LL`), `CallNextHookEx`, `UnhookWindowsHookEx`, `RegisterHotKey`, `SetWinEventHook(EVENT_SYSTEM_FOREGROUND)`, `GetForegroundWindow`, `GetWindowThreadProcessId`, `OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION)`, `QueryFullProcessImageNameW`, `ClipCursor`, `WTSRegisterSessionNotification`, `WM_POWERBROADCAST`
- Timing: `CreateWaitableTimerExW(CREATE_WAITABLE_TIMER_HIGH_RESOLUTION)`, `SetWaitableTimer`, `WaitForSingleObject`
- Devices: `SetupDi*`, `CM_Get_Parent`, `CM_Get_Device_IDW`, `CM_Get_DevNode_Registry_PropertyW`, `HidD_*`, `HidP_GetCaps`, `CreateFileW` (access 0 for listing, `GENERIC_READ` + full sharing for DualSense monitoring), `ReadFile` (overlapped)
- `ViGEmClient.dll` from the NuGet package

All of these are documented user-mode APIs.

## Driver

- AnyKBtoPS **never** installs, updates or configures drivers. It **never** asks you to disable driver signature enforcement or antivirus.
- ViGEmBus is **retired upstream** (README: "THIS PROJECT HAS BEEN RETIRED"). The final release is **v1.22.0**, which removed the old updater. Older ViGEmBus updaters contact `updates.vigem.org`, a domain the author no longer controls ([end-of-life statement](https://docs.nefarius.at/projects/ViGEm/End-of-Life/)). **If an older ViGEmBus is installed, upgrade to 1.22.0.**
- Before installing, verify the installer signature and hash (see PHASE0-TEST-PLAN.md, P0-0). The result for this repository's reference machine is recorded in COMPATIBILITY.md: signature **Valid**, signer "Nefarius Software Solutions e.U." (DigiCert EV code signing), SHA-256 `89220A7865076B342892F98865F3499FB7C4CFD673159E89D352C360FD014C6A`.
- No CVEs or GitHub security advisories for ViGEmBus were found on 2026-12-05. That is not proof of safety. A kernel-mode driver always increases attack surface. Uninstall it (Settings → Apps → "ViGEm Bus Driver") when you no longer need it.
- HIDMaestro was evaluated and rejected for now because its installer adds a self-signed certificate to the machine's Trusted Root store (ARCHITECTURE.md, ADR-003).

## Explicitly prohibited in this codebase

DLL/process injection; reading or writing other processes' memory; hooks while capture is not armed; anti-debugging; sandbox detection; obfuscation; packers; downloading or executing code; silent driver installation; privilege escalation; changing antivirus or security policy; startup registration without an explicit user request; logging raw keystrokes, typed text or credentials; hiding or exclusively opening physical controllers; intercepting network or Remote Play traffic.

## Reporting a vulnerability

Please open a GitHub security advisory ("Report a vulnerability" on the repository's Security tab) rather than a public issue.

## Release transparency (planned, Phase 4)

SHA-256 checksums, SBOM (CycloneDX), source commit id, build configuration and dependency versions will be published with every release. Builds are deterministic (`Deterministic`, `PathMap`, `ContinuousIntegrationBuild` in CI). Dependencies are pinned through lock files.
