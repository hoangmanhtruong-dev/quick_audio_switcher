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
    /// 5-step interactive onboarding tour:
    /// (1) Welcome + 3-Day Pro Trial gift banner + language &amp; theme,
    /// (2) Bloom Dynamic Island with live demo trigger,
    /// (3) 4 Standalone Pro Desktop Surfaces with live toggles,
    /// (4) Streamer &amp; Audio Autopilot tools + global shortcut chips,
    /// (5) Autostart with Windows.
    /// Completing or closing it marks onboarding as done.
    /// </summary>
    public partial class OnboardingWindow : Window
    {
        private const int TotalSteps = 5;

        private readonly SettingsManager _settingsManager;
        private readonly IStartupService _startupService;
        private readonly ILicenseService? _licenseService;
        private int _step = 1;
        private bool _ready;

        public event Action? DemoDynamicIslandRequested;
        public event Action? ProSurfacesChanged;

        public OnboardingWindow(
            SettingsManager settingsManager,
            IStartupService? startupService = null,
            ILicenseService? licenseService = null)
        {
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
            _startupService = startupService ?? new WindowsRegistryStartupService();
            _licenseService = licenseService;

            QuickAudioSwitcher.Themes.ThemeResources.EnsureLoaded(this);
            InitializeComponent();

            var settings = _settingsManager.CurrentSettings;
            CmbLanguage.SelectedValue = string.IsNullOrWhiteSpace(settings.General.Language) ? Loc.System : settings.General.Language;
            CmbTheme.SelectedValue = string.IsNullOrWhiteSpace(settings.General.Theme) ? "System" : settings.General.Theme;
            ChkStartWithWindows.IsChecked = settings.General.StartWithWindows;

            ChkSurfaceSideEdge.IsChecked = settings.DynamicIsland.SideEdgeNotchEnabled;
            ChkSurfaceTaskbarSpectrum.IsChecked = settings.DynamicIsland.TaskbarSpectrumDockEnabled;
            ChkSurfaceRoundedCorners.IsChecked = settings.DynamicIsland.RoundedScreenCornersEnabled;

            RefreshLocalizedFields();

            _ready = true;
            ShowStep(1);
        }

        private void RefreshLocalizedFields()
        {
            var settings = _settingsManager.CurrentSettings;
            TxtKeyFlyout.Text = Describe(settings.Hotkeys.OpenFlyout);
            TxtKeyMic.Text = Describe(settings.Hotkeys.ToggleGlobalMicMute);
            TxtKeyCycle.Text = Describe(settings.Hotkeys.CycleOutputDevices);

            bool showTrialBanner = _licenseService == null || _licenseService.IsTrialActive;
            TrialGiftBanner.Visibility = showTrialBanner ? Visibility.Visible : Visibility.Collapsed;
            if (showTrialBanner)
            {
                int days = _licenseService != null
                    ? Math.Max(1, _licenseService.DaysRemainingInTrial)
                    : Math.Max(1, settings.License.TrialDurationDays);
                TxtTrialDaysBadge.Text = Loc.Format("Trial_ActiveBadgeFormat", days);
            }
        }

        private static string Describe(HotkeyBinding? binding) =>
            binding == null || string.IsNullOrWhiteSpace(binding.Key) ? Loc.Get("Hotkey_NotAssigned") : binding.ToString();

        /// <summary>For snapshot tests: jump straight to a step (1..5).</summary>
        public void ShowStep(int step)
        {
            _step = Math.Clamp(step, 1, TotalSteps);
            Step1.Visibility = _step == 1 ? Visibility.Visible : Visibility.Collapsed;
            Step2.Visibility = _step == 2 ? Visibility.Visible : Visibility.Collapsed;
            Step3.Visibility = _step == 3 ? Visibility.Visible : Visibility.Collapsed;
            Step4.Visibility = _step == 4 ? Visibility.Visible : Visibility.Collapsed;
            Step5.Visibility = _step == 5 ? Visibility.Visible : Visibility.Collapsed;

            BtnBack.Visibility = _step == 1 ? Visibility.Hidden : Visibility.Visible;
            Loc.Bind(BtnNext, ContentProperty, _step == TotalSteps ? "Onboarding_Done" : "Onboarding_Next");
            TxtStepCounter.Text = $"{_step} / {TotalSteps}";

            var on = new SolidColorBrush(Color.FromRgb(56, 189, 248));
            var off = new SolidColorBrush(Color.FromArgb(64, 255, 255, 255));
            foreach (var (dot, index) in new[] { (Dot1, 1), (Dot2, 2), (Dot3, 3), (Dot4, 4), (Dot5, 5) })
            {
                dot.Fill = index == _step ? on : off;
                dot.Width = index == _step ? 18 : 8;
            }

            if (IsLoaded && StepHost != null)
            {
                StepHost.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0.2, 1.0, TimeSpan.FromMilliseconds(140))
                {
                    EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
                });
                StepSlideTransform.BeginAnimation(TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(140))
                {
                    EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
                });
            }

            RefreshLocalizedFields();
        }

        private void OnCloseClicked(object sender, RoutedEventArgs e) => Close();

        private void OnLanguageChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_ready || CmbLanguage.SelectedValue is not string lang) return;
            _settingsManager.CurrentSettings.General.Language = lang;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                Loc.Instance.SetLanguage(lang);
                ShowStep(_step); // refresh code-set strings
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        private void OnThemeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_ready || CmbTheme.SelectedValue is not string theme) return;
            _settingsManager.CurrentSettings.General.Theme = theme;
            QuickAudioSwitcher.Services.ThemeManager.ApplyTheme(theme);
            ShowStep(_step); // dots use theme brushes
        }

        private void OnDemoDynamicIslandClick(object sender, RoutedEventArgs e) =>
            DemoDynamicIslandRequested?.Invoke();

        private void OnProSurfaceToggled(object sender, RoutedEventArgs e)
        {
            if (!_ready) return;
            var island = _settingsManager.CurrentSettings.DynamicIsland;
            island.SideEdgeNotchEnabled = ChkSurfaceSideEdge.IsChecked == true;
            island.TaskbarSpectrumDockEnabled = ChkSurfaceTaskbarSpectrum.IsChecked == true;
            island.RoundedScreenCornersEnabled = ChkSurfaceRoundedCorners.IsChecked == true;
            ProSurfacesChanged?.Invoke();
        }

        private void OnBack(object sender, RoutedEventArgs e) => ShowStep(_step - 1);

        private void OnNext(object sender, RoutedEventArgs e)
        {
            if (_step < TotalSteps)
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
            if (e.ChangedButton != MouseButton.Left) return;

            var dep = e.OriginalSource as DependencyObject;
            while (dep != null)
            {
                if (dep is System.Windows.Controls.Primitives.ButtonBase or ComboBox)
                    return;
                dep = dep is Visual or System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(dep)
                    : LogicalTreeHelper.GetParent(dep);
            }

            try { DragMove(); }
            catch (InvalidOperationException ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }
        }
    }
}
