# AnyKBtoPS
## Technical Specification v1.1

> Originally drafted as "GTA Input Bridge". Renamed to **AnyKBtoPS** because the application is general-purpose software for PlayStation remote/cloud play, not specific to one game. GTA VI remains the first calibrated game profile. Code namespaces use the neutral prefix `InputBridge.*`.

### 1. Project Overview

Develop a lightweight, secure, standalone Windows application that translates keyboard and mouse input into a virtual hardware game controller recognized by Windows and third-party applications.

The primary use case is playing PlayStation games through Chiaki-ng Remote Play using keyboard and mouse with controls approximating native PC gaming.

The application must remain completely independent of Chiaki-ng, PlayStation Remote Play protocols, and individual games.

The application must coexist seamlessly with physically connected DualSense controllers without interfering with their native functionality.

The user must be able to switch between keyboard/mouse and physical DualSense at any moment without restarting applications, reconnecting devices, or manually switching input modes.

GTA VI shall be the first officially supported and calibrated game profile. However, the application architecture must remain universal and game-independent.

### 2. Core Principles

- System-level virtual controller emulation.
- Unmodified third-party applications.
- Mandatory native DualSense coexistence.
- Minimal input latency.
- Precise mouse aiming.
- Configurable analog input simulation.
- Complete offline operation.
- Transparent, auditable source code.
- No invasive system modifications.
- No unnecessary dependencies.
- No game-specific hardcoded logic in the core engine.

### 3. Technology Stack

- Language: C#.
- Runtime: .NET 10 LTS.
- UI Framework: WPF / MVVM.
- Platform: Windows 10/11 x64.
- Input API: Windows Raw Input.
- Controller emulation: ViGEmBus / ViGEm.NET.
- Optional alternative controller backend: HIDMaestro, subject to technical and security evaluation.
- Physical controller monitoring: SDL3 or Windows HID with non-exclusive access.
- Configuration: JSON.
- Testing: xUnit.
- Benchmarking: BenchmarkDotNet and custom runtime latency measurements.
- Distribution: portable self-contained Windows application.
- License: MIT.

No custom kernel-mode drivers shall be developed.

The virtual controller implementation must be abstracted to allow replacement of ViGEmBus with another driver.

ViGEmBus is a discontinued project. Its compatibility, security implications and limitations must be evaluated before selecting it as the production backend.

All dependencies must be verified against official documentation and source repositories before implementation.

### 4. System Architecture

The application shall consist of independent modules.

#### 4.1. Input Manager

Responsibilities:

- Keyboard input processing.
- Raw mouse delta processing.
- Input device enumeration.
- Physical controller activity monitoring, where required.
- Device connection and disconnection handling.
- Input timestamps.
- Input state management.
- Capture lifecycle management.

#### 4.2. Mapping Engine

Responsibilities:

- Translation of physical input into logical controller actions.
- Modifier and key combination processing.
- Mapping layer management.
- Input conflict resolution.
- Profile-dependent behavior.
- Deterministic binding evaluation.

#### 4.3. Analog Simulation Engine

Responsibilities:

- Mouse-to-stick translation.
- Digital-to-analog translation.
- Response curves.
- Deadzone compensation.
- Trigger pressure simulation.
- Analog acceleration and deceleration.
- Input smoothing.
- Stick magnitude normalization.

#### 4.4. Virtual Controller Manager

Responsibilities:

- Virtual controller creation.
- Controller lifecycle management.
- Controller report submission.
- Optional virtual controller feedback processing.
- Backend abstraction.
- Connection recovery.
- Neutral state management.

#### 4.5. Controller Coexistence Manager

Responsibilities:

- Detection of physical controller activity.
- Arbitration between physical and virtual input.
- Prevention of conflicting controller states.
- Preservation of native DualSense operation.
- Prevention of virtual input feedback loops.
- Automatic virtual controller neutralization.

This module must never interfere with the communication between Chiaki-ng and physical DualSense devices.

#### 4.6. Profile Manager

Responsibilities:

- Profile loading and saving.
- Runtime profile switching.
- Import and export.
- Configuration validation.
- Schema versioning.
- Configuration migration.

#### 4.7. Application UI

Responsibilities:

- Configuration.
- Calibration.
- Diagnostics.
- Controller visualization.
- Runtime state management.
- Profile management.
- Driver status reporting.

### 5. Virtual Controller Emulation

The application must create a system-level virtual controller that appears as an independent game controller device to Windows.

The virtual controller must be recognized by standard Windows controller APIs and compatible third-party applications without requiring modifications to those applications.

Supported controller types:

- Sony DualShock 4: primary backend target.
- Xbox 360: fallback backend target.
- DualSense: optional future backend, subject to driver availability and compatibility.

The emulated controller must support:

- Left analog stick.
- Right analog stick.
- L1 and R1.
- Independent analog L2 and R2.
- L3 and R3.
- D-Pad.
- Triangle.
- Square.
- Circle.
- Cross.
- Options.
- Share.
- PS Button, where supported.
- Touchpad click, where supported.
- Touchpad coordinates and gestures, where supported.

Unsupported capabilities must be explicitly exposed by the backend capability interface.

