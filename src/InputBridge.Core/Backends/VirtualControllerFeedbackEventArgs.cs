namespace InputBridge.Core.Backends;

/// <summary>Output report a host application sent to a virtual controller.</summary>
public sealed class VirtualControllerFeedbackEventArgs(byte largeMotor, byte smallMotor, LightbarColor? lightbar) : EventArgs
{
    /// <summary>Low-frequency (left/large) motor strength, 0-255.</summary>
    public byte LargeMotor { get; } = largeMotor;

    /// <summary>High-frequency (right/small) motor strength, 0-255.</summary>
    public byte SmallMotor { get; } = smallMotor;

    /// <summary>Light bar color, if the controller type has one.</summary>
    public LightbarColor? Lightbar { get; } = lightbar;
}

/// <summary>RGB light bar color.</summary>
public readonly record struct LightbarColor(byte Red, byte Green, byte Blue);
