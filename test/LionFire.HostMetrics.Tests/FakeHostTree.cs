using LionFire.HostMetrics;

namespace LionFire.HostMetrics.Tests;

/// <summary>
/// A throwaway fake /proc + /sys tree in a temp dir: /proc/stat, /proc/meminfo, /proc/diskstats, a drm root, a hwmon root and a block root. hwmon
/// directories take arbitrary indices on purpose, because discovery must go by each chip's <c>name</c> file.
/// </summary>
public sealed class FakeHostTree : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "lf-hostmetrics-" + Guid.NewGuid().ToString("N"));
    public string Stat => Path.Combine(Root, "proc", "stat");
    public string Meminfo => Path.Combine(Root, "proc", "meminfo");
    public string Drm => Path.Combine(Root, "drm");
    public string Hwmon => Path.Combine(Root, "hwmon");
    public string Diskstats => Path.Combine(Root, "proc", "diskstats");
    public string Block => Path.Combine(Root, "block");

    public FakeHostTree()
    {
        Directory.CreateDirectory(Path.Combine(Root, "proc"));
        Directory.CreateDirectory(Drm);
        Directory.CreateDirectory(Hwmon);
    }

    public void Dispose() { try { Directory.Delete(Root, true); } catch { } }

    public HostMetricsPaths Paths => new(Stat, Meminfo, Drm, Hwmon) { ProcDiskstats = Diskstats, SysBlockRoot = Block };

    public HostMetricsSampler Sampler(HostMetricsOptions options, TimeProvider? time = null) => new(options, Paths, time: time);

    public HostMetricsSampler Sampler(string? fan = null, int history = 10, string? cpuTemp = null, string? gpuTemp = null) =>
        Sampler(new HostMetricsOptions { FanSensor = fan, HistoryPoints = history, CpuTempSensor = cpuTemp, GpuTempSensor = gpuTemp });

    /// <summary>Aggregate line plus a per-core line, as the kernel writes it (10 fields: guest and guest_nice included).</summary>
    public void WriteStat(long user, long idle, long iowait = 0, long guest = 0) =>
        File.WriteAllText(Stat, $"cpu  {user} 0 0 {idle} {iowait} 0 0 0 {guest} 0\ncpu0 1 2 3 4 5\n");

    public void WriteMem(long total, long avail, long swapTotal, long swapFree) =>
        File.WriteAllText(Meminfo,
            $"MemTotal:       {total} kB\nMemFree:  1 kB\nMemAvailable:   {avail} kB\nSwapTotal:      {swapTotal} kB\nSwapFree:       {swapFree} kB\n");

    /// <summary>A hwmon chip at <c>hwmon/{dir}</c> with a <c>name</c> file and the given (file, value) pairs (labels are files too).</summary>
    public string Chip(string dir, string name, params (string file, string value)[] files)
    {
        var d = Path.Combine(Hwmon, dir);
        Directory.CreateDirectory(d);
        File.WriteAllText(Path.Combine(d, "name"), name + "\n");
        foreach (var (f, v) in files) File.WriteAllText(Path.Combine(d, f), v + "\n");
        return d;
    }

    /// <summary>A GPU busy node at drm/card1/device, plus a connector directory that also matches <c>card*</c>.</summary>
    public string Gpu(string busy = "37")
    {
        Directory.CreateDirectory(Path.Combine(Drm, "card1-HDMI-A-1"));
        var dev = Path.Combine(Drm, "card1", "device");
        Directory.CreateDirectory(dev);
        var node = Path.Combine(dev, "gpu_busy_percent");
        File.WriteAllText(node, busy + "\n");
        return node;
    }

    /// <summary>Writes /proc/diskstats with one row per device, in the kernel's 20-column layout.</summary>
    public void WriteDiskstats(params (string device, ulong sectorsRead, ulong sectorsWritten)[] rows) =>
        File.WriteAllText(Diskstats, string.Concat(rows.Select((r, i) =>
            $" 259       {i} {r.device} 1001 2 {r.sectorsRead} 3004 5005 6 {r.sectorsWritten} 7008 0 8 9 10 11 12 13 14 15\n")));

    /// <summary>A whole block device under /sys/block; only a physical one has a <c>device</c> entry.</summary>
    public void BlockDevice(string name, bool physical, bool hidden = false)
    {
        var dir = Path.Combine(Block, name.Replace('/', '!'));
        Directory.CreateDirectory(physical ? Path.Combine(dir, "device") : dir);
        File.WriteAllText(Path.Combine(dir, "hidden"), hidden ? "1\n" : "0\n");
    }

    /// <summary>The verita layout: k10temp Tctl, amdgpu edge, cros_ec with a fan and cpu@4c among other sensors, nvme noise.</summary>
    public void VeritaLike(string k10 = "hwmon4", string gpu = "hwmon3", string ec = "hwmon7")
    {
        Chip("hwmon2", "nvme", ("temp1_input", "41850"), ("temp1_label", "Composite"));
        Chip(gpu, "amdgpu", ("temp1_input", "40000"), ("temp1_label", "edge"));
        Chip(k10, "k10temp", ("temp1_input", "84900"), ("temp1_label", "Tctl"));
        Chip(ec, "cros_ec", ("fan1_input", "1493"), ("fan2_input", "0"), ("fan3_input", "0"),
            ("temp1_input", "41850"), ("temp1_label", "mainboard_power@4d"),
            ("temp4_input", "69850"), ("temp4_label", "cpu@4c"),
            ("temp5_input", "73850"), ("temp5_label", "cpu_virtual@4c"));
    }
}
