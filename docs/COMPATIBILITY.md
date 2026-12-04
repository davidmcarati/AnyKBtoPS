# Compatibility

Compatibility is claimed **only** from recorded hardware tests (spec §18). Being recognized by Windows does not count.

## Tested configurations

*None yet.* Phase 0 hardware tests have not been run. Results go here once [PHASE0-TEST-PLAN.md](PHASE0-TEST-PLAN.md) has been completed.

| Date | Windows | ViGEmBus | Chiaki-ng | SmoovPlay | DualSense link | Virtual type | Result | Notes |
|---|---|---|---|---|---|---|---|---|
| | | | | | | | | |

## Driver installer verification

| Date | File | SHA-256 | Signature status | Signer |
|---|---|---|---|---|
| | `ViGEmBus_1.22.0_x64_x86_arm64.exe` | | | |

## Verified in development (no hardware)

| Date | What | Result |
|---|---|---|
| 2026-12-05 | Build and 64 unit tests on Windows 11 (10.0.26300), .NET SDK 10.0.401 | Pass |
| 2026-12-05 | `AnyKBtoPS.Probe --list` without ViGEmBus installed | Reports `DriverMissing` with the official link and exits with code 2. HID listing works (one non-Sony HID gamepad collection found and shown as physical/USB). |

## Known requirements and limitations

- Chiaki-ng **1.10.0 or newer** (issue #753: older versions saw only the left stick from a ViGEm pad).
- Windows 10/11 x64 only. ViGEmBus does not support Windows Server.
- Touchpad coordinates and motion sensors are **not** emulated (backend capability flags say so).
- The virtual DS4 may compete with the DualSense for gyro data (risk R1). Not yet tested.
