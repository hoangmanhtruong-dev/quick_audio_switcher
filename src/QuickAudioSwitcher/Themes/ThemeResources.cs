using System;
using System.Windows;

namespace QuickAudioSwitcher.Themes
{
    /// <summary>
    /// Windows reference shared styles with StaticResource. In the running app those come from
    /// App.xaml; when a window is created without the app's resources (unit tests on their own STA
    /// threads), the window merges Themes/AppResources.xaml into itself so it can still be built.
    /// </summary>
    public static class ThemeResources
    {
        private const string ProbeKey = "QasCard";
        private static readonly Uri AppResourcesUri =
            new("/QuickAudioSwitcher;component/Themes/AppResources.xaml", UriKind.Relative);

        /// <summary>Call from a window/control constructor BEFORE InitializeComponent().</summary>
        public static void EnsureLoaded(FrameworkElement element)
        {
            var app = Application.Current;
            if (app != null && app.CheckAccess() && app.TryFindResource(ProbeKey) != null)
            {
                return; // normal app run: App.xaml already provides everything
            }

            var dict = (ResourceDictionary)Application.LoadComponent(AppResourcesUri);
            element.Resources.MergedDictionaries.Add(dict);
        }
    }
}
