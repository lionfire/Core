namespace LionFire.HostMetrics;

/// <summary>
/// Options for <see cref="HostMetricsSampler"/>. The library defines no configuration section: each host binds its own
/// (axi-web <c>Axi:Web:SystemMetrics</c>, the trading Silo <c>Trading:HostMetrics</c>) through
/// <see cref="LionFire.Hosting.HostMetricsServiceCollectionExtensions.AddHostMetrics"/>.
/// </summary>
public sealed class HostMetricsOptions
{
    /// <summary>Master switch. Also forced off on non-Linux hosts (the readers are /proc and /sys).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Seconds between samples (clamped to 1..60).</summary>
    public int IntervalSeconds { get; set; } = 2;

    /// <summary>Ring-buffer length per series (clamped to 10..600). 90 points at 2s is three minutes.</summary>
    public int HistoryPoints { get; set; } = 90;

    /// <summary>
    /// Optional fan override: a hwmon chip name (<c>cros_ec</c>) or <c>chip/selector</c>, where the selector is the input
    /// file (<c>fan2_input</c> or <c>fan2</c>) or its label. Chip names are matched against each hwmon <c>name</c> file,
    /// never against the unstable <c>hwmonN</c> index. Empty means auto-discover. See <see cref="SensorOverride"/>.
    /// </summary>
    public string? FanSensor { get; set; }

    /// <summary>
    /// Optional CPU temperature override, same grammar as <see cref="FanSensor"/> (<c>k10temp/Tctl</c>,
    /// <c>cros_ec/cpu@4c</c>, <c>cros_ec/temp4</c>). A bare chip name picks that chip's preferred CPU sensor, else its
    /// first temperature. Empty means auto-discover (see <see cref="HwmonDiscovery.SelectTemp"/>).
    /// </summary>
    public string? CpuTempSensor { get; set; }

    /// <summary>Optional GPU temperature override, same grammar as <see cref="CpuTempSensor"/> (<c>amdgpu/edge</c>). Empty = auto.</summary>
    public string? GpuTempSensor { get; set; }

    /// <summary><see cref="IntervalSeconds"/> clamped to 1..60.</summary>
    public int EffectiveIntervalSeconds => Math.Clamp(IntervalSeconds, 1, 60);

    /// <summary><see cref="HistoryPoints"/> clamped to 10..600.</summary>
    public int EffectiveHistoryPoints => Math.Clamp(HistoryPoints, 10, 600);
}
