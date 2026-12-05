namespace InputBridge.Analog;

/// <summary>
/// Validated, allocation-free evaluator for a <see cref="CurveSpec"/>. Every curve is monotonic
/// non-decreasing, maps 0 to 0 and stays inside [0, 1]; specs that would break this are rejected.
/// </summary>
public sealed class ResponseCurve
{
    public static readonly ResponseCurve Linear = new(CurveKind.Linear, 1, 0, [0f, 1f], [0f, 1f]);

    private readonly CurveKind _kind;
    private readonly float _exponent;
    private readonly float _steepness;
    private readonly float _expDenominator;
    private readonly float[] _xs;
    private readonly float[] _ys;

    private ResponseCurve(CurveKind kind, float exponent, float steepness, float[] xs, float[] ys)
    {
        _kind = kind;
        _exponent = exponent;
        _steepness = steepness;
        _expDenominator = kind == CurveKind.Exponential ? MathF.Exp(steepness) - 1f : 1f;
        _xs = xs;
        _ys = ys;
    }

    public CurveKind Kind => _kind;

    /// <summary>Builds a curve, throwing <see cref="ArgumentException"/> if the spec is invalid.</summary>
    public static ResponseCurve FromSpec(CurveSpec? spec)
    {
        if (spec is null)
        {
            return Linear;
        }

        var errors = Validate(spec);
        if (errors.Count > 0)
        {
            throw new ArgumentException(string.Join("; ", errors), nameof(spec));
        }

        return spec.Kind switch
        {
            CurveKind.Linear => Linear,
            CurveKind.Power => new ResponseCurve(CurveKind.Power, spec.Exponent, 0, [], []),
            CurveKind.Exponential => new ResponseCurve(CurveKind.Exponential, 1, spec.Steepness, [], []),
            _ => BuildPiecewise(spec),
        };
    }

    /// <summary>Returns human-readable problems; empty when the spec can be activated.</summary>
    public static IReadOnlyList<string> Validate(CurveSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var errors = new List<string>();
        switch (spec.Kind)
        {
            case CurveKind.Linear:
                break;
            case CurveKind.Power:
                if (!float.IsFinite(spec.Exponent) || spec.Exponent < 0.1f || spec.Exponent > 10f)
                {
                    errors.Add("Power exponent must be between 0.1 and 10.");
                }

                break;
            case CurveKind.Exponential:
                if (!float.IsFinite(spec.Steepness) || MathF.Abs(spec.Steepness) < 0.01f || MathF.Abs(spec.Steepness) > 20f)
                {
                    errors.Add("Exponential steepness must be between 0.01 and 20 in magnitude (not 0).");
                }

                break;
            case CurveKind.Piecewise:
                if (spec.Points.Count < 2)
                {
                    errors.Add("A piecewise curve needs at least 2 points.");
                    break;
                }

                for (var i = 0; i < spec.Points.Count; i++)
                {
                    var p = spec.Points[i];
                    if (!float.IsFinite(p.X) || !float.IsFinite(p.Y) || p.X is < 0 or > 1 || p.Y is < 0 or > 1)
                    {
                        errors.Add($"Point {i + 1} must have X and Y in [0, 1].");
                    }

                    if (i > 0 && p.X <= spec.Points[i - 1].X)
                    {
                        errors.Add($"Point {i + 1}: X must increase.");
                    }

                    if (i > 0 && p.Y < spec.Points[i - 1].Y)
                    {
                        errors.Add($"Point {i + 1}: Y must not decrease (curve must be monotonic).");
                    }
                }

                break;
            default:
                errors.Add($"Unknown curve kind {spec.Kind}.");
                break;
        }

        return errors;
    }

    /// <summary>Evaluates the curve; input is clamped to [0, 1].</summary>
    public float Evaluate(float x)
    {
        x = float.IsFinite(x) ? Math.Clamp(x, 0f, 1f) : 0f;
        var y = _kind switch
        {
            CurveKind.Linear => x,
            CurveKind.Power => MathF.Pow(x, _exponent),
            CurveKind.Exponential => (MathF.Exp(_steepness * x) - 1f) / _expDenominator,
            _ => EvaluatePiecewise(x),
        };
        return Math.Clamp(y, 0f, 1f);
    }

    private static ResponseCurve BuildPiecewise(CurveSpec spec)
    {
        var points = spec.Points.ToList();

        // Anchor the curve at 0 and 1 so every input has an output.
        if (points[0].X > 0f)
        {
            points.Insert(0, new CurvePoint(0f, 0f));
        }

        if (points[^1].X < 1f)
        {
            points.Add(new CurvePoint(1f, points[^1].Y));
        }

        return new ResponseCurve(
            CurveKind.Piecewise,
            1,
            0,
            [.. points.Select(p => p.X)],
            [.. points.Select(p => p.Y)]);
    }

    private float EvaluatePiecewise(float x)
    {
        for (var i = 1; i < _xs.Length; i++)
        {
            if (x <= _xs[i])
            {
                var span = _xs[i] - _xs[i - 1];
                var t = span <= 0 ? 1f : (x - _xs[i - 1]) / span;
                return _ys[i - 1] + (t * (_ys[i] - _ys[i - 1]));
            }
        }

        return _ys[^1];
    }
}
