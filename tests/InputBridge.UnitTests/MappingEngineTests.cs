using InputBridge.Analog;
using InputBridge.Core.Controllers;
using InputBridge.Mapping;
using InputBridge.Profiles;
using Binding = InputBridge.Profiles.Binding;

namespace InputBridge.UnitTests;

public class MappingEngineTests
{
    private static Binding B(string input, ControllerAction action, float value = 1f, params string[] mods) =>
        new() { Input = input, Action = action, Value = value, Modifiers = [.. mods] };

    private static Profile Make(params MappingLayer[] layers) => new() { Name = "test", Layers = [.. layers] };

    private static MappingLayer Base(params Binding[] bindings) => new()
    {
        Name = "Base",
        Mouse = new MouseSettings { AntiDeadzone = 0, WindowMs = 8, JitterSpeed = 0 },
        Movement = new MovementSettings { SlowModifier = "LeftAlt", SlowMagnitude = 0.5f },
        Bindings = [.. bindings],
    };

    private static ControllerState Eval(MappingEngine engine, Core.Input.InputFrame frame) => engine.Evaluate(frame, out _);

    [Fact]
    public void Wasd_moves_left_stick_and_release_returns_to_neutral()
    {
        var engine = new MappingEngine(Make(Base(B("W", ControllerAction.LeftStickUp))));
        var f = new TestFrames();

        var state = Eval(engine, f.Press("W").Next());
        Assert.Equal(1f, state.LeftStick.Y, 4);

        state = Eval(engine, f.Release("W").Next());
        Assert.True(state.IsNeutral);
    }

    [Fact]
    public void Diagonal_movement_is_normalized()
    {
        var engine = new MappingEngine(Make(Base(B("W", ControllerAction.LeftStickUp), B("D", ControllerAction.LeftStickRight))));
        var state = Eval(engine, new TestFrames().Press("W", "D").Next());
        Assert.InRange(state.LeftStick.Magnitude, 0.999f, 1.0001f);
        Assert.Equal(state.LeftStick.X, state.LeftStick.Y, 4);
    }

    [Fact]
    public void Opposing_directions_last_pressed_wins()
    {
        var engine = new MappingEngine(Make(Base(B("A", ControllerAction.LeftStickLeft), B("D", ControllerAction.LeftStickRight))));
        var f = new TestFrames();
        Assert.Equal(-1f, Eval(engine, f.Press("A").Next()).LeftStick.X, 4);
        Assert.Equal(1f, Eval(engine, f.Press("D").Next()).LeftStick.X, 4);
        Assert.Equal(-1f, Eval(engine, f.Release("D").Next()).LeftStick.X, 4);
    }

    [Fact]
    public void Opposing_directions_can_cancel()
    {
        var layer = Base(B("A", ControllerAction.LeftStickLeft), B("D", ControllerAction.LeftStickRight));
        layer.Movement!.Opposing = OpposingResolution.Neutral;
        var engine = new MappingEngine(Make(layer));
        Assert.Equal(0f, Eval(engine, new TestFrames().Press("A", "D").Next()).LeftStick.X);
    }

    [Fact]
    public void Slow_modifier_scales_movement()
    {
        var engine = new MappingEngine(Make(Base(B("W", ControllerAction.LeftStickUp))));
        Assert.Equal(0.5f, Eval(engine, new TestFrames().Press("W", "LeftAlt").Next()).LeftStick.Y, 4);
    }

    [Theory]
    [InlineData(new string[0], 1f)]
    [InlineData(new[] { "LeftAlt" }, 0.5f)]
    [InlineData(new[] { "LeftCtrl" }, 0.25f)]
    [InlineData(new[] { "LeftAlt", "LeftCtrl" }, 0.75f)]
    public void Modifier_based_trigger_pressure(string[] modifiers, float expected)
    {
        var engine = new MappingEngine(Make(new MappingLayer
        {
            Name = "Base",
            Bindings =
            [
                B("MouseLeft", ControllerAction.R2),
                B("MouseLeft", ControllerAction.R2, 0.5f, "Alt"),
                B("MouseLeft", ControllerAction.R2, 0.25f, "Ctrl"),
                B("MouseLeft", ControllerAction.R2, 0.75f, "Alt", "Ctrl"),
            ],
        }));
        var f = new TestFrames().Press(modifiers).Press("MouseLeft");
        Assert.Equal(expected, Eval(engine, f.Next()).RightTrigger, 4);
    }

