using InputBridge.Analog;

namespace InputBridge.UnitTests;

public class ResponseCurveTests
{
    public static TheoryData<CurveSpec> ValidCurves() =>
    [
        new CurveSpec(),
        new CurveSpec { Kind = CurveKind.Power, Exponent = 2f },
        new CurveSpec { Kind = CurveKind.Power, Exponent = 0.5f },
        new CurveSpec { Kind = CurveKind.Exponential, Steepness = 3f },
        new CurveSpec { Kind = CurveKind.Exponential, Steepness = -2f },
        new CurveSpec { Kind = CurveKind.Piecewise, Points = [new(0.2f, 0.1f), new(0.6f, 0.6f), new(1f, 1f)] },
    ];

    [Theory]
    [MemberData(nameof(ValidCurves))]
    public void Valid_curves_are_monotonic_and_bounded(CurveSpec spec)
    {
        var curve = ResponseCurve.FromSpec(spec);
        Assert.Equal(0f, curve.Evaluate(0f), 4);
        var previous = 0f;
        for (var i = 0; i <= 1000; i++)
        {
            var y = curve.Evaluate(i / 1000f);
            Assert.InRange(y, 0f, 1f);
            Assert.True(y >= previous - 1e-6f);
            previous = y;
        }
    }

    [Fact]
    public void Non_monotonic_piecewise_is_rejected()
    {
        var spec = new CurveSpec { Kind = CurveKind.Piecewise, Points = [new(0.2f, 0.5f), new(0.5f, 0.3f), new(1f, 1f)] };
        Assert.NotEmpty(ResponseCurve.Validate(spec));
        Assert.Throws<ArgumentException>(() => ResponseCurve.FromSpec(spec));
    }

    [Theory]
    [InlineData(CurveKind.Power, 0f)]
    [InlineData(CurveKind.Power, float.NaN)]
    [InlineData(CurveKind.Exponential, 0f)]
    public void Out_of_range_parameters_are_rejected(CurveKind kind, float parameter)
    {
        var spec = new CurveSpec { Kind = kind, Exponent = parameter, Steepness = parameter };
        Assert.NotEmpty(ResponseCurve.Validate(spec));
    }

    [Fact]
    public void Piecewise_interpolates()
    {
        var curve = ResponseCurve.FromSpec(new CurveSpec { Kind = CurveKind.Piecewise, Points = [new(0f, 0f), new(0.5f, 0.2f), new(1f, 1f)] });
        Assert.Equal(0.1f, curve.Evaluate(0.25f), 4);
        Assert.Equal(0.6f, curve.Evaluate(0.75f), 4);
    }
}

public class MouseStickProcessorTests
{
    private static readonly MouseParameters P = MouseParameters.Default with { AntiDeadzone = 0, JitterSpeed = 0 };

    /// <summary>Feeds a constant hand speed for 0.5 s at a given polling rate, ticking at 250 Hz.</summary>
    private static float SteadyOutput(double countsPerSecond, int pollingHz, in MouseParameters p)
    {
        var processor = new MouseStickProcessor();
        const double tick = 0.004;
        var time = 0.0;
        var nextPoll = 0.0;
        var countsPerPoll = countsPerSecond / pollingHz;
        double carry = 0;
        MouseStickResult result = default;
        for (var i = 0; i < 125; i++)
        {
            time += tick;
            var dx = 0;
            while (nextPoll <= time)
            {
                carry += countsPerPoll;
                var whole = (int)carry;
                dx += whole;
                carry -= whole;
                nextPoll += 1.0 / pollingHz;
            }

            result = processor.Process(dx, 0, time, tick, p, ResponseCurve.Linear);
        }

        return result.Stick.X;
    }

