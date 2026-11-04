using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Localization;
using QuickAudioSwitcher.ViewModels;

namespace QuickAudioSwitcher.Views
{
    /// <summary>
    /// First-run welcome: (1) language + theme, (2) the shortcuts worth remembering, (3) autostart.
    /// Language and theme apply live, so a user who can't read the default language can fix it on the
    /// very first screen. Completing or closing it marks onboarding as done.
    /// </summary>
    public partial class OnboardingWindow : Window
    {
        private readonly SettingsManager _settingsManager;
        private readonly IStartupService _startupService;
        private int _step = 1;
        private bool _ready;

        public OnboardingWindow(SettingsManager settingsManager, IStartupService? startupService = null)
        {
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
            _startupService = startupService ?? new WindowsRegistryStartupService();

            QuickAudioSwitcher.Themes.ThemeResources.EnsureLoaded(this);
            InitializeComponent();

            var settings = _settingsManager.CurrentSettings;
            CmbLanguage.SelectedValue = string.IsNullOrWhiteSpace(settings.General.Language) ? Loc.System : settings.General.Language;
            CmbTheme.SelectedValue = string.IsNullOrWhiteSpace(settings.General.Theme) ? "System" : settings.General.Theme;
            ChkStartWithWindows.IsChecked = settings.General.StartWithWindows;

            TxtKeyFlyout.Text = Describe(settings.Hotkeys.OpenFlyout);
            TxtKeyMic.Text = Describe(settings.Hotkeys.ToggleGlobalMicMute);
            TxtKeyCycle.Text = Describe(settings.Hotkeys.CycleOutputDevices);

            _ready = true;
            ShowStep(1);
        }

        private static string Describe(HotkeyBinding? binding) =>
            binding == null || string.IsNullOrWhiteSpace(binding.Key) ? Loc.Get("Hotkey_NotAssigned") : binding.ToString();

        /// <summary>For snapshot tests: jump straight to a step.</summary>
        public void ShowStep(int step)
        {
            _step = Math.Clamp(step, 1, 3);
            Step1.Visibility = _step == 1 ? Visibility.Visible : Visibility.Collapsed;
            Step2.Visibility = _step == 2 ? Visibility.Visible : Visibility.Collapsed;
            Step3.Visibility = _step == 3 ? Visibility.Visible : Visibility.Collapsed;

            BtnBack.Visibility = _step == 1 ? Visibility.Hidden : Visibility.Visible;
            Loc.Bind(BtnNext, ContentProperty, _step == 3 ? "Onboarding_Done" : "Onboarding_Next");

            var on = TryFindResource("AccentFillColorDefaultBrush") as Brush;
            var off = TryFindResource("ControlStrongFillColorDisabledBrush") as Brush;
            foreach (var (dot, index) in new[] { (Dot1, 1), (Dot2, 2), (Dot3, 3) })
            {
                dot.Fill = index == _step ? on : off;
            }
        }

        private void OnLanguageChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_ready || CmbLanguage.SelectedValue is not string lang) return;
            _settingsManager.CurrentSettings.General.Language = lang;
            Loc.Instance.SetLanguage(lang);
            ShowStep(_step); // refresh code-set strings
        }

        private void OnThemeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_ready || CmbTheme.SelectedValue is not string theme) return;
            _settingsManager.CurrentSettings.General.Theme = theme;
            QuickAudioSwitcher.Services.ThemeManager.ApplyTheme(theme);
            ShowStep(_step); // dots use theme brushes
        }

        private void OnBack(object sender, RoutedEventArgs e) => ShowStep(_step - 1);

        private void OnNext(object sender, RoutedEventArgs e)
        {
            if (_step < 3)
            {
                ShowStep(_step + 1);
                return;
            }

            bool startWithWindows = ChkStartWithWindows.IsChecked == true;
            _settingsManager.CurrentSettings.General.StartWithWindows = startWithWindows;
            _startupService.SetStartWithWindows(startWithWindows);
            Close();
        }

        protected override void OnClosed(EventArgs e)
        {
            // Closing early still counts: never nag the user with this again.
            var settings = _settingsManager.CurrentSettings;
            settings.General.HasCompletedOnboarding = true;
            _settingsManager.SaveSettings(settings);
            base.OnClosed(e);
        }

        private void OnDragWindow(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && e.OriginalSource is not System.Windows.Controls.Primitives.ButtonBase)
            {
                try { DragMove(); }
                catch (InvalidOperationException ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }
            }
        }
    }
}
