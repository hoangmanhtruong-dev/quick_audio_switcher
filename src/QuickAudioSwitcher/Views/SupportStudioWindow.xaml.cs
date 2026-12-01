using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.ViewModels;

namespace QuickAudioSwitcher.Views
{
    public partial class SupportStudioWindow : Window
    {
        public SupportStudioWindow()
        {
            InitializeComponent();
        }

        private void OnCloseClicked(object sender, RoutedEventArgs e) => Close();

        private void OnDonatePayPalClicked(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo(SettingsViewModel.SupportStudioUrl) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogSwallowed(ex);
            }
        }

        private void OnRateStoreClicked(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo("ms-windows-store://review/?ProductId=9PC7TTDCCN2V") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogSwallowed(ex);
                try
                {
                    Process.Start(new ProcessStartInfo("https://www.microsoft.com/store/productId/9PC7TTDCCN2V") { UseShellExecute = true });
                }
                catch (Exception ex2) { DiagnosticLogger.Instance.LogSwallowed(ex2); }
            }
        }

        private void OnDragWindow(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                try { DragMove(); } catch { }
            }
        }
    }
}
