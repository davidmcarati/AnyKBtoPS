namespace InputBridge.Core.Controllers;

/// <summary>
/// Complete, backend-independent snapshot of a virtual controller.
/// Analog values stay normalized floats; they are quantized only by a backend when it builds
/// its own report (spec 8). This is a value type so the update loop can build states without
/// allocating.
/// </summary>
public readonly record struct ControllerState
{
    private readonly float _leftTrigger;
    private readonly float _rightTrigger;

    /// <summary>All buttons released, sticks centered, triggers at 0, D-pad neutral.</summary>
    public static readonly ControllerState Neutral;

    public ControllerButtons Buttons { get; init; }

    public DPadDirection DPad { get; init; }

    public StickPosition LeftStick { get; init; }

    public StickPosition RightStick { get; init; }

    /// <summary>L2 pressure in [0, 1]. Out-of-range or non-finite input is clamped/zeroed.</summary>
    public float LeftTrigger
    {
        get => _leftTrigger;
        init => _leftTrigger = ClampTrigger(value);
    }

    /// <summary>R2 pressure in [0, 1]. Out-of-range or non-finite input is clamped/zeroed.</summary>
    public float RightTrigger
    {
        get => _rightTrigger;
        init => _rightTrigger = ClampTrigger(value);
    }

    /// <summary>True when the state is exactly <see cref="Neutral"/>.</summary>
    public bool IsNeutral => this == Neutral;

    /// <summary>
    /// Returns a copy with every input the target controller cannot represent removed, so an
    /// unsupported capability is never silently faked (spec 5).
    /// </summary>
    public ControllerState MaskTo(ControllerCapabilities capabilities)
    {
        var allowed = ControllerButtons.Standard;
        if (capabilities.HasFlag(ControllerCapabilities.PsButton))
        {
            allowed |= ControllerButtons.Ps;
        }

        if (capabilities.HasFlag(ControllerCapabilities.TouchpadClick))
        {
            allowed |= ControllerButtons.TouchpadClick;
        }

        var masked = this with { Buttons = Buttons & allowed };
        if (!capabilities.HasFlag(ControllerCapabilities.AnalogTriggers))
        {
            masked = masked with
            {
                LeftTrigger = LeftTrigger >= 0.5f ? 1f : 0f,
                RightTrigger = RightTrigger >= 0.5f ? 1f : 0f,
            };
        }

        return masked;
    }

    private static float ClampTrigger(float value) => float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 0f;
}
