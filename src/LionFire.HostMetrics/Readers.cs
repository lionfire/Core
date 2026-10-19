using Microsoft.Extensions.Logging;

namespace LionFire.HostMetrics;

/// <summary>
/// Machine-wide CPU busy percent from the aggregate line of <c>/proc/stat</c>: the busy share of the jiffies elapsed
/// between two consecutive reads. Not thread-safe; one instance per sampling loop.
/// </summary>
/// <remarks>
/// <see cref="Sample"/> returns null on the first successful read (it only primes the baseline), when no jiffies
/// elapsed or the counters went backwards, when the file is absent, unreadable or malformed, and off Linux. It never throws.
/// </remarks>
public sealed class CpuUsageReader
{
    private readonly HostMetricsPaths _paths;
    private long _prevBusy = -1, _prevTotal = -1;

    /// <summary>Reads the live <c>/proc/stat</c>.</summary>
    public CpuUsageReader() : this(HostMetricsPaths.Linux) { }

    public CpuUsageReader(HostMetricsPaths paths) => _paths = paths;

    /// <summary>Busy percent [0,100] since the previous successful read, or null (see remarks).</summary>
    public double? Sample()
    {
        if (!_paths.Available) return null;
        if (!HostMetricsParsers.TryParseCpuLine(HostFs.TryReadFirstLine(_paths.ProcStat), out var busy, out var total))
            return null; // a failed read leaves the baseline where it was
        var pct = HostMetricsParsers.CpuPercent(_prevBusy, _prevTotal, busy, total);
        _prevBusy = busy;
        _prevTotal = total;
        return pct;
    }
}

/// <summary>One <c>/proc/meminfo</c> reading. <see cref="SwapUsedPercent"/> is null when no swap is configured.</summary>
public readonly record struct MemoryReading(double RamUsedPercent, double? SwapUsedPercent, long RamTotalKb, long SwapTotalKb);

/// <summary>RAM (MemTotal - MemAvailable) and swap (SwapTotal - SwapFree) usage from <c>/proc/meminfo</c>. Never throws.</summary>
public sealed class MemoryReader
{
    private readonly HostMetricsPaths _paths;

    public MemoryReader() : this(HostMetricsPaths.Linux) { }

    public MemoryReader(HostMetricsPaths paths) => _paths = paths;

    /// <summary>The current reading, or null when the file is absent, unreadable or malformed, or off Linux.</summary>
    public MemoryReading? Read()
    {
        if (!_paths.Available) return null;
        var text = HostFs.TryReadAll(_paths.ProcMeminfo);
        if (text is null || !HostMetricsParsers.TryParseMemory(text, out var ram, out var swap, out var ramKb, out var swapKb))
            return null;
        return new MemoryReading(ram, swap, ramKb, swapKb);
    }
}

/// <summary>
/// GPU busy percent from DRM <c>gpu_busy_percent</c> (amdgpu; first card that exposes it). A failed read forgets the node
/// and discovers again on the next call. Not thread-safe. Never throws.
/// </summary>
public sealed class GpuBusyReader
{
    private readonly HostMetricsPaths _paths;
    private string? _path;

    public GpuBusyReader() : this(HostMetricsPaths.Linux) { }

    public GpuBusyReader(HostMetricsPaths paths) => _paths = paths;

    /// <summary>The busy node currently in use, or null when none has been found.</summary>
    public string? NodePath => _path;

    /// <summary>Busy percent [0,100], or null when there is no such node, the read failed, or off Linux.</summary>
    public double? Read()
    {
        if (!_paths.Available) return null;
        _path ??= HwmonDiscovery.FindGpuBusyPath(_paths.DrmRoot);
        if (_path is null) return null;
        if (HostMetricsParsers.TryParseBusyPercent(HostFs.TryReadTrimmed(_path), out var v)) return v;
        _path = null; // re-discover next call
        return null;
    }
}

/// <summary>
/// Reads one hwmon sensor (a fan or a temperature) found by <see cref="HwmonDiscovery"/>. The sensor is discovered on first
/// use and kept; a failed or implausible read forgets it, so the next call discovers again (a chip may have been
/// re-enumerated). <see cref="LastGoodSensor"/> survives that, so a transient failure does not blank the sensor's name.
/// Not thread-safe. Never throws.
/// </summary>
public sealed class HwmonSensorReader
{
    private readonly Func<HwmonSensor?> _discover;
    private readonly HwmonDiscovery.TryParseValue _parse;
    private readonly bool _available;
    private readonly ILogger? _log;
    private readonly string _what;

    private HwmonSensorReader(HostMetricsPaths paths, Func<HwmonSensor?> discover, HwmonDiscovery.TryParseValue parse, ILogger? log, string what)
    {
        _available = paths.Available;
        _discover = discover;
        _parse = parse;
        _log = log;
        _what = what;
    }

    /// <summary>The fan (RPM). <paramref name="configured"/> is a <see cref="SensorOverride"/> string or null.</summary>
    public static HwmonSensorReader Fan(HostMetricsPaths paths, string? configured, ILogger? log = null) =>
        new(paths, () => HwmonDiscovery.FindFan(paths.HwmonRoot, configured), HostMetricsParsers.TryParseRpm, log, "fan");

    /// <summary>The CPU (<paramref name="isGpu"/> false) or GPU temperature (degrees C).</summary>
    public static HwmonSensorReader Temperature(HostMetricsPaths paths, string? configured, bool isGpu, ILogger? log = null) =>
        new(paths, () => HwmonDiscovery.FindTemp(paths.HwmonRoot, configured, isGpu), HostMetricsParsers.TryParseTempC, log,
            isGpu ? "GPU temperature" : "CPU temperature");

    /// <summary>The sensor in use right now, or null when none is found or the last read failed.</summary>
    public HwmonSensor? Sensor { get; private set; }

    /// <summary>The sensor of the last successful read, kept across a transient failure.</summary>
    public HwmonSensor? LastGoodSensor { get; private set; }

    /// <summary>The current value, or null when there is no sensor, the read failed or was implausible, or off Linux.</summary>
    public double? Read()
    {
        if (!_available) return null;
        if (Sensor is null)
        {
            Sensor = _discover();
            if (Sensor is null) return null;
            if (Sensor != LastGoodSensor)
                _log?.LogInformation("Host metrics {Which} sensor: {Sensor}", _what, Sensor.Describe);
        }
        if (_parse(HostFs.TryReadTrimmed(Sensor.Path), out var value))
        {
            LastGoodSensor = Sensor;
            return value;
        }
        Sensor = null; // discover again next call
        return null;
    }
}
