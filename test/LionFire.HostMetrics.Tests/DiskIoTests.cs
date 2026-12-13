using LionFire.HostMetrics;
using Xunit;

namespace LionFire.HostMetrics.Tests;

/// <summary>Disk throughput: which rows of /proc/diskstats count, the rate arithmetic, and the adaptive scale.</summary>
public sealed class DiskIoTests : IDisposable
{
    private const double MB = 1_000_000;
    private const ulong SectorsPerMiB = 2048; // 512-byte sectors
    private const double MiB = 1024 * 1024;

    private readonly FakeHostTree _t = new();
    private readonly ManualClock _clock = new();
    public void Dispose() => _t.Dispose();

    /// <summary>A monotonic clock the test moves; wall time is deliberately unrelated.</summary>
    private sealed class ManualClock : TimeProvider
    {
        private long _ticks = 12345;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _ticks;
        public void Advance(double seconds) => _ticks += TimeSpan.FromSeconds(seconds).Ticks;
    }

    private DiskIoReader Reader() => new(_t.Paths, _clock);

    /// <summary>verita's devices: one NVMe disk, its partitions, two dm volumes stacked on them, and zram swap.</summary>
    private void VeritaDisks(ulong read, ulong written)
    {
        _t.BlockDevice("nvme0n1", physical: true);
        _t.BlockDevice("dm-0", physical: false);
        _t.BlockDevice("dm-1", physical: false);
        _t.BlockDevice("zram0", physical: false);
        _t.WriteDiskstats(("nvme0n1", read, written), ("nvme0n1p1", 10, 10), ("nvme0n1p2", read / 2, written / 2),
            ("nvme0n1p3", read / 2, written / 2), ("dm-0", read / 2, written / 2), ("zram0", read * 3, written * 3), ("dm-1", read / 2, written / 2));
    }

    [Fact]
    public void CountsOnlyTheWholePhysicalDisk_NotPartitionsStackedVolumesOrZram()
    {
        var r = Reader();
        VeritaDisks(1000, 2000);
        Assert.Null(r.Sample()); // primes
        _clock.Advance(2);
        VeritaDisks(1000 + 100 * SectorsPerMiB, 2000 + 20 * SectorsPerMiB);

        var io = r.Sample()!.Value;
        Assert.Equal(50 * MiB, io.ReadBytesPerSecond, 3);
        Assert.Equal(10 * MiB, io.WriteBytesPerSecond, 3);
        Assert.Equal(new[] { "nvme0n1" }, io.Disks);
    }

    [Fact]
    public void SumsSeveralPhysicalDisks_AndSkipsAHiddenMultipathLeg()
    {
        _t.BlockDevice("sda", physical: true);
        _t.BlockDevice("cciss/c0d0", physical: true);
        _t.BlockDevice("nvme0c0n1", physical: true, hidden: true);
        var r = Reader();
        _t.WriteDiskstats(("sda", 0, 0), ("cciss/c0d0", 0, 0), ("nvme0c0n1", 0, 0));
        r.Sample();
        _clock.Advance(1);
        _t.WriteDiskstats(("sda", SectorsPerMiB, 0), ("cciss/c0d0", SectorsPerMiB, SectorsPerMiB), ("nvme0c0n1", 900 * SectorsPerMiB, 0));

        var io = r.Sample()!.Value;
        Assert.Equal((2 * MiB, 1 * MiB), (io.ReadBytesPerSecond, io.WriteBytesPerSecond));
        Assert.Equal(new[] { "sda", "cciss/c0d0" }, io.Disks);
    }

    [Fact]
    public void RateUsesTheTimeThatReallyElapsed_IncludingAcrossAFailedRead()
    {
        var r = Reader();
        VeritaDisks(0, 0);
        r.Sample();
        _clock.Advance(7.5); // a late tick
        VeritaDisks(75 * SectorsPerMiB, 0);
        Assert.Equal(10 * MiB, r.Sample()!.Value.ReadBytesPerSecond, 3);

        File.Delete(_t.Diskstats);
        _clock.Advance(2);
        Assert.Null(r.Sample()); // failed read: the baseline stays
        _clock.Advance(2);
        VeritaDisks(75 * SectorsPerMiB + 40 * SectorsPerMiB, 0);
        Assert.Equal(10 * MiB, r.Sample()!.Value.ReadBytesPerSecond, 3); // 40 MiB over 4 s
    }

