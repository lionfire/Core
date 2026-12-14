using Xunit;

namespace LionFire.HostMetrics.Tests;

public sealed class PressureTests
{
    [Fact]
    public void HostPressure_UsesCpuSomeAndPairedMemoryFullSome()
    {
        using var tree = new FakeHostTree();
        using var sampler = new HostMetricsSampler(new(), tree.Paths with { ProcPressure = tree.Root });
        var cpu = Path.Combine(tree.Root, "cpu");
        var memory = Path.Combine(tree.Root, "memory");
        const string some = "some avg10=3.25 avg60=1.20 avg300=0.30 total=100\n";
        const string full = "full avg10=0.25 avg60=0.11 avg300=0.01 total=10\n";
        File.WriteAllText(cpu, some);
        File.WriteAllText(memory, some + full);
        sampler.SampleOnce(DateTimeOffset.UtcNow);
        Assert.Equal(3.25, sampler.Current.Find(HostMetricIds.CpuPressure)!.Current);
        File.WriteAllText(cpu, some + full);
        File.WriteAllText(memory, some + full.Replace("0.25", "NaN"));
        for (int i = 0; i < HostMetricsSampler.MaxFailures; i++)
            sampler.SampleOnce(DateTimeOffset.UtcNow);
        Assert.Null(sampler.Current.Find(HostMetricIds.MemoryPressure));
        var c = sampler.Current.Find(HostMetricIds.CpuPressure)!;
        Assert.Null(c.Secondary);
        Assert.Null(c.Pressure!.Full);
        Assert.Equal(new PressureAverages(3.25, 1.2, 0.3), c.Pressure.Some);

        File.WriteAllText(memory, full.Replace("0.25", "0.00") + some);
        sampler.SampleOnce(DateTimeOffset.UtcNow);
        var m = sampler.Current.Find(HostMetricIds.MemoryPressure)!;
        Assert.Equal(new[] { 0.25, 0.0 }, m.Primary);
        Assert.Equal(new[] { 3.25, 3.25 }, m.Secondary);
        Assert.Equal(new PressureAverages(0, 0.11, 0.01), m.Pressure!.Full);
    }
}
