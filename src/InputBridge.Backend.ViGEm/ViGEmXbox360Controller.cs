using InputBridge.Core.Backends;
using InputBridge.Core.Controllers;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;

namespace InputBridge.Backend.ViGEm;

/// <summary>
/// Virtual Xbox 360 controller on ViGEmBus (fallback target). It has no touchpad and no motion
/// sensors, so it cannot compete with the DualSense for gyro data in hosts that merge controllers.
/// PS maps to Guide; Options/Share map to Start/Back.
/// </summary>
internal sealed class ViGEmXbox360Controller : IVirtualController
{
    private static readonly (ControllerButtons Logical, Xbox360Button Native)[] ButtonMap =
    [
        (ControllerButtons.Cross, Xbox360Button.A),
        (ControllerButtons.Circle, Xbox360Button.B),
        (ControllerButtons.Square, Xbox360Button.X),
        (ControllerButtons.Triangle, Xbox360Button.Y),
        (ControllerButtons.L1, Xbox360Button.LeftShoulder),
        (ControllerButtons.R1, Xbox360Button.RightShoulder),
        (ControllerButtons.L3, Xbox360Button.LeftThumb),
        (ControllerButtons.R3, Xbox360Button.RightThumb),
        (ControllerButtons.Options, Xbox360Button.Start),
        (ControllerButtons.Share, Xbox360Button.Back),
        (ControllerButtons.Ps, Xbox360Button.Guide),
    ];

    private readonly IXbox360Controller _device;
    private bool _connected;
    private bool _disposed;

    public ViGEmXbox360Controller(IXbox360Controller device)
    {
        _device = device;
        _device.AutoSubmitReport = false;
    }

    public VirtualControllerType Type => VirtualControllerType.Xbox360;

    public ControllerCapabilities Capabilities =>
        ControllerCapabilities.AnalogTriggers
        | ControllerCapabilities.PsButton
        | ControllerCapabilities.RumbleFeedback;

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
        _device.FeedbackReceived += OnFeedback;
    }

    public void Disconnect()
    {
        if (!_connected)
        {
            return;
        }

        _device.FeedbackReceived -= OnFeedback;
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

        var dpad = state.DPad;
        _device.SetButtonState(Xbox360Button.Up, dpad is DPadDirection.North or DPadDirection.NorthEast or DPadDirection.NorthWest);
        _device.SetButtonState(Xbox360Button.Down, dpad is DPadDirection.South or DPadDirection.SouthEast or DPadDirection.SouthWest);
        _device.SetButtonState(Xbox360Button.Left, dpad is DPadDirection.West or DPadDirection.NorthWest or DPadDirection.SouthWest);
        _device.SetButtonState(Xbox360Button.Right, dpad is DPadDirection.East or DPadDirection.NorthEast or DPadDirection.SouthEast);

        _device.SetAxisValue(Xbox360Axis.LeftThumbX, AxisQuantizer.ToXInputAxis(state.LeftStick.X));
        _device.SetAxisValue(Xbox360Axis.LeftThumbY, AxisQuantizer.ToXInputAxis(state.LeftStick.Y));
        _device.SetAxisValue(Xbox360Axis.RightThumbX, AxisQuantizer.ToXInputAxis(state.RightStick.X));
        _device.SetAxisValue(Xbox360Axis.RightThumbY, AxisQuantizer.ToXInputAxis(state.RightStick.Y));
        _device.SetSliderValue(Xbox360Slider.LeftTrigger, AxisQuantizer.ToTriggerByte(state.LeftTrigger));
        _device.SetSliderValue(Xbox360Slider.RightTrigger, AxisQuantizer.ToTriggerByte(state.RightTrigger));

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

    private void OnFeedback(object sender, Xbox360FeedbackReceivedEventArgs e) =>
        FeedbackReceived?.Invoke(this, new VirtualControllerFeedbackEventArgs(e.LargeMotor, e.SmallMotor, null));
}
