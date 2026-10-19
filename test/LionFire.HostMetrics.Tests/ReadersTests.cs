using LionFire.HostMetrics;
using LionFire.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;

namespace LionFire.HostMetrics.Tests;

/// <summary>
/// The standalone readers, the override grammar, the ramp maths, the icons and the DI extension. <see cref="CpuUsageReader"/>
/// carries the contract the trading worker heartbeat relied on from its own LinuxCpuSampler: null baseline first, then
/// 0..100, null when nothing elapsed or on a bad read (keeping the baseline).
/// </summary>
public sealed class ReadersTests : IDisposable
{
    private readonly FakeHostTree _t = new();
    public void Dispose() => _t.Dispose();

    [Fact]
    public void CpuUsageReader_FirstSampleIsBaseline_ThenBusyShare()
    {
        var r = new CpuUsageReader(_t.Paths);
        _t.WriteStat(100, 900);
        Assert.Null(r.Sample());
        _t.WriteStat(130, 970); // +30 busy of +100
        Assert.Equal(30, r.Sample()!.Value, 6);
    }

    [Fact]
    public void CpuUsageReader_NoElapsedJiffies_IsNull_AndBadReadsKeepTheBaseline()
    {
        var r = new CpuUsageReader(_t.Paths);
        _t.WriteStat(100, 900); r.Sample();
        Assert.Null(r.Sample());                        // same counters: nothing elapsed
        File.WriteAllText(_t.Stat, "intr 1 2 3\n");
        Assert.Null(r.Sample());                        // malformed
        File.Delete(_t.Stat);
        Assert.Null(r.Sample());                        // absent
        _t.WriteStat(150, 950);
        Assert.Equal(50, r.Sample()!.Value, 6);         // still measured against the last good read
    }

    [Fact]
    public void CpuUsageReader_ResetCounters_AreNullThenRebaseline()
    {
        var r = new CpuUsageReader(_t.Paths);
        _t.WriteStat(1000, 9000); r.Sample();
        _t.WriteStat(10, 90);
        Assert.Null(r.Sample());
        _t.WriteStat(20, 180);
        Assert.Equal(10, r.Sample()!.Value, 6);
    }

    [Fact]
    public void MemoryReader_AndGpuBusyReader_ReadOrReturnNull()
    {
        Assert.Null(new MemoryReader(_t.Paths).Read());
        _t.WriteMem(1000, 400, 200, 150);
        Assert.Equal(new MemoryReading(60, 25, 1000, 200), new MemoryReader(_t.Paths).Read());

        var g = new GpuBusyReader(_t.Paths);
        Assert.Null(g.Read());
        var node = _t.Gpu("12");
        Assert.Equal(12, g.Read());
        Assert.Equal(node, g.NodePath);
        File.WriteAllText(node, "x\n");
        Assert.Null(g.Read());
        Assert.Null(g.NodePath); // forgotten; discovered again next call
    }

    [Fact]
    public void HwmonSensorReader_RediscoversAfterAFailedRead()
    {
        var d = _t.Chip("hwmon5", "cros_ec", ("fan1_input", "1000"));
        var r = HwmonSensorReader.Fan(_t.Paths, configured: null);
        Assert.Equal(1000, r.Read());
        Directory.Delete(d, true);
        _t.Chip("hwmon8", "cros_ec", ("fan1_input", "1100")); // re-enumerated under another index
        Assert.Null(r.Read());
        Assert.Equal("cros_ec/fan1_input", r.LastGoodSensor!.ShortName);
        Assert.Equal(1100, r.Read());
        Assert.EndsWith(Path.Combine("hwmon8", "fan1_input"), r.Sensor!.Path);
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData("  ", null, null)]
    [InlineData("cros_ec", "cros_ec", null)]
    [InlineData(" k10temp/Tctl ", "k10temp", "Tctl")]
    [InlineData("cros_ec/temp4_input", "cros_ec", "temp4_input")]
    [InlineData("chip/a/b", "chip", "a/b")]
    public void SensorOverride_Parse(string? text, string? chip, string? selector)
    {
        var o = SensorOverride.Parse(text);
        Assert.Equal((chip, selector), (o.Chip, o.Selector));
        Assert.Equal(chip is not null, o.IsSet);
    }

