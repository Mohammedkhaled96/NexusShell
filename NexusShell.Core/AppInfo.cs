using System;

namespace NexusShell.Core
{
    /// <summary>
    /// The product version, read from the compiled assembly. The number itself lives in
    /// one place only: <c>&lt;NexusShellVersion&gt;</c> in Directory.Build.props, which sets
    /// Version / FileVersion / AssemblyVersion for every project in the solution.
    /// This file is compiled into NexusShell.App (linked), so there it reports the app's version.
    /// </summary>
    public static class AppInfo
    {
        /// <summary>Full four-part assembly version, e.g. 1.2.3.0.</summary>
        public static Version Version { get; } =
            typeof(AppInfo).Assembly.GetName().Version ?? new Version(0, 0, 0, 0);

        /// <summary>Three-part product version shown to users, e.g. 1.2.3.</summary>
        public static string VersionShort { get; } = Version.ToString(3);
    }
}
