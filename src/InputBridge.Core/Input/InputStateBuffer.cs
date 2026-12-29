using System.Diagnostics;

namespace InputBridge.Core.Input;

/// <summary>
/// Lock-free hand-off of keyboard/mouse state from the input thread (single writer) to the
/// update loop (single reader). Keys are level state; mouse motion and wheel are accumulated
/// and consumed exactly once by <see cref="ReadInto"/>. A tap that starts and ends between two
/// reads is latched, so it is never lost, and two presses of one key always have a visible release
/// between them. Nothing is ever logged or persisted.
/// </summary>
public sealed class InputStateBuffer
{
    private readonly ulong[] _pressOrder = new ulong[InputKey.CodeSpace];
    private readonly ulong[] _lastPress = new ulong[InputKey.CodeSpace];    // order of the newest press, kept after its release
    private readonly int[] _pressCount = new int[InputKey.CodeSpace];
    private readonly int[] _discardedCount = new int[InputKey.CodeSpace];   // presses before this are void (ReleaseAll)
    private readonly int[] _takenCount = new int[InputKey.CodeSpace];       // reader only: presses shown so far
    private readonly ulong[] _shownOrder = new ulong[InputKey.CodeSpace];   // reader only
    private readonly double[] _shownUntil = new double[InputKey.CodeSpace]; // reader only
    private readonly double[] _releasedUntil = new double[InputKey.CodeSpace]; // reader only
    private int _releaseGeneration;
    private int _seenGeneration;
    private ulong _sequence;
    private long _mouseDx;
    private long _mouseDy;
    private long _wheelUnits;
    private long _events;
    private long _firstPendingTimestamp;
    private long _lastKeyPressTimestamp;

    /// <summary>Windows reports 120 units per wheel notch.</summary>
    public const int WheelDelta = 120;

    /// <summary>
    /// A press stays visible at least this long: a little more than one frame of a 60 fps game.
    /// Normal key presses last longer, so only very short taps are stretched.
    /// </summary>
    public const double MinimumPressSeconds = 0.020;

    /// <summary>
    /// A release stays visible at least this long before the same key shows as pressed again, so a
    /// fast double tap is two presses for the game. Up to <see cref="MaximumWaitingPresses"/> wait meanwhile.
    /// </summary>
    public const double MinimumReleaseSeconds = 0.020;

    /// <summary>
    /// Presses of one key that may wait to be shown. Further ones are dropped, so the game never
    /// keeps receiving old presses after a burst.
    /// </summary>
    public const int MaximumWaitingPresses = 3;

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
            var order = ++_sequence;
            Volatile.Write(ref _pressOrder[key.Code], order);
            Volatile.Write(ref _lastPress[key.Code], order);
            Volatile.Write(ref _pressCount[key.Code], _pressCount[key.Code] + 1);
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
            Volatile.Write(ref _discardedCount[i], Volatile.Read(ref _pressCount[i]));
        }

        // The reader drops its stretched taps too: a release is never delayed.
        Interlocked.Increment(ref _releaseGeneration);

        Interlocked.Exchange(ref _mouseDx, 0);
        Interlocked.Exchange(ref _mouseDy, 0);
        Interlocked.Exchange(ref _wheelUnits, 0);
        Interlocked.Exchange(ref _firstPendingTimestamp, 0);
    }

    /// <summary>
    /// Copies key state and consumes accumulated motion into <paramref name="frame"/>.
    /// <see cref="InputFrame.Time"/> must already be set; it times <see cref="MinimumPressSeconds"/>
    /// and <see cref="MinimumReleaseSeconds"/>.
    /// Returns the timestamp of the oldest event consumed (0 if none) for latency measurement.
    /// </summary>
    public long ReadInto(InputFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var table = frame.PressOrderTable;
        var generation = Volatile.Read(ref _releaseGeneration);
        if (generation != _seenGeneration)
        {
            _seenGeneration = generation;
            Array.Clear(_shownOrder);
            Array.Clear(_releasedUntil);
        }

        for (var i = 0; i < _pressOrder.Length; i++)
        {
            var count = Volatile.Read(ref _pressCount[i]);
            var discarded = Volatile.Read(ref _discardedCount[i]);
            if (discarded - _takenCount[i] > 0)
            {
                _takenCount[i] = discarded;
            }

            // The shown press ended, or a newer one waits: show the release once the press was long enough.
            if (_shownOrder[i] != 0
                && (Volatile.Read(ref _pressOrder[i]) == 0 || count - _takenCount[i] > 0)
                && frame.Time >= _shownUntil[i])
            {
                _shownOrder[i] = 0;
                _releasedUntil[i] = frame.Time + MinimumReleaseSeconds;
            }

            if (_shownOrder[i] == 0 && count - _takenCount[i] > 0 && frame.Time >= _releasedUntil[i])
            {
                _takenCount[i] = Math.Max(_takenCount[i], count - MaximumWaitingPresses) + 1;
                _shownOrder[i] = Volatile.Read(ref _lastPress[i]);
                _shownUntil[i] = frame.Time + MinimumPressSeconds;
            }

            table[i] = _shownOrder[i];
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
