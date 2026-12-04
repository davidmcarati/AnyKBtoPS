# Controller coexistence

Native DualSense coexistence is a **release-blocking** requirement (spec §9). This document records what we know about how the unmodified client handles several controllers, which risks follow from that, and how each risk is tested.

Everything under "Findings from source" comes from **reading code**. It has not been tested on hardware yet. Hardware results go in [PHASE0-TEST-PLAN.md](PHASE0-TEST-PLAN.md).

## Findings from source (Chiaki-ng, read 2026-12-05)

Latest release at the time of reading: **v1.10.1** (2026-11-03), AGPL-3.0.

1. **Controller stack.** Chiaki-ng is written against the SDL2 API. Its Windows (MSYS2) build ships SDL3 3.4.x behind `sdl2-compat`. It sets `SDL_HINT_JOYSTICK_HIDAPI_PS4_RUMBLE`, `…_PS5_RUMBLE` and `…_ALLOW_BACKGROUND_EVENTS` (`gui/src/controllermanager.cpp`).
2. **Input from all controllers is merged** (`StreamSession::UpdateGamepads` / `SendFeedbackState`, `chiaki_controller_state_or` in `lib/src/controller.c`):
   - buttons: bitwise **OR**
   - L2 / R2: **max**
   - sticks: the value with the **larger magnitude** (`MAX_ABS`)
   - gyro / accelerometer: taken from the **first source whose motion is not the "default" (at-rest) value**
3. **Feedback routing:**
   - DualSense is detected by VID/PID `054C:0CE6` (DualSense) and `054C:0DF2` (Edge).
   - Adaptive trigger effects are offered to every controller, but `SetTriggerEffects` returns early for anything that is not a DualSense or Edge.
   - Haptics audio opens **one** SDL audio device whose name contains "Wireless Controller", and only while a DualSense is present.
   - Rumble, LED colour and player index are sent to **every** controller.
   - The ViGEm DS4 (`054C:05C4`) is treated as a PlayStation pad but not as a DualSense. It therefore gets rumble, LED and player index, but never trigger effects or haptics audio.
4. **Issue #753** (2026-04): a user driving ViGEmBus from AutoHotKey saw only left-stick movement. Updating Chiaki-ng 1.9.9 → 1.10.0 fixed it. **Use Chiaki-ng ≥ 1.10.0.**
5. **Issue #724** (mouse → right stick): a maintainer said on 2026-10-30 that it is "done in new core to be released in a week". The v1.10.1 notes do not mention it. If Chiaki-ng ships native mouse aiming, it should be compared against AnyKBtoPS before Phase 2 (calibration).

## What the merge rules mean

| Situation | Expected result | Why |
|---|---|---|
| Virtual pad idle (neutral), DualSense in use | DualSense fully in control | OR with 0 = no change, max(0, x) = x, MAX_ABS picks the deflected stick |
| Keyboard/mouse in use, DualSense put down | Virtual pad in control | same rules, reversed |
| Both used at the same moment | buttons combine, the larger stick and trigger win | spec §9.5 arbitration may be needed **only if** this causes real problems |
| Virtual pad **holding** a partial trigger (e.g. R2 40 %) | DualSense R2 can only go **above** 40 % | max(). This is why persistent virtual states must be cleared when the DualSense is used (spec §7.5) |
| Game sends adaptive trigger effect | goes only to the DualSense | effects are gated on DualSense VID/PID |
| Game sends haptics | goes only to the DualSense's audio device | haptics are gated on a "Wireless Controller" audio device |
| Game sends rumble / light bar | sent to **both** pads | the virtual pad's copy is ignored (counted by the probe's `f` key) |

So unmodified Chiaki-ng probably needs **no arbitration logic** for the basic case. That matches spec §9.5: "avoid unnecessary arbitration logic". This must be confirmed on hardware (P0-8 to P0-13).

## Known risks

### R1 — Virtual DS4 may override DualSense motion (gyro)
ViGEmBus' DS4 starts from a **captured real-pad report**. Its motion bytes are non-zero, slightly tilted at-rest values (`sys/Ds4Pdo.cpp`, `PdoPrepareHardware`, `DefaultHidReport`). The "old" partial report API that we use never touches those bytes. If SDL reports them as non-default motion, Chiaki-ng's "first non-default motion source" rule may pick the virtual pad, depending on iteration order. The DualSense gyro would then be ignored or replaced by a constant tilt.
- **Test:** P0-11 (motion with virtual DS4) vs the same test with `--x360`.
- **Mitigations, in order of preference:** (a) use the virtual Xbox 360 type (no motion); (b) disable SDL sensors for the virtual pad, which needs a client-side change and is out of scope; (c) send extended reports with neutral motion values. Option (c) would mean writing synthetic sensor data and needs an ADR first.

### R2 — Rumble duplicated to the virtual pad
This is harmless; the data is ignored. The probe counts these reports so we can confirm feedback is *also* still reaching the DualSense (P0-10).

### R3 — Persistent virtual trigger masks lower physical values
This follows from the max() rule. Phase 1 requirement: physical activity must clear every persistent virtual state (spec §7.5 already requires it). Phase 0 demonstrates it with the probe's `]` key.

### R4 — Player index / LED assignment changes
Adding a controller may change the player LED or index shown on the DualSense. This is cosmetic, but it must be recorded (P0-4).

### R5 — Controller order on reconnect
When the DualSense reconnects while the virtual pad is connected, it gets a new SDL instance. Because input is merged, this should not matter. Verify in P0-12 and P0-20.

## Rules for future code

- Never open a physical controller with read or write access. `InputBridge.Coexistence` uses access mask `0`.
- Never forward virtual-pad feedback to a physical pad (spec §9.6).
- Never use HidHide or similar filters, and never change VID/PID to look like a DualSense (`054C:0CE6`/`0DF2`). Chiaki-ng would then send trigger effects and haptics to the virtual device.
