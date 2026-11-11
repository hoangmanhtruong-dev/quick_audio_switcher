using System;
using System.Collections.Generic;
using System.Linq;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services
{
    public enum DeviceChangeKind { Plugged, UnpluggedWasDefault, DefaultChanged }

    public sealed record DeviceChange(DeviceChangeKind Kind, EDataFlow Flow, string DeviceId, string Name, string? ReplacementName = null);

    /// <summary>
    /// Turns "the list of devices / the defaults are now like this" into the announcements the island makes. Pure: it
    /// remembers the last snapshot and reports only what changed. The first snapshot only primes it (no start-up noise),
    /// and a rescan that finds the same devices reports nothing.
    /// </summary>
    public sealed class DeviceChangeDetector
    {
        private readonly Dictionary<string, (string Name, EDataFlow Flow)> _known = new(StringComparer.OrdinalIgnoreCase);
        private string? _renderDefault, _captureDefault;
        private bool _primed;

        public static string NameOf(AudioDeviceInfo d) =>
            !string.IsNullOrWhiteSpace(d.CustomAlias) ? d.CustomAlias
            : !string.IsNullOrWhiteSpace(d.DisplayName) ? d.DisplayName : d.Name;

        public IReadOnlyList<DeviceChange> Update(IReadOnlyList<AudioDeviceInfo> active, string? renderDefaultId, string? captureDefaultId)
        {
            var changes = new List<DeviceChange>();
            var now = active.ToDictionary(d => d.Id, d => (Name: NameOf(d), Flow: d.DataFlow), StringComparer.OrdinalIgnoreCase);
            string? NameFor(string? id) => id != null && now.TryGetValue(id, out var v) ? v.Name : null;

            if (_primed)
            {
                bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
                var removedDefaultFlows = new HashSet<EDataFlow>();

                // A device that was the default and is gone: say where Windows moved the sound.
                foreach (var gone in _known.Where(k => !now.ContainsKey(k.Key)))
                {
                    bool wasDefault = gone.Value.Flow == EDataFlow.eRender ? Same(gone.Key, _renderDefault) : Same(gone.Key, _captureDefault);
                    if (!wasDefault) continue;
                    string? replacement = NameFor(gone.Value.Flow == EDataFlow.eRender ? renderDefaultId : captureDefaultId);
                    changes.Add(new DeviceChange(DeviceChangeKind.UnpluggedWasDefault, gone.Value.Flow, gone.Key, gone.Value.Name, replacement));
                    removedDefaultFlows.Add(gone.Value.Flow);
                }

                // A new device. If Windows already switched to it, the default announcement says everything.
                foreach (var added in now.Where(n => !_known.ContainsKey(n.Key)))
                {
                    bool isDefaultNow = added.Value.Flow == EDataFlow.eRender ? Same(added.Key, renderDefaultId) : Same(added.Key, captureDefaultId);
                    if (!isDefaultNow) changes.Add(new DeviceChange(DeviceChangeKind.Plugged, added.Value.Flow, added.Key, added.Value.Name));
                }

                if (!Same(renderDefaultId, _renderDefault) && renderDefaultId != null && !removedDefaultFlows.Contains(EDataFlow.eRender))
                    changes.Add(new DeviceChange(DeviceChangeKind.DefaultChanged, EDataFlow.eRender, renderDefaultId, NameFor(renderDefaultId) ?? ""));
                if (!Same(captureDefaultId, _captureDefault) && captureDefaultId != null && !removedDefaultFlows.Contains(EDataFlow.eCapture))
                    changes.Add(new DeviceChange(DeviceChangeKind.DefaultChanged, EDataFlow.eCapture, captureDefaultId, NameFor(captureDefaultId) ?? ""));
            }

            _known.Clear();
            foreach (var n in now) _known[n.Key] = n.Value;
            _renderDefault = renderDefaultId;
            _captureDefault = captureDefaultId;
            _primed = true;
            return changes;
        }
    }
}
