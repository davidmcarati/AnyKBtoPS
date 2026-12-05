namespace InputBridge.Core.Input;

/// <summary>
/// The keyboard/mouse input consumed by one update tick. Reused between ticks (no allocations).
/// Mouse deltas and wheel steps in a frame are consumed exactly once.
/// </summary>
public sealed class InputFrame
{
    private readonly ulong[] _pressOrder = new ulong[InputKey.CodeSpace];

    /// <summary>Monotonic time of this frame in seconds.</summary>
    public double Time { get; set; }

    /// <summary>Seconds since the previous frame.</summary>
    public double DeltaSeconds { get; set; }

    /// <summary>Raw mouse counts since the previous frame (+X right, +Y down, like Windows).</summary>
    public int MouseDx { get; set; }

    public int MouseDy { get; set; }

    /// <summary>Wheel notches since the previous frame (+ = away from the user / up).</summary>
    public int WheelSteps { get; set; }

    /// <summary>Raw input events (keys, buttons, moves) that arrived for this frame.</summary>
    public int EventCount { get; set; }

    internal ulong[] PressOrderTable => _pressOrder;

    /// <summary>
    /// Press order of a key: 0 when released, otherwise a number that increases with every key press,
    /// so a later press has a larger value (used for "last pressed wins").
    /// </summary>
    public ulong PressOrder(InputKey key)
    {
        switch (key.Code)
        {
            case 0x10:
                return Math.Max(_pressOrder[0xA0], _pressOrder[0xA1]);
            case 0x11:
                return Math.Max(_pressOrder[0xA2], _pressOrder[0xA3]);
            case 0x12:
                return Math.Max(_pressOrder[0xA4], _pressOrder[0xA5]);
            case 0x110:
                return WheelSteps > 0 ? ulong.MaxValue : 0;
            case 0x111:
                return WheelSteps < 0 ? ulong.MaxValue : 0;
            default:
                return key.Code < InputKey.CodeSpace ? _pressOrder[key.Code] : 0;
        }
    }

    public bool IsDown(InputKey key) => PressOrder(key) != 0;

    /// <summary>Number of impulses for a wheel key this frame, 1/0 for other keys.</summary>
    public int ImpulseCount(InputKey key) => key.Code switch
    {
        0x110 => Math.Max(WheelSteps, 0),
        0x111 => Math.Max(-WheelSteps, 0),
        _ => IsDown(key) ? 1 : 0,
    };

    /// <summary>True when any key or mouse button is held.</summary>
    public bool AnyKeyDown
    {
        get
        {
            foreach (var order in _pressOrder)
            {
                if (order != 0)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Test/helper setter. Order 0 releases the key.</summary>
    public void SetKey(InputKey key, ulong order)
    {
        if (key.Code is > 0 and < InputKey.CodeSpace && !key.IsWheel)
        {
            _pressOrder[key.Code] = order;
        }
    }

    /// <summary>Releases every key and clears motion.</summary>
    public void Clear()
    {
        Array.Clear(_pressOrder);
        MouseDx = 0;
        MouseDy = 0;
        WheelSteps = 0;
        EventCount = 0;
    }
}
