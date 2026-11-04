using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using QuickAudioSwitcher.Core.Interop;

namespace QuickAudioSwitcher.Services
{
    /// <summary>
    /// Coordinates dynamic application theme switching (Dark, Light, System) in real-time,
    /// updating dynamic brush resources and Win32 DWM window attributes (Immersive Dark Mode).
    /// </summary>
    public static class ThemeManager
    {
        public static string CurrentTheme { get; private set; } = "System";
        public static bool IsDarkTheme { get; private set; } = true;

        public static event EventHandler<bool>? ThemeChanged;

        public static void ApplyTheme(string theme, Window? targetWindow = null)
        {
            CurrentTheme = string.IsNullOrWhiteSpace(theme) ? "System" : theme;
            bool isDark = ResolveIsDark(CurrentTheme);
            IsDarkTheme = isDark;

            // 1. Update WPF Application Resources: WPF-UI Fluent brushes + legacy Theme* brushes
            var resources = Application.Current?.Resources;
            if (resources != null)
            {
                try
                {
                    // ApplicationThemeManager only inspects top-level merged dictionaries; ours is nested
                    // (App.xaml -> Themes/AppResources.xaml -> ThemesDictionary), so switch it directly too.
                    var wpfUiTheme = isDark ? Wpf.Ui.Appearance.ApplicationTheme.Dark : Wpf.Ui.Appearance.ApplicationTheme.Light;
                    foreach (var dict in FindThemesDictionaries(resources))
                    {
                        dict.Theme = wpfUiTheme;
                    }
                    Wpf.Ui.Appearance.ApplicationThemeManager.Apply(
                        isDark ? Wpf.Ui.Appearance.ApplicationTheme.Dark : Wpf.Ui.Appearance.ApplicationTheme.Light,
                        Wpf.Ui.Controls.WindowBackdropType.None,
                        updateAccent: true);
                }
                catch (Exception ex)
                {
                    QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogError("[ThemeManager] WPF-UI theme apply failed", ex);
                }
                ApplyBrushes(resources, isDark);
            }

            // 2. Update DWM Window frame / titlebar
            if (targetWindow != null)
            {
                ApplyWindowDwm(targetWindow, isDark);
            }
            else if (Application.Current != null)
            {
                foreach (Window window in Application.Current.Windows)
                {
                    ApplyWindowDwm(window, isDark);
                }
            }

            ThemeChanged?.Invoke(null, isDark);
        }

        private static System.Collections.Generic.IEnumerable<Wpf.Ui.Markup.ThemesDictionary> FindThemesDictionaries(ResourceDictionary root)
        {
            foreach (var child in root.MergedDictionaries)
            {
                if (child is Wpf.Ui.Markup.ThemesDictionary themes)
                {
                    yield return themes;
                }
                foreach (var nested in FindThemesDictionaries(child))
                {
                    yield return nested;
                }
            }
        }

