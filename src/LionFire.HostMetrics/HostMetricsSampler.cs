using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LionFire.HostMetrics;

/// <summary>
/// One process-wide sampler of the HOST's CPU, GPU, RAM/swap, disk throughput, fan speed and CPU/GPU temperature. Singleton hosted
/// service (register with <see cref="LionFire.Hosting.HostMetricsServiceCollectionExtensions.AddHostMetrics"/>): UI circuits
/// only subscribe to <see cref="Changed"/> and read <see cref="Current"/>; none of them sample.
/// </summary>
/// <remarks>
/// Every source degrades independently. A source that does not exist (no GPU node, no fan chip, non-Linux), or that
/// fails <see cref="MaxFailures"/> reads in a row (an implausible temperature counts as a failed read), drops out of the
/// snapshot; nothing here throws into the host. A hwmon sensor's name is kept across a transient failure.
/// Extracted from axi-web and the trading Silo, which each had a copy (job Andre/261018-005).
/// </remarks>
public sealed class HostMetricsSampler : BackgroundService
{
    /// <summary>Consecutive failed reads after which a source is hidden.</summary>
    public const int MaxFailures = 3;

    private readonly HostMetricsOptions _options;
    private readonly ILogger _log;
    private readonly int _capacity;

    private readonly CpuUsageReader _cpuReader;
    private readonly GpuBusyReader _gpuReader;
    private readonly MemoryReader _memReader;
    private readonly PressureHistory _cpuPressure, _memoryPressure;
    private readonly DiskIoReader _diskReader;
    private readonly HwmonSensorReader _fanReader, _cpuTempReader, _gpuTempReader;

    private readonly MetricHistory _cpu, _gpu, _ram, _swap, _fan, _cpuTemp, _gpuTemp, _diskRead, _diskWrite;
    private double _fanMax = 1;
    private long _ramTotalKb, _swapTotalKb;
    private string? _diskSource;

    private volatile HostMetricsSnapshot _current = HostMetricsSnapshot.Empty;

    public HostMetricsSampler(IOptions<HostMetricsOptions> options, ILogger<HostMetricsSampler> log)
        : this(options.Value, HostMetricsPaths.Linux, log) { }

    /// <summary>
    /// Explicit options and filesystem roots; tests point <paramref name="paths"/> at a fake tree and may drive the clock the
    /// disk rates are measured against through <paramref name="time"/>.
    /// </summary>
    public HostMetricsSampler(HostMetricsOptions options, HostMetricsPaths paths, ILogger<HostMetricsSampler>? log = null,
        TimeProvider? time = null)
    {
        _options = options;
        _log = (ILogger?)log ?? NullLogger.Instance;
        _capacity = options.EffectiveHistoryPoints;

        _cpuReader = new CpuUsageReader(paths);
        _gpuReader = new GpuBusyReader(paths);
        _memReader = new MemoryReader(paths);
        _cpuPressure = new(paths, _capacity, memory: false);
        _memoryPressure = new(paths, _capacity, memory: true);
        _diskReader = new DiskIoReader(paths, time);
        _fanReader = HwmonSensorReader.Fan(paths, options.FanSensor, _log);
        _cpuTempReader = HwmonSensorReader.Temperature(paths, options.CpuTempSensor, isGpu: false, _log);
        _gpuTempReader = HwmonSensorReader.Temperature(paths, options.GpuTempSensor, isGpu: true, _log);

        _cpu = new(_capacity); _gpu = new(_capacity); _ram = new(_capacity); _swap = new(_capacity);
        _fan = new(_capacity); _cpuTemp = new(_capacity); _gpuTemp = new(_capacity);
        _diskRead = new(_capacity); _diskWrite = new(_capacity);
    }

    /// <summary>False when disabled by config or when the host is not Linux; a UI renders nothing then.</summary>
    public bool Enabled => _options.Enabled && OperatingSystem.IsLinux();

    /// <summary>The latest snapshot (<see cref="HostMetricsSnapshot.Empty"/> before the first tick). Immutable.</summary>
    public HostMetricsSnapshot Current => _current;

