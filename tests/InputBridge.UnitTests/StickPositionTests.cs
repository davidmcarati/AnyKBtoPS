using InputBridge.Core.Controllers;

namespace InputBridge.UnitTests;

public class StickPositionTests
{
    [Fact]
    public void Center_is_zero()
    {
        Assert.Equal(0f, StickPosition.Center.X);
        Assert.Equal(0f, StickPosition.Center.Y);
        Assert.Equal(0f, StickPosition.Center.Magnitude);
    }

    [Theory]
    [InlineData(1f, 1f)]
    [InlineData(-1f, 1f)]
    [InlineData(5f, -3f)]
    [InlineData(1e30f, 1e30f)]
    public void Diagonal_input_never_exceeds_unit_magnitude(float x, float y)
    {
        var position = StickPosition.Create(x, y);
        Assert.InRange(position.Magnitude, 0f, 1.0001f);
    }

    [Fact]
    public void Clamping_preserves_direction()
    {
        var position = StickPosition.Create(1f, 1f);
        Assert.Equal(position.X, position.Y, 5);
        Assert.Equal(MathF.Sqrt(0.5f), position.X, 4);
    }

    [Fact]
    public void Inside_unit_circle_is_unchanged()
    {
        var position = StickPosition.Create(0.3f, -0.4f);
        Assert.Equal(0.3f, position.X, 6);
        Assert.Equal(-0.4f, position.Y, 6);
    }

    [Theory]
    [InlineData(float.NaN, 0.5f)]
    [InlineData(float.PositiveInfinity, 0.5f)]
    [InlineData(float.NegativeInfinity, 0.5f)]
    public void Non_finite_components_become_zero(float bad, float good)
    {
        var position = StickPosition.Create(bad, good);
        Assert.Equal(0f, position.X);
        Assert.Equal(good, position.Y, 6);
    }
}