    [Fact]
    public void Changing_modifier_while_held_updates_immediately()
    {
        var engine = new MappingEngine(Make(new MappingLayer
        {
            Name = "Base",
            Bindings = [B("MouseLeft", ControllerAction.R2), B("MouseLeft", ControllerAction.R2, 0.5f, "Alt")],
        }));
        var f = new TestFrames().Press("MouseLeft");
        Assert.Equal(1f, Eval(engine, f.Next()).RightTrigger, 4);
        Assert.Equal(0.5f, Eval(engine, f.Press("LeftAlt").Next()).RightTrigger, 4);
        Assert.Equal(1f, Eval(engine, f.Release("LeftAlt").Next()).RightTrigger, 4);
        Assert.Equal(0f, Eval(engine, f.Release("MouseLeft").Next()).RightTrigger);
    }

    [Fact]
    public void One_key_can_press_several_buttons()
    {
        var engine = new MappingEngine(Make(Base(B("E", ControllerAction.L3), B("E", ControllerAction.R3), B("E", ControllerAction.Cross, 1f, "Shift"))));
        var f = new TestFrames().Press("E");
        Assert.Equal(ControllerButtons.L3 | ControllerButtons.R3, Eval(engine, f.Next()).Buttons);
        Assert.Equal(ControllerButtons.Cross, Eval(engine, f.Press("LeftShift").Next()).Buttons);
    }

    [Fact]
    public void Touchpad_click_is_mapped()
    {
        var engine = new MappingEngine(DefaultProfiles.GtaSix());
        Assert.Equal(ControllerButtons.TouchpadClick, Eval(engine, new TestFrames().Press("M").Next()).Buttons);
    }

    [Fact]
    public void Hold_layer_overrides_binding_and_releases_on_exit()
    {
        var engine = new MappingEngine(Make(
            Base(B("Space", ControllerAction.Cross)),
            new MappingLayer { Name = "Alt layer", HoldKey = "Q", Bindings = [B("Space", ControllerAction.Circle)] }));
        var f = new TestFrames().Press("Space");
        Assert.Equal(ControllerButtons.Cross, Eval(engine, f.Next()).Buttons);
        Assert.Equal(ControllerButtons.Circle, Eval(engine, f.Press("Q").Next()).Buttons);
        Assert.Equal(ControllerButtons.Cross, Eval(engine, f.Release("Q").Next()).Buttons);
    }

    [Fact]
    public void Layer_inheritance_keeps_unoverridden_bindings()
    {
        var engine = new MappingEngine(Make(
            Base(B("Space", ControllerAction.Cross), B("R", ControllerAction.Square)),
            new MappingLayer { Name = "Top", HoldKey = "Q", Bindings = [B("Space", ControllerAction.Circle)] }));
        var state = Eval(engine, new TestFrames().Press("Q", "R").Next());
        Assert.Equal(ControllerButtons.Square, state.Buttons);
    }

    [Fact]
    public void Toggle_layer_switches_on_press()
    {
        var engine = new MappingEngine(Make(
            Base(B("Space", ControllerAction.Cross)),
            new MappingLayer { Name = "Driving", ToggleKey = "F6", Bindings = [B("Space", ControllerAction.R1)] }));
        var f = new TestFrames();
        Eval(engine, f.Press("F6").Next());
        Eval(engine, f.Release("F6").Next());
        Assert.Equal(ControllerButtons.R1, Eval(engine, f.Press("Space").Next()).Buttons);
        Eval(engine, f.Release("Space").Press("F6").Next());
        Assert.Equal(ControllerButtons.Cross, Eval(engine, f.Release("F6").Press("Space").Next()).Buttons);
    }

