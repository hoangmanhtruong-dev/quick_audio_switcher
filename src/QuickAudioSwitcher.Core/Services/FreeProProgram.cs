using System;

namespace QuickAudioSwitcher.Core.Services
{
    /// <summary>
    /// The free Pro programme ends for everyone on one fixed date: <see cref="OfferDays"/> days after this version first ran.
    /// Welcome trials last <see cref="WelcomeTrialDays"/> days and end cleanly after their duration (never extended by cutoff).
    /// </summary>
    public static class FreeProProgram
    {
        public const int OfferDays = 3;
        public const int WelcomeTrialDays = 3;

        /// <summary>The date to use on first run of this version: now + OfferDays (the earliest known date always wins).</summary>
        public static DateTime NewCutoff(DateTime nowUtc) => nowUtc.AddDays(OfferDays);

        public static DateTime? Earliest(DateTime? a, DateTime? b) =>
            a.HasValue && b.HasValue ? (a.Value <= b.Value ? a : b) : a ?? b;

        /// <summary>When a trial that started at <paramref name="start"/> really stops giving Pro (never exceeds start + durationDays).</summary>
        public static DateTime EffectiveTrialEnd(DateTime start, int durationDays, DateTime? cutoff)
        {
            var natural = start.AddDays(Math.Max(0, durationDays));
            return cutoff.HasValue && cutoff.Value < natural ? cutoff.Value : natural;
        }

        public static bool IsOver(DateTime? cutoff, DateTime nowUtc) => cutoff.HasValue && nowUtc >= cutoff.Value;
    }
}
