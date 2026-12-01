using System;
using System.Collections.Generic;
using System.Linq;

namespace QuickAudioSwitcher.Core.Services
{
    /// <summary>
    /// Pro Solo Focus: mutes every active audio session except the specified process and snapshots each
    /// session's prior mute state so <see cref="RestoreAll"/> brings everything back exactly as it was.
    /// </summary>
    public sealed class SoloFocusService
    {
        private readonly IAudioSessionService _sessionService;
        private readonly ILicenseService? _licenseService;
        private readonly Dictionary<string, bool> _savedMuteStates = new(StringComparer.OrdinalIgnoreCase);
        private readonly object _sync = new();

        private bool _isSoloActive;
        private string? _soloProcessName;

        public event EventHandler? StateChanged;

        public bool IsPro => _licenseService == null || _licenseService.IsPro;

        public bool IsSoloActive
        {
            get
            {
                lock (_sync) return _isSoloActive;
            }
        }

        public string? SoloProcessName
        {
            get
            {
                lock (_sync) return _soloProcessName;
            }
        }

        public SoloFocusService(IAudioSessionService sessionService, ILicenseService? licenseService = null)
        {
            _sessionService = sessionService ?? throw new ArgumentNullException(nameof(sessionService));
            _licenseService = licenseService;
        }

        /// <summary>
        /// Toggles Solo Focus for <paramref name="activeProcessName"/>.
        /// If Solo Focus is already active, restores all sessions and returns <c>false</c>.
        /// Otherwise snapshots every non-matching active session's mute state, mutes them, and returns <c>true</c>.
        /// Returns <c>false</c> when not Pro or <paramref name="activeProcessName"/> is empty.
        /// </summary>
        public bool ToggleSoloForProcess(string? activeProcessName)
        {
            bool wasActive;
            lock (_sync)
            {
                wasActive = _isSoloActive;
            }

            if (wasActive)
            {
                RestoreAll();
                return false;
            }

            if (!IsPro || string.IsNullOrWhiteSpace(activeProcessName))
            {
                return false;
            }

            string trimmedName = activeProcessName.Trim();
            string normalizedTarget = NormalizeProcessName(trimmedName);

            lock (_sync)
            {
                if (_isSoloActive)
                {
                    return true;
                }

                _savedMuteStates.Clear();
                var sessions = _sessionService.GetActiveSessions();
                foreach (var session in sessions)
                {
                    if (MatchesTarget(session.ProcessName, session.GroupKey, session.DisplayName, normalizedTarget))
                    {
                        continue;
                    }

                    _savedMuteStates[session.GroupKey] = session.IsMuted;
                    if (!session.IsMuted)
                    {
                        _sessionService.SetSessionMute(session.GroupKey, true);
                    }
                }

                _isSoloActive = true;
                _soloProcessName = trimmedName;
            }

            StateChanged?.Invoke(this, EventArgs.Empty);
            return true;
        }

        /// <summary>
        /// Restores the exact mute state saved for every session before Solo Focus was engaged.
        /// </summary>
        public void RestoreAll()
        {
            List<KeyValuePair<string, bool>> toRestore;

            lock (_sync)
            {
                if (!_isSoloActive && _savedMuteStates.Count == 0)
                {
                    return;
                }

                toRestore = _savedMuteStates.ToList();
                _savedMuteStates.Clear();
                _isSoloActive = false;
                _soloProcessName = null;
            }

            if (toRestore.Count > 0)
            {
                var activeKeys = new HashSet<string>(
                    _sessionService.GetActiveSessions().Select(s => s.GroupKey),
                    StringComparer.OrdinalIgnoreCase);

                foreach (var kvp in toRestore)
                {
                    if (activeKeys.Contains(kvp.Key))
                    {
                        _sessionService.SetSessionMute(kvp.Key, kvp.Value);
                    }
                }
            }

            StateChanged?.Invoke(this, EventArgs.Empty);
        }

        private static bool MatchesTarget(string? processName, string? groupKey, string? displayName, string normalizedTarget)
        {
            if (string.IsNullOrEmpty(normalizedTarget)) return false;

            return string.Equals(NormalizeProcessName(processName), normalizedTarget, StringComparison.OrdinalIgnoreCase)
                || string.Equals(NormalizeProcessName(groupKey), normalizedTarget, StringComparison.OrdinalIgnoreCase)
                || string.Equals(NormalizeProcessName(displayName), normalizedTarget, StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeProcessName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return string.Empty;
            string trimmed = name.Trim();
            if (trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed[..^4];
            }
            return trimmed;
        }
    }
}
