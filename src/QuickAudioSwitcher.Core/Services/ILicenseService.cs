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
    }
}
