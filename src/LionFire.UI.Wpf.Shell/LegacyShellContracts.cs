// WPF-side shell contracts the LionFire.Avalon shell was compiled against, with no live
// definition in the net10 tree.
//
// The platform-neutral halves of this restoration live elsewhere, so that net10.0 app assemblies
// (which cannot reference a net10.0-windows one) can share them:
//   - LionFire.Shell.ILionFireShell           -> LionFire.UI/Shell/ILionFireShell.cs
//   - LionFire.Applications.LegacyLionFireApp -> LionFire.Applications/Apps/LegacyLionFireApp.cs
//   - LionFire.Applications.LionFireAppCapabilities -> same folder

using System.Windows;

namespace LionFire.Shell
{
    /// <summary>
    /// The WPF shell surface: <see cref="ILionFireShell"/> plus the content presenter it manages.
    /// </summary>
    /// <remarks>
    /// Split out from ILionFireShell because <see cref="IShellContentPresenter"/> is WPF-typed
    /// (System.Windows.Window) and ILionFireShell must stay platform-neutral.
    /// </remarks>
    public interface IWpfLionFireShell : ILionFireShell
    {
        IShellContentPresenter MainPresenter { get; }
    }

    /// <summary>
    /// Ambient accessor for the running shell.
    /// </summary>
    /// <remarks>
    /// The shell assigns <c>LionFireShell.Instance = this</c> in its constructor, and legacy view
    /// code reaches the shell through it. No definition survives in any source tree - like
    /// TabManager and UIEntityAttribute it was referenced but never committed - so it is
    /// reconstructed here from those usages. Typed as the concrete base so callers get the whole
    /// shell surface (EventAggregator, BeginInvoke, MainPresenter) as they did originally.
    /// </remarks>
    public static class LionFireShell
    {
        public static WpfLionFireShell Instance { get; set; }
    }

    /// <summary>
    /// The content host a shell manages - typically one per window/monitor.
    /// </summary>
    /// <remarks>
    /// ShellContentPresenter declared itself as implementing this, but the interface was never
    /// present in any surviving source. Reconstructed from ShellContentPresenter's own members and
    /// the calls the shell makes against MainPresenter.
    /// </remarks>
    public interface IShellContentPresenter
    {
        bool HasTabs { get; }
        Window CurrentWindow { get; }

        void Show();
        void Hide();

        /// <summary>
        /// Show the named tab. ShellContentPresenter also exposes a public
        /// <c>FrameworkElement ShowTab(string)</c>; the interface form is the void one, which it
        /// implements explicitly.
        /// </summary>
        void ShowTab(string tabKey);

        /// <summary>Close the current tab. False if a tab vetoed the close.</summary>
        bool CloseTab();
    }
}
