using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using Windows.Services.Store;

namespace QuickAudioSwitcher.Services
{
    public interface IStoreReviewService
    {
        int SuccessfulActionsCount { get; }
        bool HasPromptedReview { get; }
        void RecordAction();
        void OpenStoreReviewPage();
    }

    /// <summary>
    /// Asks for a Store rating at most once, and only after the user has clearly gotten value from the app
    /// (enough successful actions AND several days of use).
    ///
    /// Uses the system Rate &amp; Review dialog (StoreContext.RequestRateAndReviewAppAsync): it is localized by
    /// Windows, neutral (no "please give 5 stars", which Store policy treats as rating manipulation), and
    /// throttled by the Store itself.
    /// </summary>
    public class StoreReviewService : IStoreReviewService
    {
        public const string ProductId = "9PC7TTDCCN2V";
        public const int ActionsThreshold = 30;
        public static readonly TimeSpan MinimumUsage = TimeSpan.FromDays(3);

        private readonly SettingsManager _settingsManager;
        private readonly object _lock = new();
        private bool _promptInFlight;

        public int SuccessfulActionsCount { get; private set; }
        public bool HasPromptedReview { get; private set; }
        private readonly DateTime _firstRunUtc;

        public StoreReviewService(SettingsManager settingsManager)
        {
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
            var license = _settingsManager.CurrentSettings.License ??= new LicenseSettings();

            SuccessfulActionsCount = license.SuccessfulActionsCount;
            HasPromptedReview = license.HasPromptedStoreReview;

            if (license.FirstRunUtc == null)
            {
                license.FirstRunUtc = DateTime.UtcNow;
                _ = _settingsManager.SaveSettingsAsync(_settingsManager.CurrentSettings);
            }
            _firstRunUtc = license.FirstRunUtc.Value;
        }

        public void RecordAction()
        {
            bool shouldPrompt;
            lock (_lock)
            {
                SuccessfulActionsCount++;
                if (SuccessfulActionsCount % 5 == 0)
                {
                    SaveState();
                }

                shouldPrompt = !HasPromptedReview
                               && !_promptInFlight
                               && SuccessfulActionsCount >= ActionsThreshold
                               && DateTime.UtcNow - _firstRunUtc >= MinimumUsage
                               && StoreLicenseService.IsRunningPackaged();
                if (shouldPrompt) _promptInFlight = true;
            }

            if (shouldPrompt)
            {
                Application.Current?.Dispatcher?.BeginInvoke(async () => await PromptAsync());
            }
        }

        private async Task PromptAsync()
        {
            try
            {
                // Only prompt while one of our windows is in front, never on top of a game or a meeting.
                IntPtr owner = StoreWindowInterop.ResolveOwnerWindow();
                if (owner == IntPtr.Zero)
                {
                    return; // try again on a later action
                }

                var context = StoreWindowInterop.CreateContextForUi(owner);
                StoreRateAndReviewResult result = await context.RequestRateAndReviewAppAsync();
                DiagnosticLogger.Instance.LogInfo($"[StoreReviewService] Rate & review result: {result.Status}");

                lock (_lock)
                {
                    HasPromptedReview = true; // once per install, whatever the user chose
                    SaveState();
                }
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogError("[StoreReviewService] RequestRateAndReviewAppAsync failed", ex);
            }
            finally
            {
                lock (_lock) { _promptInFlight = false; }
            }
        }

        /// <summary>Opens the Store review page directly (for an explicit "Rate this app" button).</summary>
        public void OpenStoreReviewPage()
        {
            try
            {
                Process.Start(new ProcessStartInfo($"ms-windows-store://review/?ProductId={ProductId}") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogError("[StoreReviewService] Failed to open review URI", ex);
                try
                {
                    Process.Start(new ProcessStartInfo($"https://apps.microsoft.com/detail/{ProductId}") { UseShellExecute = true });
                }
                catch (Exception inner)
                {
                    DiagnosticLogger.Instance.LogError("[StoreReviewService] Failed to open web Store page", inner);
                }
            }
        }

        private void SaveState()
        {
            try
            {
                var settings = _settingsManager.CurrentSettings;
                settings.License ??= new LicenseSettings();
                settings.License.SuccessfulActionsCount = SuccessfulActionsCount;
                settings.License.HasPromptedStoreReview = HasPromptedReview;
                _ = _settingsManager.SaveSettingsAsync(settings);
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogError("[StoreReviewService] SaveState error", ex);
            }
        }
    }
}
