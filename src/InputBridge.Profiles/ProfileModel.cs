using InputBridge.Analog;
using InputBridge.Core.Controllers;

namespace InputBridge.Profiles;

/// <summary>A complete, self-contained controller profile (one JSON file).</summary>
public sealed class Profile
{
    /// <summary>Schema version this build writes.</summary>
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name { get; set; } = "New profile";

    /// <summary>
    /// Version of a built-in profile's defaults. When a newer build ships changed defaults, a saved
    /// copy with a lower revision is backed up and replaced (custom profiles keep 0 and are never touched).
    /// </summary>
    public int DefaultsRevision { get; set; }

    public VirtualControllerType ControllerType { get; set; } = VirtualControllerType.DualShock4;

    /// <summary>Controller report rate: 125, 200, 250 or 500 Hz.</summary>
    public int UpdateRateHz { get; set; } = 250;

    public CaptureSettings Capture { get; set; } = new();

    public HotkeySettings Hotkeys { get; set; } = new();

    public CoexistenceSettings Coexistence { get; set; } = new();

    /// <summary>Layers in priority order: index 0 is the always-active base layer; later layers override earlier ones.</summary>
    public List<MappingLayer> Layers { get; set; } = [];
}

public enum CaptureMode
{
    /// <summary>Hotkeys never start capture.</summary>
    Disabled,

    /// <summary>Capture is effective only while one of the target processes has focus.</summary>
    TargetWindow,

    /// <summary>Capture is effective regardless of focus (explicit opt-in).</summary>
    Global,
}

public sealed class CaptureSettings
{
    public CaptureMode Mode { get; set; } = CaptureMode.TargetWindow;

    /// <summary>Process names (without .exe) that count as the target window.</summary>
    public List<string> TargetProcesses { get; set; } = ["chiaki", "chiaki-ng"];

    /// <summary>While capture is effective, mapped keys and mouse buttons are not passed to other applications.</summary>
    public bool SuppressInput { get; set; } = true;

    /// <summary>While capture is effective, keep the cursor inside the target window.</summary>
    public bool LockCursor { get; set; } = true;

    /// <summary>
    /// Also accept key presses sent by other programs (SendInput: AutoHotkey, on-screen keyboards,
    /// assistive tools). Off by default: any program running as the user could then press buttons.
    /// Keyboard only; injected mouse input is always ignored.
    /// </summary>
    public bool AcceptInjectedKeyboard { get; set; }
}

public sealed class HotkeySettings
{
    public string ToggleCapture { get; set; } = "F8";

    public string NextLayer { get; set; } = "F9";

    public string FineControl { get; set; } = "F10";

    public string EmergencyRelease { get; set; } = "Ctrl+Alt+F12";
}

public sealed class CoexistenceSettings
{
    /// <summary>Watch the physical DualSense (read-only, shared) and give it priority.</summary>
    public bool MonitorPhysicalController { get; set; } = true;

    /// <summary>Physical stick deflection that counts as deliberate use (0..1). Lower values are treated as drift.</summary>
    public float StickThreshold { get; set; } = 0.35f;

    /// <summary>Physical trigger pressure that counts as deliberate use (0..1).</summary>
    public float TriggerThreshold { get; set; } = 0.15f;

    /// <summary>The physical pad must be idle this long before keyboard/mouse take over again.</summary>
    public int ReleaseHoldMs { get; set; } = 400;
}

/// <summary>Where mouse movement goes.</summary>
public enum MouseTarget
{
    RightStick,
    LeftStick,
    None,
}

public sealed class MouseSettings
{
    public MouseTarget Target { get; set; } = MouseTarget.RightStick;

    public float Dpi { get; set; } = 800f;

    public float FullDeflectionSpeed { get; set; } = 4f;

    public float SensitivityX { get; set; } = 1f;

    public float SensitivityY { get; set; } = 1f;

    /// <summary>Context multiplier (e.g. ADS / sniper).</summary>
    public float Multiplier { get; set; } = 1f;

    public bool InvertX { get; set; }

    public bool InvertY { get; set; }

    public CurveSpec Curve { get; set; } = new();

    public float AntiDeadzone { get; set; } = 0.12f;

    public float MaxDeflection { get; set; } = 1f;

    public float WindowMs { get; set; } = 8f;

    public float Smoothing { get; set; }

    public float JitterSpeed { get; set; } = 0.02f;

    public float Acceleration { get; set; }

