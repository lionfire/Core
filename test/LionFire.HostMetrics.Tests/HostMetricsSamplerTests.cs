// Drives the sampler against a fake /proc and /sys tree, so every source's presence, absence and degradation is
// exercised without touching the real host. Merged from the axi-web and trading-Silo copies of these tests
// (jobs Andre/261018-001, -002, -003, -004), which moved here with the readers in Andre/261018-005.

using LionFire.HostMetrics;
using Xunit;

namespace LionFire.HostMetrics.Tests;

public sealed class HostMetricsSamplerTests : IDisposable
{
    private readonly FakeHostTree _t = new();
    public void Dispose() => _t.Dispose();

    private static MetricSeries? Get(HostMetricsSampler s, string id) => s.Current.Find(id);
    private static void Tick(HostMetricsSampler s) => s.SampleOnce(DateTimeOffset.UtcNow);

    // ---- CPU, RAM, GPU ----

    [Fact]
    public void Cpu_IsDeltaBetweenSamples_AndFirstSampleOnlyPrimes()
    {
        var s = _t.Sampler();
        _t.WriteStat(100, 900); Tick(s);
        Assert.Null(Get(s, "cpu"));
        _t.WriteStat(150, 950); Tick(s); // +50 busy of +100 total
        Assert.Equal(50, Get(s, "cpu")!.Current, 3);
        Assert.Equal("/proc/stat", Get(s, "cpu")!.Source);
    }

    [Fact]
    public void Ram_AndSwap_AreTwoLinesOnOneSeries_AndSwapIsOmittedWithoutSwap()
    {
        var s = _t.Sampler();
        _t.WriteMem(1000, 400, 200, 150); Tick(s);
        var ram = Get(s, "ram")!;
        Assert.Equal(60, ram.Current, 3);
        Assert.Equal(25, ram.SecondaryCurrent!.Value, 3);
        Assert.Equal("swap", ram.SecondaryLabel);
        Assert.Equal(new MemoryTotals(1000, 200), ram.Memory);

        var s2 = _t.Sampler();
        _t.WriteMem(1000, 400, 0, 0); Tick(s2);
        Assert.Null(Get(s2, "ram")!.Secondary);
        Assert.Equal(new MemoryTotals(1000, 0), Get(s2, "ram")!.Memory); // "no swap" is a known 0, not a missing value
    }

    [Fact]
    public void Gpu_ReadsFirstCardWithBusyNode_AndIsAbsentOtherwise()
    {
        var s = _t.Sampler();
        Tick(s);
        Assert.Null(Get(s, "gpu"));

        Directory.CreateDirectory(Path.Combine(_t.Drm, "card0-HDMI-A-1")); // connector dir: no device node
        _t.Gpu("37");
        Tick(s);
        Assert.Equal(37, Get(s, "gpu")!.Current, 3);
    }

    // ---- fan ----

    [Fact]
    public void Fan_IsFoundByChipName_NotHwmonIndex_SkipsGpuChips_AndPicksFirstNonZero()
    {
        _t.Chip("hwmon3", "amdgpu", ("fan1_input", "900"));          // GPU fan: ignored by auto-discovery
        _t.Chip("hwmon7", "cros_ec", ("fan1_input", "0"), ("fan2_input", "1493"), ("fan3_input", "0"));
        var s = _t.Sampler();
        Tick(s);
        var fan = Get(s, "fan")!;
        Assert.Equal(1493, fan.Current, 3);
        Assert.Equal("cros_ec/fan2_input", fan.Source);
        Assert.Equal("cros_ec", fan.Sensor!.Chip);
    }

