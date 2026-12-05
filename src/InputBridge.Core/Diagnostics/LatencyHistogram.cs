namespace InputBridge.Core.Diagnostics;

/// <summary>
/// Fixed-bin latency histogram (single writer, many approximate readers, no allocations after
/// construction). Values above the last bin land in an overflow bin and still update <see cref="MaxMicros"/>.
/// </summary>
public sealed class LatencyHistogram
{
    private readonly long[] _bins;
    private readonly double _binWidthMicros;
    private long _count;
    private double _maxMicros;
    private double _sumMicros;

    public LatencyHistogram(double binWidthMicros = 10, int binCount = 5000)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(binWidthMicros);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(binCount);
        _binWidthMicros = binWidthMicros;
        _bins = new long[binCount + 1];
    }

    public long Count => Interlocked.Read(ref _count);

    public double MaxMicros => Volatile.Read(ref _maxMicros);

    public double MeanMicros
    {
        get
        {
            var count = Count;
            return count == 0 ? 0 : Volatile.Read(ref _sumMicros) / count;
        }
    }

    public void Record(double micros)
    {
        if (!double.IsFinite(micros) || micros < 0)
        {
            return;
        }

        var bin = (int)Math.Min(micros / _binWidthMicros, _bins.Length - 1);
        Interlocked.Increment(ref _bins[bin]);
        Interlocked.Increment(ref _count);
        Volatile.Write(ref _sumMicros, Volatile.Read(ref _sumMicros) + micros);
        if (micros > Volatile.Read(ref _maxMicros))
        {
            Volatile.Write(ref _maxMicros, micros);
        }
    }

    /// <summary>Upper edge of the bin containing the given percentile (0..100), in microseconds.</summary>
    public double Percentile(double percentile)
    {
        var count = Count;
        if (count == 0)
        {
            return 0;
        }

        var target = (long)Math.Ceiling(Math.Clamp(percentile, 0, 100) / 100.0 * count);
        target = Math.Max(target, 1);
        long seen = 0;
        for (var i = 0; i < _bins.Length; i++)
        {
            seen += Interlocked.Read(ref _bins[i]);
            if (seen >= target)
            {
                return i == _bins.Length - 1 ? MaxMicros : (i + 1) * _binWidthMicros;
            }
        }

        return MaxMicros;
    }

    public void Reset()
    {
        for (var i = 0; i < _bins.Length; i++)
        {
            Interlocked.Exchange(ref _bins[i], 0);
        }

        Interlocked.Exchange(ref _count, 0);
        Volatile.Write(ref _maxMicros, 0);
        Volatile.Write(ref _sumMicros, 0);
    }
}
