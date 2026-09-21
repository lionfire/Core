using MudBlazor;
using MudBlazor.Utilities;

namespace LionFire.Blazor.MudBlazor_.Theming;

/// <summary>
/// Makes every palette's "text on a solid semantic fill" colour (PrimaryContrastText and friends) readable.
///
/// MudBlazor defaults those to white, which suits a saturated Material accent but not this catalog's dark
/// palettes, whose accents are deliberately light (#64B5F6, #FFB74D, ...) so they read on a dark ground:
/// white on them is ~2:1. Anything drawn as a solid fill with <c>--mud-palette-primary-text</c> on it — a
/// selected toggle or timeframe button, an active list row, a badge — was hard to read.
///
/// A contrast text the palette author chose is kept whenever it reaches <see cref="MinContrast"/> against its
/// fill; otherwise it becomes whichever of near-black / white contrasts more.
/// </summary>
public static class PaletteContrast
{
    /// <summary>WCAG AA for large / bold text — the smallest thing drawn on these fills is a bold button label.</summary>
    public const double MinContrast = 3.0;

    /// <summary>Near-black used on light fills (same value the /alerts filter chips settled on).</summary>
    public static readonly MudColor DarkText = new("#10141A");
    public static readonly MudColor LightText = new("#FFFFFF");

    /// <summary>Fixes both palettes of <paramref name="theme"/> in place and returns it.</summary>
    public static MudTheme ApplyReadableContrastText(MudTheme theme)
    {
        Apply(theme.PaletteLight);
        Apply(theme.PaletteDark);
        return theme;
    }

    private static void Apply(Palette? p)
    {
        if (p is null) return;
        p.PrimaryContrastText = Readable(p.Primary, p.PrimaryContrastText);
        p.SecondaryContrastText = Readable(p.Secondary, p.SecondaryContrastText);
        p.TertiaryContrastText = Readable(p.Tertiary, p.TertiaryContrastText);
        p.InfoContrastText = Readable(p.Info, p.InfoContrastText);
        p.SuccessContrastText = Readable(p.Success, p.SuccessContrastText);
        p.WarningContrastText = Readable(p.Warning, p.WarningContrastText);
        p.ErrorContrastText = Readable(p.Error, p.ErrorContrastText);
    }

    public static MudColor Readable(MudColor fill, MudColor current)
    {
        if (current is not null && current.A == 255 && Contrast(fill, current) >= MinContrast) return current;
        return Contrast(fill, DarkText) >= Contrast(fill, LightText) ? DarkText : LightText;
    }

    public static double Contrast(MudColor a, MudColor b)
    {
        var la = Luminance(a);
        var lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// <summary>WCAG relative luminance.</summary>
    public static double Luminance(MudColor c)
    {
        static double Channel(byte v)
        {
            var s = v / 255d;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }
}