    [Fact]
    public void Fan_PrefersCpuLabel_AndHonoursConfigOverride_ByChipFileOrLabel()
    {
        _t.Chip("hwmon2", "thinkpad", ("fan1_input", "3000"), ("fan1_label", "gpu"), ("fan2_input", "2000"), ("fan2_label", "CPU Fan"));
        _t.Chip("hwmon9", "cros_ec", ("fan1_input", "1500"));
        _t.Chip("hwmon1", "amdgpu", ("fan1_input", "2500"));
        Assert.Equal(2000, SampleFan(_t.Sampler()), 3);
        Assert.Equal(1500, SampleFan(_t.Sampler(fan: "cros_ec")), 3);
        Assert.Equal(3000, SampleFan(_t.Sampler(fan: "thinkpad/fan1_input")), 3);
        Assert.Equal(3000, SampleFan(_t.Sampler(fan: "thinkpad/fan1")), 3);
        Assert.Equal(3000, SampleFan(_t.Sampler(fan: "THINKPAD/gpu")), 3);   // by label, any case
        Assert.Equal(2500, SampleFan(_t.Sampler(fan: "amdgpu")), 3);         // explicit config may pick a GPU chip
    }

    private static double SampleFan(HostMetricsSampler s) { Tick(s); return Get(s, "fan")!.Current; }

    [Fact]
    public void Fan_ScaleAutoscalesUpward_NeverBelow1000()
    {
        var d = _t.Chip("hwmon7", "cros_ec", ("fan1_input", "300"));
        var s = _t.Sampler();
        Tick(s);
        Assert.Equal(1000, Get(s, "fan")!.ScaleMax);
        File.WriteAllText(Path.Combine(d, "fan1_input"), "2087\n");
        Tick(s);
        Assert.Equal(2300, Get(s, "fan")!.ScaleMax); // ceil(2087 * 1.1 / 100) * 100
    }

    // ---- presence, history, degradation ----

    [Fact]
    public void FullHost_ProducesEverySeries_InCollectionOrder()
    {
        _t.VeritaLike();
        _t.Gpu();
        _t.WriteMem(32000000, 8000000, 8000000, 6000000);
        var s = _t.Sampler();
        _t.WriteStat(100, 900); Tick(s);
        _t.WriteStat(200, 1000); Tick(s);

        var snap = s.Current;
        Assert.Equal(new[] { "fan", "cpu", "cpu-temp", "gpu-temp", "gpu", "ram" }, snap.Series.Select(x => x.Id));
        Assert.Equal(new[] { "cpu-temp", "gpu-temp" }, snap.Temps.Select(x => x.Id));
        Assert.All(snap.Temps, x => Assert.Equal(MetricKind.TempBar, x.Kind));
        Assert.All(snap.Series.Where(x => !x.Id.EndsWith("-temp")), x => Assert.Equal(MetricKind.Spark, x.Kind));
        Assert.Equal(1493, snap.Find("fan")!.Current);
        Assert.Equal(50, snap.Find("cpu")!.Current, 3);
        Assert.Equal(37, snap.Find("gpu")!.Current);
        Assert.Equal(75, snap.Find("ram")!.Current, 3);
        Assert.Equal(25, snap.Find("ram")!.SecondaryCurrent!.Value, 3);
        Assert.Equal(("gpu_busy_percent", "/proc/meminfo"), (snap.Find("gpu")!.Source, snap.Find("ram")!.Source));
        Assert.Equal(10, snap.Capacity);
        Assert.Equal(2, snap.IntervalSeconds);
    }

    [Fact]
    public void MissingSources_HideOnlyTheirOwnSeries_AndNeverThrow()
    {
        _t.WriteMem(1000, 500, 0, 0); // only memory exists; no stat, no drm card, no hwmon
        var s = _t.Sampler();
        Tick(s); Tick(s);
        Assert.Equal(new[] { "ram" }, s.Current.Series.Select(x => x.Id).ToArray());
    }

    [Fact]
    public void NothingReadable_YieldsEmptySnapshot_WithoutThrowing()
    {
        Directory.Delete(_t.Root, true);
        var s = _t.Sampler();
        Tick(s); Tick(s);
        Assert.Empty(s.Current.Series);
    }

