namespace LionFire.HostMetrics;

/// <summary>Filesystem roots the readers use. Overridable so tests can point at a fake /proc and /sys tree.</summary>
public sealed record HostMetricsPaths(string ProcStat, string ProcMeminfo, string DrmRoot, string HwmonRoot)
{
    /// <summary>The real kernel trees. Marked <see cref="IsLiveHost"/>, so off Linux they read as unavailable without touching the disk.</summary>
    public static HostMetricsPaths Linux { get; } =
        new("/proc/stat", "/proc/meminfo", "/sys/class/drm", "/sys/class/hwmon") { IsLiveHost = true };

    /// <summary>True for the real kernel trees (<see cref="Linux"/>); false for a test tree.</summary>
    public bool IsLiveHost { get; init; }

    /// <summary>
    /// False when these are the live kernel paths on a non-Linux OS. Readers then report every source unavailable
    /// (no exceptions, no stray reads of a <c>C:\proc</c> that happens to exist). Test trees are always available.
    /// </summary>
    public bool Available => !IsLiveHost || OperatingSystem.IsLinux();
}
