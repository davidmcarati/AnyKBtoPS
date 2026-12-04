using InputBridge.Core.Controllers;

namespace InputBridge.Core.Backends;

/// <summary>
/// One virtual controller device created by a backend. It is a separate device: it never wraps,
/// replaces or impersonates an already-connected physical controller (spec 9.1).
/// Use <see cref="VirtualControllerSession"/> rather than this interface directly so neutral-state
/// handling is applied consistently.
/// </summary>
public interface IVirtualController : IDisposable
{
    VirtualControllerType Type { get; }

    ControllerCapabilities Capabilities { get; }

    bool IsConnected { get; }

    /// <summary>Plugs the virtual device into the virtual bus (Windows sees a new controller).</summary>
    void Connect();

    /// <summary>Unplugs the virtual device. Safe to call when already disconnected.</summary>
    void Disconnect();

    /// <summary>
    /// Sends one complete report. The state has already been masked to <see cref="Capabilities"/>.
    /// </summary>
    void Submit(in ControllerState state);

    /// <summary>
    /// Raised (on a backend thread) when the host sends output such as rumble to the virtual device.
    /// This feedback is diagnostic only and must never be forwarded to a physical controller (spec 9.6).
    /// </summary>
    event EventHandler<VirtualControllerFeedbackEventArgs>? FeedbackReceived;
}
