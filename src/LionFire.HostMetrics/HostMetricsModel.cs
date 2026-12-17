namespace LionFire.HostMetrics;

/// <summary>Stable ids of the series in a <see cref="HostMetricsSnapshot"/>.</summary>
public static class HostMetricIds
{
    public const string Fan = "fan";
    public const string Cpu = "cpu";
    public const string CpuTemp = "cpu-temp";
    public const string GpuTemp = "gpu-temp";
    public const string Gpu = "gpu";
    public const string CpuPressure = "cpu-pressure";
    public const string MemoryPressure = "memory-pressure";
    public const string Ram = "ram";
    /// <summary>Physical-disk throughput in bytes per second: read is the primary line, write the secondary.</summary>
    public const string DiskIo = "disk-io";
}

/// <summary>What kind of reading a series is, so a UI can pick its graphic.</summary>
public enum MetricKind
{
    /// <summary>A usage / speed history, typically drawn as a sparkline.</summary>
    Spark,
    /// <summary>A temperature in degrees C (0..<see cref="TemperatureRamp.ScaleMaxC"/> gauge scale).</summary>
    TempBar,
}

/// <summary>A discovered hwmon input: its path plus the chip name, input file and label it was matched by.</summary>
public sealed record HwmonSensor(string Path, string Chip, string File, string? Label)
{
    /// <summary>Compact name, label preferred: <c>k10temp/Tctl</c>, or <c>cros_ec/fan1_input</c> when unlabelled.</summary>
    public string ShortName => Chip + "/" + (Label ?? File);

    /// <summary>Full name, file plus label: <c>k10temp/temp1_input (Tctl)</c>, or <c>cros_ec/fan1_input</c> when unlabelled.</summary>
    public string Describe => Label is null ? $"{Chip}/{File}" : $"{Chip}/{File} ({Label})";
}

/// <summary>
/// One source's recent history, oldest first. <see cref="Secondary"/> is an optional second line on the same scale (swap on
/// the RAM series, writes on the disk series). <see cref="Source"/> says where the reading comes from (<c>/proc/stat</c>, or a hwmon sensor's
/// <see cref="HwmonSensor.Describe"/>); <see cref="Sensor"/> is that hwmon sensor, when there is one.
/// </summary>
public sealed record MetricSeries(
    string Id,
    string Label,
    string Unit,
    IReadOnlyList<double> Primary,
    IReadOnlyList<double>? Secondary,
    string? SecondaryLabel,
    double ScaleMax,
    MetricKind Kind = MetricKind.Spark,
    string? Source = null)
{
    /// <summary>Latest Linux PSI averages. History holds avg10 only.</summary>
    public PressureReading? Pressure { get; init; }

    /// <summary>The hwmon sensor behind this series (fan and temperatures), else null.</summary>
    public HwmonSensor? Sensor { get; init; }

    /// <summary>The sizes behind the RAM series' percentages (RAM and swap totals), else null.</summary>
    public MemoryTotals? Memory { get; init; }

    /// <summary>Newest value, or 0 for an empty series.</summary>
    public double Current => Primary.Count > 0 ? Primary[^1] : 0;

    /// <summary>Newest secondary value, or null when there is no secondary line.</summary>
    public double? SecondaryCurrent => Secondary is { Count: > 0 } s ? s[^1] : null;
}

/// <summary>
/// Totals from the latest <c>/proc/meminfo</c> read, so a UI can turn the RAM series' percentages into sizes.
/// <see cref="SwapTotalKb"/> is 0 when the host has no swap configured.
/// </summary>
public sealed record MemoryTotals(long RamTotalKb, long SwapTotalKb);

/// <summary>
/// Immutable point-in-time copy of every available series, safe to hand to any thread or Blazor circuit. A source the
/// host does not have, or one that has failed <see cref="HostMetricsSampler.MaxFailures"/> reads in a row, is simply
/// absent. Collection order is fan, CPU, CPU temperature, GPU temperature, GPU, RAM, pressure, disk; display order is the UI's choice.
/// </summary>
public sealed record HostMetricsSnapshot(DateTimeOffset At, int Capacity, int IntervalSeconds, IReadOnlyList<MetricSeries> Series)
{
    public static readonly HostMetricsSnapshot Empty = new(DateTimeOffset.MinValue, 0, 0, Array.Empty<MetricSeries>());

    /// <summary>The series with this id (<see cref="HostMetricIds"/>), or null when that source is absent.</summary>
    public MetricSeries? Find(string id)
    {
        foreach (var s in Series)
            if (s.Id == id) return s;
        return null;
    }

    /// <summary>The temperature series present, in collection order (CPU then GPU).</summary>
    public IEnumerable<MetricSeries> Temps => Series.Where(s => s.Kind == MetricKind.TempBar);
}
