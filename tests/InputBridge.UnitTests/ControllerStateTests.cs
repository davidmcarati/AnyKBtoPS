using InputBridge.Core.Controllers;

namespace InputBridge.UnitTests;

public class ControllerStateTests
{
    [Fact]
    public void Default_is_neutral()
    {
        var state = default(ControllerState);
        Assert.True(state.IsNeutral);
        Assert.Equal(ControllerButtons.None, state.Buttons);
        Assert.Equal(DPadDirection.None, state.DPad);
        Assert.Equal(StickPosition.Center, state.LeftStick);
        Assert.Equal(StickPosition.Center, state.RightStick);
        Assert.Equal(0f, state.LeftTrigger);
        Assert.Equal(0f, state.RightTrigger);
    }

    [Theory]
    [InlineData(-1f, 0f)]
    [InlineData(1.5f, 1f)]
    [InlineData(float.NaN, 0f)]
    [InlineData(0.37f, 0.37f)]
    public void Triggers_are_clamped(float input, float expected)
    {
        var state = ControllerState.Neutral with { LeftTrigger = input, RightTrigger = input };
        Assert.Equal(expected, state.LeftTrigger, 6);
        Assert.Equal(expected, state.RightTrigger, 6);
    }

    [Fact]
    public void Any_input_makes_state_non_neutral()
    {
        Assert.False((ControllerState.Neutral with { Buttons = ControllerButtons.Cross }).IsNeutral);
        Assert.False((ControllerState.Neutral with { DPad = DPadDirection.North }).IsNeutral);
        Assert.False((ControllerState.Neutral with { RightTrigger = 0.01f }).IsNeutral);
        Assert.False((ControllerState.Neutral with { LeftStick = StickPosition.Create(0.01f, 0f) }).IsNeutral);
    }

    [Fact]
    public void Mask_removes_unsupported_buttons()
    {
        var state = ControllerState.Neutral with
        {
            Buttons = ControllerButtons.Cross | ControllerButtons.Ps | ControllerButtons.TouchpadClick,
        };

        var masked = state.MaskTo(ControllerCapabilities.AnalogTriggers | ControllerCapabilities.PsButton);

        Assert.Equal(ControllerButtons.Cross | ControllerButtons.Ps, masked.Buttons);
    }

    [Fact]
    public void Mask_keeps_intermediate_triggers_when_analog_supported()
    {
        var state = ControllerState.Neutral with { RightTrigger = 0.4f };
        Assert.Equal(0.4f, state.MaskTo(ControllerCapabilities.AnalogTriggers).RightTrigger, 6);
    }

    [Fact]
    public void Mask_makes_triggers_digital_when_analog_unsupported()
    {
        var state = ControllerState.Neutral with { LeftTrigger = 0.4f, RightTrigger = 0.6f };
        var masked = state.MaskTo(ControllerCapabilities.None);
        Assert.Equal(0f, masked.LeftTrigger);
        Assert.Equal(1f, masked.RightTrigger);
    }

    [Fact]
    public void Neutral_stays_neutral_after_masking()
    {
        Assert.True(ControllerState.Neutral.MaskTo(ControllerCapabilities.None).IsNeutral);
    }
}