    [Fact]
    public void Output_is_independent_of_polling_rate()
    {
        var p = P with { WindowMs = 16 };
        var at125 = SteadyOutput(1600, 125, p);
        var at1000 = SteadyOutput(1600, 1000, p);
        var at8000 = SteadyOutput(1600, 8000, p);
        Assert.InRange(at125, at1000 - 0.05f, at1000 + 0.05f);
        Assert.InRange(at8000, at1000 - 0.05f, at1000 + 0.05f);
        Assert.InRange(at1000, 0.45f, 0.55f); // 1600 counts/s / 800 dpi = 2 in/s; full at 4 in/s
    }

    [Fact]
    public void Returns_to_center_within_50ms_without_motion()
    {
        var processor = new MouseStickProcessor();
        var t = 0.004;
        processor.Process(20, 0, t, 0.004, P, ResponseCurve.Linear);
        MouseStickResult r = default;
        for (var i = 0; i < 14; i++)
        {
            t += 0.004;
            r = processor.Process(0, 0, t, 0.004, P, ResponseCurve.Linear);
        }

        Assert.Equal(0f, r.Stick.Magnitude);
    }

    /// <summary>
    /// Regression (owner report "the camera moves in jerks"): slow hand movement delivers a count only
    /// every few ticks. The output must stay steady instead of flickering between 0 and the anti-deadzone.
    /// </summary>
    [Fact]
    public void Slow_movement_does_not_flicker_to_zero()
    {
        var processor = new MouseStickProcessor();
        var p = P with { AntiDeadzone = 0.19f };
        var t = 0.0;
        var outputs = new List<float>();
        for (var i = 0; i < 250; i++)
        {
            t += 0.004;
            var dx = i % 3 == 0 ? 1 : 0; // ~83 counts/s at 800 DPI ≈ 0.1 in/s
            outputs.Add(processor.Process(dx, 0, t, 0.004, p, ResponseCurve.Linear).Stick.X);
        }

        var steady = outputs.Skip(25).ToList();
        Assert.All(steady, x => Assert.True(x >= 0.19f, $"output dropped to {x}"));
        Assert.True(steady.Max() - steady.Min() < 0.02f, $"output varies {steady.Min()}..{steady.Max()}");
    }

    [Fact]
    public void Long_stall_does_not_produce_a_spike()
    {
        var processor = new MouseStickProcessor();
        // 200 ms of accumulated movement arrives in one frame after a stall.
        var r = processor.Process(400, 0, 0.2, 0.2, P, ResponseCurve.Linear);
        // 400 counts / 0.2 s = 2000 counts/s = 2.5 in/s → 0.625, not 400/0.008 s.
        Assert.InRange(r.Stick.X, 0.6f, 0.65f);
        Assert.False(r.Saturated);
    }

    [Fact]
    public void Fast_motion_saturates_but_never_exceeds_unit_magnitude()
    {
        var processor = new MouseStickProcessor();
        var r = processor.Process(500, -500, 0.004, 0.004, P, ResponseCurve.Linear);
        Assert.True(r.Saturated);
        Assert.InRange(r.Stick.Magnitude, 0.99f, 1.0001f);
    }

    [Fact]
    public void Anti_deadzone_sets_minimum_output_for_any_motion()
    {
        var processor = new MouseStickProcessor();
        var r = processor.Process(1, 0, 0.004, 0.004, P with { AntiDeadzone = 0.2f }, ResponseCurve.Linear);
        Assert.True(r.Stick.X >= 0.2f);
    }

    [Fact]
    public void Inversion_and_vertical_direction()
    {
        var processor = new MouseStickProcessor();
        var up = processor.Process(0, -10, 0.004, 0.004, P, ResponseCurve.Linear);
        Assert.True(up.Stick.Y > 0);
        processor.Reset();
        var inverted = processor.Process(0, -10, 0.004, 0.004, P with { InvertY = true }, ResponseCurve.Linear);
        Assert.True(inverted.Stick.Y < 0);
    }

    [Fact]
    public void Max_deflection_limits_output()
    {
        var processor = new MouseStickProcessor();
        var r = processor.Process(1000, 0, 0.004, 0.004, P with { MaxDeflection = 0.7f }, ResponseCurve.Linear);
        Assert.Equal(0.7f, r.Stick.X, 3);
    }
}