    [Fact]
    public void RingBuffer_KeepsOnlyCapacityNewestPoints()
    {
        var s = _t.Sampler(history: 10);
        for (var i = 0; i < 25; i++) { _t.WriteMem(1000, 1000 - i * 10, 0, 0); Tick(s); }
        var ram = Get(s, "ram")!;
        Assert.Equal(10, ram.Primary.Count);
        Assert.Equal(24, ram.Current, 3);   // last sample: 240/1000
        Assert.Equal(15, ram.Primary[0], 3); // oldest retained: i = 15
        Assert.Equal(10, s.Current.Capacity);
    }

    [Fact]
    public void HistoryAndInterval_AreClamped()
    {
        _t.WriteMem(1000, 500, 0, 0);
        var s = _t.Sampler(new HostMetricsOptions { HistoryPoints = 1, IntervalSeconds = 0 });
        Tick(s);
        Assert.Equal((10, 1), (s.Current.Capacity, s.Current.IntervalSeconds));
        var s2 = _t.Sampler(new HostMetricsOptions { HistoryPoints = 100000, IntervalSeconds = 1000 });
        Tick(s2);
        Assert.Equal((600, 60), (s2.Current.Capacity, s2.Current.IntervalSeconds));
    }

    [Fact]
    public void SourceThatStopsReading_StaysThroughTwoFailures_AndDropsOutOnTheThird()
    {
        _t.Gpu();
        _t.Chip("hwmon1", "cros_ec", ("fan1_input", "1200"));
        _t.WriteMem(1000, 500, 0, 0);
        var s = _t.Sampler();
        Tick(s);
        Assert.NotNull(Get(s, "fan"));
        Assert.NotNull(Get(s, "gpu"));

        Directory.Delete(_t.Hwmon, true);
        File.Delete(Path.Combine(_t.Drm, "card1", "device", "gpu_busy_percent"));
        Tick(s); Tick(s);
        Assert.NotNull(Get(s, "fan"));   // two misses: still shown with its last history
        Tick(s);
        Assert.Null(Get(s, "fan"));
        Assert.Null(Get(s, "gpu"));
        Assert.NotNull(Get(s, "ram"));   // the others are unaffected
    }

    [Fact]
    public void SourceThatComesBack_ReappearsOnItsNextGoodRead()
    {
        var d = _t.Chip("hwmon1", "cros_ec", ("fan1_input", "1200"));
        var s = _t.Sampler();
        Tick(s);
        File.Delete(Path.Combine(d, "fan1_input"));
        Tick(s); Tick(s); Tick(s);
        Assert.Null(Get(s, "fan"));
        File.WriteAllText(Path.Combine(d, "fan1_input"), "1300\n");
        Tick(s);
        Assert.Equal(1300, Get(s, "fan")!.Current);
    }

    [Fact]
    public void Changed_IsRaisedEveryTick_AndASubscriberThatThrowsDoesNotBreakSampling()
    {
        _t.WriteMem(1000, 500, 0, 0);
        var s = _t.Sampler();
        var calls = 0;
        s.Changed += () => { calls++; throw new InvalidOperationException("subscriber bug"); };
        Tick(s); Tick(s);
        Assert.Equal(2, calls);
        Assert.NotNull(Get(s, "ram"));
    }

    // ---- temperatures ----

    [Fact]
    public void Temps_AreFoundByChipNameAndLabel_AndReportedInCelsius()
    {
        _t.VeritaLike();
        var s = _t.Sampler();
        Tick(s);
        var cpu = Get(s, "cpu-temp")!;
        var gpu = Get(s, "gpu-temp")!;
        Assert.Equal(84.9, cpu.Current, 3);                       // k10temp Tctl, not cros_ec cpu@4c
        Assert.Equal("k10temp/Tctl", cpu.Sensor!.ShortName);
        Assert.Equal("k10temp/temp1_input (Tctl)", cpu.Source);
        Assert.Equal(40.0, gpu.Current, 3);                       // amdgpu edge
        Assert.Equal("amdgpu/edge", gpu.Sensor!.ShortName);
        Assert.Equal(("°C", 100.0), (cpu.Unit, cpu.ScaleMax));
        Assert.Equal(("CPU", "GPU"), (cpu.Label, gpu.Label));
    }