    [Fact]
    public void Select_keys_switch_modes()
    {
        var baseLayer = Base(B("Space", ControllerAction.Cross));
        baseLayer.SelectKey = "1";
        var engine = new MappingEngine(Make(
            baseLayer,
            new MappingLayer { Name = "Driving", SelectKey = "2", Bindings = [B("Space", ControllerAction.R1)] },
            new MappingLayer { Name = "Menu", SelectKey = "3", Bindings = [B("Space", ControllerAction.Circle)] }));
        var f = new TestFrames();

        Eval(engine, f.Press("2").Next());
        Eval(engine, f.Release("2").Next());
        Assert.Equal(1, engine.SelectedLayer);
        Assert.Equal(ControllerButtons.R1, Eval(engine, f.Press("Space").Next()).Buttons);

        Eval(engine, f.Release("Space").Press("3").Next());
        Assert.Equal(2, engine.SelectedLayer);
        Assert.False(engine.IsLayerActive(1));

        Eval(engine, f.Release("3").Press("1").Next());
        Assert.Equal(0, engine.SelectedLayer);
        Assert.Equal(ControllerButtons.Cross, Eval(engine, f.Release("1").Press("Space").Next()).Buttons);
        Assert.Equal(1u, engine.ActiveLayerMask);
    }

    [Fact]
    public void Progressive_press_rises_over_rise_time_and_releases()
    {
        var engine = new MappingEngine(Make(new MappingLayer
        {
            Name = "Base",
            Bindings = [new Binding { Input = "W", Action = ControllerAction.R2, Mode = AnalogMode.Progressive, RiseMs = 800, ReleaseMs = 0 }],
        }));
        var f = new TestFrames(0.01).Press("W");
        var values = Enumerable.Range(0, 100).Select(_ => Eval(engine, f.Next()).RightTrigger).ToList();
        Assert.InRange(values[39], 0.45f, 0.55f); // 400 ms
        Assert.Equal(1f, values[^1], 3);
        Assert.True(values.Zip(values.Skip(1)).All(p => p.Second >= p.First));
        Assert.Equal(0f, Eval(engine, f.Release("W").Next()).RightTrigger);
    }

    [Fact]
    public void Incremental_wheel_steps_are_clamped_and_persist_until_reset()
    {
        var engine = new MappingEngine(Make(new MappingLayer
        {
            Name = "Base",
            Bindings =
            [
                new Binding { Input = "WheelUp", Action = ControllerAction.R2, Mode = AnalogMode.Incremental, Step = 0.05f },
                new Binding { Input = "WheelDown", Action = ControllerAction.R2, Mode = AnalogMode.Incremental, Step = -0.05f },
                new Binding { Input = "Space", Action = ControllerAction.R2, Mode = AnalogMode.Reset },
            ],
        }));
        var f = new TestFrames();
        Assert.Equal(0.15f, Eval(engine, f.Next(wheel: 3)).RightTrigger, 4);
        Assert.Equal(0.15f, Eval(engine, f.Next()).RightTrigger, 4);
        Assert.Equal(0.10f, Eval(engine, f.Next(wheel: -1)).RightTrigger, 4);
        Assert.Equal(1f, Eval(engine, f.Next(wheel: 40)).RightTrigger, 4);
        Assert.Equal(0f, Eval(engine, f.Press("Space").Next()).RightTrigger);
    }

    [Fact]
    public void Toggle_cycles_values()
    {
        var engine = new MappingEngine(Make(new MappingLayer
        {
            Name = "Base",
            Bindings = [new Binding { Input = "T", Action = ControllerAction.R2, Mode = AnalogMode.Toggle, ToggleValues = [0f, 0.25f, 0.5f] }],
        }));
        var f = new TestFrames();
        var seen = new List<float>();
        for (var i = 0; i < 4; i++)
        {
            seen.Add(Eval(engine, f.Press("T").Next()).RightTrigger);
            Eval(engine, f.Release("T").Next());
        }

        Assert.Equal([0f, 0.25f, 0.5f, 0f], seen.Select(v => MathF.Round(v, 3)));
    }

