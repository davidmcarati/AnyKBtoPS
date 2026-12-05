using System.Diagnostics;

namespace InputBridge.Core.Input;

/// <summary>
/// Lock-free hand-off of keyboard/mouse state from the input thread (single writer) to the
/// update loop (single reader). Keys are level state; mouse motion and wheel are accumulated
/// and consumed exactly once by <see cref="ReadInto"/>. Nothing is ever logged or persisted.
/// </summary>
public sealed class InputStateBuffer
{
    private readonly ulong[] _pressOrder = new ulong[InputKey.CodeSpace];
    private ulong _sequence;
    private long _mouseDx;
    private long _mouseDy;
    private long _wheelUnits;
    private long _events;
    private long _firstPendingTimestamp;
    private long _lastKeyPressTimestamp;

    /// <summary>Windows reports 120 units per wheel notch.</summary>
    public const int WheelDelta = 120;

    /// <summary>Total raw events received (for rate statistics).</summary>
    public long TotalEvents => Interlocked.Read(ref _events);

    /// <summary><see cref="Stopwatch"/> timestamp of the most recent key/button press.</summary>
    public long LastKeyPressTimestamp => Interlocked.Read(ref _lastKeyPressTimestamp);

    public void KeyDown(InputKey key)
    {
        if (key.Code is 0 or >= InputKey.CodeSpace || key.IsWheel)
        {
            return;
        }

        MarkEvent();
        if (Volatile.Read(ref _pressOrder[key.Code]) == 0)
        {
            Volatile.Write(ref _pressOrder[key.Code], ++_sequence);
            Interlocked.Exchange(ref _lastKeyPressTimestamp, Stopwatch.GetTimestamp());
        }
    }

    public void KeyUp(InputKey key)
    {
        if (key.Code is 0 or >= InputKey.CodeSpace || key.IsWheel)
        {
            return;
        }

        MarkEvent();
        Volatile.Write(ref _pressOrder[key.Code], 0UL);
    }

    public bool IsDown(InputKey key) =>
        key.Code is > 0 and < InputKey.CodeSpace && Volatile.Read(ref _pressOrder[key.Code]) != 0;

    public void AddMouseMotion(int dx, int dy)
    {
        MarkEvent();
        Interlocked.Add(ref _mouseDx, dx);
        Interlocked.Add(ref _mouseDy, dy);
    }

    /// <summary>Adds raw wheel units (multiples or fractions of 120).</summary>
    public void AddWheel(int units)
    {
        MarkEvent();
        Interlocked.Add(ref _wheelUnits, units);
        Interlocked.Exchange(ref _lastKeyPressTimestamp, Stopwatch.GetTimestamp());
    }

    /// <summary>Releases all keys and discards pending motion (capture stop, emergency release).</summary>
    public void ReleaseAll()
    {
        for (var i = 0; i < _pressOrder.Length; i++)
        {
            Volatile.Write(ref _pressOrder[i], 0UL);
        }

        Interlocked.Exchange(ref _mouseDx, 0);
        Interlocked.Exchange(ref _mouseDy, 0);
        Interlocked.Exchange(ref _wheelUnits, 0);
        Interlocked.Exchange(ref _firstPendingTimestamp, 0);
    }

    /// <summary>
    /// Copies key state and consumes accumulated motion into <paramref name="frame"/>.
    /// Returns the timestamp of the oldest event consumed (0 if none) for latency measurement.
    /// </summary>
    public long ReadInto(InputFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var table = frame.PressOrderTable;
        for (var i = 0; i < _pressOrder.Length; i++)
        {
            table[i] = Volatile.Read(ref _pressOrder[i]);
        }

        frame.MouseDx = (int)Math.Clamp(Interlocked.Exchange(ref _mouseDx, 0), int.MinValue, int.MaxValue);
        frame.MouseDy = (int)Math.Clamp(Interlocked.Exchange(ref _mouseDy, 0), int.MinValue, int.MaxValue);

        // Whole notches are consumed; a high-resolution wheel's remainder stays for the next frame.
        var wheel = Interlocked.Read(ref _wheelUnits);
        var steps = (int)(wheel / WheelDelta);
        if (steps != 0)
        {
            Interlocked.Add(ref _wheelUnits, -steps * (long)WheelDelta);
        }

        frame.WheelSteps = steps;
        return Interlocked.Exchange(ref _firstPendingTimestamp, 0);
    }

    private void MarkEvent()
    {
        Interlocked.Increment(ref _events);
        Interlocked.CompareExchange(ref _firstPendingTimestamp, Stopwatch.GetTimestamp(), 0);
    }
}