    [Fact]
    public void Temps_DoNotDependOnHwmonIndex()
    {
        _t.VeritaLike(k10: "hwmon0", gpu: "hwmon9", ec: "hwmon1"); // shuffled enumeration order
        var s = _t.Sampler();
        Tick(s);
        Assert.Equal(84.9, Get(s, "cpu-temp")!.Current, 3);
        Assert.Equal(40.0, Get(s, "gpu-temp")!.Current, 3);
    }

    [Fact]
    public void CpuTemp_FallsBackToCrosEcCpuLabel_WhenNoCpuDriver_AndNotTheVirtualOne()
    {
        _t.Chip("hwmon7", "cros_ec",
            ("temp1_input", "41850"), ("temp1_label", "mainboard_power@4d"),
            ("temp5_input", "99000"), ("temp5_label", "cpu_virtual@4c"),
            ("temp4_input", "69850"), ("temp4_label", "cpu@4c"));
        var s = _t.Sampler();
        Tick(s);
        Assert.Equal(69.85, Get(s, "cpu-temp")!.Current, 3);
        Assert.Equal("cros_ec/cpu@4c", Get(s, "cpu-temp")!.Sensor!.ShortName);
        Assert.Null(Get(s, "gpu-temp")); // no GPU chip: only its own series hides
    }

    [Fact]
    public void CpuTemp_PrefersCpuDriverOverEmbeddedController_AndPreferredLabelsInOrder()
    {
        _t.Chip("hwmon1", "cros_ec", ("temp4_input", "69850"), ("temp4_label", "cpu@4c"));
        _t.Chip("hwmon2", "coretemp", ("temp2_input", "55000"), ("temp2_label", "Core 0"), ("temp1_input", "58000"), ("temp1_label", "Package id 0"));
        Assert.Equal(58, Reading(_t.Sampler(), "cpu-temp"), 3);

        _t.Chip("hwmon3", "zenpower", ("temp1_input", "61000"), ("temp1_label", "Tdie"));
        Assert.Equal(61, Reading(_t.Sampler(), "cpu-temp"), 3); // Tdie outranks Package id 0
    }

    [Fact]
    public void GpuTemp_UsesAnyGpuChip_EdgeFirst()
    {
        _t.Chip("hwmon1", "amdgpu", ("temp2_input", "55000"), ("temp2_label", "junction"), ("temp1_input", "47000"), ("temp1_label", "edge"));
        Assert.Equal(47, Reading(_t.Sampler(), "gpu-temp"), 3);
    }

    [Fact]
    public void Temps_ConfigOverrideWins_ByLabelFileOrChipOnly()
    {
        _t.VeritaLike();
        Assert.Equal(69.85, Reading(_t.Sampler(cpuTemp: "cros_ec/cpu@4c"), "cpu-temp"), 3);
        Assert.Equal(73.85, Reading(_t.Sampler(cpuTemp: "cros_ec/temp5_input"), "cpu-temp"), 3);
        Assert.Equal(69.85, Reading(_t.Sampler(cpuTemp: "cros_ec/temp4"), "cpu-temp"), 3);           // file without _input
        Assert.Equal(41.85, Reading(_t.Sampler(cpuTemp: "cros_ec/mainboard_power@4d"), "cpu-temp"), 3);
        Assert.Equal(41.85, Reading(_t.Sampler(cpuTemp: "nvme"), "cpu-temp"), 3);   // chip only, no CPU sensor on it: its first
        Assert.Equal(84.9, Reading(_t.Sampler(cpuTemp: "k10temp"), "cpu-temp"), 3); // chip only: its preferred label
        Assert.Equal(69.85, Reading(_t.Sampler(cpuTemp: "cros_ec"), "cpu-temp"), 3); // chip only: its CPU sensor, not mainboard
        Assert.Equal(73.85, Reading(_t.Sampler(gpuTemp: "cros_ec/cpu_virtual@4c"), "gpu-temp"), 3);
    }

