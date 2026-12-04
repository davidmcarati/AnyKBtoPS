using InputBridge.Core.Controllers;

namespace InputBridge.UnitTests;

public class AxisQuantizerTests
{
    [Theory]
    [InlineData(0f, 128)]
    [InlineData(-1f, 0)]
    [InlineData(1f, 255)]
    [InlineData(-2f, 0)]
    [InlineData(2f, 255)]
    [InlineData(float.NaN, 128)]
    [InlineData(float.PositiveInfinity, 128)]
    public void Unsigned_axis_limits_and_neutral(float input, byte expected) =>
        Assert.Equal(expected, AxisQuantizer.ToUnsignedAxis(input));

    [Fact]
    public void Unsigned_axis_is_monotonic()
    {
        var previous = AxisQuantizer.ToUnsignedAxis(-1f);
        for (var i = -1000; i <= 1000; i++)
        {
            var current = AxisQuantizer.ToUnsignedAxis(i / 1000f);
            Assert.True(current >= previous, $"not monotonic at {i / 1000f}");
            previous = current;
        }
    }

    [Fact]
    public void Tiny_deflection_leaves_center()
    {
        // Smallest representable steps must not be swallowed by rounding toward center forever.
        Assert.Equal(129, AxisQuantizer.ToUnsignedAxis(1f / 127f));
        Assert.Equal(127, AxisQuantizer.ToUnsignedAxis(-1f / 128f));
    }

    [Fact]
    public void DualShock4_y_axis_is_inverted_up_is_zero()
    {
        Assert.Equal(0, AxisQuantizer.ToDualShock4Y(1f));
        Assert.Equal(255, AxisQuantizer.ToDualShock4Y(-1f));
        Assert.Equal(128, AxisQuantizer.ToDualShock4Y(0f));
    }

    [Fact]
    public void DualShock4_x_axis_right_is_max()
    {
        Assert.Equal(255, AxisQuantizer.ToDualShock4X(1f));
        Assert.Equal(0, AxisQuantizer.ToDualShock4X(-1f));
    }

    [Theory]
    [InlineData(0f, 0)]
    [InlineData(0.25f, 64)]
    [InlineData(0.5f, 128)]
    [InlineData(0.75f, 191)]
    [InlineData(1f, 255)]
    [InlineData(-0.5f, 0)]
    [InlineData(3f, 255)]
    [InlineData(float.NaN, 0)]
    public void Trigger_bytes_cover_full_range_with_intermediate_values(float input, byte expected) =>
        Assert.Equal(expected, AxisQuantizer.ToTriggerByte(input));

    [Fact]
    public void Five_percent_trigger_steps_are_all_distinct()
    {
        var seen = new HashSet<byte>();
        for (var step = 0; step <= 20; step++)
        {
            Assert.True(seen.Add(AxisQuantizer.ToTriggerByte(step * 0.05f)));
        }
    }

    [Theory]
    [InlineData(0f, 0)]
    [InlineData(1f, short.MaxValue)]
    [InlineData(-1f, short.MinValue)]
    [InlineData(float.NaN, 0)]
    [InlineData(-5f, short.MinValue)]
    public void XInput_axis_limits(float input, short expected) =>
        Assert.Equal(expected, AxisQuantizer.ToXInputAxis(input));
}
