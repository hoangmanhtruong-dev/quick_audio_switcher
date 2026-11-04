using QuickAudioSwitcher.Localization;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.ViewModels;

namespace QuickAudioSwitcher.Views
{
    public partial class SettingsWindow : Window
    {
        public SettingsViewModel ViewModel { get; }

        public SettingsWindow(SettingsViewModel viewModel, ILicenseService? licenseService = null)
        {
            ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
            DataContext = viewModel;

            QuickAudioSwitcher.Themes.ThemeResources.EnsureLoaded(this);
            InitializeComponent();

            ViewModel.RequestClose += (s, e) => Close();
            ViewModel.RequestPaywall += (s, e) =>
            {
                var paywall = new PaywallWindow(licenseService);
                paywall.Owner = this;
                paywall.PurchaseRequested += async (sender, args) =>
                {
                    if (licenseService != null)
                    {
                        var res = await licenseService.PurchaseProAsync();
                        if (res.IsSuccess)
                        {
                            paywall.Close();
                            MessageBox.Show(Loc.Get("Pro_PurchaseSuccess"), Loc.Get("Pro_Title"), MessageBoxButton.OK, MessageBoxImage.Information);
                        }
                    }
                };
                paywall.RestoreRequested += async (sender, args) =>
                {
                    if (licenseService != null)
                    {
                        bool ok = await licenseService.RestorePurchasesAsync();
                        if (ok && licenseService.IsPro)
                        {
                            paywall.Close();
                            MessageBox.Show(Loc.Get("Pro_RestoreSuccess"), Loc.Get("Pro_Title"), MessageBoxButton.OK, MessageBoxImage.Information);
                        }
                    }
                };
                paywall.ShowDialog();
            };

            Loaded += (s, e) =>
            {
                QuickAudioSwitcher.Services.ThemeManager.ApplyTheme(ViewModel.GeneralTab.Theme, this);
                ApplyDwmBackdrop();
                SyncTabButtons(ViewModel.CurrentTab);
            };

            Closed += (s, e) =>
            {
                (ViewModel as IDisposable)?.Dispose();
            };
        }

        public SettingsWindow(
            SettingsManager settingsManager,
            IAudioDeviceService deviceService,
            IProfileManager profileManager,
            IAutoSwitchRuleEngine ruleEngine,
            ILicenseService? licenseService = null)
            : this(new SettingsViewModel(settingsManager, deviceService, profileManager, ruleEngine, null, licenseService), licenseService)
        {
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            ApplyDwmBackdrop();
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (ViewModel.HasChanges)
            {
                var result = MessageBox.Show(
                    Loc.Get("SettingsWin_UnsavedPrompt"),
                    Loc.Get("SettingsWin_UnsavedTitle"),
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Question);

                if (result == MessageBoxResult.Yes)
                {
                    ViewModel.SaveAndApplySettings();
                }
                else if (result == MessageBoxResult.Cancel)
                {
                    e.Cancel = true;
                    return;
                }
                else
                {
                    ViewModel.DiscardChanges();
                }
            }
            base.OnClosing(e);
        }

        private void ApplyDwmBackdrop()
        {
            try
            {
                nint hwnd = new WindowInteropHelper(this).Handle;
                int build = Environment.OSVersion.Version.Build;

                // 1. DWMWA_USE_IMMERSIVE_DARK_MODE = 20
                bool isDark = QuickAudioSwitcher.Services.ThemeManager.IsDarkTheme;
                int darkMode = isDark ? 1 : 0;
                Win32Native.DwmSetWindowAttribute(hwnd, Win32Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkMode, sizeof(int));

                // 2. DWMWA_WINDOW_CORNER_PREFERENCE = 33 (DWMWCP_ROUND = 2)
                int cornerPref = Win32Native.DWMWCP_ROUND;
                Win32Native.DwmSetWindowAttribute(hwnd, Win32Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPref, sizeof(int));

                if (build >= 22000)
                {
                    // Transparent composition target background for Mica
                    if (HwndSource.FromHwnd(hwnd)?.CompositionTarget is { } target)
                    {
                        target.BackgroundColor = Colors.Transparent;
                    }

                    // 3. DWMWA_SYSTEMBACKDROP_TYPE = 38 (DWMSBT_MAINWINDOW = 2)
                    int backdropType = Win32Native.DWMSBT_MAINWINDOW;
                    Win32Native.DwmSetWindowAttribute(hwnd, Win32Native.DWMWA_SYSTEMBACKDROP_TYPE, ref backdropType, sizeof(int));
                }
                else
                {
                    // Windows 10 clean solid fallback
                    Background = (Brush)FindResource("ThemeWindowBackground");
                }
            }
            catch (System.Exception swallowedEx1) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx1); }
        }

        public void SelectTab(SettingsTab tab)
        {
            ViewModel.CurrentTab = tab;
            SyncTabButtons(tab);
        }

        private void OnNavTabChanged(object sender, RoutedEventArgs e)
        {
            if (ViewModel == null) return;

            if (sender == NavGeneral) ViewModel.CurrentTab = SettingsTab.General;
            else if (sender == NavHotkeys) ViewModel.CurrentTab = SettingsTab.Hotkeys;
            else if (sender == NavDevices) ViewModel.CurrentTab = SettingsTab.Devices;
            else if (sender == NavProfilesAndRules) ViewModel.CurrentTab = SettingsTab.ProfilesAndRules;

            SyncTabButtons(ViewModel.CurrentTab);
        }

        private void SyncTabButtons(SettingsTab tab)
        {
            if (NavGeneral == null || NavHotkeys == null || NavDevices == null || NavProfilesAndRules == null)
            {
                return;
            }

            NavGeneral.IsChecked = tab == SettingsTab.General;
            NavHotkeys.IsChecked = tab == SettingsTab.Hotkeys;
            NavDevices.IsChecked = tab == SettingsTab.Devices;
            NavProfilesAndRules.IsChecked = tab == SettingsTab.ProfilesAndRules;

            if (PanelGeneral != null) PanelGeneral.Visibility = tab == SettingsTab.General ? Visibility.Visible : Visibility.Collapsed;
            if (PanelHotkeys != null) PanelHotkeys.Visibility = tab == SettingsTab.Hotkeys ? Visibility.Visible : Visibility.Collapsed;
            if (PanelDevices != null) PanelDevices.Visibility = tab == SettingsTab.Devices ? Visibility.Visible : Visibility.Collapsed;
            if (PanelProfilesAndRules != null) PanelProfilesAndRules.Visibility = tab == SettingsTab.ProfilesAndRules ? Visibility.Visible : Visibility.Collapsed;

            if (tab == SettingsTab.Devices)
            {
                ViewModel?.DevicesTab?.RefreshDevices();
            }
        }

        public void BringToFront()
        {
            if (WindowState == WindowState.Minimized)
            {
                WindowState = WindowState.Normal;
            }
            Activate();
            nint hwnd = new WindowInteropHelper(this).Handle;
            Win32Native.SetForegroundWindow(hwnd);
        }
    }
}
