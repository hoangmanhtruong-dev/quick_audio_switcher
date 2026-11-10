using System;
using System.Collections.Generic;
using System.Linq;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services
{
    /// <summary>What a double-click on the tray icon does (a setting; the default keeps the app's classic behaviour).</summary>
    public static class TrayDoubleClickAction
    {
        public const string CycleOutput = "CycleOutput";
        public const string OpenFlyout = "OpenFlyout";
        public const string NextProfile = "NextProfile";
        public const string ToggleMicMute = "ToggleMicMute";
        public const string OpenSettings = "OpenSettings";
        public const string None = "None";

        public static readonly IReadOnlyList<string> All =
            [CycleOutput, OpenFlyout, NextProfile, ToggleMicMute, OpenSettings, None];

        /// <summary>A stored value that is missing or unknown (older/newer file) falls back to the default.</summary>
        public static string Normalize(string? value) =>
            All.FirstOrDefault(a => string.Equals(a, value, StringComparison.OrdinalIgnoreCase)) ?? CycleOutput;
    }

    /// <summary>Picks the next device in a list, wrapping around.</summary>
    public static class DeviceCycler
    {
        /// <summary>
        /// The device after <paramref name="currentId"/> (the first one when the current is not in the list), or null
        /// when there is nothing to switch to (fewer than two devices).
        /// </summary>
        public static AudioDeviceInfo? Next(IReadOnlyList<AudioDeviceInfo> candidates, string? currentId)
        {
            if (candidates.Count < 2) return null;
            int index = -1;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (string.Equals(candidates[i].Id, currentId, StringComparison.OrdinalIgnoreCase)) { index = i; break; }
            }
            return candidates[(index + 1) % candidates.Count];
        }
    }
}
