using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;
using static InputBridge.Coexistence.Native.NativeMethods;

namespace InputBridge.Coexistence;

/// <summary>Live view of one physical DualSense.</summary>
public sealed record PhysicalPadStatus(string Model, ControllerOrigin Origin, PadState State, bool Active, long Reports);

/// <summary>
/// Non-exclusive, read-only monitoring of physical DualSense / DualSense Edge controllers
/// (spec §9.5). Devices are opened with GENERIC_READ and FILE_SHARE_READ | FILE_SHARE_WRITE:
/// every HID reader gets its own copy of each input report, so nothing is consumed or delayed for
/// Chiaki-ng. Nothing is ever written to the device. Virtual (ViGEm) devices are excluded by
/// device ancestry, not by VID/PID.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class DualSenseMonitor : IDisposable
{
    private const uint GENERIC_READ = 0x80000000;
    private const uint FILE_FLAG_OVERLAPPED = 0x40000000;

    private readonly Dictionary<string, PadReader> _readers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _gate = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _scanner;
    private float _stickThreshold;
    private float _triggerThreshold;
    private long _lastActiveTimestamp;
    private volatile bool _enabled;

    public DualSenseMonitor(float stickThreshold, float triggerThreshold, bool enabled)
    {
        _stickThreshold = stickThreshold;
        _triggerThreshold = triggerThreshold;
        _enabled = enabled;
        _scanner = Task.Run(ScanLoopAsync);
    }

    /// <summary>True while any physical DualSense is being used deliberately.</summary>
    public bool AnyActive
    {
        get
        {
            lock (_gate)
            {
                foreach (var reader in _readers.Values)
                {
                    if (reader.Detector.IsActive)
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }

    /// <summary>Stopwatch timestamp of the last deliberate physical activity (0 = never).</summary>
    public long LastActiveTimestamp => Interlocked.Read(ref _lastActiveTimestamp);

    public bool Enabled => _enabled;

    public IReadOnlyList<PhysicalPadStatus> Pads
    {
        get
        {
            lock (_gate)
            {
                return [.. _readers.Values.Select(r => new PhysicalPadStatus(r.Info.Model, r.Info.Origin, r.State, r.Detector.IsActive, Interlocked.Read(ref r.Reports)))];
            }
        }
    }

    public void Configure(float stickThreshold, float triggerThreshold, bool enabled)
    {
        _stickThreshold = stickThreshold;
        _triggerThreshold = triggerThreshold;
        _enabled = enabled;
        lock (_gate)
        {
            foreach (var reader in _readers.Values)
            {
                reader.Detector.StickThreshold = stickThreshold;
                reader.Detector.TriggerThreshold = triggerThreshold;
            }

            if (!enabled)
            {
                CloseAllLocked();
            }
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        try
        {
            _scanner.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
        }

        lock (_gate)
        {
            CloseAllLocked();
        }

        _cts.Dispose();
    }

    private async Task ScanLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            if (_enabled)
            {
                try
                {
                    Rescan();
                }
#pragma warning disable CA1031 // Monitoring is best-effort and must never crash the app.
                catch (Exception)
                {
                }
#pragma warning restore CA1031
            }

            try
            {
                await Task.Delay(2000, _cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private void Rescan()
    {
        var present = HidControllerEnumerator.Enumerate()
            .Where(c => c.IsDualSense && !c.IsVirtual && c.DevicePath.Length > 0)
            .ToList();

        lock (_gate)
        {
            foreach (var gone in _readers.Where(kv => kv.Value.Finished || present.All(p => !string.Equals(p.DevicePath, kv.Key, StringComparison.OrdinalIgnoreCase))).Select(kv => kv.Key).ToList())
            {
                _readers[gone].Dispose();
                _readers.Remove(gone);
            }

            foreach (var info in present)
            {
                if (_readers.ContainsKey(info.DevicePath))
                {
                    continue;
                }

                var handle = CreateFile(info.DevicePath, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, 0, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, 0);
                if (handle.IsInvalid)
                {
                    handle.Dispose();
                    continue;
                }

                var reader = new PadReader(info, handle, new PhysicalActivityDetector(_stickThreshold, _triggerThreshold), this);
                _readers[info.DevicePath] = reader;
                reader.Start();
            }
        }
    }

    private void CloseAllLocked()
    {
        foreach (var reader in _readers.Values)
        {
            reader.Dispose();
        }

        _readers.Clear();
    }

    private void OnActive() => Interlocked.Exchange(ref _lastActiveTimestamp, Stopwatch.GetTimestamp());

    private sealed class PadReader(GameControllerInfo info, SafeFileHandle handle, PhysicalActivityDetector detector, DualSenseMonitor owner) : IDisposable
    {
        private readonly CancellationTokenSource _cts = new();
        private FileStream? _stream;

        public long Reports;

        public volatile bool Finished;

        public GameControllerInfo Info { get; } = info;

        public PhysicalActivityDetector Detector { get; } = detector;

        public PadState State { get; private set; } = PadState.Neutral;

        public void Start()
        {
            _stream = new FileStream(handle, FileAccess.Read, 0, isAsync: true);
            _ = Task.Run(ReadLoopAsync);
        }

        public void Dispose()
        {
            _cts.Cancel();
            _stream?.Dispose();
            handle.Dispose();
            _cts.Dispose();
        }

        private async Task ReadLoopAsync()
        {
            var length = Math.Max(Info.InputReportLength, 64);
            var buffer = new byte[length];
            var bluetooth = Info.Origin == ControllerOrigin.Bluetooth;
            try
            {
                while (!_cts.IsCancellationRequested && _stream is not null)
                {
                    var read = await _stream.ReadAsync(buffer.AsMemory(0, length), _cts.Token).ConfigureAwait(false);
                    if (read <= 0)
                    {
                        break;
                    }

                    if (DualSenseReportParser.TryParse(buffer.AsSpan(0, read), bluetooth, out var state))
                    {
                        State = state;
                        Interlocked.Increment(ref Reports);
                        if (Detector.Update(state))
                        {
                            owner.OnActive();
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException or UnauthorizedAccessException)
            {
                // Device unplugged or monitor stopped: the next rescan reopens it if it comes back.
            }

            State = PadState.Neutral;
            Detector.Update(PadState.Neutral);
            Finished = true;
        }
    }
}