    [Fact]
    public void Temps_ConfiguredButMissing_HideOnlyThatSeries()
    {
        _t.VeritaLike();
        var s = _t.Sampler(cpuTemp: "no-such-chip", gpuTemp: "amdgpu/no-such-label");
        Tick(s);
        Assert.Null(Get(s, "cpu-temp"));  // an explicit override is not silently replaced by auto-discovery
        Assert.Null(Get(s, "gpu-temp"));
        Assert.NotNull(Get(s, "fan"));
    }

    [Fact]
    public void Temps_AbsentHardware_HidesBothAndNeverThrows()
    {
        _t.WriteMem(1000, 500, 0, 0);
        var s = _t.Sampler();
        Tick(s);
        Assert.Empty(s.Current.Temps);
        Assert.NotNull(Get(s, "ram"));
    }

    [Fact]
    public void Temps_TrackRecentMinMax_AndRejectImplausibleReads()
    {
        var d = _t.Chip("hwmon1", "k10temp", ("temp1_input", "50000"), ("temp1_label", "Tctl"));
        var s = _t.Sampler();
        Tick(s);
        File.WriteAllText(Path.Combine(d, "temp1_input"), "70000\n"); Tick(s);
        File.WriteAllText(Path.Combine(d, "temp1_input"), "60000\n"); Tick(s);
        var t = Get(s, "cpu-temp")!;
        Assert.Equal((60.0, 50.0, 70.0), (t.Current, t.Primary.Min(), t.Primary.Max()));

        File.WriteAllText(Path.Combine(d, "temp1_input"), "-274000\n"); // garbage: a failed read, not a value
        Tick(s);
        Assert.Equal(60.0, Get(s, "cpu-temp")!.Current, 3);
        Assert.Equal(3, Get(s, "cpu-temp")!.Primary.Count);
    }

    [Fact]
    public void ImplausibleSensors_AreNotDiscovered()
    {
        _t.Chip("hwmon1", "k10temp", ("temp1_input", "0"), ("temp1_label", "Tctl"), ("temp2_input", "52000"), ("temp2_label", "Tccd1"));
        Assert.Equal(52, Reading(_t.Sampler(), "cpu-temp"), 3); // the dead Tctl is passed over for the chip's live sensor
    }

    [Fact]
    public void TempSensorName_IsKeptAcrossATransientFailure()
    {
        var d = _t.Chip("hwmon1", "k10temp", ("temp1_input", "50000"), ("temp1_label", "Tctl"));
        var s = _t.Sampler();
        Tick(s);
        File.WriteAllText(Path.Combine(d, "temp1_input"), "garbage\n");
        Tick(s);
        var t = Get(s, "cpu-temp")!;
        Assert.Equal("k10temp/temp1_input (Tctl)", t.Source);
        Assert.Equal("k10temp/Tctl", t.Sensor!.ShortName);
    }

    [Fact]
    public void TempSource_ThatVanishes_DropsOutAfterRepeatedFailures()
    {
        _t.VeritaLike();
        var s = _t.Sampler();
        Tick(s);
        Assert.Equal(2, s.Current.Temps.Count());
        Directory.Delete(_t.Hwmon, true);
        for (var i = 0; i < 3; i++) Tick(s);
        Assert.Empty(s.Current.Temps);
    }

    private static double Reading(HostMetricsSampler s, string id) { Tick(s); return s.Current.Find(id)!.Current; }

    // ---- platform tolerance ----

    [Fact]
    public void LivePaths_AreMarkedLive_AndTestTreesAreAlwaysAvailable()
    {
        Assert.True(HostMetricsPaths.Linux.IsLiveHost);
        Assert.Equal(OperatingSystem.IsLinux(), HostMetricsPaths.Linux.Available);
        Assert.True(_t.Paths.Available);
        Assert.False(_t.Paths.IsLiveHost);
    }

    [Fact]
    public void Enabled_FollowsOptionAndPlatform()
    {
        Assert.Equal(OperatingSystem.IsLinux(), _t.Sampler().Enabled);
        Assert.False(_t.Sampler(new HostMetricsOptions { Enabled = false }).Enabled);
    }
}
