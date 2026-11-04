using System;

namespace QuickAudioSwitcher.Core
{
    /// <summary>
    /// Localization hook for the few user-visible strings produced inside Core (which cannot reference the
    /// app's resources). The app sets <see cref="Resolver"/> to its localizer at startup; without it
    /// (tests, CLI fast path) the English fallback is used.
    /// </summary>
    public static class CoreText
    {
        public static Func<string, string?>? Resolver { get; set; }

        public static string Get(string key, string englishFallback)
        {
            try
            {
                var value = Resolver?.Invoke(key);
                return string.IsNullOrEmpty(value) || value == key ? englishFallback : value;
            }
            catch (Exception)
            {
                return englishFallback;
            }
        }
    }
}
