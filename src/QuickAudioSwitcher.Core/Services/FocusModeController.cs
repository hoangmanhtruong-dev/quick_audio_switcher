using System;
using System.Collections.Generic;
using System.Linq;

namespace QuickAudioSwitcher.Core.Services
{
    /// <summary>
    /// Pro "Focus mode": one hotkey mutes every app except the one in front (music, browser tabs, notifications),
    /// the next press restores exactly the apps it muted — apps the user had muted already stay muted.
    /// </summary>
    public sealed class FocusModeController
    {
        private readonly IAudioSessionService _sessions;
        private readonly IForegroundWindowResolver _foreground;
        private readonly ILicenseService? _license;
        private readonly HashSet<string> _mutedByUs = new(StringComparer.OrdinalIgnoreCase);
        private readonly object _lock = new();

        public FocusModeController(IAudioSessionService sessions, IForegroundWindowResolver foreground, ILicenseService? license = null)
        {
            _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
            _foreground = foreground ?? throw new ArgumentNullException(nameof(foreground));
            _license = license;
        }

        public bool IsActive { get; private set; }

        public bool IsAllowed => _license == null || _license.IsPro;

        public enum Result { NotAllowed, Enabled, Disabled }

        /// <summary>Toggles focus mode. Returns what happened plus the name of the app kept audible (when enabling).</summary>
        public (Result Result, string? KeptApp, int MutedCount) Toggle()
        {
            lock (_lock)
            {
                if (IsActive)
                {
                    var stillThere = new HashSet<string>(_sessions.GetActiveSessions().Select(s => s.GroupKey), StringComparer.OrdinalIgnoreCase);
                    int restored = 0;
                    foreach (var key in _mutedByUs.Where(stillThere.Contains))
                    {
                        _sessions.SetSessionMute(key, false);
                        restored++;
                    }
                    _mutedByUs.Clear();
                    IsActive = false;
                    return (Result.Disabled, null, restored);
                }

                if (!IsAllowed) return (Result.NotAllowed, null, 0);

                var active = _sessions.GetActiveSessions();
                int focusPid = _foreground.ResolveActiveSessionProcessId(active);
                var kept = focusPid > 0 ? _sessions.GetSessionByProcessId(focusPid) : null;

                foreach (var session in active)
                {
                    if (kept != null && string.Equals(session.GroupKey, kept.GroupKey, StringComparison.OrdinalIgnoreCase)) continue;
                    if (session.IsMuted) continue; // already muted by the user: leave it alone on restore too
                    _sessions.SetSessionMute(session.GroupKey, true);
                    _mutedByUs.Add(session.GroupKey);
                }

                IsActive = true;
                return (Result.Enabled, kept?.DisplayName, _mutedByUs.Count);
            }
        }
    }
}
