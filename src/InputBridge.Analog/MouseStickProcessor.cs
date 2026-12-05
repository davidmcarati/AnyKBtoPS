using InputBridge.Core.Controllers;

namespace InputBridge.Analog;

/// <summary>Parameters of the mouse-to-stick pipeline (spec §6.1). All distances in physical units.</summary>
public readonly record struct MouseParameters
{
    /// <summary>Mouse resolution in counts per inch.</summary>
    public float Dpi { get; init; }

    /// <summary>Hand speed (inches/second) that produces full stick deflection at sensitivity 1.</summary>
    public float FullDeflectionSpeed { get; init; }

    public float SensitivityX { get; init; }

    public float SensitivityY { get; init; }

    /// <summary>Extra multiplier for the current context (e.g. ADS 0.6).</summary>
    public float Multiplier { get; init; }

    public bool InvertX { get; init; }

    public bool InvertY { get; init; }

    /// <summary>Minimum output magnitude for any movement, to jump past the game's internal deadzone.</summary>
    public float AntiDeadzone { get; init; }

    /// <summary>Output magnitude limit in [0, 1].</summary>
    public float MaxDeflection { get; init; }

    /// <summary>Velocity averaging window (ms). Makes output independent of mouse polling rate.</summary>
    public float WindowMs { get; init; }

    /// <summary>Exponential smoothing factor in [0, 0.95]; 0 disables smoothing (default).</summary>
    public float Smoothing { get; init; }

    /// <summary>Speeds below this (inches/s) are treated as sensor jitter and ignored.</summary>
    public float JitterSpeed { get; init; }

    /// <summary>Optional acceleration: magnitude is multiplied by (1 + Acceleration · speed).</summary>
    public float Acceleration { get; init; }

    public static MouseParameters Default => new()
    {
        Dpi = 800,
        FullDeflectionSpeed = 4f,
        SensitivityX = 1f,
        SensitivityY = 1f,
        Multiplier = 1f,
        AntiDeadzone = 0f,
        MaxDeflection = 1f,
        WindowMs = 8f,
        Smoothing = 0f,
        JitterSpeed = 0.02f,
        Acceleration = 0f,
    };
}

/// <summary>Output of one mouse processing step.</summary>
/// <param name="Stick">Stick position to submit.</param>
/// <param name="RequestedMagnitude">Magnitude before clamping; above 1 means the mouse asked for more than the stick can give.</param>
/// <param name="Saturated">True when <paramref name="RequestedMagnitude"/> exceeded the maximum deflection.</param>
/// <param name="SpeedInchesPerSecond">Measured hand speed.</param>
public readonly record struct MouseStickResult(StickPosition Stick, float RequestedMagnitude, bool Saturated, float SpeedInchesPerSecond);

/// <summary>
/// Mouse-to-stick pipeline (spec §6.2): raw delta → time normalization (velocity over a fixed
/// window) → sensitivity → response curve → anti-deadzone → optional smoothing → magnitude clamp.
/// Each raw delta is consumed once; nothing older than the window can influence output, so there is
/// no backlog and the stick returns to center as soon as the mouse stops (after at most one window).
/// Allocation-free after construction.
/// </summary>
public sealed class MouseStickProcessor
{
    private const int Capacity = 512;

    /// <summary>At slow hand speeds the window grows until it holds this many counts…</summary>
    private const int MinCounts = 4;

    /// <summary>…but never beyond this, so the stick still returns to center quickly after a stop.</summary>
    private const double MaxWindowSeconds = 0.05;

    private readonly double[] _times = new double[Capacity];
    private readonly double[] _dts = new double[Capacity];
    private readonly int[] _dx = new int[Capacity];
    private readonly int[] _dy = new int[Capacity];
    private int _head;
    private int _count;
    private float _smoothX;
    private float _smoothY;

    public void Reset()
    {
        _head = 0;
        _count = 0;
        _smoothX = 0;
        _smoothY = 0;
    }