The application must not simulate unsupported features by modifying the target application's memory or behavior.

The virtual controller must remain connected and discoverable while the application is running, including when keyboard/mouse capture is disabled.

When inactive, the virtual controller must continuously maintain or submit a valid neutral state as required by the selected backend.

### 6. Mouse-to-Analog-Stick Translation

This is the most critical input processing subsystem.

The objective is to reproduce the responsiveness and precision of native PC mouse aiming as closely as possible within the physical and software limitations of console controller input.

The mouse shall be captured using Windows Raw Input, bypassing Windows pointer acceleration.

#### 6.1. Configuration

Supported parameters:

- Independent horizontal sensitivity.
- Independent vertical sensitivity.
- Horizontal and vertical axis inversion.
- Mouse DPI calibration.
- Deadzone compensation.
- Anti-deadzone.
- Response curve exponent.
- Maximum stick deflection.
- Optional smoothing.
- Optional mouse acceleration.
- ADS sensitivity multiplier.
- Axis-specific sensitivity multipliers.
- Maximum angular velocity calibration.
- Low-speed movement compensation.
- Configurable jitter filtering.
- Configurable neutral return behavior.

#### 6.2. Processing Pipeline

Raw Mouse Delta → Time Normalization → Sensitivity → Response Curve → Anti-Deadzone → Optional Smoothing → Magnitude Clamp → Virtual Controller Report.

Mouse deltas must be accumulated within each processing interval and consumed exactly once.

The system must not replay previously consumed mouse movement.

#### 6.3. Functional Requirements

- Mouse movement must be normalized against elapsed time.
- Equivalent physical mouse movement should produce consistent behavior across different mouse polling rates.
- Mouse movement must not accumulate after the mouse stops.
- The right stick must return to neutral when mouse movement stops.
- Diagonal movement must not exceed the maximum valid stick magnitude.
- Smoothing must be optional and disabled by default.
- High-frequency mouse input must not cause excessive allocations or UI updates.
- Sudden frame-time changes must not generate unexpected stick spikes.
- The system must prevent persistent camera drift.
- Mouse input must not produce unintended stick output when capture is inactive.
- Excessive mouse movement must not generate an artificial backlog of camera rotation.

#### 6.4. Response Curve Modes

Implement:

- Linear response.
- Exponential response.
- Power curve.
- Piecewise linear response.
- Custom editable response curve.

All custom curves must be validated before activation.

The application must support monotonic response curves and provide explicit visualization of their output.

#### 6.5. Context-Specific Mouse Profiles

Separate mouse configuration must be supported for:

- General camera movement.
- Hip-fire aiming.
- Aiming down sights.
- Sniper aiming.
- Vehicle camera.
- Mini-game controls.
- Menu navigation.

Profiles must support independent sensitivity, response curves and deadzone settings for each context.

#### 6.6. Console Camera Limitations

The application must acknowledge that console camera rotation is controlled by analog stick deflection rather than direct mouse displacement.

Native PC mouse behavior cannot be reproduced perfectly when the game imposes:

- Maximum camera rotation speed.
- Camera acceleration.
- Camera deceleration.
- Internal deadzones.
- Aim assistance.
- Context-dependent sensitivity.

The application must clearly indicate saturation when mouse movement exceeds the maximum representable controller output.

The calibration system must prioritize predictable movement over artificial attempts to compensate for unavailable camera rotation.

### 7. Digital-to-Analog Simulation

Keyboard and mouse buttons must support configurable analog output rather than exclusively binary input.

Every analog binding must support the following modes.

#### 7.1. Fixed Value

A pressed key produces a configurable analog value between 0% and 100%.

Example:

- Left Mouse Button: R2 at 100%.
- Alt + Left Mouse Button: R2 at 50%.
- Ctrl + Left Mouse Button: R2 at 25%.
- Alt + Ctrl + Left Mouse Button: R2 at 75%.

#### 7.2. Progressive Press

The analog value gradually increases while a button is held.

Configurable parameters:

- Initial value.
- Maximum value.
- Rise duration.
- Release duration.
- Response curve.

Example:

Holding a keyboard key gradually increases R2 from 0% to 100% over 800 milliseconds.

#### 7.3. Incremental Control

Individual keys or mouse wheel movements increase or decrease the analog value by a configurable step.

Supported configuration:

- Increment size.
- Decrement size.
- Minimum value.
- Maximum value.
- Reset behavior.
- Hold or persistent mode.

#### 7.4. Toggle Value

A key switches between predefined analog states.

Example:

0% → 25% → 50% → 75% → 100% → 0%.

The number and values of states must be configurable.

#### 7.5. Modifier-Based Pressure

Modifier keys change the output value of an existing binding.

Modifier priority must be deterministic and configurable.

Changes to modifiers while the primary key is held must immediately update the resulting analog output.

Releasing all relevant inputs must return the output to its neutral value unless an explicitly configured persistent mode is active.

All persistent modes must be cleared when input capture is disabled or physical controller priority is activated.

#### 7.6. Analog Movement

Digital movement keys must support configurable analog movement strength.

Supported use cases:

- Slow walking.
- Normal walking.
- Running.
- Gradual vehicle steering.
- Partial acceleration.
- Partial braking.
- Precise character positioning.

Opposing directional inputs must be resolved deterministically.

Diagonal movement must be normalized to avoid exceeding the supported stick magnitude.

### 8. Adaptive Trigger and Mini-Game Support

The application must distinguish analog trigger position from physical adaptive trigger resistance.

Physical adaptive resistance cannot be reproduced using a standard mouse or keyboard.

The application must instead provide:

- Configurable partial trigger presses.
- Precise trigger pressure adjustment.
- Progressive trigger pressure.
- Independent L2 and R2 control.
- Visual representation of trigger position.
- Dedicated fine-control mode.
- Optional feedback visualization where supported by the virtual controller backend.

Example fine-control mode:

- Mouse wheel up: increase R2 by 5%.
- Mouse wheel down: decrease R2 by 5%.
- Shift: temporarily hold 50% pressure.
- Ctrl: temporarily hold 25% pressure.
- Space: release the trigger.

Fine-control mode must support precise adjustment throughout the entire supported analog range.

Internally, analog values should use normalized floating-point representations and be quantized only when generating backend-specific controller reports.

Native adaptive trigger resistance and advanced haptic feedback must remain available through the physically connected DualSense wherever supported by Chiaki-ng.

The user must be able to immediately use the physical DualSense for mini-games requiring tactile feedback.

No automated mini-game completion or game-state modification shall be implemented.

### 9. Mandatory Native DualSense Coexistence

This is a mandatory architectural requirement and a release-blocking acceptance criterion.

The application MUST NOT interfere with the operation of physically connected DualSense or DualSense Edge controllers.

Simultaneous availability of keyboard, mouse and physical controller input is a mandatory MVP requirement, not an optional enhancement.

#### 9.1. Physical Device Preservation

The application MUST NOT:

- Hide physical controllers from Windows.
- Hide physical controllers from Chiaki-ng.
- Use HidHide or equivalent device filtering mechanisms.
- Request exclusive access to physical controllers.
- Intercept or suppress native DualSense input.
- Replace physical controller drivers.
- Modify physical controller firmware.
- Disconnect physical controllers.
- Disable physical controllers.
- Impersonate an existing physical controller.
- Intercept, suppress or modify native controller feedback.

The physical DualSense must remain directly accessible to Chiaki-ng at all times.

The application must create a separate virtual controller device rather than replacing or wrapping the physical controller.

#### 9.2. Native Feature Preservation

The application must not interfere with existing support for:

- Adaptive trigger resistance.
- Analog trigger pressure.
- Advanced haptic feedback.
- Touchpad input.
- Gyroscope.
- Motion sensors.
- Controller vibration.
- Controller speaker.
- USB connectivity.
- Bluetooth connectivity.
- Native controller identification.

Existing functionality must remain available wherever supported by Chiaki-ng and the selected connection method.

The application is not required to implement features that Chiaki-ng itself does not support.

However, it must not degrade functionality that was available before the application was introduced.

#### 9.3. Independent Controller Architecture

The required architecture consists of two independent input paths.

Path A:

Keyboard and Mouse → AnyKBtoPS → Virtual Controller → Chiaki-ng → PlayStation.

Path B:

Physical DualSense → Chiaki-ng → PlayStation.

The physical controller path must not pass through AnyKBtoPS.

Native controller feedback must continue to travel directly between Chiaki-ng and the physical controller.

A physical controller merging or replacement mode is explicitly excluded from the MVP.

#### 9.4. Seamless Input Switching

The user must be able to alternate between keyboard/mouse and physical DualSense without:

- Restarting AnyKBtoPS.
- Restarting Chiaki-ng.
- Reconnecting to PlayStation.
- Manually switching input modes.
- Disconnecting the virtual controller.
- Reconnecting the physical controller.
- Re-registering the PlayStation console.

The virtual controller must remain neutral whenever keyboard and mouse input is inactive.

The user must be able to perform the following sequence naturally:

1. Play using keyboard and mouse.
2. Pick up the DualSense.
3. Immediately continue playing using the DualSense.
4. Complete a mini-game using adaptive triggers and haptic feedback.
5. Put down the DualSense.
6. Immediately continue playing using keyboard and mouse.

No explicit user action must be required to switch between input devices.

#### 9.5. Input Arbitration

The application must first verify how the unmodified Chiaki-ng client processes multiple connected controllers.

If native Chiaki-ng input aggregation already provides reliable coexistence, the application should avoid unnecessary arbitration logic.

If additional arbitration is required, implement non-exclusive physical controller activity monitoring.

Requirements:

- Physical controller input takes priority over conflicting virtual input.
- Virtual buttons and axes are released when deliberate physical controller activity is detected.
- Keyboard/mouse input automatically resumes after deliberate keyboard or mouse activity when the physical controller is neutral.
- Analog stick drift must not trigger unwanted input switching.
- Controller activity detection must support configurable thresholds and hysteresis.
- Arbitration must not cause controller disconnections.
- Physical controller input must never be consumed or suppressed.
- Virtual controller activity must not be mistaken for physical controller activity.
- No feedback loops may occur.

