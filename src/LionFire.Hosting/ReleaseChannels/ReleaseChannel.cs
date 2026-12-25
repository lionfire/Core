using System.Text.RegularExpressions;

namespace LionFire.Deployment;

public record ReleaseChannel(string Id, string Name, int Precedence)
{
    /// <summary>
    /// Which block of ports the channel gets (<see cref="ReleaseChannels.GetChannelPortOffset"/>). Apart from the precedence, so that a
    /// channel can be added between others without moving the ports of those that are in use.
    /// </summary>
    public int PortSlot { get; init; } = Precedence;

    public string KebabCaseId => ToKebabCase(Id)!;

    //public static string? ToKebabCase(string? s) => s == null ? null : Regex.Replace(s, @"([a-z])([A-Z])", "$1-$2").ToLowerInvariant();
    public static string? ToKebabCase(string? s) => LionFire.StringX.ToKebabCase(s); 
    public override string ToString() => $"{Id} ({Name} - precedence: {Precedence})";
}