    /// <param name="dx">Raw counts since the last call (+ right).</param>
    /// <param name="dy">Raw counts since the last call (+ down, Windows convention).</param>
    /// <param name="now">Current time in seconds (monotonic).</param>
    /// <param name="dt">Seconds since the last call.</param>
    /// <param name="p">Pipeline parameters of the active context.</param>
    /// <param name="curve">Validated response curve of the active context.</param>
    public MouseStickResult Process(int dx, int dy, double now, double dt, in MouseParameters p, ResponseCurve curve)
    {
        ArgumentNullException.ThrowIfNull(curve);
        dt = double.IsFinite(dt) ? Math.Clamp(dt, 0.0001, 0.25) : 0.004;

        Push(now, dx, dy, dt);

        // Velocity = counts / covered time over a window of at least WindowMs. At low speeds a short
        // window often holds 0 or 1 counts, so the estimate would flicker between 0 and the
        // anti-deadzone and the camera stutters. The window therefore grows (up to 50 ms) until it
        // holds a few counts. Old movement is never replayed beyond that limit.
        var minWindow = Math.Max(p.WindowMs, 0f) / 1000.0;
        var maxWindow = Math.Max(minWindow, MaxWindowSeconds);
        long sumX = 0;
        long sumY = 0;
        double covered = 0;
        var kept = 0;
        for (var i = 0; i < _count; i++)
        {
            var index = (_head - 1 - i + Capacity) % Capacity;
            if (covered >= minWindow && (Math.Abs(sumX) + Math.Abs(sumY) >= MinCounts || covered >= maxWindow - 1e-9))
            {
                break;
            }

            if (now - _times[index] > maxWindow + 0.25)
            {
                break; // stale history from before a pause
            }

            sumX += _dx[index];
            sumY += _dy[index];
            covered += _dts[index];
            kept++;
        }

        // Keep only what the longest window can need.
        var keep = 0;
        for (var i = 0; i < _count; i++)
        {
            var index = (_head - 1 - i + Capacity) % Capacity;
            if (now - _times[index] > maxWindow + 0.05)
            {
                break;
            }

            keep++;
        }

        _count = Math.Max(keep, kept);

        // Divide by the covered time, never less than the current frame: a long stall cannot turn
        // its accumulated movement into a spike.
        var duration = Math.Max(covered, dt);        var dpi = p.Dpi > 0 ? p.Dpi : 800f;
        var vx = (float)(sumX / duration) / dpi; // inches/s, + right
        var vy = (float)(-sumY / duration) / dpi; // inches/s, + up
        var speed = MathF.Sqrt((vx * vx) + (vy * vy));

        float targetX = 0;
        float targetY = 0;
        float requested = 0;
        var saturated = false;

        if (speed > Math.Max(p.JitterSpeed, 0f) && speed > 0)
        {
            var full = p.FullDeflectionSpeed > 0 ? p.FullDeflectionSpeed : 4f;
            var gain = (p.Multiplier <= 0 ? 1f : p.Multiplier) / full;
            var ux = vx * gain * p.SensitivityX * (p.InvertX ? -1f : 1f);
            var uy = vy * gain * p.SensitivityY * (p.InvertY ? -1f : 1f);
            var magnitude = MathF.Sqrt((ux * ux) + (uy * uy));
            if (p.Acceleration > 0)
            {
                magnitude *= 1f + (p.Acceleration * speed);
            }

            requested = magnitude;
            var max = Math.Clamp(p.MaxDeflection <= 0 ? 1f : p.MaxDeflection, 0f, 1f);
            saturated = magnitude > max;

            if (magnitude > 0)
            {
                var shaped = curve.Evaluate(Math.Min(magnitude, 1f));
                var adz = Math.Clamp(p.AntiDeadzone, 0f, 0.95f);
                var output = shaped > 0 ? adz + ((1f - adz) * shaped) : 0f;
                output = Math.Min(output, max);
                var dirX = ux / MathF.Sqrt((ux * ux) + (uy * uy));
                var dirY = uy / MathF.Sqrt((ux * ux) + (uy * uy));
                targetX = dirX * output;
                targetY = dirY * output;
            }
        }

        var smoothing = Math.Clamp(p.Smoothing, 0f, 0.95f);
        if (smoothing > 0)
        {
            // Frame-rate independent EMA referenced to a 4 ms tick.
            var alpha = 1f - MathF.Pow(smoothing, (float)(dt / 0.004));
            _smoothX += (targetX - _smoothX) * alpha;
            _smoothY += (targetY - _smoothY) * alpha;
            if (targetX == 0 && targetY == 0 && MathF.Abs(_smoothX) < 0.002f && MathF.Abs(_smoothY) < 0.002f)
            {
                _smoothX = 0;
                _smoothY = 0;
            }

            targetX = _smoothX;
            targetY = _smoothY;
        }
        else
        {
            _smoothX = targetX;
            _smoothY = targetY;
        }

        return new MouseStickResult(StickPosition.Create(targetX, targetY), requested, saturated, speed);
    }

    private void Push(double time, int dx, int dy, double dt)
    {
        _times[_head] = time;
        _dts[_head] = dt;
        _dx[_head] = dx;
        _dy[_head] = dy;
        _head = (_head + 1) % Capacity;
        _count = Math.Min(_count + 1, Capacity);
    }
}
