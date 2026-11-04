using System.Reflection;

namespace QuickAudioSwitcher.Core
{
    /// <summary>
    /// Runtime app metadata. The version comes from Directory.Build.props — never hardcode it elsewhere.
    /// </summary>
    public static class AppInfo
    {
        public const string ProductName = "Quick Audio Switcher";

        /// <summary>Three-part display version, e.g. "2.1.0".</summary>
        public static string Version { get; } = ResolveVersion();

        private static string ResolveVersion()
        {
            var v = (Assembly.GetEntryAssembly() ?? typeof(AppInfo).Assembly).GetName().Version;
            return v == null ? "0.0.0" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }
}
