# Phase 0 — manual hardware acceptance tests

Phase 0 is a **hard gate** (spec §19). Phase 1 does not start until every row below has a recorded result, or a blocking limitation has been written down.

**Never record a result you did not observe.** "Not tested" is a valid result. "Pass" without evidence is not.

## Setup to record

| Item | Value |
|---|---|
| Date | |
| Windows version (`winver`) | |
| ViGEmBus version (probe `--list`, "Driver") | |
| Chiaki-ng version | (must be ≥ 1.10.0, see issue #753) |
| SmoovPlay version | |
| PlayStation model / firmware | |
| DualSense connection | USB / Bluetooth |
| Game used | |
| AnyKBtoPS commit | |

## Preparation

- **P0-0 Driver origin.** Download `ViGEmBus_1.22.0_x64_x86_arm64.exe` **only** from <https://github.com/nefarius/ViGEmBus/releases/tag/v1.22.0>. Before running it, check its signature:
  ```powershell
  Get-AuthenticodeSignature .\ViGEmBus_1.22.0_x64_x86_arm64.exe | Format-List Status, SignerCertificate
  Get-FileHash .\ViGEmBus_1.22.0_x64_x86_arm64.exe -Algorithm SHA256
  ```
  Record the signer, status and SHA-256 in COMPATIBILITY.md, then install. Do not install any older version: the old updaters contact a domain the author no longer controls.
- Build: `dotnet build AnyKBtoPS.slnx -c Release`.
- Optional, to watch both pads live: `joy.cpl` (Game Controllers) or <https://hardwaretester.com/gamepad>.

## Tests

Run the whole list with the default virtual **DualShock 4**. Then repeat at least P0-6 to P0-13 with `--x360` (ADR-005).

| ID | Spec | Procedure | Expected | DS4 result | X360 result |
|---|---|---|---|---|---|
| P0-1 | §9.8.1–2 | Connect the DualSense. **Without AnyKBtoPS running**, start Chiaki-ng, connect, and play briefly. Note adaptive triggers, haptics, touchpad, gyro and speaker. | Baseline works. Write down what works: this is the reference. | | |
| P0-2 | §19.1–2 | Run the probe, press `c`. | "Virtual … connected". A new device is listed as `[VIRTUAL ] … via ViGEmVirtual`. | | |
| P0-3 | §9.8.4 | Press `l`. Open `joy.cpl`. | Both the DualSense (physical) and the virtual pad are visible. | | |
| P0-4 | R4 | Look at the DualSense player LED before and after `c`. | Recorded. A cosmetic change is acceptable. | | |
| P0-5 | §19.3–5 | With a gamepad tester, press `1`, `2`, `3`, `4`, `5`. | Every button lights up. L2/R2 show 10/25/50/75/90/100 % (not only 0/100). Sticks make full circles in the correct directions (up is up). | | |
| P0-6 | §19.6 | Start Chiaki-ng (unmodified) **with the probe connected**. Check its controller list or settings. | Chiaki-ng lists the virtual pad. | | |
| P0-7 | §19.7 | In a Remote Play session, open a menu and press `x`, `5`. Run `3` and `4` in game. | Cross and the D-pad act in the console UI; the character moves and the camera turns. | | |
| P0-8 | §9.8.7–8 | While in game, after the probe has finished a sequence, pick up the DualSense and play. | DualSense works immediately; nothing to switch, nothing to reconnect. | | |
| P0-9 | §9.8.9 | Use something with adaptive triggers (weapon, menu with resistance). | Resistance is the same as in P0-1. | | |
| P0-10 | §9.8.10, §9.6 | Trigger rumble or haptics in game, then press `f` in the probe. | DualSense haptics are the same as in P0-1. Record whether `f` shows reports to the virtual pad (expected: rumble/LED yes, which is harmless). | | |
| P0-11 | §9.8.11, R1 | Use touchpad and **gyro** (gyro aiming, motion in a menu, or a tester in the PS UI if available). | Touchpad and gyro as in P0-1. **If gyro is dead or drifts only with DS4, record it: that is risk R1.** | | |
| P0-12 | §19.12 | Alternate: run probe sequence `3` → DualSense → `4` → DualSense, 10 or more times. | No reconnection, no stuck inputs. | | |
| P0-13 | §19.13, R3 | Press `]` 8 times (R2 held at 40 %). Pull the DualSense R2 gently, then fully. Press `n`. | While held, physical R2 below 40 % has no effect and above 40 % works (max rule). After `n`, physical R2 works over its whole range. | | |
| P0-14 | §19.14, §9.8.16 | (a) Press `q`. (b) Restart the probe, `c`, then close the console window with X. (c) Restart, `c`, then kill the process in Task Manager. After each, use the DualSense in Chiaki-ng. | The DualSense keeps working every time. The virtual pad disappears from `joy.cpl`. Record whether the pad was left non-neutral after (c). | | |
| P0-15 | §19.15 | Repeat P0-7 and P0-8 through SmoovPlay. | Same behaviour. | | |
| P0-16 | §9.7 | With the probe connected, unplug and replug the DualSense (or turn Bluetooth off and on) during Remote Play. | DualSense comes back. The probe does not need a restart. | | |
| P0-17 | §9.8.17 | Repeat P0-8 to P0-11 on the other connection type (USB ↔ Bluetooth). | Same as the baseline for that connection type. | | |
| P0-18 | §9.7 | Restart the probe during an active Remote Play session (`q`, run again, `c`). | Chiaki-ng picks the virtual pad up again without reconnecting the session. | | |

## Gate decision

| Question | Answer |
|---|---|
| Does the DualSense keep its native functions (P0-9, P0-10, P0-11) with the virtual DS4 connected? | |
| Same with the virtual X360? | |
| Is arbitration logic needed, or does Chiaki-ng's merge suffice (P0-8, P0-12, P0-13)? | |
| Chosen default virtual controller type for Phase 1 | |
| Blocking limitations found | |

If the gate fails for both types, do not start Phase 1. Document the failure and evaluate alternative backends (spec §9.8, last paragraph).
