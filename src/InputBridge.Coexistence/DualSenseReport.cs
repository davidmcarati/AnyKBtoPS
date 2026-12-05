namespace InputBridge.Coexistence;

/// <summary>
/// Decoded physical controller state, normalized. Sticks: [-1, 1] with Y positive up; triggers: [0, 1].
/// <see cref="Buttons"/> holds digital buttons except L2/R2 (which are covered by the analog values).
/// </summary>
public readonly record struct PadState(
    float LeftX,
    float LeftY,
    float RightX,
    float RightY,
    float L2,
    float R2,
    uint Buttons,
    byte Hat)
{
    /// <summary>Hat switch value meaning "no direction".</summary>
    public const byte HatNeutral = 8;

    public static readonly PadState Neutral = new(0, 0, 0, 0, 0, 0, 0, HatNeutral);

    public float LeftMagnitude => MathF.Sqrt((LeftX * LeftX) + (LeftY * LeftY));

    public float RightMagnitude => MathF.Sqrt((RightX * RightX) + (RightY * RightY));
}

/// <summary>
/// Parses DualSense input reports (as returned by ReadFile on the HID device, report id first).
/// Layouts:
/// <list type="bullet">
/// <item>USB, id 0x01 (64 bytes): sticks [1..4], L2 [5], R2 [6], buttons [8..10].</item>
/// <item>Bluetooth enhanced, id 0x31 (78 bytes): same fields shifted by one byte.</item>
/// <item>Bluetooth simple, id 0x01 (10 bytes): sticks [1..4], buttons [5..7], L2 [8], R2 [9].</item>
/// </list>
/// Only used to detect deliberate physical use. Reports are never stored or forwarded.
/// </summary>
public static class DualSenseReportParser
{
    public static bool TryParse(ReadOnlySpan<byte> report, bool bluetooth, out PadState state)
    {
        state = PadState.Neutral;
        if (report.Length < 10)
        {
            return false;
        }

        switch (report[0])
        {
            case 0x31 when report.Length >= 12:
                state = Decode(report[2], report[3], report[4], report[5], report[6], report[7], report[9], report[10], report[11]);
                return true;
            case 0x01 when !bluetooth && report.Length >= 11:
                state = Decode(report[1], report[2], report[3], report[4], report[5], report[6], report[8], report[9], report[10]);
                return true;
            case 0x01 when bluetooth:
                // Byte 7 = PS (bit 0) + touchpad (bit 1) + a report counter in bits 2..7.
                // Only the two low bits are buttons (regression: the counter showed up as "mute").
                state = Decode(report[1], report[2], report[3], report[4], report[8], report[9], report[5], report[6], (byte)(report[7] & 0x03));
                return true;
            default:
                return false;
        }
    }

    private static PadState Decode(byte lx, byte ly, byte rx, byte ry, byte l2, byte r2, byte b0, byte b1, byte b2)
    {
        var hat = (byte)(b0 & 0x0F);
        var face = (uint)(b0 >> 4);                        // square, cross, circle, triangle
        var shoulder = (uint)(b1 & ~0x0C) & 0xFF;          // L1, R1, (L2, R2 removed), create, options, L3, R3
        var system = (uint)(b2 & 0x07);                    // PS, touchpad click, mute
        var buttons = face | (shoulder << 4) | (system << 12);
        return new PadState(Axis(lx), -Axis(ly), Axis(rx), -Axis(ry), l2 / 255f, r2 / 255f, buttons, hat > 8 ? PadState.HatNeutral : hat);
    }

    private static float Axis(byte value) => Math.Clamp((value - 128) / 127f, -1f, 1f);
}

/// <summary>
/// Decides whether a physical pad is being used deliberately. Sticks need to pass a threshold
/// (so drift is ignored) and must fall below 60 % of it before the pad counts as idle again
/// (hysteresis). Any button, D-pad press or trigger above its threshold counts immediately.
/// </summary>
public sealed class PhysicalActivityDetector(float stickThreshold, float triggerThreshold)
{
    private const float Hysteresis = 0.6f;

    public bool IsActive { get; private set; }

    public float StickThreshold { get; set; } = stickThreshold;

    public float TriggerThreshold { get; set; } = triggerThreshold;

    public bool Update(in PadState state)
    {
        var scale = IsActive ? Hysteresis : 1f;
        var stick = Math.Max(state.LeftMagnitude, state.RightMagnitude) > StickThreshold * scale;
        var trigger = Math.Max(state.L2, state.R2) > TriggerThreshold * scale;
        var digital = state.Buttons != 0 || state.Hat != PadState.HatNeutral;
        IsActive = stick || trigger || digital;
        return IsActive;
    }
}
