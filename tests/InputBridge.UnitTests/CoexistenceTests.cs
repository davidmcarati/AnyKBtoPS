using InputBridge.Coexistence;
using InputBridge.Core.Diagnostics;
using InputBridge.Core.Input;

namespace InputBridge.UnitTests;

public class DualSenseParserTests
{
    private static byte[] UsbReport(byte lx = 128, byte ly = 128, byte l2 = 0, byte r2 = 0, byte b0 = 0x08, byte b1 = 0, byte b2 = 0)
    {
        var r = new byte[64];
        r[0] = 0x01;
        r[1] = lx;
        r[2] = ly;
        r[3] = 128;
        r[4] = 128;
        r[5] = l2;
        r[6] = r2;
        r[8] = b0;
        r[9] = b1;
        r[10] = b2;
        return r;
    }

    [Fact]
    public void Usb_neutral_report()
    {
        Assert.True(DualSenseReportParser.TryParse(UsbReport(), bluetooth: false, out var s));
        Assert.Equal(0u, s.Buttons);
        Assert.Equal(PadState.HatNeutral, s.Hat);
        Assert.InRange(s.LeftMagnitude, 0f, 0.01f);
    }

    [Fact]
    public void Usb_cross_triggers_and_stick()
    {
        Assert.True(DualSenseReportParser.TryParse(UsbReport(lx: 255, ly: 0, l2: 255, r2: 128, b0: 0x28), false, out var s));
        Assert.Equal(1f, s.LeftX, 2);
        Assert.Equal(1f, s.LeftY, 2); // up is positive
        Assert.Equal(1f, s.L2, 3);
        Assert.InRange(s.R2, 0.49f, 0.51f);
        Assert.Equal(0x2u, s.Buttons); // cross
    }

    [Fact]
    public void L2_R2_digital_bits_are_not_counted_as_buttons()
    {
        Assert.True(DualSenseReportParser.TryParse(UsbReport(b1: 0x0C), false, out var s));
        Assert.Equal(0u, s.Buttons);
    }

    [Fact]
    public void Bluetooth_enhanced_report_is_shifted_by_one()
    {
        var r = new byte[78];
        r[0] = 0x31;
        r[2] = 0;
        r[3] = 128;
        r[4] = 128;
        r[5] = 128;
        r[6] = 0;
        r[7] = 200;
        r[9] = 0x08;
        r[11] = 0x01; // PS
        Assert.True(DualSenseReportParser.TryParse(r, bluetooth: true, out var s));
        Assert.Equal(-1f, s.LeftX, 2);
        Assert.InRange(s.R2, 0.78f, 0.79f);
        Assert.Equal(1u << 12, s.Buttons);
    }

    [Fact]
    public void Bluetooth_simple_report()
    {
        byte[] r = [0x01, 128, 128, 128, 128, 0x08, 0, 0, 255, 0];
        Assert.True(DualSenseReportParser.TryParse(r, bluetooth: true, out var s));
        Assert.Equal(1f, s.L2, 3);
    }

    /// <summary>
    /// Regression: real idle reports from a Bluetooth DualSense in simple mode. Byte 7 carries a
    /// counter in bits 2..7; it must never be read as a button (it made the pad look "in use").
    /// </summary>
    [Theory]
    [InlineData("01818482820800200000000100B5FA45")]
    [InlineData("01818482820800240000000100B5FA45")]
    [InlineData("018184828208003C0000000100B5FA45")]
    [InlineData("01818482820800FC0000000100B5FA45")]
    public void Bluetooth_simple_counter_is_not_a_button(string hex)
    {
        var report = new byte[78];
        Convert.FromHexString(hex).CopyTo(report, 0);
        Assert.True(DualSenseReportParser.TryParse(report, bluetooth: true, out var s));
        Assert.Equal(0u, s.Buttons);
        Assert.False(new PhysicalActivityDetector(0.35f, 0.15f).Update(s));
    }

    [Fact]
    public void Bluetooth_simple_ps_and_touchpad_still_count()
    {
        var report = new byte[78];
        Convert.FromHexString("01818482820800270000").CopyTo(report, 0); // counter 0x24 + PS + touchpad
        Assert.True(DualSenseReportParser.TryParse(report, bluetooth: true, out var s));
        Assert.Equal((1u << 12) | (1u << 13), s.Buttons);
    }

    [Fact]
    public void Unknown_or_short_reports_are_ignored()
    {
        Assert.False(DualSenseReportParser.TryParse(new byte[5], false, out _));
        var r = UsbReport();
        r[0] = 0x05;
        Assert.False(DualSenseReportParser.TryParse(r, false, out _));
    }
}

public class PhysicalActivityDetectorTests
{
    private static PadState Stick(float x) => PadState.Neutral with { LeftX = x };