    [Fact]
    public void SensorOverride_MatchesChipAndFileOrLabel_IgnoringCase()
    {
        var o = SensorOverride.Parse("CROS_EC/Temp4");
        Assert.True(o.MatchesChip("cros_ec"));
        Assert.False(o.MatchesChip("k10temp"));
        Assert.True(o.MatchesInput("temp4_input", null));
        Assert.True(SensorOverride.Parse("cros_ec/temp4_input").MatchesInput("temp4_input", null));
        Assert.True(SensorOverride.Parse("cros_ec/CPU@4C").MatchesInput("temp4_input", "cpu@4c"));
        Assert.False(o.MatchesInput("temp5_input", "cpu_virtual@4c"));
        Assert.True(SensorOverride.None.MatchesChip("anything"));
        Assert.True(SensorOverride.None.MatchesInput("x", null));
    }

    [Fact]
    public void HwmonSensor_Names()
    {
        var labelled = new HwmonSensor("/x", "k10temp", "temp1_input", "Tctl");
        var bare = new HwmonSensor("/y", "cros_ec", "fan1_input", null);
        Assert.Equal(("k10temp/Tctl", "k10temp/temp1_input (Tctl)"), (labelled.ShortName, labelled.Describe));
        Assert.Equal(("cros_ec/fan1_input", "cros_ec/fan1_input"), (bare.ShortName, bare.Describe));
    }

    [Fact]
    public void TemperatureRamp_FillAndLevel()
    {
        Assert.Equal(0.0, TemperatureRamp.Fill(-5));
        Assert.Equal(0.42, TemperatureRamp.Fill(42), 6);
        Assert.Equal(1.0, TemperatureRamp.Fill(130));
        Assert.Equal(0.0, TemperatureRamp.Fill(double.NaN));
        Assert.Equal(new[] { "cool", "cool", "warm", "hot", "critical", "critical" },
            new[] { 30, 49.9, 50, 75, 90, 120 }.Select(TemperatureRamp.Level));
    }

    [Fact]
    public void TemperatureRamp_BlendsGreenAmberRed_Continuously()
    {
        Assert.Equal(new TempBlend(TempTone.Ok, TempTone.Ok, 100), TemperatureRamp.Blend(30));
        Assert.Equal(new TempBlend(TempTone.Ok, TempTone.Ok, 100), TemperatureRamp.Blend(50));
        Assert.Equal(new TempBlend(TempTone.Ok, TempTone.Ok, 100), TemperatureRamp.Blend(double.NaN));
        Assert.Equal(new TempBlend(TempTone.Ok, TempTone.Warning, 40), TemperatureRamp.Blend(60));
        Assert.Equal(new TempBlend(TempTone.Ok, TempTone.Warning, 100), TemperatureRamp.Blend(75)); // fully amber at 75
        var justAbove = TemperatureRamp.Blend(75.0001);
        Assert.Equal((TempTone.Warning, TempTone.Error), (justAbove.From, justAbove.To));
        Assert.True(justAbove.ToPercent < 0.01);                                              // continuous at the amber point
        Assert.Equal(new TempBlend(TempTone.Warning, TempTone.Error, 50), TemperatureRamp.Blend(82.5));
        Assert.True(TemperatureRamp.Blend(90).IsSolid);
        Assert.Equal(TempTone.Error, TemperatureRamp.Blend(120).From);
    }

    [Fact]
    public void Icons_AreInnerSvgPaths()
    {
        Assert.StartsWith("<path d=\"M12,11", HostMetricsIcons.Fan);
        Assert.EndsWith("Z\"/>", HostMetricsIcons.Fan);
        Assert.StartsWith("<path d=\"M0 0h24v24H0z\" fill=\"none\"/><path d=\"M15 13V5", HostMetricsIcons.Thermometer);
        Assert.DoesNotContain("<svg", HostMetricsIcons.Thermometer);
    }

    [Fact]
    public void AddHostMetrics_BindsTheGivenSection_AndRegistersOneSamplerThatIsAlsoTheHostedService()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["App:Metrics:IntervalSeconds"] = "5",
            ["App:Metrics:HistoryPoints"] = "30",
            ["App:Metrics:FanSensor"] = "cros_ec/fan1",
        }).Build();

        var services = new ServiceCollection().AddLogging();
        services.AddHostMetrics(config.GetSection("App:Metrics"));
        services.AddHostMetrics(config.GetSection("App:Metrics")); // idempotent
        using var sp = services.BuildServiceProvider();

        var o = sp.GetRequiredService<IOptions<HostMetricsOptions>>().Value;
        Assert.Equal((5, 30, "cros_ec/fan1"), (o.IntervalSeconds, o.HistoryPoints, o.FanSensor));
        var sampler = sp.GetRequiredService<HostMetricsSampler>();
        Assert.Same(sampler, Assert.Single(sp.GetServices<IHostedService>()));
        Assert.Same(HostMetricsSnapshot.Empty, sampler.Current);
    }
}