The application must distinguish its own virtual controller from physical controller devices using reliable backend-specific device identification.

A neutral virtual controller must not overwrite or cancel active physical controller input.

#### 9.6. Feedback Routing

The application must verify that connecting the virtual controller does not cause Chiaki-ng to redirect native DualSense feedback exclusively to the virtual controller.

The application must not:

- Modify feedback reports sent to the physical DualSense.
- Intercept adaptive trigger commands.
- Substitute software vibration for native DualSense haptic feedback.
- Prevent the physical controller from receiving supported game feedback.

Any feedback received by the virtual controller may be ignored or exposed through optional local diagnostics.

It must not be forwarded to the physical controller unless a separate future feature is explicitly approved.

#### 9.7. Connection and Recovery

The following scenarios must be supported:

- Physical DualSense connected before application startup.
- Physical DualSense connected after application startup.
- Physical DualSense connected during an active Remote Play session.
- Physical DualSense disconnected during gameplay.
- Physical DualSense reconnected during gameplay.
- USB-to-Bluetooth connection changes, subject to Chiaki-ng support.
- Multiple physical controllers connected simultaneously.
- Virtual controller application stopped during physical controller gameplay.
- Virtual controller application restarted during an active Remote Play session.
- Virtual controller application crash.

In every scenario, the application must avoid disabling or otherwise interfering with the physical controller.

#### 9.8. Mandatory Acceptance Tests

1. Connect a physical DualSense.
2. Verify native functionality in unmodified Chiaki-ng before starting AnyKBtoPS.
3. Start AnyKBtoPS.
4. Verify that both physical and virtual controllers remain visible to Windows.
5. Launch the original Chiaki-ng.
6. Establish a Remote Play session.
7. Play using keyboard and mouse.
8. Pick up the DualSense and immediately continue playing.
9. Verify native adaptive trigger resistance.
10. Verify native haptic feedback.
11. Verify touchpad and motion input where supported.
12. Complete a mini-game requiring precise analog trigger control.
13. Return to keyboard and mouse without manual switching.
14. Repeat switching between devices at least 100 times without reconnecting.
15. Verify that simultaneous input does not produce stuck buttons or conflicting axes.
16. Verify that starting, stopping or crashing AnyKBtoPS does not disable the physical DualSense.
17. Verify coexistence over both USB and Bluetooth.
18. Compare native DualSense functionality against the original baseline.
19. Verify that virtual controller creation does not redirect or degrade native feedback.
20. Verify that reconnecting the physical controller does not require restarting AnyKBtoPS.

Failure of native DualSense coexistence is considered a release-blocking defect.

If the required behavior cannot be achieved using unmodified Chiaki-ng, the implementation agent must document the limitation and evaluate alternative virtual controller backends.

The implementation agent must not introduce invasive workarounds.

### 10. Mapping Layers

Profiles must support multiple independent mapping layers.

Default GTA VI layers:

- On Foot.
- Driving.
- Aiming.
- Sniper Aiming.
- Fine Analog Control.
- Mini-Games.
- Menu Navigation.

Layers can be activated through:

- Toggle keys.
- Hold keys.
- Key combinations.
- UI selection.

Non-exclusive physical controller button monitoring may optionally activate mapping layers if it does not interfere with native controller operation.

Layers must support:

- Inheritance.
- Overriding individual bindings.
- Independent analog configuration.
- Independent mouse configuration.
- Deterministic activation priority.
- Temporary activation.
- Persistent activation.

Switching layers must release obsolete button states to prevent stuck inputs.

Automatic game-state detection is outside the MVP scope.

The application must not inspect game memory, game network traffic or Remote Play protocol data to determine game state.

### 11. Input Capture and Safety Controls

The application must provide configurable input capture modes:

- Disabled.
- Target window focused.
- Explicitly enabled global capture.

The application must never activate input capture automatically on startup.

Input capture must exclusively affect keyboard and mouse input.

Physical controller input must remain unaffected.

Default hotkeys:

- F8: enable or disable keyboard/mouse capture.
- F9: switch mapping layer.
- F10: toggle fine analog control.
- Ctrl + Alt + F12: emergency release.

All hotkeys must be configurable.

#### 11.1. Emergency Release

Emergency release must:

- Immediately stop keyboard/mouse capture.
- Reset all virtual buttons.
- Reset both virtual analog sticks.
- Reset both virtual analog triggers.
- Clear persistent analog states.
- Release cursor restrictions.
- Restore normal keyboard and mouse behavior.
- Preserve physical controller operation.

#### 11.2. Lifecycle Safety

The application must safely handle:

- Focus changes.
- Alt+Tab.
- Keyboard disconnection.
- Mouse disconnection.
- Controller disconnection.
- Windows session lock.
- Sleep.
- Resume.
- Application shutdown.
- Unexpected exceptions.
- Driver errors.
- Virtual device connection failure.

All virtual controller states must be neutralized when keyboard/mouse capture is interrupted.

The application must implement best-effort cleanup during unexpected termination.

Crash recovery behavior must be verified against the selected virtual controller driver.

