using System.Globalization;

namespace LionFire.HostMetrics;

/// <summary>Percent of wall time stalled over the kernel's three PSI averaging windows.</summary>
public readonly record struct PressureAverages(double Avg10, double Avg60, double Avg300);

/// <summary>System-wide CPU full is undefined. Only memory reports both kinds of stall.</summary>
public sealed record PressureReading(PressureAverages Some, PressureAverages? Full);

internal sealed class PressureHistory(HostMetricsPaths paths, int capacity, bool memory)
{
    private readonly string? _path = paths.Available && paths.ProcPressure is { } root
        ? Path.Combine(root, memory ? "memory" : "cpu") : null;
    private readonly MetricHistory _primary = new(capacity);
    private readonly MetricHistory? _secondary = memory ? new(capacity) : null;
    private PressureReading? _latest;

    public void Sample()
    {
        var text = _path is null ? null : HostFs.TryReadAll(_path);
        var lines = text?.Split('\n') ?? Array.Empty<string>();
        var some = Parse(lines, "some");
        var full = memory ? Parse(lines, "full") : null;
        // Accept both memory lines together so the histories and tooltip stay aligned.
        if (some is null || (memory && full is null))
        {
            _primary.Track(null);
            return;
        }
        _latest = new(some.Value, full);
        _primary.Track((full ?? some.Value).Avg10);
        _secondary?.Add(some.Value.Avg10);
    }

    public MetricSeries? Snapshot() => !_primary.Healthy ? null : new MetricSeries(
        memory ? HostMetricIds.MemoryPressure : HostMetricIds.CpuPressure,
        memory ? "RAM ψ" : "CPU ψ", "%", _primary.ToArray(), _secondary?.ToArray(),
        memory ? "some" : null, 100, Source: _path) { Pressure = _latest };

    private static PressureAverages? Parse(string[] lines, string kind)
    {
        var line = Array.Find(lines, l => l.StartsWith(kind + " ", StringComparison.Ordinal));
        if (line is null) return null;
        double? ten = null, minute = null, five = null;
        foreach (var field in line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = field.IndexOf('=');
            if (eq < 0 || !double.TryParse(field.AsSpan(eq + 1), NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out var pct) || !(pct >= 0 && pct <= 100)) continue;
            switch (field[..eq])
            {
                case "avg10": ten = pct; break;
                case "avg60": minute = pct; break;
                case "avg300": five = pct; break;
            }
        }
        return ten is double a && minute is double b && five is double c ? new(a, b, c) : null;
    }
}