    [Fact]
    public void BackToBackSamples_AreNotTurnedIntoARate_AndLoseNothing()
    {
        var r = Reader();
        VeritaDisks(0, 0);
        r.Sample();
        _clock.Advance(0.001);
        VeritaDisks(5 * SectorsPerMiB, 0);
        Assert.Null(r.Sample()); // 5 MiB in 1 ms is not 5 GiB/s
        _clock.Advance(0.999);
        Assert.Equal(5 * MiB, r.Sample()!.Value.ReadBytesPerSecond, 3); // the transfer still counts, over the whole second
    }

    [Fact]
    public void CounterReset_GivesNoReadingForThatInterval_NeverASpikeOrANegative()
    {
        var r = Reader();
        VeritaDisks(1_000_000, 9_000_000);
        r.Sample();
        _clock.Advance(2);
        VeritaDisks(500, 9_000_500); // reads restarted, writes went on
        Assert.Null(r.Sample());
        _clock.Advance(2);
        VeritaDisks(500 + 4 * SectorsPerMiB, 9_000_500);
        var io = r.Sample()!.Value;
        Assert.Equal((2 * MiB, 0.0), (io.ReadBytesPerSecond, io.WriteBytesPerSecond));
    }

    [Fact]
    public void HotPluggedDisk_DoesNotSpike_AndAReplugUnderTheSameNameIsLookedAtAgain()
    {
        _t.BlockDevice("sda", physical: true);
        _t.BlockDevice("sdb", physical: false);
        var r = Reader();
        _t.WriteDiskstats(("sda", 0, 0), ("sdb", 0, 0));
        r.Sample();
        _clock.Advance(1);
        _t.WriteDiskstats(("sda", SectorsPerMiB, 0)); // sdb gone
        Assert.Equal(1 * MiB, r.Sample()!.Value.ReadBytesPerSecond, 3);

        _t.BlockDevice("sdb", physical: true); // another device takes the name, with a large lifetime counter
        _clock.Advance(1);
        _t.WriteDiskstats(("sda", 2 * SectorsPerMiB, 0), ("sdb", 5_000_000, 0));
        Assert.Equal(1 * MiB, r.Sample()!.Value.ReadBytesPerSecond, 3);
        _clock.Advance(1);
        _t.WriteDiskstats(("sda", 3 * SectorsPerMiB, 0), ("sdb", 5_000_000 + SectorsPerMiB, 0));
        Assert.Equal(2 * MiB, r.Sample()!.Value.ReadBytesPerSecond, 3);
    }

    [Fact]
    public void NoPhysicalDisk_NoFile_OrATreeWithoutDiskPaths_ReadsAsUnavailable()
    {
        var r = Reader();
        Assert.Null(r.Sample()); // no diskstats file
        _t.BlockDevice("zram0", physical: false);
        _t.WriteDiskstats(("zram0", 1, 1));
        r.Sample(); _clock.Advance(1);
        _t.WriteDiskstats(("zram0", 9999, 9999));
        Assert.Null(r.Sample());

        var bare = new DiskIoReader(new HostMetricsPaths(_t.Stat, _t.Meminfo, _t.Drm, _t.Hwmon), _clock); // the other consumers' test trees
        bare.Sample(); _clock.Advance(1);
        Assert.Null(bare.Sample());
    }

