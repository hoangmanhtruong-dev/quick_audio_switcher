using System;

namespace QuickAudioSwitcher.Core.Models
{
    public enum LicenseStatus
    {
        Free = 0,
        ProLifetime = 1,
        TrialActive = 2,
        Unknown = 3
    }

    public enum PurchaseStatus
    {
        Succeeded,
        AlreadyPurchased,
        NotPurchased,
        NetworkError,
        ServerError,
        /// <summary>The Pro add-on cannot be found in the Store (not on sale yet).</summary>
        NotAvailable,
        UnknownError
    }

    public class PurchaseResult
    {
        public PurchaseStatus Status { get; set; }
        public string? ErrorMessage { get; set; }
        public bool IsSuccess => Status == PurchaseStatus.Succeeded || Status == PurchaseStatus.AlreadyPurchased;

        public static PurchaseResult Success(PurchaseStatus status = PurchaseStatus.Succeeded)
        {
            return new PurchaseResult { Status = status };
        }

        public static PurchaseResult Failed(PurchaseStatus status, string? errorMessage = null)
        {
            return new PurchaseResult { Status = status, ErrorMessage = errorMessage };
        }
    }
}
