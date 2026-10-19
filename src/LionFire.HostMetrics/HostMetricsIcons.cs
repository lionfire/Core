namespace LionFire.HostMetrics;

/// <summary>
/// Inner SVG markup (24x24 viewBox, filled with currentColor) for host-metrics item icons, so every app's bar shows the
/// same glyphs (job Andre/261018-004). Plain strings: wrap them in an <c>&lt;svg viewBox="0 0 24 24"&gt;</c> of your own.
/// </summary>
public static class HostMetricsIcons
{
    /// <summary>
    /// Four-blade fan. MudBlazor 8.15 ships only <c>ModeFanOff</c> (a struck-through fan, which would read as "fan off"),
    /// so this is the Pictogrammers Material Design Icons "fan" path (Apache-2.0).
    /// </summary>
    public const string Fan =
        "<path d=\"M12,11A1,1 0 0,0 11,12A1,1 0 0,0 12,13A1,1 0 0,0 13,12A1,1 0 0,0 12,11M12.5,2C17,2 17.11,5.57 14.75,6.75"
        + "C13.76,7.24 13.32,8.29 13.13,9.22C13.61,9.42 14.03,9.73 14.35,10.13C18.05,8.13 22.03,8.92 22.03,12.5"
        + "C22.03,17 18.46,17.1 17.28,14.73C16.78,13.74 15.72,13.3 14.79,13.11C14.59,13.59 14.28,14 13.88,14.34"
        + "C15.87,18.03 15.08,22 11.5,22C7,22 6.91,18.42 9.27,17.24C10.25,16.75 10.69,15.71 10.89,14.79"
        + "C10.4,14.59 9.97,14.27 9.65,13.87C5.96,15.85 2,15.07 2,11.5C2,7 5.56,6.89 6.74,9.26"
        + "C7.24,10.25 8.29,10.68 9.22,10.87C9.41,10.39 9.73,9.97 10.14,9.65C8.15,5.96 8.94,2 12.5,2Z\"/>";

    /// <summary>
    /// Thermometer: Google Material Icons "device_thermostat" (Apache-2.0), byte-identical to MudBlazor 8.15's
    /// <c>Icons.Material.Filled.DeviceThermostat</c>, inlined so this library does not depend on MudBlazor.
    /// </summary>
    public const string Thermometer =
        "<path d=\"M0 0h24v24H0z\" fill=\"none\"/><path d=\"M15 13V5c0-1.66-1.34-3-3-3S9 3.34 9 5v8c-1.21.91-2 2.37-2 4 "
        + "0 2.76 2.24 5 5 5s5-2.24 5-5c0-1.63-.79-3.09-2-4zm-4-8c0-.55.45-1 1-1s1 .45 1 1h-1v1h1v2h-1v1h1v2h-2V5z\"/>";
}
