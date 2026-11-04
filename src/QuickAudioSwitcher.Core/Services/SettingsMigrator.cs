using System;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services
{
    /// <summary>
    /// Upgrades settings written by older versions. Idempotent: safe to run on every startup.
    /// </summary>
    public static class SettingsMigrator
    {
        public const string CurrentSchemaVersion = "2.1.0";

        /// <returns>true if anything changed and the settings should be saved.</returns>
        public static bool Migrate(AppSettings settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (settings.SchemaVersion == CurrentSchemaVersion) return false;

            // v2.0 (schema 1.0.0) shipped with Language defaulting to "vi-VN" and persisted it on first run,
            // so every v2.0 user has "vi-VN" saved whether they chose it or not. Switch them to "System":
            // Vietnamese Windows still gets Vietnamese, everyone else gets English.
            if (IsOlderThan(settings.SchemaVersion, "2.1.0") &&
                string.Equals(settings.General.Language, "vi-VN", StringComparison.OrdinalIgnoreCase))
            {
                settings.General.Language = "System";
            }

            if (string.IsNullOrWhiteSpace(settings.General.Language))
            {
                settings.General.Language = "System";
            }

            settings.SchemaVersion = CurrentSchemaVersion;
            return true;
        }

        private static bool IsOlderThan(string? version, string than)
        {
            if (!Version.TryParse(version, out var v)) return true; // missing/garbage = oldest
            return v < Version.Parse(than);
        }
    }
}