    [Fact]
    public void Clear_persistent_resets_incremental_and_toggle()
    {
        var engine = new MappingEngine(Make(new MappingLayer
        {
            Name = "Base",
            Bindings = [new Binding { Input = "WheelUp", Action = ControllerAction.L2, Mode = AnalogMode.Incremental, Step = 0.1f }],
        }));
        var f = new TestFrames();
        Assert.Equal(0.3f, Eval(engine, f.Next(wheel: 3)).LeftTrigger, 4);
        engine.ClearPersistent();
        Assert.True(Eval(engine, f.Next()).IsNeutral);
    }

    [Fact]
    public void Fine_control_layer_toggles()
    {
        var engine = new MappingEngine(Make(
            Base(B("LeftShift", ControllerAction.Cross)),
            new MappingLayer { Name = "Fine", IsFineControl = true, Bindings = [B("LeftShift", ControllerAction.R2, 0.5f)] }));
        var f = new TestFrames().Press("LeftShift");
        Assert.Equal(ControllerButtons.Cross, Eval(engine, f.Next()).Buttons);
        engine.ToggleFineControl();
        var state = Eval(engine, f.Next());
        Assert.Equal(ControllerButtons.None, state.Buttons);
        Assert.Equal(0.5f, state.RightTrigger, 4);
        Assert.True(engine.FineControlActive);
    }

    [Fact]
    public void Wheel_on_button_produces_a_short_pulse()
    {
        var engine = new MappingEngine(Make(new MappingLayer { Name = "Base", Bindings = [B("WheelUp", ControllerAction.DPadRight)] }));
        var f = new TestFrames(0.01);
        Assert.Equal(DPadDirection.East, Eval(engine, f.Next(wheel: 1)).DPad);
        Assert.Equal(DPadDirection.East, Eval(engine, f.Next()).DPad);
        for (var i = 0; i < 10; i++)
        {
            Eval(engine, f.Next());
        }

        Assert.Equal(DPadDirection.None, Eval(engine, f.Next()).DPad);
    }

    [Fact]
    public void Mouse_moves_right_stick_and_stops_without_drift()
    {
        var engine = new MappingEngine(Make(Base()));
        var f = new TestFrames();
        StickPosition last = default;
        for (var i = 0; i < 25; i++)
        {
            last = Eval(engine, f.Next(dx: 8)).RightStick; // 2000 counts/s
        }

        Assert.True(last.X > 0.3f);
        for (var i = 0; i < 14; i++)
        {
            last = Eval(engine, f.Next()).RightStick;
        }

        Assert.Equal(StickPosition.Center, last);
    }

    [Fact]
    public void Mouse_up_moves_stick_up()
    {
        var engine = new MappingEngine(Make(Base()));
        var state = Eval(engine, new TestFrames().Next(dy: -10));
        Assert.True(state.RightStick.Y > 0);
    }

    [Fact]
    public void Same_frames_give_same_output()
    {
        var a = new MappingEngine(DefaultProfiles.GtaSix());
        var b = new MappingEngine(DefaultProfiles.GtaSix());
        var fa = new TestFrames().Press("W", "MouseLeft", "LeftAlt");
        var fb = new TestFrames().Press("W", "MouseLeft", "LeftAlt");
        for (var i = 0; i < 50; i++)
        {
            Assert.Equal(Eval(a, fa.Next(dx: i % 7, dy: -(i % 3))), Eval(b, fb.Next(dx: i % 7, dy: -(i % 3))));
        }
    }

    [Fact]
    public void Invalid_profile_is_rejected()
    {
        var profile = Make(new MappingLayer { Name = "Base", Bindings = [B("NotAKey", ControllerAction.Cross)] });
        Assert.Throws<ArgumentException>(() => new MappingEngine(profile));
    }
}
