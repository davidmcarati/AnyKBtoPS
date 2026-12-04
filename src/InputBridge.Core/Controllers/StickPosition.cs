namespace InputBridge.Core.Controllers;

/// <summary>
/// Normalized analog stick position. X is positive to the right, Y is positive <b>up</b>.
/// Instances created through <see cref="Create"/> are always finite and inside the unit circle,
/// so diagonal input can never exceed the maximum valid stick magnitude (spec 6.3, 7.6).
/// </summary>
public readonly record struct StickPosition
{
    public static readonly StickPosition Center;

    private StickPosition(float x, float y)
    {
        X = x;
        Y = y;
    }

    /// <summary>Horizontal deflection in [-1, 1].</summary>
    public float X { get; }

    /// <summary>Vertical deflection in [-1, 1], positive is up.</summary>
    public float Y { get; }

    /// <summary>Euclidean magnitude in [0, 1].</summary>
    public float Magnitude => MathF.Sqrt((X * X) + (Y * Y));

    /// <summary>
    /// Creates a sanitized position: non-finite components become 0 and a vector longer than 1
    /// is scaled back onto the unit circle while keeping its direction.
    /// </summary>
    public static StickPosition Create(float x, float y)
    {
        x = float.IsFinite(x) ? x : 0f;
        y = float.IsFinite(y) ? y : 0f;

        var squared = (x * x) + (y * y);
        if (squared > 1f)
        {
            var scale = 1f / MathF.Sqrt(squared);
            x *= scale;
            y *= scale;
        }

        return new StickPosition(Math.Clamp(x, -1f, 1f), Math.Clamp(y, -1f, 1f));
    }
}
