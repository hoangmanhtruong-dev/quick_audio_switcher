using System;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services
{
    /// <summary>
    /// The one-time apology shown after the update that ends the "free Pro for a month" programme. It tells people the
    /// offer stays for 3 more days (counted from the day they see it) and that Pro is paid afterwards.
    /// Only people who already lived with the app see it: a fresh install has nothing to apologise for.
    /// </summary>
    public static class PromoEndNotice
    {
        public const int OfferDaysLeft = 3;

        public static bool ShouldShow(LicenseSettings license, bool isPro)
            => license.PromoEndNoticeShownUtc == null && (license.TrialOfferShown || license.IsTrialStarted || isPro);

        /// <summary>Last day of the remaining free offer, from the day the notice was shown.</summary>
        public static DateTime OfferEndsOn(DateTime shownAtLocal) => shownAtLocal.Date.AddDays(OfferDaysLeft);
    }
}
