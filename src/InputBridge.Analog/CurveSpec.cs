namespace InputBridge.Analog;

/// <summary>Shape of a response curve mapping input magnitude [0,1] to output magnitude [0,1].</summary>
public enum CurveKind
{
    /// <summary>y = x.</summary>
    Linear,

    /// <summary>y = x^Exponent (Exponent &gt; 1 = finer control near center).</summary>
    Power,

    /// <summary>y = (e^(k·x) − 1) / (e^k − 1) with k = Steepness (k ≠ 0).</summary>
    Exponential,

    /// <summary>Straight segments through <see cref="CurveSpec.Points"/>; also the "custom" editable curve.</summary>
    Piecewise,
}

/// <summary>A point of a piecewise curve, both coordinates in [0, 1].</summary>
public sealed record CurvePoint(float X, float Y);

/// <summary>Serializable description of a response curve.</summary>
public sealed class CurveSpec
{
    public CurveKind Kind { get; set; } = CurveKind.Linear;

    public float Exponent { get; set; } = 1.5f;

    public float Steepness { get; set; } = 3f;

    public List<CurvePoint> Points { get; set; } = [];

    public CurveSpec Clone() => new()
    {
        Kind = Kind,
        Exponent = Exponent,
        Steepness = Steepness,
        Points = [.. Points],
    };
}
