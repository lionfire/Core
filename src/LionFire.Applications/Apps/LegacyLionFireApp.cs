// The app-lifecycle surface the pre-DI LionFire shells drive.
//
// Today's LionFireApp (same folder) is a DI-constructed IHostedService - its ctor takes
// IServiceProvider, IHostApplicationLifetime, ILogger<LionFireApp> and IDependencyStateMachine.
// It has no static Current, no Shell, no StartTime, no AppStarted/AppFinished, and no
// parameterless constructor, so the ambient-singleton shells cannot drive it.
//
// Restored 2026-08 so those shells (LionFire.UI.Wpf.Shell, and the apps on top of it: Gaxastar,
// Dycen, LionRing, TimeTracker) build and run again. Deliberately platform-neutral - it is shared
// by net10.0 app assemblies and net10.0-windows shells alike - so nothing here may reference WPF.

using System;

namespace LionFire.Applications
{
    public class LegacyLionFireApp
    {
        #region (Static)

        /// <summary>The running app. Set by the constructor; the shell reads it throughout.</summary>
        public static LegacyLionFireApp Current { get; protected set; }

        /// <summary>
        /// Whether the app is running from a development tree. Governs whether the shell starts
        /// full-screen by default, and whether debug affordances are shown.
        /// </summary>
        /// <remarks>
        /// The modern LionFireApp parses "-d" from its args for the same purpose but exposes no
        /// equivalent static, so this honours the LIONFIRE_DEVMODE environment variable and stays
        /// settable from an app's startup path.
        /// </remarks>
        public static bool IsDevMode { get; set; }
            = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LIONFIRE_DEVMODE"));

        #endregion

        public LegacyLionFireApp()
        {
            Current ??= this;
            StartTime = DateTime.UtcNow;
        }

        /// <summary>When the app started. Shown by the splash screen.</summary>
        public DateTime StartTime { get; protected set; }

        /// <summary>
        /// App-wide event bus. This is LionFire.Core's vendored Caliburn.Micro contract (the 2.x
        /// shape, with PublicationThreadMarshaller), not the Caliburn.Micro package - the package's
        /// 4.x IEventAggregator dropped that member and went async.
        /// </summary>
        public Caliburn.Micro.IEventAggregator EventAggregator { get; } = new Caliburn.Micro.EventAggregator();

        /// <summary>
        /// Set by the shell on itself once the app instance is constructed. Typed as object to
        /// keep this assembly free of any UI dependency; shells cast to their own interface.
        /// </summary>
        public object Shell { get; set; }

        /// <summary>Optional subsystems the shell should bring up (splash screen, etc).</summary>
        public virtual LionFireAppCapabilities Capabilities => LionFireAppCapabilities.Unspecified;

        /// <summary>True when an auto-update is waiting; the shell offers it before showing the UI.</summary>
        public virtual bool UpdatesAvailable => false;

        /// <summary>
        /// Main entry point. The shell hands control here on a worker thread so the splash screen
        /// stays responsive, and waits for <see cref="AppStarted"/>.
        /// </summary>
        public virtual void Start() => OnAppStarted();

        protected void OnAppStarted() => AppStarted?.Invoke();
        protected void OnAppFinished() => AppFinished?.Invoke();

        /// <summary>Raised once the app is up; the shell then shows the default view.</summary>
        public event Action AppStarted;

        /// <summary>Raised when the app wants to exit; the shell closes in response.</summary>
        public event Action AppFinished;

        /// <summary>Veto point for shutdown. Return false to cancel.</summary>
        public virtual bool OnClosing() => true;

        /// <summary>
        /// Last-chance handler for exceptions escaping the UI dispatcher. Args are passed as
        /// object for the platform-neutrality reason above (WPF supplies a
        /// DispatcherUnhandledExceptionEventArgs).
        /// </summary>
        public virtual void OnApplicationDispatcherException(object sender, object e) { }

        /// <summary>
        /// Was an IMultiTyped slot assignment - the old LionFireApp was itself MultiTyped. Kept so
        /// legacy apps that register services this way still compile.
        /// </summary>
        public virtual void SetType(object obj, Type slotType) { }
    }
}
