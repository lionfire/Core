using LionFire.HostMetrics;
using Xunit;

namespace LionFire.HostMetrics.Tests;

public class HostMetricsParsersTests
{
    [Fact]
    public void CpuLine_BusyExcludesIdleAndIowait()
    {
        Assert.True(HostMetricsParsers.TryParseCpuLine("cpu  100 0 50 800 50 0 0 0 0 0", out var busy, out var total));
        Assert.Equal(1000, total);
        Assert.Equal(150, busy);
        Assert.True(HostMetricsParsers.TryParseCpuLine("cpu  10 0 10 70 10 0 0 0 0 0", out busy, out total));
        Assert.Equal((20L, 100L), (busy, total));
    }

    [Fact]
    public void CpuLine_IgnoresGuestFields_WhichAreAlreadyInsideUserAndNice()
    {
        Assert.True(HostMetricsParsers.TryParseCpuLine("cpu  100 0 0 900 0 0 0 0 40 7", out var busy, out var total));
        Assert.Equal(1000, total);
        Assert.Equal(100, busy);
    }

    [Fact]
    public void CpuLine_RejectsPerCoreShortAndMalformedLines()
    {
        Assert.False(HostMetricsParsers.TryParseCpuLine("cpu0 1 2 3 4 5", out _, out _));
        Assert.False(HostMetricsParsers.TryParseCpuLine("cpu  1 2 3", out _, out _));
        Assert.False(HostMetricsParsers.TryParseCpuLine("cpu  1 x 3 4 5", out _, out _));
        Assert.False(HostMetricsParsers.TryParseCpuLine(null, out _, out _));
    }

    [Fact]
    public void CpuPercent_IsBusyShareOfElapsedJiffies_AndNullWithoutElapsedTime()
    {
        Assert.Equal(50, HostMetricsParsers.CpuPercent(100, 1000, 150, 1100)!.Value, 6);
        Assert.Null(HostMetricsParsers.CpuPercent(-1, -1, 150, 1100));   // no baseline yet
        Assert.Null(HostMetricsParsers.CpuPercent(100, 1000, 100, 1000)); // no jiffies elapsed
        Assert.Null(HostMetricsParsers.CpuPercent(100, 1000, 50, 500));   // counters went backwards
        Assert.Equal(100, HostMetricsParsers.CpuPercent(0, 0, 500, 100)!.Value); // clamped
    }

    [Fact]
    public void Memory_UsesAvailableAndSwapFree_AndOmitsSwapWhenAbsent()
    {
        var txt = "MemTotal: 1000 kB\nMemAvailable: 250 kB\nSwapTotal: 400 kB\nSwapFree: 300 kB\n";
        Assert.True(HostMetricsParsers.TryParseMemory(txt, out var ram, out var swap, out var ramKb, out var swapKb));
        Assert.Equal(75, ram, 6);
        Assert.Equal(25, swap!.Value, 6);
        Assert.Equal((1000L, 400L), (ramKb, swapKb));

        Assert.True(HostMetricsParsers.TryParseMemory("MemTotal: 1000 kB\nMemAvailable: 500 kB\nSwapTotal: 0 kB\nSwapFree: 0 kB\n", out _, out var none, out _, out _));
        Assert.Null(none);
        Assert.False(HostMetricsParsers.TryParseMemory("MemFree: 1 kB\n", out _, out _, out _, out _));
    }

    [Theory]
    [InlineData("84900\n", true, 84.9)]
    [InlineData("150000", true, 150)]
    [InlineData("0", false, 0)]
    [InlineData("-5000", false, 0)]
    [InlineData("-274000", false, 0)]
    [InlineData("150001", false, 0)]
    [InlineData("999000", false, 0)]
    [InlineData("n/a", false, 0)]
    public void TempParse_IsMillidegrees_WithinPlausibleBounds(string text, bool ok, double expected)
    {
        Assert.Equal(ok, HostMetricsParsers.TryParseTempC(text, out var c));
        if (ok) Assert.Equal(expected, c, 6);
    }

    [Theory]
    [InlineData("2087\n", true, 2087)]
    [InlineData("0", true, 0)]
    [InlineData("-1", false, 0)]
    [InlineData("", false, 0)]
    public void RpmParse(string text, bool ok, double expected)
    {
        Assert.Equal(ok, HostMetricsParsers.TryParseRpm(text, out var rpm));
        if (ok) Assert.Equal(expected, rpm);
    }

    [Theory]
    [InlineData("37\n", true, 37)]
    [InlineData("140", true, 100)]
    [InlineData("busy", false, 0)]
    public void BusyPercentParse_Clamps(string text, bool ok, double expected)
    {
        Assert.Equal(ok, HostMetricsParsers.TryParseBusyPercent(text, out var v));
        if (ok) Assert.Equal(expected, v);
    }
}