    /// <summary>Raised on the sampler thread after each tick. Subscribers must marshal to their own sync context.</summary>
    public event Action? Changed;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!Enabled)
        {
            _log.LogInformation("Host metrics sampler disabled (Enabled={Enabled}, Linux={Linux})",
                _options.Enabled, OperatingSystem.IsLinux());
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(_options.EffectiveIntervalSeconds));
        do
        {
            try { SampleOnce(DateTimeOffset.UtcNow); }
            catch (Exception ex) { _log.LogDebug(ex, "Host metrics sample failed"); }
        }
        while (await WaitNextAsync(timer, stoppingToken).ConfigureAwait(false));
    }

    private static async Task<bool> WaitNextAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try { return await timer.WaitForNextTickAsync(ct).ConfigureAwait(false); }
        catch (OperationCanceledException) { return false; }
    }

    /// <summary>One synchronous sampling pass. Public so tests (and timer-less hosts) can drive it.</summary>
    public void SampleOnce(DateTimeOffset now)
    {
        // The first CPU read only primes the delta, so it is a miss; one miss is below MaxFailures.
        _cpu.Track(_cpuReader.Sample());
        _gpu.Track(_gpuReader.Read());

        _cpuPressure.Sample();
        _memoryPressure.Sample();

        var mem = _memReader.Read();
        _ram.Track(mem?.RamUsedPercent);
        if (mem is { } m)
        {
            _ramTotalKb = m.RamTotalKb;
            _swapTotalKb = m.SwapTotalKb;
            if (m.SwapUsedPercent is double s) _swap.Add(s);
        }

        var fan = _fanReader.Read();
        if (fan is double f) _fanMax = Math.Max(_fanMax, f);
        _fan.Track(fan);

        _cpuTemp.Track(_cpuTempReader.Read());
        _gpuTemp.Track(_gpuTempReader.Read());

        // Like the CPU, the first disk read only primes the delta.
        var io = _diskReader.Sample();
        _diskRead.Track(io?.ReadBytesPerSecond);
        if (io is { } d)
        {
            _diskWrite.Add(d.WriteBytesPerSecond); // one write per read, so the two lines stay aligned
            _diskSource = $"/proc/diskstats ({string.Join(", ", d.Disks)})";
        }

        _current = BuildSnapshot(now);
        try { Changed?.Invoke(); }
        catch (Exception ex) { _log.LogDebug(ex, "Host metrics subscriber threw"); }
    }

    private HostMetricsSnapshot BuildSnapshot(DateTimeOffset now)
    {
        var list = new List<MetricSeries>(9);
        if (_fan.Healthy)
        {
            // Autoscale upward with headroom; never below 1000 so an idle 0..300 RPM wiggle is not blown up to full height.
            var scale = Math.Max(1000, Math.Ceiling(_fanMax * 1.1 / 100) * 100);
            list.Add(Hwmon(HostMetricIds.Fan, "FAN", " RPM", _fan, scale, MetricKind.Spark, _fanReader));
        }
        if (_cpu.Healthy)
            list.Add(new MetricSeries(HostMetricIds.Cpu, "CPU", "%", _cpu.ToArray(), null, null, 100, MetricKind.Spark, "/proc/stat"));
        if (_cpuTemp.Healthy)
            list.Add(Hwmon(HostMetricIds.CpuTemp, "CPU", "°C", _cpuTemp, TemperatureRamp.ScaleMaxC, MetricKind.TempBar, _cpuTempReader));
        if (_gpuTemp.Healthy)
            list.Add(Hwmon(HostMetricIds.GpuTemp, "GPU", "°C", _gpuTemp, TemperatureRamp.ScaleMaxC, MetricKind.TempBar, _gpuTempReader));
        if (_gpu.Healthy)
            list.Add(new MetricSeries(HostMetricIds.Gpu, "GPU", "%", _gpu.ToArray(), null, null, 100, MetricKind.Spark, "gpu_busy_percent"));
        if (_ram.Healthy)
            list.Add(new MetricSeries(HostMetricIds.Ram, "RAM", "%", _ram.ToArray(),
                _swapTotalKb > 0 && _swap.Count > 0 ? _swap.ToArray() : null, "swap", 100, MetricKind.Spark, "/proc/meminfo")
            {
                Memory = new MemoryTotals(_ramTotalKb, _swapTotalKb),
            });
        if (_cpuPressure.Snapshot() is { } cpu) list.Add(cpu);
        if (_memoryPressure.Snapshot() is { } memory) list.Add(memory);
        if (_diskRead.Healthy)
        {
            double[] read = _diskRead.ToArray(), write = _diskWrite.ToArray();
            list.Add(new MetricSeries(HostMetricIds.DiskIo, "DISK", " B/s", read, write, "write",
                ThroughputScale.For(read.Concat(write)), MetricKind.Spark, _diskSource));
        }
        return new HostMetricsSnapshot(now, _capacity, _options.EffectiveIntervalSeconds, list);
    }

    private static MetricSeries Hwmon(string id, string label, string unit, MetricHistory history, double scaleMax, MetricKind kind,
        HwmonSensorReader reader)
    {
        var sensor = reader.LastGoodSensor;
        return new MetricSeries(id, label, unit, history.ToArray(), null, null, scaleMax, kind, sensor?.Describe) { Sensor = sensor };
    }
}