    [Theory]
    [InlineData(" 259       0 nvme0n1 1 2 333 4 5 6 777 8 0 9 10", true, "nvme0n1", 333UL, 777UL)]
    [InlineData("   8       0 sda 1 2 18446744073709551615 4 5 6 7 8 0 9 10 11 12 13 14 15 16", true, "sda", ulong.MaxValue, 7UL)]
    [InlineData("   8       1 sda1 1 2 3 4", false, "", 0UL, 0UL)]       // pre-2.6.25 short partition row
    [InlineData("   8       0 sda 1 2 x 4 5 6 7 8 0 9 10", false, "", 0UL, 0UL)]
    [InlineData("", false, "", 0UL, 0UL)]
    [InlineData(null, false, "", 0UL, 0UL)]
    public void ParsesDiskstatsRows(string? line, bool ok, string device, ulong read, ulong written)
    {
        Assert.Equal(ok, HostMetricsParsers.TryParseDiskstatsLine(line, out var d, out var r, out var w));
        Assert.Equal(device, d);
        if (ok) Assert.Equal((read, written), (r, w));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(0.4, 10)]       // idle noise does not fill the graph
    [InlineData(10, 10)]
    [InlineData(10.1, 20)]
    [InlineData(49.9, 50)]
    [InlineData(50, 50)]
    [InlineData(51, 100)]
    [InlineData(420, 500)]
    [InlineData(3400, 5000)]
    [InlineData(7000, 10000)]
    public void ScaleIsTheBusiestValueRoundedUpTo125_WithAFloor(double busiestMBps, double expectedMBps) =>
        Assert.Equal(expectedMBps * MB, ThroughputScale.For([1 * MB, busiestMBps * MB, 0]), 3);

    [Fact]
    public void ScaleIgnoresNonFiniteValues_AndAnEmptyWindowIsTheFloor()
    {
        Assert.Equal(ThroughputScale.FloorBytesPerSecond, ThroughputScale.For([]));
        Assert.Equal(ThroughputScale.FloorBytesPerSecond, ThroughputScale.For([double.NaN, double.PositiveInfinity]));
    }

    // ---- through the sampler ----

    private static void Tick(HostMetricsSampler s) => s.SampleOnce(DateTimeOffset.UnixEpoch);

    [Fact]
    public void Sampler_PublishesReadsAndWritesAsTwoLinesOnOneSharedScale_AndTheScaleComesBackDown()
    {
        var s = _t.Sampler(new HostMetricsOptions { HistoryPoints = 10 }, _clock);
        ulong read = 0, written = 0;
        VeritaDisks(read, written); Tick(s);
        Assert.Null(s.Current.Find(HostMetricIds.DiskIo)); // primed only

        void Move(ulong readMiB, ulong writeMiB)
        {
            _clock.Advance(1);
            VeritaDisks(read += readMiB * SectorsPerMiB, written += writeMiB * SectorsPerMiB);
            Tick(s);
        }

        Move(2, 1);
        var io = s.Current.Find(HostMetricIds.DiskIo)!;
        Assert.Equal((2 * MiB, 1 * MiB), (io.Current, io.SecondaryCurrent));
        Assert.Equal(("DISK", " B/s", "write", "/proc/diskstats (nvme0n1)"), (io.Label, io.Unit, io.SecondaryLabel, io.Source));
        Assert.Equal(10 * MB, io.ScaleMax);

        Move(0, 300); // the write line alone sets the scale
        io = s.Current.Find(HostMetricIds.DiskIo)!;
        Assert.Equal(500 * MB, io.ScaleMax);
        Assert.Equal(io.Primary.Count, io.Secondary!.Count);

        for (var i = 0; i < 10; i++) Move(1, 0); // the burst leaves the window
        io = s.Current.Find(HostMetricIds.DiskIo)!;
        Assert.Equal(10 * MB, io.ScaleMax);
        Assert.Equal((10, 10), (io.Primary.Count, io.Secondary!.Count));
    }

    [Fact]
    public void Sampler_AddsTheDiskSeriesLast_AndDropsItAfterRepeatedFailures()
    {
        _t.VeritaLike();
        _t.Gpu();
        _t.WriteMem(32000000, 8000000, 8000000, 6000000);
        var s = _t.Sampler(new HostMetricsOptions { HistoryPoints = 10 }, _clock);
        _t.WriteStat(100, 900); VeritaDisks(0, 0); Tick(s);
        _clock.Advance(2);
        _t.WriteStat(200, 1000); VeritaDisks(100, 100); Tick(s);
        Assert.Equal(new[] { "fan", "cpu", "cpu-temp", "gpu-temp", "gpu", "ram", "disk-io" }, s.Current.Series.Select(x => x.Id));

        File.Delete(_t.Diskstats);
        for (var i = 0; i < HostMetricsSampler.MaxFailures; i++) { _clock.Advance(2); Tick(s); }
        Assert.Null(s.Current.Find(HostMetricIds.DiskIo));
        Assert.NotNull(s.Current.Find("ram"));
    }
}
