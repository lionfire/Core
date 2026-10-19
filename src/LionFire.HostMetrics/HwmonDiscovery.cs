namespace LionFire.HostMetrics;

/// <summary>
/// hwmon sensor discovery under <c>/sys/class/hwmon</c>. Chips are matched by their <c>name</c> file and sensors by file
/// name or <c>_label</c>, never by the <c>hwmonN</c> index (it is not stable across boots). Selection rules are pure
/// functions over the enumerated candidates so they are testable without a tree.
/// </summary>
public static class HwmonDiscovery
{
    /// <summary>GPU-owned chips: their fans are not the CPU fan (skipped by fan auto-discovery), and their temperatures are the GPU's.</summary>
    public static readonly IReadOnlyList<string> GpuChips = ["amdgpu", "radeon", "nouveau", "nvidia"];

    /// <summary>CPU package/die temperature drivers, preferred over any other CPU-labelled sensor.</summary>
    public static readonly IReadOnlyList<string> CpuTempChips = ["k10temp", "coretemp", "zenpower"];

    /// <summary>Preferred labels on a <see cref="CpuTempChips"/> chip, in order.</summary>
    public static readonly IReadOnlyList<string> CpuTempPreferredLabels = ["Tctl", "Tdie", "Package id 0"];

    /// <summary>Preferred label on a <see cref="GpuChips"/> chip.</summary>
    public const string GpuTempPreferredLabel = "edge";

    /// <summary>One enumerated hwmon input and the value it read during discovery.</summary>
    public readonly record struct Candidate(HwmonSensor Sensor, double Value);

