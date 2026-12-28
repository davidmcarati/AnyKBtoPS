using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.Versioning;
using InputBridge.Coexistence;
using InputBridge.Core.Backends;
using InputBridge.Core.Controllers;
using InputBridge.Core.Diagnostics;
using InputBridge.Core.Input;
using InputBridge.Input;
using InputBridge.Mapping;
using InputBridge.Profiles;

namespace InputBridge.Controllers;

/// <summary>One in-memory diagnostic log line. Never contains key names or typed text.</summary>
public sealed record LogEntry(DateTime Time, string Message);

/// <summary>
/// Owns the whole runtime: virtual controller, input capture, physical-pad monitor and the update
/// loop on its own thread. The virtual controller stays connected (neutral) for as long as the
/// engine runs, even while capture is off (spec §5).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class BridgeEngine : IDisposable
{
    private static readonly double TicksToMicros = 1_000_000.0 / Stopwatch.Frequency;

    private readonly IVirtualControllerBackend _backend;
    private readonly InputStateBuffer _buffer = new();
    private readonly ConcurrentQueue<Action> _commands = new();
    private readonly LatencyHistogram _processing = new(binWidthMicros: 5, binCount: 4000);
    private readonly LatencyHistogram _inputToReport = new(binWidthMicros: 20, binCount: 2500);
    private readonly Lock _stateGate = new();
    private readonly Lock _logGate = new();
    private readonly Queue<LogEntry> _log = new();

    private InputCaptureService? _input;
    private DualSenseMonitor? _monitor;
    private VirtualControllerSession? _session;
    private Thread? _loop;
    private volatile bool _running;
    private volatile bool _emergency;
    private MappingEngine? _mapping;
    private MappingEngine? _pendingMapping;
    private Profile _profile = DefaultProfiles.Generic();
    private BackendProbeResult _probe = new(BackendAvailability.Error, "Not started");
    private bool _highResTimer;

    // Loop-owned state.
    private bool _wasEffective;
    private bool _physicalPriority;
    private long _lastNonNeutralTimestamp;
    private long _nextReconnectAttempt;
    private bool _wantVirtualConnected = true;

    // Telemetry (written by loop, read by UI).
    private ControllerState _output;
    private MappingDiagnostics _diagnostics;
    private string[] _activeLayers = [];
    private bool _fineControl;
    private int _selectedLayer;
    private uint _activeMask;
    private long _ticks;
    private long _missed;
    private long _conflicts;
    private long _feedback;
    private long _driverErrors;
    private string? _lastError;
    private InputSource _source = InputSource.Disabled;

    public BridgeEngine(IVirtualControllerBackend backend)
    {
        ArgumentNullException.ThrowIfNull(backend);
        _backend = backend;
    }

    public event Action<LogEntry>? LogAdded;

    public Profile ActiveProfile => _profile;

    public bool IsRunning => _running;

    public IReadOnlyList<LogEntry> Log
    {
        get
        {
            lock (_logGate)
            {
                return [.. _log];
            }
        }
    }

    /// <summary>Starts the engine with a validated profile. Capture stays OFF until the user enables it.</summary>
    public void Start(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (_running)
        {
            throw new InvalidOperationException("Engine already running.");
        }

        _mapping = new MappingEngine(profile);
        _profile = profile;
        _probe = _backend.Probe();
        AddLog($"Backend {_backend.DisplayName}: {_probe.Availability} (driver {_probe.DriverVersion ?? "unknown"}).");
        if (_probe.IsAvailable)
        {
            CreateVirtualController(profile.ControllerType);
        }

        _input = new InputCaptureService(_buffer, CaptureOptions.FromProfile(profile));
        _input.HotkeyPressed += OnHotkey;
        _input.SystemNoticeReceived += notice => AddLog($"System: {notice}. Capture stopped.");
        _input.ArmedChanged += armed => AddLog(armed ? "Capture armed." : "Capture disarmed.");

        _monitor = new DualSenseMonitor(profile.Coexistence.StickThreshold, profile.Coexistence.TriggerThreshold, profile.Coexistence.MonitorPhysicalController);

        _running = true;
        _loop = new Thread(LoopMain) { IsBackground = true, Name = "AnyKBtoPS.Loop", Priority = ThreadPriority.Highest };
        _loop.Start();
        AddLog($"Engine started with profile '{profile.Name}' at {profile.UpdateRateHz} Hz. Capture is off until you enable it.");
    }

    /// <summary>Validates and activates a profile at the next tick. Throws <see cref="ArgumentException"/> when invalid.</summary>
    public void ApplyProfile(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var compiled = new MappingEngine(profile);
        var typeChanged = profile.ControllerType != _profile.ControllerType;
        _profile = profile;
        Volatile.Write(ref _pendingMapping, compiled);
        _input?.Reconfigure(CaptureOptions.FromProfile(profile));
        _monitor?.Configure(profile.Coexistence.StickThreshold, profile.Coexistence.TriggerThreshold, profile.Coexistence.MonitorPhysicalController);
        if (typeChanged && _probe.IsAvailable)
        {
            _commands.Enqueue(() => CreateVirtualController(profile.ControllerType));
        }
    }

    public void SetCaptureArmed(bool armed) => _input?.SetArmed(armed);

    public void ToggleCapture() => _input?.SetArmed(!(_input?.Armed ?? true));

    /// <summary>Immediate neutral report, capture off, all persistent analog state cleared (spec §11.1).</summary>
    public void EmergencyRelease()
    {
        _input?.SetArmed(false);
        _buffer.ReleaseAll();
        _emergency = true;
        NeutralizeNow();
        AddLog("Emergency release: capture stopped, all virtual inputs neutral.");
    }

    public void NextLayer() => _commands.Enqueue(() => _mapping?.NextLayer());

    public void ToggleFineControl() => _commands.Enqueue(() => _mapping?.ToggleFineControl());

    public void SelectLayer(int index) => _commands.Enqueue(() => _mapping?.SelectLayer(index));

    public void SetVirtualConnected(bool connected) => _commands.Enqueue(() =>
    {
        _wantVirtualConnected = connected;
        try
        {
            if (connected)
            {
                _session?.Connect();
            }
            else
            {
                _session?.Disconnect();
            }

            AddLog(connected ? "Virtual controller connected." : "Virtual controller disconnected.");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            RecordError(ex);
        }
    });

    /// <summary>Raw mouse statistics even while capture is off (mouse page, DPI calibration).</summary>
    public void SetMouseMonitoring(bool enabled) => _input?.SetMouseMonitoring(enabled);

    public void ResetStatistics()
    {
        _processing.Reset();
        _inputToReport.Reset();
        Interlocked.Exchange(ref _missed, 0);
        Interlocked.Exchange(ref _conflicts, 0);
    }

    public EngineSnapshot Snapshot()
    {
        ControllerState output;
        MappingDiagnostics diagnostics;
        string[] layers;
        bool fine;
        int selected;
        uint mask;
        InputSource source;
        bool priority;
        lock (_stateGate)
        {
            output = _output;
            diagnostics = _diagnostics;
            layers = _activeLayers;
            fine = _fineControl;
            selected = _selectedLayer;
            mask = _activeMask;
            source = _source;
            priority = _physicalPriority;
        }

        var input = _input;
        return new EngineSnapshot
        {
            Backend = _probe,
            VirtualConnected = _session?.IsConnected ?? false,
            ControllerType = _session?.Type ?? _profile.ControllerType,
            CaptureMode = _profile.Capture.Mode,
            CaptureArmed = input?.Armed ?? false,
            CaptureEffective = input?.Effective ?? false,
            TargetFocused = input?.TargetFocused ?? false,
            ForegroundProcess = input?.ForegroundProcess ?? string.Empty,
            Source = source,
            PhysicalPriority = priority,
            PhysicalPads = _monitor?.Pads ?? [],
            Output = output,
            ProfileName = _profile.Name,
            ActiveLayers = layers,
            FineControl = fine,
            SelectedLayer = selected,
            ActiveLayerMask = mask,
            TargetRateHz = _profile.UpdateRateHz,
            HighResolutionTimer = _highResTimer,
            Ticks = Interlocked.Read(ref _ticks),
            ReportsSubmitted = _session?.SubmittedReports ?? 0,
            MissedDeadlines = Interlocked.Read(ref _missed),
            InputEvents = _buffer.TotalEvents,
            RawMouseEvents = input?.RawMouseEvents ?? 0,
            RawCountsX = input?.RawCountsX ?? 0,
            RawCountsY = input?.RawCountsY ?? 0,
            ProcessingP50Micros = _processing.Percentile(50),
            ProcessingP95Micros = _processing.Percentile(95),
            ProcessingP99Micros = _processing.Percentile(99),
            ProcessingMaxMicros = _processing.MaxMicros,
            InputToReportP50Micros = _inputToReport.Percentile(50),
            InputToReportP95Micros = _inputToReport.Percentile(95),
            InputToReportMaxMicros = _inputToReport.MaxMicros,
            MouseSaturated = diagnostics.MouseSaturated,
            MouseRequestedMagnitude = diagnostics.MouseRequestedMagnitude,
            MouseSpeed = diagnostics.MouseSpeed,
            ConflictFrames = Interlocked.Read(ref _conflicts),
            FeedbackReports = Interlocked.Read(ref _feedback),
            DriverErrors = Interlocked.Read(ref _driverErrors),
            LastError = Volatile.Read(ref _lastError),
        };
    }

    public void Dispose()
    {
        if (!_running && _input is null)
        {
            return;
        }

        _running = false;
        _input?.SetArmed(false);
        _loop?.Join(TimeSpan.FromSeconds(2));
        _input?.Dispose();
        _input = null;
        _monitor?.Dispose();
        _session?.Dispose(); // neutral, then unplug
        _session = null;
    }

    private void CreateVirtualController(VirtualControllerType type)
    {
        try
        {
            _session?.Dispose();
            var controller = _backend.CreateController(type);
            controller.FeedbackReceived += (_, _) => Interlocked.Increment(ref _feedback);
            _session = new VirtualControllerSession(controller);
            if (_wantVirtualConnected)
            {
                _session.Connect();
            }

            AddLog($"Virtual {type} created and connected (neutral).");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            RecordError(ex);
        }
    }

    private void OnHotkey(HotkeyAction action)
    {
        switch (action)
        {
            case HotkeyAction.EmergencyRelease:
                EmergencyRelease();
                break;
            case HotkeyAction.NextLayer:
                NextLayer();
                break;
            case HotkeyAction.FineControl:
                ToggleFineControl();
                break;
            case HotkeyAction.ToggleCapture:
                break; // already applied by the input thread
        }
    }

    private void NeutralizeNow()
    {
        try
        {
            _session?.Neutralize();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            RecordError(ex);
        }
    }

    private void LoopMain()
    {
        using var timer = new PrecisionTimer();
        _highResTimer = timer.IsHighResolution;
        var frame = new InputFrame();
        var frequency = (double)Stopwatch.Frequency;
        var previous = Stopwatch.GetTimestamp();
        var next = previous;

        while (_running)
        {
            var period = Stopwatch.Frequency / Math.Max(_profile.UpdateRateHz, 1);
            next += period;
            timer.WaitUntil(next);
            var now = Stopwatch.GetTimestamp();
            if (now - next > period)
            {
                Interlocked.Increment(ref _missed);
                next = now; // resynchronise instead of bursting to catch up
            }

            try
            {
                Tick(frame, now, previous, frequency);
            }
#pragma warning disable CA1031 // The loop must survive anything; errors are reported, output goes neutral.
            catch (Exception ex)
            {
                RecordError(ex);
                NeutralizeNow();
            }
#pragma warning restore CA1031

            previous = now;
        }

        NeutralizeNow();
    }

    private void Tick(InputFrame frame, long now, long previous, double frequency)
    {
        Interlocked.Increment(ref _ticks);

        var pending = Interlocked.Exchange(ref _pendingMapping, null);
        if (pending is not null)
        {
            _mapping = pending;
            _wasEffective = false; // re-sync key edges with the new mapping
        }

        while (_commands.TryDequeue(out var command))
        {
            command();
        }

        frame.Time = now / frequency; // before ReadInto, which times short taps with it
        var oldestEvent = _buffer.ReadInto(frame);
        frame.DeltaSeconds = (now - previous) / frequency;

        var mapping = _mapping!;
        if (_emergency)
        {
            _emergency = false;
            mapping.Reset();
            _physicalPriority = false;
            _wasEffective = false;
        }

        var effective = _input?.Effective ?? false;
        if (effective && !_wasEffective)
        {
            mapping.SyncKeyEdges(frame);
        }
        else if (!effective && _wasEffective)
        {
            mapping.ClearPersistent();
        }

        _wasEffective = effective;

        var state = ControllerState.Neutral;
        MappingDiagnostics diagnostics = default;
        if (effective)
        {
            state = mapping.Evaluate(frame, out diagnostics);
        }

        // Arbitration with the physical DualSense (spec §9.5). Chiaki-ng merges both pads; this only
        // makes sure lingering virtual values (held keys, persistent triggers) never mask the pad.
        var monitor = _monitor;
        var physicalActive = monitor is { Enabled: true } && monitor.AnyActive;
        if (physicalActive && !state.IsNeutral)
        {
            Interlocked.Increment(ref _conflicts);
        }

        if (physicalActive && !_physicalPriority)
        {
            _physicalPriority = true;
            AddLog("Physical controller in use: virtual input released.");
        }

        if (_physicalPriority)
        {
            var idleTicks = now - (monitor?.LastActiveTimestamp ?? 0);
            var hold = _profile.Coexistence.ReleaseHoldMs * frequency / 1000.0;
            if (!physicalActive && idleTicks > hold && diagnostics.DeliberateActivity)
            {
                _physicalPriority = false;
                AddLog("Keyboard/mouse activity: virtual input resumed.");
            }
            else
            {
                mapping.ClearPersistent();
                state = ControllerState.Neutral;
            }
        }

        SubmitIfChanged(state, now);

        var done = Stopwatch.GetTimestamp();
        _processing.Record((done - now) * TicksToMicros);
        if (oldestEvent != 0 && effective)
        {
            _inputToReport.Record((done - oldestEvent) * TicksToMicros);
        }

        if (!state.IsNeutral)
        {
            _lastNonNeutralTimestamp = now;
        }

        var source = !(_input?.Armed ?? false) ? InputSource.Disabled
            : _physicalPriority || physicalActive ? InputSource.PhysicalController
            : effective && now - _lastNonNeutralTimestamp < Stopwatch.Frequency ? InputSource.KeyboardMouse
            : InputSource.Idle;
        if (!(_input?.Armed ?? false) && physicalActive)
        {
            source = InputSource.PhysicalController;
        }

        lock (_stateGate)
        {
            _output = state;
            _diagnostics = diagnostics;
            _source = source;
            _fineControl = mapping.FineControlActive;
            _selectedLayer = mapping.SelectedLayer;
            _activeMask = mapping.ActiveLayerMask;
            if (_activeLayers.Length != CountActive(mapping) || LayersChanged(mapping))
            {
                _activeLayers = [.. Enumerable.Range(0, mapping.LayerCount).Where(mapping.IsLayerActive).Select(mapping.LayerName)];
            }
        }
    }

    private void SubmitIfChanged(in ControllerState state, long now)
    {
        var session = _session;
        if (session is null)
        {
            return;
        }

        if (!session.IsConnected)
        {
            if (_wantVirtualConnected && now >= _nextReconnectAttempt && _probe.IsAvailable)
            {
                _nextReconnectAttempt = now + (2 * Stopwatch.Frequency);
                try
                {
                    session.Connect();
                    AddLog("Virtual controller reconnected.");
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    RecordError(ex);
                }
            }

            return;
        }

        if (state == session.LastSubmitted)
        {
            return;
        }

        try
        {
            session.Submit(state);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            RecordError(ex);
            try
            {
                session.Disconnect();
            }
#pragma warning disable CA1031
            catch (Exception)
            {
            }
#pragma warning restore CA1031
        }
    }

    private static int CountActive(MappingEngine mapping)
    {
        var count = 0;
        for (var i = 0; i < mapping.LayerCount; i++)
        {
            if (mapping.IsLayerActive(i))
            {
                count++;
            }
        }

        return count;
    }

    private bool LayersChanged(MappingEngine mapping)
    {
        var index = 0;
        for (var i = 0; i < mapping.LayerCount; i++)
        {
            if (mapping.IsLayerActive(i))
            {
                if (index >= _activeLayers.Length || !ReferenceEquals(_activeLayers[index], mapping.LayerName(i)))
                {
                    return true;
                }

                index++;
            }
        }

        return false;
    }

    private void RecordError(Exception ex)
    {
        Interlocked.Increment(ref _driverErrors);
        Volatile.Write(ref _lastError, $"{ex.GetType().Name}: {ex.Message}");
        AddLog($"Error: {ex.GetType().Name}: {ex.Message}");
    }

    private void AddLog(string message)
    {
        var entry = new LogEntry(DateTime.Now, message);
        lock (_logGate)
        {
            _log.Enqueue(entry);
            while (_log.Count > 300)
            {
                _log.Dequeue();
            }
        }

        LogAdded?.Invoke(entry);
    }
}
