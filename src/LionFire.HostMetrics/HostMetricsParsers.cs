using System.Globalization;

namespace LionFire.HostMetrics;

/// <summary>Pure parsers for the kernel text formats. Static and I/O-free so they are unit-testable.</summary>
public static class HostMetricsParsers
{
    /// <summary>Lowest plausible hwmon temperature, exclusive. A 0 C reading is a dead or unwired sensor, not a temperature.</summary>
    public const double MinPlausibleTempC = 0;

    /// <summary>Highest plausible hwmon temperature, inclusive. Anything hotter is a bad read.</summary>
    public const double MaxPlausibleTempC = 150;

    /// <summary>
    /// Parses the aggregate <c>cpu</c> line of /proc/stat into (busy, total) jiffies. Total is user..steal (the first 8
    /// fields; guest and guest_nice are already inside user and nice, so they are not added twice). Busy excludes idle and
    /// iowait. Per-core lines (<c>cpu0</c>, ...) are rejected.
    /// </summary>
    public static bool TryParseCpuLine(string? line, out long busy, out long total)
    {
        busy = total = 0;
        if (line is null || !line.StartsWith("cpu ", StringComparison.Ordinal))
            return false;
        var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 5)
            return false;
        var v = new long[Math.Min(parts.Length - 1, 8)]; // user nice system idle iowait irq softirq steal
        for (var i = 0; i < v.Length; i++)
            if (!long.TryParse(parts[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out v[i]))
                return false;
        total = v.Sum();
        var idle = v[3] + (v.Length > 4 ? v[4] : 0);
        busy = total - idle;
        return true;
    }

    /// <summary>
    /// Busy percent [0,100] between two (busy, total) samples, or null when no jiffies elapsed or the counters went
    /// backwards (e.g. after a reset).
    /// </summary>
    public static double? CpuPercent(long prevBusy, long prevTotal, long busy, long total)
    {
        if (prevTotal < 0 || total <= prevTotal) return null;
        return Math.Clamp((busy - prevBusy) * 100.0 / (total - prevTotal), 0, 100);
    }

    /// <summary>Reads a named /proc/meminfo field (value in kB) from the full text.</summary>
    public static bool TryGetMeminfoKb(string meminfo, string name, out long kb)
    {
        kb = 0;
        foreach (var raw in meminfo.Split('\n'))
        {
            if (!raw.StartsWith(name + ":", StringComparison.Ordinal))
                continue;
            var parts = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 2 && long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out kb);
        }
        return false;
    }

    /// <summary>RAM used = MemTotal - MemAvailable; swap used = SwapTotal - SwapFree. Swap is null when no swap is configured.</summary>
    public static bool TryParseMemory(string meminfo, out double ramUsedPct, out double? swapUsedPct,
        out long ramTotalKb, out long swapTotalKb)
    {
        ramUsedPct = 0; swapUsedPct = null; swapTotalKb = 0;
        if (!TryGetMeminfoKb(meminfo, "MemTotal", out ramTotalKb) || ramTotalKb <= 0
            || !TryGetMeminfoKb(meminfo, "MemAvailable", out var avail))
            return false;
        ramUsedPct = Math.Clamp((ramTotalKb - avail) * 100.0 / ramTotalKb, 0, 100);
        if (TryGetMeminfoKb(meminfo, "SwapTotal", out swapTotalKb) && swapTotalKb > 0
            && TryGetMeminfoKb(meminfo, "SwapFree", out var swapFree))
            swapUsedPct = Math.Clamp((swapTotalKb - swapFree) * 100.0 / swapTotalKb, 0, 100);
        return true;
    }

    /// <summary>
    /// Parses a hwmon <c>temp*_input</c> value (millidegrees C) to degrees C. Rejects non-numeric and implausible readings
    /// (at or below <see cref="MinPlausibleTempC"/>, above <see cref="MaxPlausibleTempC"/>): those are bad reads, not readings.
    /// </summary>
    public static bool TryParseTempC(string? text, out double celsius)
    {
        celsius = 0;
        if (text is null || !double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var milli))
            return false;
        celsius = milli / 1000.0;
        return celsius > MinPlausibleTempC && celsius <= MaxPlausibleTempC;
    }

    /// <summary>Parses a hwmon <c>fan*_input</c> value (RPM). Rejects non-numeric and negative values.</summary>
    public static bool TryParseRpm(string? text, out double rpm)
    {
        rpm = 0;
        return text is not null
            && double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out rpm)
            && rpm >= 0;
    }

    /// <summary>Parses DRM <c>gpu_busy_percent</c>, clamped to 0..100.</summary>
    public static bool TryParseBusyPercent(string? text, out double percent)
    {
        percent = 0;
        if (text is null || !double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
            return false;
        percent = Math.Clamp(v, 0, 100);
        return true;
    }

    /// <summary>
    /// Parses one <c>/proc/diskstats</c> row into the device name and its cumulative sectors read and written. The sector
    /// counters are unsigned and always in 512-byte units, whatever the device's own sector size.
    /// </summary>
    public static bool TryParseDiskstatsLine(string? line, out string device, out ulong sectorsRead, out ulong sectorsWritten)
    {
        device = ""; sectorsRead = sectorsWritten = 0;
        if (line is null) return false;
        // major minor name | reads merged SECTORS ms | writes merged SECTORS ms | ...
        var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 10
            || !ulong.TryParse(parts[5], NumberStyles.None, CultureInfo.InvariantCulture, out sectorsRead)
            || !ulong.TryParse(parts[9], NumberStyles.None, CultureInfo.InvariantCulture, out sectorsWritten))
            return false;
        device = parts[2];
        return true;
    }
}
