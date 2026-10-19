namespace LionFire.HostMetrics;

/// <summary>
/// A configured sensor override: <c>chip</c> or <c>chip/selector</c>. The chip is a hwmon <c>name</c> (<c>k10temp</c>,
/// <c>cros_ec</c>), never the unstable <c>hwmonN</c> directory. The selector is an input file with or without its
/// <c>_input</c> suffix (<c>temp4_input</c>, <c>temp4</c>) or that input's label (<c>Tctl</c>, <c>cpu@4c</c>). All
/// comparisons ignore case. An empty or whitespace value means "not set" (auto-discover).
/// </summary>
public readonly record struct SensorOverride(string? Chip, string? Selector)
{
    public static SensorOverride None => default;

    /// <summary>Parses <c>chip</c> or <c>chip/selector</c>; anything after the first slash is the selector.</summary>
    public static SensorOverride Parse(string? configured)
    {
        var c = configured?.Trim();
        if (string.IsNullOrEmpty(c)) return None;
        var slash = c.IndexOf('/');
        return slash < 0 ? new(c, null) : new(c[..slash], c[(slash + 1)..]);
    }

    /// <summary>True when an override is configured.</summary>
    public bool IsSet => Chip is not null;

    /// <summary>True when unset, or when <paramref name="chip"/> is the configured chip.</summary>
    public bool MatchesChip(string chip) => Chip is null || chip.Equals(Chip, StringComparison.OrdinalIgnoreCase);

    /// <summary>True when no selector is set, or the selector names this input's file (with or without <c>_input</c>) or label.</summary>
    public bool MatchesInput(string file, string? label)
    {
        if (Selector is null) return true;
        return file.Equals(Selector, StringComparison.OrdinalIgnoreCase)
            || file.Replace("_input", "", StringComparison.Ordinal).Equals(Selector, StringComparison.OrdinalIgnoreCase)
            || (label?.Equals(Selector, StringComparison.OrdinalIgnoreCase) ?? false);
    }

    public override string ToString() => Chip is null ? "" : Selector is null ? Chip : Chip + "/" + Selector;
}
