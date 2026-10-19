namespace LionFire.HostMetrics;

/// <summary>
/// One source's fixed-capacity history plus its consecutive-failure count, which is what decides whether the source is
/// shown. Touched only on the sampling thread; read out by copy via <see cref="ToArray"/>.
/// </summary>
public sealed class MetricHistory
{
    private readonly double[] _buf;
    private readonly int _maxFailures;
    private int _start, _count;

    public MetricHistory(int capacity, int maxFailures = HostMetricsSampler.MaxFailures)
    {
        if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
        _buf = new double[capacity];
        _maxFailures = Math.Max(1, maxFailures);
    }

    public int Capacity => _buf.Length;

    /// <summary>Number of values held (at most <see cref="Capacity"/>).</summary>
    public int Count => _count;

    /// <summary>Consecutive failed reads since the last success, saturating at the failure limit.</summary>
    public int Failures { get; private set; }

    /// <summary>True when the source has some history and has not failed the limit's worth of reads in a row.</summary>
    public bool Healthy => _count > 0 && Failures < _maxFailures;

    /// <summary>Records a read: a value is appended (evicting the oldest when full) and clears the failure count; null counts a failure.</summary>
    public void Track(double? value)
    {
        if (value is double v)
        {
            Add(v);
            Failures = 0;
        }
        else
        {
            Failures = Math.Min(Failures + 1, _maxFailures);
        }
    }

    /// <summary>Appends a value without touching the failure count (for a secondary line such as swap).</summary>
    public void Add(double v)
    {
        if (_count < _buf.Length) _buf[(_start + _count++) % _buf.Length] = v;
        else { _buf[_start] = v; _start = (_start + 1) % _buf.Length; }
    }

    /// <summary>Copy of the history, oldest first.</summary>
    public double[] ToArray()
    {
        var a = new double[_count];
        for (var i = 0; i < _count; i++) a[i] = _buf[(_start + i) % _buf.Length];
        return a;
    }
}
