namespace LionFire.HostMetrics;

/// <summary>Filesystem roots the readers use. Overridable so tests can point at a fake /proc and /sys tree.</summary>
public sealed record HostMetricsPaths(string ProcStat, string ProcMeminfo, string DrmRoot, string HwmonRoot)
{
    /// <summary>The real kernel trees. Marked <see cref="IsLiveHost"/>, so off Linux they read as unavailable without touching the disk.</summary>
    public static HostMetricsPaths Linux { get; } =
        new("/proc/stat", "/proc/meminfo", "/sys/class/drm", "/sys/class/hwmon")
        {
            IsLiveHost = true,
            ProcPressure = "/proc/pressure",
            ProcDiskstats = "/proc/diskstats",
            SysBlockRoot = "/sys/block",
        };

    public string? ProcPressure { get; init; }

    /// <summary><c>/proc/diskstats</c>, or null when this tree has none; the disk source is then unavailable.</summary>
    public string? ProcDiskstats { get; init; }

    /// <summary><c>/sys/block</c>, which is what tells a physical disk from a stacked or in-RAM one. Null like <see cref="ProcDiskstats"/>.</summary>
    public string? SysBlockRoot { get; init; }

    /// <summary>True for the real kernel trees (<see cref="Linux"/>); false for a test tree.</summary>
    public bool IsLiveHost { get; init; }

    /// <summary>
    /// False when these are the live kernel paths on a non-Linux OS. Readers then report every source unavailable
    /// (no exceptions, no stray reads of a <c>C:\proc</c> that happens to exist). Test trees are always available.
    /// </summary>
    public bool Available => !IsLiveHost || OperatingSystem.IsLinux();
}
