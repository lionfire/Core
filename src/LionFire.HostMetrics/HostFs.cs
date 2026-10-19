using System.Security;

namespace LionFire.HostMetrics;

/// <summary>Exception-free filesystem reads for the readers: an absent or unreadable node is null, never a throw.</summary>
internal static class HostFs
{
    internal static bool IsExpected(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or SecurityException or NotSupportedException or ArgumentException;

    /// <summary>Whole file, trimmed; null when it is absent or unreadable.</summary>
    public static string? TryReadTrimmed(string path)
    {
        try { return File.Exists(path) ? File.ReadAllText(path).Trim() : null; }
        catch (Exception ex) when (IsExpected(ex)) { return null; }
    }

    /// <summary>Whole file, untrimmed; null when it is absent or unreadable.</summary>
    public static string? TryReadAll(string path)
    {
        try { return File.ReadAllText(path); }
        catch (Exception ex) when (IsExpected(ex)) { return null; }
    }

    /// <summary>First line only (/proc/stat's aggregate line, without reading the long intr/softirq lines); null on failure.</summary>
    public static string? TryReadFirstLine(string path)
    {
        try
        {
            using var sr = new StreamReader(path);
            return sr.ReadLine();
        }
        catch (Exception ex) when (IsExpected(ex)) { return null; }
    }

    /// <summary>Subdirectories in ordinal order; empty when the directory is absent or unreadable.</summary>
    public static IReadOnlyList<string> Directories(string root, string pattern = "*")
    {
        try
        {
            if (!Directory.Exists(root)) return Array.Empty<string>();
            return Directory.EnumerateDirectories(root, pattern).OrderBy(d => d, StringComparer.Ordinal).ToList();
        }
        catch (Exception ex) when (IsExpected(ex)) { return Array.Empty<string>(); }
    }

    /// <summary>Files in ordinal order; empty when the directory is absent or unreadable.</summary>
    public static IReadOnlyList<string> Files(string dir, string pattern)
    {
        try { return Directory.EnumerateFiles(dir, pattern).OrderBy(f => f, StringComparer.Ordinal).ToList(); }
        catch (Exception ex) when (IsExpected(ex)) { return Array.Empty<string>(); }
    }
}
