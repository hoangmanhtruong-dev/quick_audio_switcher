using System;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services
{
    public interface ILicenseService
    {
        LicenseStatus CurrentStatus { get; }
        bool IsPro { get; }
        bool IsTrialStarted { get; }
        bool IsTrialActive { get; }
        bool IsTrialExpired { get; }
        int DaysRemainingInTrial { get; }
        event EventHandler<LicenseStatus>? LicenseChanged;

        Task InitializeAsync();
        Task<bool> CheckLicenseAsync();
        Task<PurchaseResult> PurchaseProAsync();
        Task<bool> RestorePurchasesAsync();
        bool StartTrial();
        /// <summary>The fixed day the free Pro programme ends (UTC), or null when there is no such date.</summary>
        DateTime? FreeProEndsUtc => null;
    }
}
