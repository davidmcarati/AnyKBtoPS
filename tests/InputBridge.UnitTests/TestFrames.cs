using InputBridge.Core.Input;

namespace InputBridge.UnitTests;

/// <summary>Builds input frames for mapping tests at a fixed tick rate.</summary>
internal sealed class TestFrames
{
    private readonly InputFrame _frame = new();
    private ulong _order;
    private double _time;

    public TestFrames(double tickSeconds = 0.004) => Tick = tickSeconds;

    public double Tick { get; }

    public InputFrame Frame => _frame;

    public TestFrames Press(params string[] keys)
    {
        foreach (var key in keys)
        {
            _frame.SetKey(KeyNames.Parse(key), ++_order);
        }

        return this;
    }

    public TestFrames Release(params string[] keys)
    {
        foreach (var key in keys)
        {
            _frame.SetKey(KeyNames.Parse(key), 0);
        }

        return this;
    }

    /// <summary>Advances time by one tick and sets per-frame motion.</summary>
    public InputFrame Next(int dx = 0, int dy = 0, int wheel = 0)
    {
        _time += Tick;
        _frame.Time = _time;
        _frame.DeltaSeconds = Tick;
        _frame.MouseDx = dx;
        _frame.MouseDy = dy;
        _frame.WheelSteps = wheel;
        return _frame;
    }
}
