using System;

namespace LionFire.Shell
{
    // Restored 2026-08. This file previously held only a commented-out declaration, annotated
    // "OLD. See IShellLifetime and IShellConductor". Those belong to the DI-oriented shell rewrite
    // in LionFire.UI.Wpf.Controls (Shell/WpfShell.cs et al), which is still entirely disabled
    // behind #if TOPORT. Until that lands, this is the contract the working shell
    // (LionFire.UI.Wpf.Shell) implements and that legacy apps are written against.
    //
    // Kept deliberately small and platform-neutral: the WPF-specific surface (MainPresenter and
    // friends) lives on IWpfLionFireShell in the shell assembly.

    /// <summary>
    /// Responsible for showing the primary user interface.
    /// Started/stopped by the app, or hosted via AddHostedService&lt;&gt;().
    /// </summary>
    public interface ILionFireShell
    {
        /// <summary>Close the app and shut down the UI.</summary>
        void Close();

        /// <summary>Run <paramref name="f"/> on the UI thread and return its result.</summary>
        object Invoke(Func<object> f);

        /// <summary>Queue <paramref name="action"/> onto the UI thread without waiting.</summary>
        void BeginInvoke(Action action);
    }
}
