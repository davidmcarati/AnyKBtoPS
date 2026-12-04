using InputBridge.Core.Controllers;

namespace InputBridge.Core.Backends;

/// <summary>
/// Owns one <see cref="IVirtualController"/> and enforces the neutral-state rules:
/// <list type="bullet">
/// <item>a freshly connected controller immediately reports <see cref="ControllerState.Neutral"/>;</item>
/// <item>every submitted state is masked to the controller's capabilities;</item>
/// <item><see cref="Neutralize"/> (emergency release) always ends with a neutral report;</item>
/// <item>disposing sends neutral before unplugging, best-effort, even after backend errors.</item>
/// </list>
/// Thread-safe. Phase 0 uses a simple lock; the high-rate update loop (Phase 1) will get its own
/// lock-free path and must keep these guarantees.
/// </summary>
public sealed class VirtualControllerSession : IDisposable
{
    private readonly IVirtualController _controller;
    private readonly Lock _gate = new();
    private ControllerState _lastSubmitted = ControllerState.Neutral;
    private long _submittedReports;
    private bool _disposed;

    public VirtualControllerSession(IVirtualController controller)
    {
        ArgumentNullException.ThrowIfNull(controller);
        _controller = controller;
    }

    public VirtualControllerType Type => _controller.Type;

    public ControllerCapabilities Capabilities => _controller.Capabilities;

    public bool IsConnected
    {
        get
        {
            lock (_gate)
            {
                return !_disposed && _controller.IsConnected;
            }
        }
    }

    /// <summary>The last state actually handed to the backend (after masking).</summary>
    public ControllerState LastSubmitted
    {
        get
        {
            lock (_gate)
            {
                return _lastSubmitted;
            }
        }
    }

    /// <summary>Number of reports successfully handed to the backend.</summary>
    public long SubmittedReports => Interlocked.Read(ref _submittedReports);

    /// <summary>Plugs in the device and immediately reports neutral.</summary>
    public void Connect()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_controller.IsConnected)
            {
                return;
            }

            _controller.Connect();
            SubmitLocked(ControllerState.Neutral);
        }
    }

    /// <summary>Reports neutral, then unplugs the device.</summary>
    public void Disconnect()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            DisconnectLocked();
        }
    }

    /// <summary>Submits a state. Ignored (returns false) while disconnected.</summary>
    public bool Submit(in ControllerState state)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_controller.IsConnected)
            {
                return false;
            }

            SubmitLocked(state);
            return true;
        }
    }

    /// <summary>
    /// Emergency release: releases every button, centers both sticks and zeroes both triggers.
    /// Returns false when the controller is not connected (nothing to release).
    /// </summary>
    public bool Neutralize() => Submit(ControllerState.Neutral);

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            try
            {
                DisconnectLocked();
            }
#pragma warning disable CA1031 // Best-effort cleanup must not throw from Dispose.
            catch (Exception)
            {
            }
#pragma warning restore CA1031
            finally
            {
                _controller.Dispose();
            }
        }
    }

    private void DisconnectLocked()
    {
        if (!_controller.IsConnected)
        {
            return;
        }

        try
        {
            SubmitLocked(ControllerState.Neutral);
        }
        finally
        {
            _controller.Disconnect();
        }
    }

    private void SubmitLocked(in ControllerState state)
    {
        var masked = state.MaskTo(_controller.Capabilities);
        _controller.Submit(masked);
        _lastSubmitted = masked;
        Interlocked.Increment(ref _submittedReports);
    }
}