Raw Input shall be used for mouse movement processing.

If keyboard or mouse event suppression is required, documented Windows low-level input hooks may be used exclusively while capture is active.

Hooks must perform minimal processing and must never access unrelated application data.

### 12. User Interface

The application must provide the following screens.

#### 12.1. Dashboard

Display:

- Virtual controller connection status.
- Selected controller backend.
- Emulated controller type.
- Physical DualSense connection status.
- Active input source.
- Physical controller priority status.
- Active profile.
- Active mapping layer.
- Capture status.
- Driver status.
- Current update frequency.
- Internal processing latency.

The active input source indicator must distinguish:

- Keyboard and mouse.
- Physical controller.
- Idle.
- Disabled.

#### 12.2. Controller Editor

Provide:

- Interactive DualShock 4 representation.
- Click-to-bind controls.
- Real-time button visualization.
- Analog stick position visualization.
- Trigger pressure indicators.
- Modifier configuration.
- Analog binding mode selection.
- Unmapped button warnings.
- Conflicting binding warnings.

#### 12.3. Mouse Configuration

Provide:

- Sensitivity controls.
- Response curve editor.
- Deadzone editor.
- Anti-deadzone controls.
- Real-time input visualization.
- Raw input statistics.
- Mouse polling rate estimation.
- Saturation indicator.
- ADS multiplier.
- Smoothing controls.
- Calibration tools.

#### 12.4. Analog Trigger Editor

Provide:

- Independent L2 and R2 configuration.
- Real-time pressure visualization.
- Fixed pressure configuration.
- Progressive press configuration.
- Incremental pressure configuration.
- Toggle pressure configuration.
- Modifier-based pressure configuration.
- Rise and release duration configuration.

#### 12.5. Profile Management

Provide:

- Create.
- Duplicate.
- Edit.
- Delete.
- Import.
- Export.
- Reset to defaults.

#### 12.6. Controller Coexistence Diagnostics

Display:

- Detected physical controllers.
- Detected virtual controllers.
- Physical controller activity.
- Current arbitration state.
- Analog drift detection.
- Input conflict statistics.
- Feedback capability information, where available.

Diagnostics must not require exclusive physical controller access.

#### 12.7. Runtime Diagnostics

Display:

- Input event frequency.
- Controller report frequency.
- Processing latency.
- Dropped events.
- Driver errors.
- Connected devices.
- Local diagnostic logs.
- Missed update deadlines.
- CPU and memory statistics.

The application should support dark mode and minimize to the system tray.

Closing or minimizing the main window must have explicitly configurable behavior.

### 13. Performance Requirements

Default controller update rate: 250 Hz.

Supported configurable update rates:

- 125 Hz.
- 200 Hz.
- 250 Hz.
- 500 Hz, if supported reliably by the backend.

Target performance:

| Metric | Target |
|---|---|
| Internal processing latency P95 | Under 1 ms |
| Raw input to report submission P95 | Under 5 ms at 250 Hz |
| Idle CPU usage | Under 0.5% |
| Active CPU usage | Under 2% on reference hardware |
| RAM usage | Under 150 MB |
| Hot-path managed allocations | Zero per update after initialization |
| Emergency release | Under 50 ms under normal operating conditions |
| Physical controller arbitration response | Within one normal processing interval after activity is detected |

Latency measurements must clearly distinguish:

- Input event arrival.
- Input processing.
- Mapping processing.
- Analog simulation.
- Controller report submission.
- Driver-level latency, where measurable.

Network streaming latency, console rendering latency and display latency are outside the application's direct control.

Performance requirements:

- Dedicated input processing thread or worker.
- High-resolution monotonic timing.
- UI thread independent of the controller update loop.
- No busy-waiting by default.
- No unnecessary locks in the input-processing hot path.
- No synchronous disk operations in the update loop.
- No per-frame logging.
- Graceful recovery from missed update deadlines.
- Bounded input queues.
- UI visualization rate independent of controller report rate.
- Configurable UI refresh frequency.
- No unbounded memory growth.

All performance targets must be benchmarked rather than assumed.

Windows is not a hard real-time operating system. The implementation must report measured latency distributions and scheduling outliers rather than claim deterministic timing guarantees.

### 14. Security Requirements

Security is a primary architectural requirement.

The application is intended to run on a developer workstation containing potentially sensitive credentials and development resources.

The application must:

- Operate entirely offline.
- Require no user account.
- Require no network connectivity.
- Contain no telemetry.
- Contain no advertising.
- Store configuration locally.
- Run without administrator privileges during normal operation.
- Use documented Windows APIs.
- Provide transparent dependency information.
- Provide publicly auditable source code.

The following are explicitly prohibited:

- DLL injection.
- Process injection.
- Target process memory modification.
- Reading target process memory.
- Anti-debugging mechanisms.
- Sandbox detection.
- Code obfuscation.
- Executable packers that unnecessarily obscure application behavior.
- Hidden executable downloads.
- Silent driver installation.
- Automatic privilege escalation.
- Modification of antivirus settings.
- Modification of Windows security policies.
- Unrequested startup registration.
- Logging raw keyboard input.
- Logging passwords or credentials.
- Unauthorized access to user files.
- Undocumented kernel APIs.
- Physical controller hiding.
- Physical controller driver replacement.
- Network interception.
- Remote Play traffic interception.
- Automatic execution of downloaded code.