    [Fact]
    public void Drift_below_threshold_is_ignored()
    {
        var d = new PhysicalActivityDetector(0.3f, 0.15f);
        Assert.False(d.Update(Stick(0.12f)));
        Assert.False(d.Update(PadState.Neutral with { R2 = 0.1f }));
    }

    [Fact]
    public void Deliberate_use_is_detected()
    {
        var d = new PhysicalActivityDetector(0.3f, 0.15f);
        Assert.True(d.Update(Stick(0.5f)));
        Assert.True(new PhysicalActivityDetector(0.3f, 0.15f).Update(PadState.Neutral with { Buttons = 1 }));
        Assert.True(new PhysicalActivityDetector(0.3f, 0.15f).Update(PadState.Neutral with { Hat = 0 }));
        Assert.True(new PhysicalActivityDetector(0.3f, 0.15f).Update(PadState.Neutral with { L2 = 0.3f }));
    }

    [Fact]
    public void Hysteresis_keeps_activity_until_well_below_threshold()
    {
        var d = new PhysicalActivityDetector(0.3f, 0.15f);
        Assert.True(d.Update(Stick(0.4f)));
        Assert.True(d.Update(Stick(0.25f)));   // below threshold, above 60 %
        Assert.False(d.Update(Stick(0.1f)));   // below 60 % of threshold
        Assert.False(d.Update(Stick(0.25f)));  // needs the full threshold again
    }
}

public class InputStateBufferTests
{
    [Fact]
    public void Motion_is_consumed_exactly_once()
    {
        var buffer = new InputStateBuffer();
        var frame = new InputFrame();
        buffer.AddMouseMotion(5, -3);
        buffer.AddMouseMotion(2, 1);
        buffer.ReadInto(frame);
        Assert.Equal(7, frame.MouseDx);
        Assert.Equal(-2, frame.MouseDy);
        buffer.ReadInto(frame);
        Assert.Equal(0, frame.MouseDx);
        Assert.Equal(0, frame.MouseDy);
    }

    [Fact]
    public void High_resolution_wheel_keeps_remainder()
    {
        var buffer = new InputStateBuffer();
        var frame = new InputFrame();
        buffer.AddWheel(60);
        buffer.ReadInto(frame);
        Assert.Equal(0, frame.WheelSteps);
        buffer.AddWheel(90);
        buffer.ReadInto(frame);
        Assert.Equal(1, frame.WheelSteps);
        buffer.AddWheel(-150);
        buffer.ReadInto(frame);
        Assert.Equal(-1, frame.WheelSteps);
    }

    [Fact]
    public void Keys_keep_press_order_and_release_all_clears()
    {
        var buffer = new InputStateBuffer();
        var frame = new InputFrame();
        buffer.KeyDown(KeyNames.Parse("A"));
        buffer.KeyDown(KeyNames.Parse("D"));
        buffer.KeyDown(KeyNames.Parse("A")); // auto-repeat does not change order
        buffer.ReadInto(frame);
        Assert.True(frame.PressOrder(KeyNames.Parse("D")) > frame.PressOrder(KeyNames.Parse("A")));
        Assert.True(frame.IsDown(InputKey.Shift) == false);

        buffer.ReleaseAll();
        buffer.ReadInto(frame);
        Assert.False(frame.AnyKeyDown);
    }

    [Fact]
    public void Tap_shorter_than_one_tick_is_not_lost()
    {
        var buffer = new InputStateBuffer();
        var frame = new InputFrame { Time = 1.0 };
        var key = KeyNames.Parse("V");
        buffer.KeyDown(key);
        buffer.KeyUp(key); // pressed and released before the loop looked

        buffer.ReadInto(frame);
        Assert.True(frame.IsDown(key));

        frame.Time = 1.0 + (InputStateBuffer.MinimumPressSeconds / 2);
        buffer.ReadInto(frame);
        Assert.True(frame.IsDown(key));

        frame.Time = 1.0 + (InputStateBuffer.MinimumPressSeconds * 1.5);
        buffer.ReadInto(frame);
        Assert.False(frame.IsDown(key));
    }

    [Fact]
    public void Normal_press_is_released_without_delay()
    {
        var buffer = new InputStateBuffer();
        var frame = new InputFrame { Time = 1.0 };
        var key = KeyNames.Parse("V");
        buffer.KeyDown(key);
        buffer.ReadInto(frame);
        frame.Time = 1.05;
        buffer.ReadInto(frame);
        Assert.True(frame.IsDown(key));

        buffer.KeyUp(key);
        frame.Time = 1.054;
        buffer.ReadInto(frame);
        Assert.False(frame.IsDown(key));
    }