    private static bool IsGpuChip(string chip) => GpuChips.Contains(chip, StringComparer.OrdinalIgnoreCase);
    private static bool Eq(string? a, string b) => a is not null && a.Equals(b, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Every input under <paramref name="hwmonRoot"/> matching <paramref name="filePattern"/> (e.g. <c>temp*_input</c>) whose
    /// chip and file/label pass <paramref name="want"/> and whose current value <paramref name="parse"/> accepts. Chips and
    /// files are visited in ordinal order. Absent or unreadable trees yield an empty list.
    /// </summary>
    public static List<Candidate> Enumerate(string hwmonRoot, string filePattern, SensorOverride want, bool skipGpuChips,
        TryParseValue parse)
    {
        var result = new List<Candidate>();
        foreach (var dir in HostFs.Directories(hwmonRoot))
        {
            var chip = HostFs.TryReadTrimmed(Path.Combine(dir, "name"));
            if (chip is null) continue;
            if (skipGpuChips && IsGpuChip(chip)) continue;
            if (!want.MatchesChip(chip)) continue;

            foreach (var file in HostFs.Files(dir, filePattern))
            {
                var name = Path.GetFileName(file);
                var label = HostFs.TryReadTrimmed(file.Replace("_input", "_label", StringComparison.Ordinal));
                if (!want.MatchesInput(name, label)) continue;
                if (!parse(HostFs.TryReadTrimmed(file), out var value)) continue;
                result.Add(new Candidate(new HwmonSensor(file, chip, name, label), value));
            }
        }
        return result;
    }

    /// <summary>Value parser shape shared by <see cref="HostMetricsParsers.TryParseRpm"/> and <see cref="HostMetricsParsers.TryParseTempC"/>.</summary>
    public delegate bool TryParseValue(string? text, out double value);

    /// <summary>
    /// Finds the fan. A configured override wins and is taken as-is (its first match; GPU chips allowed). Otherwise, among
    /// non-GPU chips: a fan whose label contains "cpu", else the first fan currently spinning, else the first fan.
    /// </summary>
    public static HwmonSensor? FindFan(string hwmonRoot, string? configured)
    {
        var want = SensorOverride.Parse(configured);
        var found = Enumerate(hwmonRoot, "fan*_input", want, skipGpuChips: !want.IsSet, HostMetricsParsers.TryParseRpm);
        return SelectFan(found, explicitConfig: want.IsSet);
    }

    /// <summary>Fan selection over enumerated candidates (see <see cref="FindFan"/>).</summary>
    public static HwmonSensor? SelectFan(IReadOnlyList<Candidate> found, bool explicitConfig)
    {
        if (found.Count == 0) return null;
        if (explicitConfig) return found[0].Sensor;
        foreach (var c in found)
            if (c.Sensor.Label?.Contains("cpu", StringComparison.OrdinalIgnoreCase) == true) return c.Sensor;
        foreach (var c in found)
            if (c.Value > 0) return c.Sensor;
        return found[0].Sensor;
    }

    /// <summary>
    /// Finds a CPU or GPU temperature sensor. Only plausible live readings are candidates. A <c>chip/selector</c> override
    /// takes its first match; a bare <c>chip</c> override applies <see cref="SelectTemp"/> to that chip, else takes its first
    /// temperature; a configured sensor that is absent yields null (it is never silently replaced by auto-discovery).
    /// Without an override, <see cref="SelectTemp"/> over every chip.
    /// </summary>
    public static HwmonSensor? FindTemp(string hwmonRoot, string? configured, bool isGpu)
    {
        var want = SensorOverride.Parse(configured);
        var found = Enumerate(hwmonRoot, "temp*_input", want, skipGpuChips: false, HostMetricsParsers.TryParseTempC);
        if (want.Selector is not null) return found.Count > 0 ? found[0].Sensor : null;
        var pick = SelectTemp(found, isGpu);
        if (pick is null && want.IsSet && found.Count > 0) pick = found[0].Sensor;
        return pick;
    }

    /// <summary>
    /// Temperature auto-selection. CPU: a <see cref="CpuTempChips"/> chip's <see cref="CpuTempPreferredLabels"/> sensor (in
    /// label order), else that chip's first temperature, else any non-GPU chip's non-virtual "cpu*" label (an embedded
    /// controller such as <c>cros_ec</c> <c>cpu@4c</c>). GPU: a <see cref="GpuChips"/> chip's <c>edge</c> sensor, else its first
    /// temperature. Null when nothing qualifies.
    /// </summary>
    public static HwmonSensor? SelectTemp(IReadOnlyList<Candidate> found, bool isGpu)
    {
        if (found.Count == 0) return null;

        if (isGpu)
        {
            var gpu = found.Where(c => IsGpuChip(c.Sensor.Chip)).ToList();
            if (gpu.Count == 0) return null;
            return (gpu.FirstOrDefault(c => Eq(c.Sensor.Label, GpuTempPreferredLabel)).Sensor) ?? gpu[0].Sensor;
        }

        var cpuChip = found.Where(c => CpuTempChips.Contains(c.Sensor.Chip, StringComparer.OrdinalIgnoreCase)).ToList();
        if (cpuChip.Count > 0)
        {
            foreach (var want in CpuTempPreferredLabels)
                if (cpuChip.FirstOrDefault(c => Eq(c.Sensor.Label, want)).Sensor is { } m)
                    return m;
            return cpuChip[0].Sensor;
        }

        return found.FirstOrDefault(c =>
            !IsGpuChip(c.Sensor.Chip)
            && c.Sensor.Label is { } l
            && l.StartsWith("cpu", StringComparison.OrdinalIgnoreCase)
            && !l.Contains("virtual", StringComparison.OrdinalIgnoreCase)).Sensor;
    }

    /// <summary>
    /// The DRM busy node (<c>cardN/device/gpu_busy_percent</c>) of the first card that has one, or null. Connector
    /// directories (<c>card1-HDMI-A-1</c>) also match <c>card*</c> but have no <c>device</c> node, so they are passed over.
    /// </summary>
    public static string? FindGpuBusyPath(string drmRoot)
    {
        foreach (var card in HostFs.Directories(drmRoot, "card*"))
        {
            var candidate = Path.Combine(card, "device", "gpu_busy_percent");
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }
}
