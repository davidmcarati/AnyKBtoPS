using InputBridge.Core.Backends;
using InputBridge.Core.Controllers;

namespace InputBridge.UnitTests;

/// <summary>In-memory controller that records every report and can be told to fail.</summary>
internal sealed class FakeVirtualController(ControllerCapabilities capabilities = ControllerCapabilities.AnalogTriggers | ControllerCapabilities.PsButton | ControllerCapabilities.TouchpadClick)
    : IVirtualController
{
    public List<ControllerState> Reports { get; } = [];

    public List<string> Calls { get; } = [];

    public bool FailOnSubmit { get; set; }

    public bool Disposed { get; private set; }

    public VirtualControllerType Type => VirtualControllerType.DualShock4;

    public ControllerCapabilities Capabilities { get; } = capabilities;

    public bool IsConnected { get; private set; }

#pragma warning disable CS0067 // Not raised in these tests.
    public event EventHandler<VirtualControllerFeedbackEventArgs>? FeedbackReceived;
#pragma warning restore CS0067

    public void Connect()
    {
        Calls.Add("connect");
        IsConnected = true;
    }

    public void Disconnect()
    {
        Calls.Add("disconnect");
        IsConnected = false;
    }

    public void Submit(in ControllerState state)
    {
        if (FailOnSubmit)
        {
            throw new InvalidOperationException("simulated driver error");
        }

        Calls.Add("submit");
        Reports.Add(state);
    }

    public void Dispose()
    {
        Calls.Add("dispose");
        Disposed = true;
    }
}
