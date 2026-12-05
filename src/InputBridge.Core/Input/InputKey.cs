namespace InputBridge.Core.Input;

/// <summary>
/// A keyboard key or mouse input. Keyboard keys use Windows virtual-key codes (0x01..0xFE);
/// mouse buttons and wheel directions use codes above 0xFF.
/// </summary>
public readonly record struct InputKey(ushort Code)
{
    /// <summary>Size of the key code space (all codes are below this).</summary>
    public const int CodeSpace = 0x120;

    public static readonly InputKey None = new(0);

    public static readonly InputKey MouseLeft = new(0x100);
    public static readonly InputKey MouseRight = new(0x101);
    public static readonly InputKey MouseMiddle = new(0x102);
    public static readonly InputKey MouseX1 = new(0x103);
    public static readonly InputKey MouseX2 = new(0x104);

    /// <summary>Wheel impulses: "down" in a frame when at least one notch was turned.</summary>
    public static readonly InputKey WheelUp = new(0x110);
    public static readonly InputKey WheelDown = new(0x111);

    // Generic modifiers (match either side) and their sided variants.
    public static readonly InputKey Shift = new(0x10);
    public static readonly InputKey Ctrl = new(0x11);
    public static readonly InputKey Alt = new(0x12);
    public static readonly InputKey LeftShift = new(0xA0);
    public static readonly InputKey RightShift = new(0xA1);
    public static readonly InputKey LeftCtrl = new(0xA2);
    public static readonly InputKey RightCtrl = new(0xA3);
    public static readonly InputKey LeftAlt = new(0xA4);
    public static readonly InputKey RightAlt = new(0xA5);

    public bool IsNone => Code == 0;

    public bool IsWheel => Code is 0x110 or 0x111;

    public bool IsMouse => Code >= 0x100;

    public bool IsModifier => Code is 0x10 or 0x11 or 0x12 or (>= 0xA0 and <= 0xA5) or 0x5B or 0x5C;

    public override string ToString() => KeyNames.GetName(this);
}
