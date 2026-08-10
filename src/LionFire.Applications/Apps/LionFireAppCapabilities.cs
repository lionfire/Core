// Restored 2026-08 from LionFire.UI/Applications/LionFireAppCapabilities_OLD.cs, where the whole
// file is commented out under "REVIEW: Replace with GetService<IVos>(), <ISplashScreen>, etc?".
// ILionFireApp.Capabilities (this same folder) is still declared in terms of it, so the type has
// to exist for that interface to compile against anything. Values reproduced verbatim.

using System;

namespace LionFire.Applications
{
    [Obsolete("Brought back for Gaxastar")]
    [Flags]
    public enum LionFireAppCapabilities
    {
        Unspecified = 0,
        Vos = 1 << 0,
        SplashScreen = 1 << 1,
        AutoUpdate = 1 << 2,
        Shell = 1 << 3,
        Packages = 1 << 4,
        Networking = 1 << 5,
        BugReporter = 1 << 6,
    }
}