Keyboard and mouse input must only be processed for the explicitly enabled input mapping functionality.

Raw input events must not be written to logs, configuration files, diagnostic reports or persistent storage.

Diagnostic reports may contain aggregate event frequencies and processing statistics, but never typed text or raw keystroke history.

#### 14.1. Driver Security

Driver installation must be a separate, explicit user action using a verified official installer.

The application must:

- Detect whether the required backend driver is installed.
- Display its detected version.
- Explain any missing dependency.
- Provide an official download link.
- Never install drivers silently.
- Never disable driver signature enforcement.
- Never instruct the user to disable antivirus protection.

The selected driver must have a documented origin and supported installation procedure.

#### 14.2. Dependency Security

All dependencies must:

- Have documented purpose.
- Have documented license.
- Have pinned versions.
- Originate from verified official repositories or package sources.
- Be reviewed for known vulnerabilities.
- Be evaluated for unnecessary network behavior.
- Be evaluated for unnecessary privilege requirements.

Unused dependencies must be removed.

Generate a Software Bill of Materials for release builds.

#### 14.3. Build Transparency

Release artifacts must include:

- SHA-256 checksums.
- Dependency version information.
- Build instructions.
- Source commit identifier.
- Build configuration.
- Security documentation.

The complete application must be buildable from publicly available source code.

Reproducible builds should be implemented where supported by the toolchain.

Build and packaging scripts must remain auditable.

#### 14.4. Security Acceptance Tests

Verify:

- No unexpected outbound network connections.
- No unauthorized file access.
- No startup registration.
- No unnecessary registry modifications.
- No process injection.
- No unexpected child processes.
- No privilege escalation during normal operation.
- No persistent raw keyboard logs.
- No interference with physical DualSense operation.
- No undocumented executable downloads.
- No unexpected driver installation.

Document expected process behavior, required Windows APIs and legitimate system interactions.

VirusTotal results may be used as supplemental information but must not be treated as proof of security.

### 15. Project Structure

```text
AnyKBtoPS/
├── src/
│   ├── InputBridge.App/
│   ├── InputBridge.Core/
│   ├── InputBridge.Input/
│   ├── InputBridge.Mapping/
│   ├── InputBridge.Analog/
│   ├── InputBridge.Controllers/
│   ├── InputBridge.Coexistence/
│   ├── InputBridge.Backend.ViGEm/
│   └── InputBridge.Profiles/
├── tests/
│   ├── InputBridge.UnitTests/
│   ├── InputBridge.IntegrationTests/
│   ├── InputBridge.SecurityTests/
│   ├── InputBridge.CoexistenceTests/
│   └── InputBridge.Benchmarks/
├── profiles/
│   └── GTA-VI.json
├── docs/
│   ├── ARCHITECTURE.md
│   ├── SECURITY.md
│   ├── PERFORMANCE.md
│   ├── COMPATIBILITY.md
│   ├── CONTROLLER-COEXISTENCE.md
│   └── CALIBRATION.md
├── scripts/
├── README.md
├── LICENSE
├── Directory.Build.props
├── Directory.Packages.props
├── AGENTS.md
└── AnyKBtoPS.slnx
```

Core modules must not depend on WPF or a specific virtual controller backend.

Interfaces and dependency boundaries must support independent unit testing.

### 16. Configuration Requirements

Configuration must use a versioned JSON schema.

Profiles must contain:

- Profile identifier.
- Profile name.
- Schema version.
- Controller type.
- Mapping layers.
- Button bindings.
- Analog bindings.
- Modifier definitions.
- Mouse sensitivity.
- Mouse response curves.
- Deadzone settings.
- Trigger pressure settings.
- Capture configuration.
- Coexistence configuration.
- Hotkey configuration.

Configuration requirements:

- Human-readable files.
- Explicit default values.
- Schema validation.
- Atomic file writes.
- Safe recovery from corrupted configuration.
- Backward-compatible migrations where practical.
- No executable scripts inside profiles.
- No arbitrary command execution.
- No remote configuration loading.

Invalid configurations must not cause persistent input capture or non-neutral controller output.

### 17. Testing Requirements

#### 17.1. Unit Tests

Automated tests must cover:

- Input normalization.
- Analog output limits.
- Deadzone compensation.
- Response curve calculations.
- Mouse polling rate independence.
- Diagonal stick normalization.
- Digital-to-analog simulation.
- Progressive analog input.
- Incremental analog input.
- Trigger modifiers.
- Input conflict resolution.
- Mapping layer inheritance.
- Mapping layer transitions.
- Profile serialization.
- Configuration migration.
- Invalid configuration handling.
- Controller disconnection.
- Emergency release.
- Stuck button prevention.
- Physical controller activity thresholds.
- Analog drift filtering.
- Input arbitration.
- Virtual controller feedback-loop prevention.

#### 17.2. Integration Tests

Verify:

- Windows recognizes the virtual controller.
- Standard Windows controller diagnostics detect the device.
- Controller buttons respond correctly.
- Controller axes respond correctly.
- Analog triggers support intermediate values.
- Virtual controller connection and disconnection work reliably.
- Capture can be enabled and disabled repeatedly.
- Original Chiaki-ng recognizes the virtual controller.
- No unexpected outbound network activity is generated.
- Physical DualSense remains directly accessible.
- Virtual and physical controllers coexist.
- Physical controller feedback remains available.
- Input remains stable during prolonged gameplay.

#### 17.3. Stress Tests

Verify:

- Continuous operation for at least eight hours.
- Rapid keyboard and mouse input.
- High mouse polling rates.
- Rapid mapping layer changes.
- Repeated capture toggling.
- Repeated controller switching.
- Repeated device connection and disconnection.
- Heavy system CPU load.
- Application focus changes.
- Virtual controller backend errors.

Stress tests must detect:

- Stuck buttons.
- Stuck triggers.
- Camera drift.
- Unbounded memory growth.
- Input queue overflow.
- Unexpected input capture.
- Device disconnections.
- Physical controller interference.

#### 17.4. Gameplay Acceptance Tests

GTA VI gameplay tests must cover:

- Character walking.
- Running.
- Camera movement.
- Hip-fire aiming.
- ADS aiming.
- Sniper aiming.
- Vehicle steering.
- Vehicle acceleration.
- Vehicle braking.
- Partial trigger presses.
- Mini-games.
- Menu navigation.
- Switching between keyboard/mouse and DualSense.
- Native DualSense feedback during gameplay.

Mouse aiming quality must be evaluated through actual gameplay and calibration rather than only synthetic input tests.

### 18. Compatibility Requirements

Primary reference environment:

- Windows 11 x64.
- Intel Core i9-14900K.
- 64 GB RAM.
- NVIDIA RTX 5080.
- PlayStation 5 Pro.
- Original Chiaki-ng.
- SmoovPlay.
- Physical DualSense controller.
- Standard keyboard and mouse.
- GTA VI.

The application must:

- Work with unmodified Chiaki-ng.
- Require no new PlayStation registration.
- Require no modification of SmoovPlay.
- Preserve the existing Remote Play configuration.
- Preserve native physical controller operation.
- Support USB and Bluetooth physical controller connectivity.
- Avoid interfering with video streaming and frame generation software.

Compatibility must be verified through actual integration testing.

The implementation agent must record:

- Tested Windows version.
- Tested Chiaki-ng version.
- Tested virtual controller backend version.
- Tested SmoovPlay version.
- Tested controller connection method.
- Known limitations.
- Unsupported configurations.

Compatibility must not be claimed solely because the virtual controller is recognized by Windows.

### 19. Development Roadmap

#### Phase 0: Technical Proof of Concept

Do not implement the full application or graphical interface before validating the fundamental architecture.

Implement a minimal console application.

Required validation:

1. Create a virtual DualShock 4.
2. Confirm Windows recognizes the virtual device.
3. Submit test button reports.
4. Submit intermediate analog trigger values.
5. Submit analog stick reports.
6. Confirm original Chiaki-ng recognizes the virtual controller.
7. Confirm the virtual controller operates during Remote Play.
8. Connect a physical DualSense simultaneously.
9. Verify physical controller input remains available.
10. Verify native adaptive trigger feedback remains available.
11. Verify native haptic feedback remains available.
12. Verify switching between physical and virtual input without reconnection.
13. Verify neutral virtual input does not override physical input.
14. Verify closing the application does not interfere with the physical controller.
15. Verify basic compatibility with SmoovPlay.

If ViGEmBus cannot satisfy the mandatory coexistence requirements, evaluate alternative virtual controller backends before proceeding.

Phase 0 is a hard architectural gate.

Do not proceed until native DualSense coexistence has been demonstrated or any blocking compatibility limitations have been explicitly reported.

#### Phase 1: Functional MVP

Implement:

- Raw keyboard input.
- Raw mouse input.
- Mouse-to-right-stick translation.
- WASD-to-left-stick translation.
- Configurable button mapping.
- Partial analog trigger pressure.
- Capture toggle.
- Emergency release.
- Basic GTA VI profile.
- Mandatory physical DualSense coexistence.
- Basic input arbitration, if required.
- Configuration persistence.
- Minimal diagnostics.

The MVP must support seamless switching between keyboard/mouse and DualSense.

#### Phase 2: Precision Input

Implement:

- Custom response curves.
- Anti-deadzone calibration.
- ADS sensitivity.
- Progressive trigger simulation.
- Incremental trigger simulation.
- Fine analog control.
- Analog steering.
- Multiple mapping layers.
- Mouse DPI calibration.
- Saturation visualization.
- Improved controller arbitration.
- GTA VI-specific calibration.

#### Phase 3: Complete Application

Implement:

- Full WPF interface.
- Visual controller editor.
- Mouse response curve editor.
- Analog trigger editor.
- Profile management.
- Diagnostic tools.
- Coexistence diagnostics.
- System tray integration.
- Configuration import and export.
- Portable distribution.