    [Theory]
    [InlineData(0.0)]   // both taps arrive before the loop looks again
    [InlineData(0.010)] // second tap while the first one is still being stretched
    [InlineData(0.022)] // second tap right after the release became visible
    public void Fast_double_tap_shows_a_release_between_the_presses(double gap)
    {
        const double Tick = 0.004;
        var buffer = new InputStateBuffer();
        var frame = new InputFrame();
        var key = KeyNames.Parse("V");
        var second = false;
        var presses = 0;
        var wasDown = false;
        double changedAt = 0;
        buffer.KeyDown(key);
        buffer.KeyUp(key);
        for (var i = 0; i < 50; i++)
        {
            frame.Time = 1.0 + (i * Tick);
            if (!second && i > 0 && frame.Time - 1.0 >= gap)
            {
                buffer.KeyDown(key);
                buffer.KeyUp(key);
                second = true;
            }

            buffer.ReadInto(frame);
            var down = frame.IsDown(key);
            if (down == wasDown)
            {
                continue;
            }

            if (presses > 0)
            {
                // Every press and the release between them last at least one 60 fps frame.
                Assert.True(frame.Time - changedAt >= 1.0 / 60.0);
            }

            presses += down ? 1 : 0;
            wasDown = down;
            changedAt = frame.Time;
        }

        Assert.Equal(2, presses);
        Assert.False(wasDown);
    }

    [Theory]
    [InlineData(2, false, 2)]
    [InlineData(3, false, 3)]
    [InlineData(10, false, InputStateBuffer.MaximumWaitingPresses)] // a burst never keeps pressing for long
    [InlineData(2, true, 2)]                                        // tap, then hold
    public void Presses_between_two_ticks_are_all_shown(int taps, bool holdLast, int expected)
    {
        var buffer = new InputStateBuffer();
        var frame = new InputFrame();
        var key = KeyNames.Parse("V");
        for (var i = 0; i < taps; i++)
        {
            buffer.KeyDown(key);
            if (i < taps - 1 || !holdLast)
            {
                buffer.KeyUp(key);
            }
        }

        var presses = 0;
        var wasDown = false;
        for (var i = 0; i < 100; i++)
        {
            frame.Time = 1.0 + (i * 0.004);
            buffer.ReadInto(frame);
            var down = frame.IsDown(key);
            presses += down && !wasDown ? 1 : 0;
            wasDown = down;
        }

        Assert.Equal(expected, presses);
        Assert.Equal(holdLast, wasDown);
    }

    [Fact]
    public void Quick_re_press_of_a_held_key_shows_a_release()
    {
        var buffer = new InputStateBuffer();
        var frame = new InputFrame { Time = 1.0 };
        var key = KeyNames.Parse("V");
        buffer.KeyDown(key);
        buffer.ReadInto(frame);

        buffer.KeyUp(key);
        buffer.KeyDown(key); // released and pressed again between two ticks, then held
        frame.Time = 1.1;
        buffer.ReadInto(frame);
        Assert.False(frame.IsDown(key));

        frame.Time = 1.1 + (InputStateBuffer.MinimumReleaseSeconds * 1.1);
        buffer.ReadInto(frame);
        Assert.True(frame.IsDown(key));

        frame.Time = 2.0;
        buffer.ReadInto(frame);
        Assert.True(frame.IsDown(key));
    }

    [Fact]
    public void Release_all_drops_a_stretched_tap_immediately()
    {
        var buffer = new InputStateBuffer();
        var frame = new InputFrame { Time = 1.0 };
        var shown = KeyNames.Parse("V");
        var pending = KeyNames.Parse("B");
        buffer.KeyDown(shown);
        buffer.KeyUp(shown);
        buffer.ReadInto(frame);
        Assert.True(frame.IsDown(shown));

        buffer.KeyDown(pending);
        buffer.KeyUp(pending);
        buffer.ReleaseAll();
        frame.Time = 1.004;
        buffer.ReadInto(frame);
        Assert.False(frame.AnyKeyDown);
    }

    [Fact]
    public void Generic_modifier_matches_either_side()
    {
        var frame = new InputFrame();
        frame.SetKey(InputKey.RightCtrl, 3);
        Assert.True(frame.IsDown(InputKey.Ctrl));
        Assert.False(frame.IsDown(InputKey.Alt));
    }
}

public class LatencyHistogramTests
{
    [Fact]
    public void Percentiles_are_ordered()
    {
        var h = new LatencyHistogram(binWidthMicros: 10, binCount: 1000);
        for (var i = 1; i <= 1000; i++)
        {
            h.Record(i);
        }

        Assert.InRange(h.Percentile(50), 490, 510);
        Assert.InRange(h.Percentile(95), 940, 960);
        Assert.Equal(1000, h.MaxMicros);
        Assert.Equal(1000, h.Count);
    }

    [Fact]
    public void Overflow_and_invalid_values()
    {
        var h = new LatencyHistogram(binWidthMicros: 10, binCount: 10);
        h.Record(double.NaN);
        h.Record(-5);
        h.Record(1_000_000);
        Assert.Equal(1, h.Count);
        Assert.Equal(1_000_000, h.Percentile(99));
        h.Reset();
        Assert.Equal(0, h.Count);
    }
}