        public static bool ResolveIsDark(string theme)
        {
            if (string.Equals(theme, "Dark", StringComparison.OrdinalIgnoreCase))
                return true;
            if (string.Equals(theme, "Light", StringComparison.OrdinalIgnoreCase))
                return false;

            // Query Windows Personalize registry for AppsUseLightTheme
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                var value = key?.GetValue("AppsUseLightTheme");
                if (value is int intVal)
                {
                    return intVal == 0; // 0 = Dark, 1 = Light
                }
            }
            catch (System.Exception swallowedEx1) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx1); }

            return true; // Default dark
        }

        public static void ApplyWindowDwm(Window window, bool isDark)
        {
            try
            {
                nint hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) return;

                int darkMode = isDark ? 1 : 0;
                Win32Native.DwmSetWindowAttribute(hwnd, Win32Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkMode, sizeof(int));

                if (Environment.OSVersion.Version.Build < 22000)
                {
                    window.Background = new SolidColorBrush(isDark ? Color.FromRgb(0x16, 0x16, 0x16) : Color.FromRgb(0xF3, 0xF3, 0xF3));
                }
            }
            catch (System.Exception swallowedEx2) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx2); }
        }

        public static void ApplyBrushes(ResourceDictionary res, bool isDark)
        {
            // Windows & Content Backgrounds
            res["ThemeWindowBackground"] = new SolidColorBrush(isDark ? Color.FromRgb(0x16, 0x16, 0x16) : Color.FromRgb(0xF3, 0xF3, 0xF3));
            res["ThemeSidebarBackground"] = new SolidColorBrush(isDark ? Color.FromRgb(0x12, 0x12, 0x12) : Color.FromRgb(0xEA, 0xEA, 0xEA));
            res["ThemeSidebarBorder"] = new SolidColorBrush(isDark ? Color.FromRgb(0x25, 0x25, 0x25) : Color.FromRgb(0xD8, 0xD8, 0xD8));
            res["ThemeCardBackground"] = new SolidColorBrush(isDark ? Color.FromRgb(0x1F, 0x1F, 0x1F) : Color.FromRgb(0xFF, 0xFF, 0xFF));
            res["ThemeCardBorder"] = new SolidColorBrush(isDark ? Color.FromRgb(0x2D, 0x2D, 0x2D) : Color.FromRgb(0xE2, 0xE2, 0xE2));
            res["ThemeCardHoverBackground"] = new SolidColorBrush(isDark ? Color.FromRgb(0x25, 0x25, 0x25) : Color.FromRgb(0xF8, 0xF8, 0xF8));

            // Typography
            res["ThemeTextPrimary"] = new SolidColorBrush(isDark ? Color.FromRgb(0xFF, 0xFF, 0xFF) : Color.FromRgb(0x11, 0x11, 0x11));
            res["ThemeTextSecondary"] = new SolidColorBrush(isDark ? Color.FromRgb(0xCC, 0xCC, 0xCC) : Color.FromRgb(0x44, 0x44, 0x44));
            res["ThemeTextMuted"] = new SolidColorBrush(isDark ? Color.FromRgb(0x88, 0x88, 0x88) : Color.FromRgb(0x66, 0x66, 0x66));

            // Inputs, ComboBox, Sliders
            res["ThemeInputBackground"] = new SolidColorBrush(isDark ? Color.FromRgb(0x24, 0x24, 0x24) : Color.FromRgb(0xF7, 0xF7, 0xF7));
            res["ThemeInputBorder"] = new SolidColorBrush(isDark ? Color.FromRgb(0x3D, 0x3D, 0x3D) : Color.FromRgb(0xCC, 0xCC, 0xCC));
            res["ThemeInputForeground"] = new SolidColorBrush(isDark ? Color.FromRgb(0xFF, 0xFF, 0xFF) : Color.FromRgb(0x11, 0x11, 0x11));

            // Structure & Dividers
            res["ThemeSeparatorBrush"] = new SolidColorBrush(isDark ? Color.FromRgb(0x28, 0x28, 0x28) : Color.FromRgb(0xE2, 0xE2, 0xE2));
            res["ThemeBottomBarBackground"] = new SolidColorBrush(isDark ? Color.FromRgb(0x16, 0x16, 0x16) : Color.FromRgb(0xEB, 0xEB, 0xEB));
            res["ThemeBottomBarBorder"] = new SolidColorBrush(isDark ? Color.FromRgb(0x26, 0x26, 0x26) : Color.FromRgb(0xD8, 0xD8, 0xD8));

            // Modern ScrollBar
            res["ThemeScrollBarThumb"] = new SolidColorBrush(isDark ? Color.FromRgb(0x45, 0x45, 0x4D) : Color.FromRgb(0xB5, 0xB5, 0xBA));
            res["ThemeScrollBarThumbHover"] = new SolidColorBrush(isDark ? Color.FromRgb(0x5A, 0x5A, 0x64) : Color.FromRgb(0x95, 0x95, 0x9E));

            // Buttons
            res["ThemeSecondaryBtnBackground"] = new SolidColorBrush(isDark ? Color.FromRgb(0x2B, 0x2B, 0x2B) : Color.FromRgb(0xE5, 0xE5, 0xE5));
            res["ThemeSecondaryBtnBorder"] = new SolidColorBrush(isDark ? Color.FromRgb(0x3A, 0x3A, 0x3A) : Color.FromRgb(0xCE, 0xCE, 0xCE));
            res["ThemeSecondaryBtnForeground"] = new SolidColorBrush(isDark ? Color.FromRgb(0xE0, 0xE0, 0xE0) : Color.FromRgb(0x22, 0x22, 0x22));
        }
    }
}
