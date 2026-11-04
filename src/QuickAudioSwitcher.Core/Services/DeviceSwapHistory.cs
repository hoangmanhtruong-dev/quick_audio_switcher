using System;
using System.Collections.Generic;
using System.Linq;

namespace QuickAudioSwitcher.Core.Services
{
    /// <summary>
    /// "Alt+Tab for audio": remembers the most recently used default playback devices so one hotkey can
    /// flip between the current device and the previous one (e.g. speakers ⇄ headset) without any setup.
    /// Thread-safe; device ids compare case-insensitively.
    /// </summary>
    public sealed class DeviceSwapHistory
    {
        private const int Capacity = 8;
        private readonly LinkedList<string> _recent = new(); // most recent first
        private readonly object _lock = new();

        /// <summary>Call whenever a device becomes the default output.</summary>
        public void Record(string? deviceId)
        {
            if (string.IsNullOrWhiteSpace(deviceId)) return;
            lock (_lock)
            {
                var existing = _recent.FirstOrDefault(id => string.Equals(id, deviceId, StringComparison.OrdinalIgnoreCase));
                if (existing != null) _recent.Remove(existing);
                _recent.AddFirst(deviceId);
                while (_recent.Count > Capacity) _recent.RemoveLast();
            }
        }

        /// <summary>
        /// The most recently used device that is not <paramref name="currentId"/> and is still available,
        /// or null when there is no usable previous device.
        /// </summary>
        public string? GetPrevious(string? currentId, IEnumerable<string> availableIds)
        {
            var available = new HashSet<string>(availableIds ?? [], StringComparer.OrdinalIgnoreCase);
            lock (_lock)
            {
                return _recent.FirstOrDefault(id =>
                    !string.Equals(id, currentId, StringComparison.OrdinalIgnoreCase) && available.Contains(id));
            }
        }

        public IReadOnlyList<string> Snapshot()
        {
            lock (_lock) return _recent.ToList();
        }
    }
}