    public MouseParameters ToParameters() => new()
    {
        Dpi = Dpi,
        FullDeflectionSpeed = FullDeflectionSpeed,
        SensitivityX = SensitivityX,
        SensitivityY = SensitivityY,
        Multiplier = Multiplier,
        InvertX = InvertX,
        InvertY = InvertY,
        AntiDeadzone = AntiDeadzone,
        MaxDeflection = MaxDeflection,
        WindowMs = WindowMs,
        Smoothing = Smoothing,
        JitterSpeed = JitterSpeed,
        Acceleration = Acceleration,
    };
}

public enum OpposingResolution
{
    /// <summary>The most recently pressed direction wins.</summary>
    LastPressed,

    /// <summary>Opposing directions cancel to neutral.</summary>
    Neutral,
}

public sealed class MovementSettings
{
    /// <summary>Held key that scales digital stick movement down (walk). Empty = none.</summary>
    public string? SlowModifier { get; set; } = "LeftAlt";

    public float SlowMagnitude { get; set; } = 0.45f;

    public OpposingResolution Opposing { get; set; } = OpposingResolution.LastPressed;

    /// <summary>Time for digital stick input to travel from center to full (0 = instant). Useful for steering.</summary>
    public float RampMs { get; set; }
}

public sealed class MappingLayer
{
    public string Name { get; set; } = "Layer";

    /// <summary>Layer is active while this key is held.</summary>
    public string? HoldKey { get; set; }

    /// <summary>Each press toggles the layer.</summary>
    public string? ToggleKey { get; set; }

    /// <summary>
    /// Pressing this key makes this the selected mode (e.g. 1 = on foot, 2 = driving). Selecting the
    /// base layer returns to "base only". Hold layers (e.g. aiming) still apply on top.
    /// </summary>
    public string? SelectKey { get; set; }

    /// <summary>The layer toggled by the "fine analog control" hotkey.</summary>
    public bool IsFineControl { get; set; }

    /// <summary>Mouse settings for this context; null inherits from lower layers.</summary>
    public MouseSettings? Mouse { get; set; }

    /// <summary>Digital movement settings; null inherits.</summary>
    public MovementSettings? Movement { get; set; }

    public List<Binding> Bindings { get; set; } = [];
}

/// <summary>Logical controller output a binding drives.</summary>
public enum ControllerAction
{
    None,
    Cross,
    Circle,
    Square,
    Triangle,
    L1,
    R1,
    L2,
    R2,
    L3,
    R3,
    Options,
    Share,
    Ps,
    TouchpadClick,
    DPadUp,
    DPadDown,
    DPadLeft,
    DPadRight,
    LeftStickUp,
    LeftStickDown,
    LeftStickLeft,
    LeftStickRight,
    RightStickUp,
    RightStickDown,
    RightStickLeft,
    RightStickRight,
}

/// <summary>How a binding produces an analog value (spec §7).</summary>
public enum AnalogMode
{
    /// <summary>Held = <see cref="Binding.Value"/>.</summary>
    Fixed,

    /// <summary>Rises from InitialValue to Max over RiseMs while held, falls over ReleaseMs.</summary>
    Progressive,

    /// <summary>Each press / wheel notch adds Step (may be negative), clamped to [Min, Max].</summary>
    Incremental,

    /// <summary>Each press cycles through ToggleValues.</summary>
    Toggle,

    /// <summary>A press sets incremental/toggle values of this trigger (in this layer) back to 0.</summary>
    Reset,
}

public sealed class Binding
{
    /// <summary>Key or mouse input name (see KeyNames).</summary>
    public string Input { get; set; } = string.Empty;

    /// <summary>All of these must be held. The matching binding with the most modifiers wins.</summary>
    public List<string> Modifiers { get; set; } = [];

    public ControllerAction Action { get; set; }

    public AnalogMode Mode { get; set; } = AnalogMode.Fixed;

    /// <summary>Fixed value, stick magnitude, or (for buttons) ignored.</summary>
    public float Value { get; set; } = 1f;

    public float InitialValue { get; set; }

    public float RiseMs { get; set; } = 800f;

    public float ReleaseMs { get; set; } = 150f;

    public CurveSpec? Curve { get; set; }

    public float Step { get; set; } = 0.05f;

    public float Min { get; set; }

    public float Max { get; set; } = 1f;

    /// <summary>Incremental value survives the layer being switched off.</summary>
    public bool Persistent { get; set; } = true;

    public List<float> ToggleValues { get; set; } = [];
}
