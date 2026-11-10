using QuickAudioSwitcher.Localization;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Services;

namespace QuickAudioSwitcher.Views
{
    public partial class PaywallWindow : Window
    {
        public event EventHandler? TrialRequested;
        public event EventHandler? PurchaseRequested;
        public event EventHandler? RestoreRequested;

        private readonly ILicenseService? _licenseService;

        public PaywallWindow(ILicenseService? licenseService = null)
        {
            QuickAudioSwitcher.Themes.ThemeResources.EnsureLoaded(this);
            InitializeComponent();
            _licenseService = licenseService;
            UpdateTrialUi();
            Loaded += async (s, e) => await LoadStorePriceAsync();

            MouseDown += (s, e) =>
            {
                if (e.ChangedButton == MouseButton.Left)
                {
                    DragMove();
                }
            };
        }

        private void UpdateTrialUi()
        {
            if (_licenseService == null) return;

            if (_licenseService.IsTrialActive)
            {
                TxtTrialButton.Text = Loc.Format("Trial_Active", _licenseService.DaysRemainingInTrial);
                BtnStartTrial.IsEnabled = false;
                BtnStartTrial.Opacity = 0.7;
            }
            else if (_licenseService.IsTrialExpired || FreeProProgram.IsOver(_licenseService.FreeProEndsUtc, DateTime.UtcNow))
            {
                TxtTrialButton.Text = Loc.Get("Trial_Expired");
                BtnStartTrial.IsEnabled = false;
                BtnStartTrial.Opacity = 0.5;
            }
            else
            {
                TxtTrialButton.Text = Loc.Get("Paywall_015");
                BtnStartTrial.IsEnabled = true;
                BtnStartTrial.Opacity = 1.0;
            }
        }

        /// <summary>Shows the real, localized Store price instead of a hardcoded "$3.99".</summary>
        private async System.Threading.Tasks.Task LoadStorePriceAsync()
        {
            if (_licenseService is not StoreLicenseService store) return;
            try
            {
                string? price = await store.GetProFormattedPriceAsync();
                if (!string.IsNullOrWhiteSpace(price))
                {
                    TxtPrice.Text = price;
                    TxtBuyButton.Text = TxtBuyButton.Text.Replace("$3.99", price);
                }
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogError("[Paywall] Failed to load Store price", ex);
            }
        }

        private void OnCloseClicked(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void OnStartTrialClicked(object sender, RoutedEventArgs e)
        {
            if (_licenseService != null && !_licenseService.IsTrialStarted)
            {
                bool ok = _licenseService.StartTrial();
                if (ok)
                {
                    TrialRequested?.Invoke(this, EventArgs.Empty);
                    AppDialog.Show(
                        Loc.Get("Trial_StartedMessage"),
                        Loc.Get("Trial_StartedTitle"),
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    Close();
                    return;
                }
            }

            TrialRequested?.Invoke(this, EventArgs.Empty);
        }

        private bool _isPurchasing;

        private async void OnPurchaseClicked(object sender, RoutedEventArgs e)
        {
            // Fix UI-09: Re-entrancy guard to prevent parallel Store purchases and 0x803F6107 errors
            if (_isPurchasing) return;
            _isPurchasing = true;

            var clickedBtn = sender as Button;
            if (clickedBtn != null) clickedBtn.IsEnabled = false;

            try
            {
                PurchaseRequested?.Invoke(this, EventArgs.Empty);
                if (_licenseService != null)
                {
                    // The Store purchase dialog must be owned by this window (desktop apps).
                    if (_licenseService is StoreLicenseService store)
                    {
                        store.SetWindowHandle(StoreWindowInterop.GetHandle(this));
                    }
                    var res = await _licenseService.PurchaseProAsync();
                    if (res.IsSuccess)
                    {
                        AppDialog.Show(
                            Loc.Get("Pro_PurchaseSuccess"),
                            Loc.Get("Pro_UpgradeTitle"),
                            MessageBoxButton.OK,
                            MessageBoxImage.Information);
                        Close();
                    }
                    else if (res.Status == PurchaseStatus.NotAvailable)
                    {
                        // Not on sale yet: say so in plain words instead of a raw error.
                        AppDialog.Show(
                            Loc.Get("Pro_NotYetAvailable"),
                            Loc.Get("Pro_Title"),
                            MessageBoxButton.OK,
                            MessageBoxImage.Information);
                    }
                    else if (res.Status != PurchaseStatus.NotPurchased)
                    {
                        AppDialog.Show(
                            Loc.Format("Pro_PurchaseFailed", res.ErrorMessage ?? res.Status.ToString()),
                            Loc.Get("Pro_PurchaseFailedTitle"),
                            MessageBoxButton.OK,
                            MessageBoxImage.Warning);
                    }
                }
                else
                {
                    AppDialog.Show(
                        Loc.Get("Pro_StoreUnavailable"),
                        Loc.Get("Pro_Title"),
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
            }
            finally
            {
                _isPurchasing = false;
                if (clickedBtn != null) clickedBtn.IsEnabled = true;
            }
        }

        private async void OnRestorePurchasesClicked(object sender, RoutedEventArgs e)
        {
            RestoreRequested?.Invoke(this, EventArgs.Empty);
            if (_licenseService != null)
            {
                bool ok = await _licenseService.RestorePurchasesAsync();
                if (ok && _licenseService.IsPro)
                {
                    AppDialog.Show(
                        Loc.Get("Pro_RestoreSuccess"),
                        Loc.Get("Pro_RestoreTitle"),
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    Close();
                }
                else
                {
                    AppDialog.Show(
                        Loc.Get("Pro_RestoreNotFound"),
                        Loc.Get("Pro_RestoreTitle"),
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
            }
            else
            {
                AppDialog.Show(
                    Loc.Get("Pro_StoreUnavailable"),
                    Loc.Get("Pro_RestoreTitle"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }
    }
}