#### Phase 4: Quality and Security

Perform:

- Performance benchmarks.
- Dependency audit.
- Source code security review.
- Driver security review.
- Extended gameplay testing.
- Physical DualSense regression testing.
- Stress testing.
- Clean build verification.
- Release checksum generation.
- Software Bill of Materials generation.
- Documentation.
- Release preparation.

### 20. Definition of Done

The project is considered successful when:

1. Windows recognizes the application as a separate virtual game controller.
2. Unmodified Chiaki-ng receives virtual controller input correctly.
3. GTA VI is playable using keyboard and mouse.
4. Mouse aiming is stable, responsive and configurable.
5. Analog trigger pressure can be controlled precisely.
6. Partial trigger presses work reliably.
7. Progressive analog presses work reliably.
8. Physical DualSense remains directly accessible to Chiaki-ng.
9. Physical DualSense operation is not degraded.
10. Native adaptive triggers remain functional wherever supported by Chiaki-ng.
11. Native haptic feedback remains functional wherever supported by Chiaki-ng.
12. The user can seamlessly alternate between keyboard/mouse and physical DualSense.
13. No manual input-device switching is required.
14. No Remote Play reconnection is required.
15. No stuck inputs occur during normal operation or focus changes.
16. Application shutdown does not interfere with physical controller operation.
17. Application crashes do not disable physical controllers.
18. The application generates no unauthorized network traffic.
19. The application meets its measured performance requirements.
20. All application binaries can be built from reviewed source code.
21. Security acceptance tests pass.
22. All documented release-blocking compatibility tests pass.

Native DualSense coexistence is a non-negotiable release requirement.

### 21. Implementation Agent Instructions

Before implementing the complete application, validate all critical dependencies and assumptions through a minimal proof of concept.

The implementation agent must:

- Inspect official documentation.
- Inspect relevant dependency source code.
- Verify actual library APIs.
- Verify actual backend capabilities.
- Validate Chiaki-ng multi-controller behavior.
- Validate native DualSense feedback routing.
- Validate controller lifecycle behavior.
- Document assumptions.
- Maintain an architectural decision log.

Do not invent library APIs.

Do not claim compatibility without testing.

Do not claim performance improvements without measurements.

Do not implement workarounds involving process injection or target application modification.

Do not introduce new dependencies without documenting their purpose, license and security implications.

Do not replace, hide or exclusively capture the physical DualSense to simplify implementation.

Do not proceed with UI development before validating the virtual controller and coexistence architecture.

For each implementation phase:

1. Define acceptance criteria.
2. Implement the minimum required functionality.
3. Add automated tests.
4. Execute tests.
5. Measure relevant performance metrics.
6. Review security implications.
7. Review physical controller coexistence implications.
8. Document limitations and unresolved issues.
9. Update architecture documentation.
10. Verify that previous acceptance criteria remain satisfied.

If an implementation defect is identified:

1. Identify the root cause.
2. Fix the implementation.
3. Add a regression test.
4. Add a static analysis rule where applicable.
5. Update AGENTS.md with the preventive engineering rule.
6. Verify that the defect cannot silently reappear.

Preventive rules must be specific, technically enforceable and based on demonstrated defects rather than speculative restrictions.

Do not proceed to the next phase until the current phase satisfies its acceptance criteria.

For tests requiring physical hardware or interactive gameplay, provide explicit manual test procedures and record actual results. Never fabricate successful hardware tests.

### 22. Official Technical References

Windows Raw Input:

https://learn.microsoft.com/en-us/windows/win32/inputdev/using-raw-input

Windows High-Resolution Timing:

https://learn.microsoft.com/en-us/windows/win32/sysinfo/acquiring-high-resolution-time-stamps

ViGEmBus:

https://github.com/nefarius/ViGEmBus

ViGEm.NET:

https://github.com/nefarius/ViGEm.NET

Chiaki-ng:

https://github.com/chiaki-ng/chiaki-ng

Chiaki-ng Virtual Controller Compatibility Discussion:

https://github.com/chiaki-ng/chiaki-ng/issues/753

SDL:

https://github.com/libsdl-org/SDL

HIDMaestro:

https://hidmaestro.org/

The implementation agent must verify the current status, licensing, documentation and compatibility of all referenced technologies before adopting them.

### 23. Initial Implementation Task

Begin with Phase 0 only.

Create the project repository, architecture documentation and a minimal console-based virtual controller proof of concept.

Implement only the functionality required to establish whether the selected virtual controller backend can coexist with a physical DualSense in unmodified Chiaki-ng.

Do not implement WPF, advanced mouse processing, profile editors or production packaging until the fundamental controller architecture has been validated.

The first deliverable must contain:

- Minimal working source code.
- Build instructions.
- Driver installation prerequisites.
- Dependency inventory.
- Basic automated tests.
- Manual hardware acceptance test instructions.
- Documented architecture decisions.
- Known limitations.
- Security considerations.

The first critical milestone is not mouse aiming.

The first critical milestone is proving that a separate virtual controller and a physical DualSense can operate simultaneously through unmodified Chiaki-ng without sacrificing native DualSense functionality.
