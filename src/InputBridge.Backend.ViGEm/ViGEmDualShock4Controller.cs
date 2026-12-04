using InputBridge.Core.Backends;
using InputBridge.Core.Controllers;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.DualShock4;

namespace InputBridge.Backend.ViGEm;

/// <summary>
/// Virtual DualShock 4 on ViGEmBus. Uses the "old" partial-report API (DS4_REPORT): sticks, buttons,
/// D-pad and triggers only. Motion and touchpad bytes keep the driver's built-in defaults
/// (see docs/CONTROLLER-COEXISTENCE.md, risk R1).
/// </summary>
internal sealed class ViGEmDualShock4Controller : IVirtualController
{
    // Explicit table so the mapping is auditable and covered by a single code path.
    private static readonly (ControllerButtons Logical, DualShock4Button Native)[] ButtonMap =
    [
        (ControllerButtons.Cross, DualShock4Button.Cross),
        (ControllerButtons.Circle, DualShock4Button.Circle),
        (ControllerButtons.Square, DualShock4Button.Square),
        (ControllerButtons.Triangle, DualShock4Button.Triangle),
        (ControllerButtons.L1, DualShock4Button.ShoulderLeft),
        (ControllerButtons.R1, DualShock4Button.ShoulderRight),
        (ControllerButtons.L3, DualShock4Button.ThumbLeft),
        (ControllerButtons.R3, DualShock4Button.ThumbRight),
        (ControllerButtons.Options, DualShock4Button.Options),
        (ControllerButtons.Share, DualShock4Button.Share),
        (ControllerButtons.Ps, DualShock4SpecialButton.Ps),
        (ControllerButtons.TouchpadClick, DualShock4SpecialButton.Touchpad),
    ];

    private readonly IDualShock4Controller _device;
    private bool _connected;
    private bool _disposed;

    public ViGEmDualShock4Controller(IDualShock4Controller device)
    {
        _device = device;
        _device.AutoSubmitReport = false;
    }

    public VirtualControllerType Type => VirtualControllerType.DualShock4;

    public ControllerCapabilities Capabilities =>
        ControllerCapabilities.AnalogTriggers
        | ControllerCapabilities.PsButton
        | ControllerCapabilities.TouchpadClick
        | ControllerCapabilities.RumbleFeedback
        | ControllerCapabilities.LightbarFeedback;

    public bool IsConnected => _connected && !_disposed;

    public event EventHandler<VirtualControllerFeedbackEventArgs>? FeedbackReceived;

    public void Connect()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_connected)
        {
            return;
        }

        _device.Connect();
        _connected = true;

        // ViGEm.NET marks this event obsolete in favour of AwaitRawOutputReport(), which needs a
        // dedicated blocking thread. Phase 0 only needs "did the host send feedback to the virtual
        // pad?" for diagnostics, so the event is sufficient. Revisit in Phase 1 (ADR-004).
#pragma warning disable CS0618
        _device.FeedbackReceived += OnFeedback;
#pragma warning restore CS0618
    }

    public void Disconnect()
    {
        if (!_connected)
        {
            return;
        }

#pragma warning disable CS0618
        _device.FeedbackReceived -= OnFeedback;
#pragma warning restore CS0618
        _connected = false;
        _device.Disconnect();
    }

    public void Submit(in ControllerState state)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        foreach (var (logical, native) in ButtonMap)
        {
            _device.SetButtonState(native, (state.Buttons & logical) != 0);
        }

        _device.SetDPadDirection(ToNative(state.DPad));
        _device.SetAxisValue(DualShock4Axis.LeftThumbX, AxisQuantizer.ToDualShock4X(state.LeftStick.X));
        _device.SetAxisValue(DualShock4Axis.LeftThumbY, AxisQuantizer.ToDualShock4Y(state.LeftStick.Y));
        _device.SetAxisValue(DualShock4Axis.RightThumbX, AxisQuantizer.ToDualShock4X(state.RightStick.X));
        _device.SetAxisValue(DualShock4Axis.RightThumbY, AxisQuantizer.ToDualShock4Y(state.RightStick.Y));

        var l2 = AxisQuantizer.ToTriggerByte(state.LeftTrigger);
        var r2 = AxisQuantizer.ToTriggerByte(state.RightTrigger);
        _device.SetSliderValue(DualShock4Slider.LeftTrigger, l2);
        _device.SetSliderValue(DualShock4Slider.RightTrigger, r2);

        // A real DS4 also reports L2/R2 as digital buttons once pressed; mirror that so hosts
        // that read only the digital bit still see the trigger.
        _device.SetButtonState(DualShock4Button.TriggerLeft, l2 > 0);
        _device.SetButtonState(DualShock4Button.TriggerRight, r2 > 0);

        _device.SubmitReport();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            Disconnect();
        }
        finally
        {
            _disposed = true;
            if (_device is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }
    }

    private static DualShock4DPadDirection ToNative(DPadDirection direction) => direction switch
    {
        DPadDirection.North => DualShock4DPadDirection.North,
        DPadDirection.NorthEast => DualShock4DPadDirection.Northeast,
        DPadDirection.East => DualShock4DPadDirection.East,
        DPadDirection.SouthEast => DualShock4DPadDirection.Southeast,
        DPadDirection.South => DualShock4DPadDirection.South,
        DPadDirection.SouthWest => DualShock4DPadDirection.Southwest,
        DPadDirection.West => DualShock4DPadDirection.West,
        DPadDirection.NorthWest => DualShock4DPadDirection.Northwest,
        _ => DualShock4DPadDirection.None,
    };

    private void OnFeedback(object sender, DualShock4FeedbackReceivedEventArgs e) =>
        FeedbackReceived?.Invoke(
            this,
            new VirtualControllerFeedbackEventArgs(
                e.LargeMotor,
                e.SmallMotor,
                new InputBridge.Core.Backends.LightbarColor(e.LightbarColor.Red, e.LightbarColor.Green, e.LightbarColor.Blue)));
}
