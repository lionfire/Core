namespace LionFire.HostMetrics;

/// <summary>Read and write throughput over the interval since the previous sample, summed over <see cref="Disks"/>.</summary>
public readonly record struct DiskIoReading(double ReadBytesPerSecond, double WriteBytesPerSecond, IReadOnlyList<string> Disks);

/// <summary>
/// Physical-disk throughput from <c>/proc/diskstats</c>: the sectors moved between two consecutive reads over the time that
/// really elapsed between them. Not thread-safe; one instance per sampling loop. Never throws.
/// </summary>
/// <remarks>
/// <para>Only whole physical disks count. The file also lists partitions, device-mapper and md volumes stacked on the same
/// disk, loop devices and zram (swap in RAM), so summing every row would count one transfer several times. A disk is
/// physical when <c>/sys/block/{name}/device</c> exists: partitions are not in <c>/sys/block</c> at all, and the kernel's
/// virtual block devices have no <c>device</c> link. Hidden multipath legs are skipped for the same double-count reason.</para>
/// <para><see cref="Sample"/> returns null on the first read (it only primes the baseline), when the files are absent or
/// unreadable, when there is no physical disk, when too little time has elapsed to measure a rate, and off Linux. A disk
/// that has just appeared, or whose counters went backwards, is left out of that one interval and re-based, so neither
/// a hot-plug nor a counter reset shows as a spike or a negative.</para>
/// </remarks>
public sealed class DiskIoReader
{
    /// <summary>The unit of the diskstats sector counters, fixed by the kernel.</summary>
    public const int SectorBytes = 512;

    /// <summary>Shortest interval a rate is computed over; a late timer can fire twice back to back.</summary>
    public static readonly TimeSpan MinElapsed = TimeSpan.FromMilliseconds(100);

    private readonly HostMetricsPaths _paths;
    private readonly TimeProvider _time;
    private readonly Dictionary<string, bool> _isPhysical = new(StringComparer.Ordinal);
    private Dictionary<string, (ulong Read, ulong Written)>? _previous;
    private long _previousAt;

    /// <summary>Reads the live <c>/proc/diskstats</c>.</summary>
    public DiskIoReader() : this(HostMetricsPaths.Linux) { }

    /// <param name="paths">Filesystem roots; a tree without <see cref="HostMetricsPaths.ProcDiskstats"/> reads as unavailable.</param>
    /// <param name="time">Monotonic clock for the elapsed time; defaults to the system's.</param>
    public DiskIoReader(HostMetricsPaths paths, TimeProvider? time = null)
    {
        _paths = paths;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>Throughput since the previous successful read, or null (see remarks).</summary>
    public DiskIoReading? Sample()
    {
        if (!_paths.Available || _paths.ProcDiskstats is not { } file || _paths.SysBlockRoot is not { } blockRoot) return null;
        var text = HostFs.TryReadAll(file);
        var at = _time.GetTimestamp();
        if (text is null) return null; // a failed read leaves the baseline where it was

        var current = PhysicalDisks(text, blockRoot);
        if (current.Count == 0) return null;

        var previous = _previous;
        var elapsed = previous is null ? TimeSpan.Zero : _time.GetElapsedTime(_previousAt, at);
        if (previous is not null && elapsed < MinElapsed) return null; // keep the baseline: the next sample covers this interval too
        _previous = current;
        _previousAt = at;
        if (previous is null) return null;

        double read = 0, written = 0;
        var disks = new List<string>(current.Count);
        foreach (var (name, now) in current)
        {
            if (!previous.TryGetValue(name, out var was) || now.Read < was.Read || now.Written < was.Written) continue;
            read += now.Read - was.Read;
            written += now.Written - was.Written;
            disks.Add(name);
        }
        if (disks.Count == 0) return null;
        return new DiskIoReading(read * SectorBytes / elapsed.TotalSeconds, written * SectorBytes / elapsed.TotalSeconds, disks);
    }

    private Dictionary<string, (ulong Read, ulong Written)> PhysicalDisks(string diskstats, string blockRoot)
    {
        var disks = new Dictionary<string, (ulong, ulong)>(StringComparer.Ordinal);
        var listed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in diskstats.Split('\n'))
        {
            if (!HostMetricsParsers.TryParseDiskstatsLine(line, out var name, out var read, out var written)) continue;
            listed.Add(name);
            if (!_isPhysical.TryGetValue(name, out var physical))
                _isPhysical[name] = physical = IsPhysical(blockRoot, name);
            if (physical) disks[name] = (read, written);
        }
        // Forget devices that have gone, so a name reused after a re-plug is looked at again.
        foreach (var gone in _isPhysical.Keys.Where(n => !listed.Contains(n)).ToList()) _isPhysical.Remove(gone);
        return disks;
    }

    private static bool IsPhysical(string blockRoot, string name)
    {
        var dir = Path.Combine(blockRoot, name.Replace('/', '!')); // sysfs spells cciss/c0d0 as cciss!c0d0
        return Directory.Exists(Path.Combine(dir, "device")) && HostFs.TryReadTrimmed(Path.Combine(dir, "hidden")) != "1";
    }
}

/// <summary>
/// Vertical scale for a throughput graph, which has no natural maximum: the busiest value in view rounded up to 1, 2 or 5
/// times a power of ten, so the scale moves in readable steps rather than with every sample.
/// </summary>
public static class ThroughputScale
{
    /// <summary>The scale never goes below this (10 MB/s), so an idle disk's background writes stay near the baseline.</summary>
    public const double FloorBytesPerSecond = 10_000_000;

    /// <summary>The full-scale value, in bytes per second, for the values currently in view.</summary>
    public static double For(IEnumerable<double> valuesInView)
    {
        var max = 0.0;
        foreach (var v in valuesInView)
            if (double.IsFinite(v) && v > max) max = v;
        if (max <= FloorBytesPerSecond) return FloorBytesPerSecond;

        var decade = Math.Pow(10, Math.Floor(Math.Log10(max)));
        foreach (var step in (ReadOnlySpan<double>)[1, 2, 5])
            if (max <= step * decade) return step * decade;
        return 10 * decade;
    }
}
