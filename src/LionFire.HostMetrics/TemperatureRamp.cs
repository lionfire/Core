namespace LionFire.HostMetrics;

/// <summary>Colour role of a point on the temperature ramp. A UI maps each to its own palette (no CSS here).</summary>
public enum TempTone
{
    /// <summary>Green / success.</summary>
    Ok,
    /// <summary>Amber / warning.</summary>
    Warning,
    /// <summary>Red / error.</summary>
    Error,
}

/// <summary>
/// A ramp colour: <see cref="To"/> mixed into <see cref="From"/> at <see cref="ToPercent"/> (0..100, unrounded). When
/// <see cref="IsSolid"/> it is just <see cref="From"/>.
/// </summary>
public readonly record struct TempBlend(TempTone From, TempTone To, double ToPercent)
{
    public bool IsSolid => From == To;
}

/// <summary>
/// Gauge maths for temperature bars: a fixed 0..<see cref="ScaleMaxC"/> scale (so two bars compare at a glance), and a
/// continuous green-amber-red ramp with a coarse level word, so a reading never rests on colour alone. Presentation-neutral:
/// each app turns <see cref="Blend"/> into its own colour syntax.
/// </summary>
public static class TemperatureRamp
{
    /// <summary>A bar is full at this temperature; hotter readings clamp to full.</summary>
    public const double ScaleMaxC = 100;
    /// <summary>Fully green up to here (inclusive).</summary>
    public const double GreenUntilC = 50;
    /// <summary>Fully amber here.</summary>
    public const double AmberAtC = 75;
    /// <summary>Fully red from here.</summary>
    public const double RedFromC = 90;

    /// <summary>Bar fill fraction 0..1 = temp / <see cref="ScaleMaxC"/>, clamped; NaN is empty.</summary>
    public static double Fill(double celsius) =>
        double.IsNaN(celsius) ? 0 : Math.Clamp(celsius / ScaleMaxC, 0, 1);

    /// <summary>Coarse level word: <c>cool</c> (below 50), <c>warm</c> (to 75), <c>hot</c> (to 90), <c>critical</c> (90 and up).</summary>
    public static string Level(double celsius) =>
        celsius < GreenUntilC ? "cool"
        : celsius < AmberAtC ? "warm"
        : celsius < RedFromC ? "hot"
        : "critical";

    /// <summary>
    /// Ramp colour: solid <see cref="TempTone.Ok"/> up to 50 C (and for NaN); Ok blending to Warning up to 75 C (fully
    /// Warning at 75); Warning blending to Error above 75 C; solid <see cref="TempTone.Error"/> from 90 C.
    /// </summary>
    public static TempBlend Blend(double celsius)
    {
        if (double.IsNaN(celsius) || celsius <= GreenUntilC) return new(TempTone.Ok, TempTone.Ok, 100);
        if (celsius >= RedFromC) return new(TempTone.Error, TempTone.Error, 100);
        if (celsius <= AmberAtC)
            return new(TempTone.Ok, TempTone.Warning, (celsius - GreenUntilC) / (AmberAtC - GreenUntilC) * 100);
        return new(TempTone.Warning, TempTone.Error, (celsius - AmberAtC) / (RedFromC - AmberAtC) * 100);
    }
}
