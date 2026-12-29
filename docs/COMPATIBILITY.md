# Compatibility

Compatibility is claimed **only** from recorded hardware tests (spec §18). Being recognized by Windows does not count.

## Tested configurations

Results from [PHASE0-TEST-PLAN.md](PHASE0-TEST-PLAN.md). Only what the owner actually observed is listed here; reports from users have their own table below.

| Date | Windows | ViGEmBus | Chiaki-ng | SmoovPlay | DualSense link | Virtual type | Result | Notes |
|---|---|---|---|---|---|---|---|---|
| 2026-12-05 | Windows 11 (10.0.26300) | 1.22.0 (driver 1.21.442.0) | 1.10.1 (unmodified) | not tested | Bluetooth (not used in this run) | DualShock 4 | **Keyboard/mouse → PS5: pass.** Astro's Playroom: WASD movement, mouse camera and buttons work, latency feels low. Camera turns slowly at the default settings (expected, see CALIBRATION.md). | **DualSense next to the virtual pad: pass.** The owner reports that haptics/vibration and adaptive trigger resistance work while the virtual pad is connected. Gyro was not confirmed separately ("everything else works"); risk R1 stays open until it is checked explicitly. |

## Reported by users

Not reproduced by the owner. Listed as reported, with the source.

| Date | Source | Setup | Reported result | Not covered |
|---|---|---|---|---|
| 2026-12-26 | [issue 1](https://github.com/davidmcarati/AnyKBtoPS/issues/1) | Windows 11 Home (10.0.26300), AnyKBtoPS 0.2.0 built from `87941f6`, ViGEmBus 1.22.0 (driver 1.21.442.0), Chiaki-ng 1.10.1, PS5 on the local network, virtual DualShock 4 | Keyboard → PS5 works in Black Jacket (menu-driven game). `TargetWindow` capture engages when the stream window gets focus. 250 Hz loop held, input→report P95 about 0.8–3 ms, no driver errors. | Mouse was not mentioned. No DualSense was connected. |
| 2026-12-29 | [issue 1](https://github.com/davidmcarati/AnyKBtoPS/issues/1#issuecomment-8171787952) | Same setup, current source installed with `Install-AnyKBtoPS.ps1`, "Accept key presses sent by other programs" on, reWASD off | Key events sent by an automation tool reach the PS5 in Black Jacket: 13 of 15 scored presses landed (D-pad 3/3, left stick 2/2, Square 2/2, L1 3/4, Circle 3/4), none doubled, none wrong. Capture engaged on focus without a click. | Both misses were immediate repeats; the cause is not confirmed. Alt+Tab was blocked during capture (fixed afterwards). |

## Driver installer verification

| Date | File | SHA-256 | Signature status | Signer |
|---|---|---|---|---|
| 2026-12-05 | `ViGEmBus_1.22.0_x64_x86_arm64.exe` (6,278,576 bytes, matches the GitHub release asset size) | `89220A7865076B342892F98865F3499FB7C4CFD673159E89D352C360FD014C6A` | Valid (timestamped by DigiCert) | Nefarius Software Solutions e.U., issued by DigiCert Trusted G4 Code Signing RSA4096 SHA384 2021 CA1 |

## Verified in development (no hardware)

| Date | What | Result |
|---|---|---|
| 2026-12-05 | Build and 64 unit tests on Windows 11 (10.0.26300), .NET SDK 10.0.401 | Pass |
| 2026-12-05 | ViGEmBus 1.22.0 installed (installer exit 0, service `ViGEmBus` running, driver file version 1.21.442.0) | Pass. The probe and the app report `Available`. |
| 2026-12-05 | App starts, creates a virtual DS4. Windows lists it as `DualShock 4 (v1) [054C:05C4]` and the app classifies it as **virtual** by PnP ancestry | Pass (no Chiaki-ng / PS5 / DualSense involved yet) |
| 2026-12-05 | Unit tests (146) | Pass |
| 2026-12-05 | DualSense over Bluetooth (simple mode, report 0x01, ~626 reports/s) next to the virtual DS4: both listed by Windows at the same time | Pass |
| 2026-12-05 | Hardware test step 1 (first attempt): the idle DualSense looked "in use" because the report counter was parsed as the mute button, so the virtual pad was held neutral | **Fail → fixed** (PR-8), regression test from captured bytes |
| 2026-12-05 | Hardware test step 1 (after the fix): the DualSense shows "connected" while idle and "in use" while touched (Bluetooth) | Pass (observed by the owner) |
| 2026-12-05 | Hardware test step 2: global capture; WASD, mouse and LMB drive the virtual pad (live view and joy.cpl) | Pass (observed by the owner) |
| 2026-12-05 | App killed with `Stop-Process -Force` (crash simulation, P0-14c) while the virtual DS4 was connected | Pass: ViGEmBus removed the virtual DS4 by itself (gone from the HID list 2 s later). DualSense not connected during this test. |
| 2026-12-29 | Capture hook with synthetic key presses (F15, global mode, no console). Option off: ignored. Option on: 20 of 20 taps with no dwell time reached the update loop. Option turned off while the key was held: released. | Pass |
| 2026-12-29 | Capture hook with the real Chiaki-ng window and synthetic keys, no console, 2 runs. Alt+Tab leaves Chiaki and comes back, capture switches off and on again by itself, Tab is not sent to the controller, Alt is not left held. 10 double taps with no gap: 20 presses seen (10 before the fix). | Pass |
| 2026-12-05 | `AnyKBtoPS.Probe --list` without ViGEmBus installed | Reports `DriverMissing` with the official link and exits with code 2. HID listing works (one non-Sony HID gamepad collection found and shown as physical/USB). |

## Known requirements and limitations

- Chiaki-ng **1.10.0 or newer** (issue #753: older versions saw only the left stick from a ViGEm pad).
- Windows 10/11 x64 only. ViGEmBus does not support Windows Server.
- Touchpad coordinates and motion sensors are **not** emulated (backend capability flags say so).
- Keys sent by other programs (`SendInput`) are ignored unless "Accept key presses sent by other programs" is on in the profile. Senders that type text instead of keys (`VK_PACKET`) are not supported, because such events carry no key to map.
- While Alt is held, Tab switches windows and is not sent to the controller.
- The virtual DS4 may compete with the DualSense for gyro data (risk R1). Not yet tested.
