namespace InputBridge.Core.Controllers;

/// <summary>
/// Converts normalized analog values to backend report units. This is the only place where
/// float values become integers (spec 8: quantize only when generating backend reports).
/// All methods are allocation-free and treat non-finite input as neutral.
/// </summary>
public static class AxisQuantizer
{
    /// <summary>Neutral value of an unsigned 8-bit stick axis.</summary>
    public const byte UnsignedAxisCenter = 128;

    /// <summary>
    /// Maps [-1, 1] to an unsigned 8-bit axis (0..255, center 128) with 0 at the negative end.
    /// </summary>
    public static byte ToUnsignedAxis(float value)
    {
        value = Sanitize(value);
        if (value == 0f)
        {
            return UnsignedAxisCenter;
        }

        // Negative half: 128 steps (0..127), positive half: 127 steps (129..255).
        var scaled = value < 0f
            ? UnsignedAxisCenter + (value * 128f)
            : UnsignedAxisCenter + (value * 127f);
        return (byte)Math.Clamp(MathF.Round(scaled, MidpointRounding.AwayFromZero), 0f, 255f);
    }

    /// <summary>
    /// DualShock 4 horizontal axis: 0 = full left, 255 = full right.
    /// </summary>
    public static byte ToDualShock4X(float x) => ToUnsignedAxis(x);

    /// <summary>
    /// DualShock 4 vertical axis: 0 = full up, 255 = full down. Our Y is positive-up, so it is inverted.
    /// </summary>
    public static byte ToDualShock4Y(float y) => ToUnsignedAxis(-Sanitize(y));

    /// <summary>Maps [0, 1] trigger pressure to 0..255.</summary>
    public static byte ToTriggerByte(float value)
    {
        value = Math.Clamp(Sanitize(value), 0f, 1f);
        return (byte)MathF.Round(value * 255f, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Maps [-1, 1] to a signed 16-bit XInput axis (-32768..32767, positive = right/up).
    /// </summary>
    public static short ToXInputAxis(float value)
    {
        value = Sanitize(value);
        var scaled = value < 0f ? value * 32768f : value * 32767f;
        return (short)Math.Clamp(MathF.Round(scaled, MidpointRounding.AwayFromZero), short.MinValue, short.MaxValue);
    }

    private static float Sanitize(float value) => float.IsFinite(value) ? Math.Clamp(value, -1f, 1f) : 0f;
}
