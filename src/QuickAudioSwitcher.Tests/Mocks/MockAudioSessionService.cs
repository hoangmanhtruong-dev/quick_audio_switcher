using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;

namespace QuickAudioSwitcher.Tests.Mocks
{
    public class MockAudioSessionService : IAudioSessionService
    {
        private readonly ConcurrentDictionary<string, AudioSessionGroupInfo> _groups = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<int, string> _pidToGroupMap = new();
        private readonly ConcurrentDictionary<string, float> _pendingVolumeMap = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, HashSet<int>> _groupPidsMap = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<int, string> _registeredProcessNames = new();
        private readonly List<(string GroupKey, float Volume, DateTime Timestamp)> _volumeHistory = [];
        private readonly object _lock = new();

        public event EventHandler? SessionsChanged;
        public event EventHandler<(string GroupKey, float Volume, bool IsMuted)>? SessionVolumeChanged;
        private int _peakUsers;
        public bool IsPeakMonitoringActive { get; private set; }
        public bool? LastSetVolumeIsTransient { get; private set; }
        public int TransientVolumeCallsCount { get; private set; }

        public IReadOnlyList<(string GroupKey, float Volume, DateTime Timestamp)> VolumeHistory
        {
            get
            {
                lock (_lock)
                {
                    return _volumeHistory.ToList();
                }
            }
        }

        public void ClearVolumeHistory()
        {
            lock (_lock)
            {
                _volumeHistory.Clear();
            }
        }

        public void SetSessionPeakValue(string groupKey, float peak)
        {
            lock (_lock)
            {
                if (_groups.TryGetValue(groupKey, out var old))
                {
                    _groups[groupKey] = old with { PeakValue = Math.Clamp(peak, 0.0f, 1.0f) };
                }
            }
        }

        public IReadOnlyDictionary<string, float> PendingVolumeMap => _pendingVolumeMap;

        public void RegisterProcessName(int pid, string processName)
        {
            _registeredProcessNames[pid] = processName;
        }

        public void AddSession(string groupKey, int pid, string processName, float volume = 1.0f, bool isMuted = false)
        {
            // Edge Case 5: Inactive session pending volume consumption
            if (_pendingVolumeMap.TryRemove(processName, out float cachedVol))
            {
                volume = cachedVol;
            }

            lock (_lock)
            {
                if (!_groups.TryGetValue(groupKey, out var group))
                {
                    group = new AudioSessionGroupInfo(
                        GroupKey: groupKey,
                        PrimaryProcessId: pid,
                        ProcessName: processName,
                        DisplayName: processName,
                        IconPath: null,
                        Volume: volume,
                        IsMuted: isMuted,
                        PeakValue: 0.0f
                    );
                    _groups[groupKey] = group;
                    _groupPidsMap[groupKey] = new HashSet<int> { pid };
                }
                else
                {
                    _groupPidsMap.GetOrAdd(groupKey, _ => new HashSet<int>()).Add(pid);
                }

                _pidToGroupMap[pid] = groupKey;
            }

            SessionsChanged?.Invoke(this, EventArgs.Empty);
        }

        public IReadOnlyList<AudioSessionGroupInfo> GetActiveSessions() => _groups.Values.ToList();

        public AudioSessionGroupInfo? GetSessionByProcessId(int processId)
        {
            if (_pidToGroupMap.TryGetValue(processId, out string? groupKey) && _groups.TryGetValue(groupKey, out var group))
            {
                return group;
            }
            return null;
        }

        public void SetSessionVolume(string groupKey, float volumeLinear, bool isTransient = false)
        {
            float clamped = Math.Clamp(volumeLinear, 0.0f, 1.0f);
            AudioSessionGroupInfo? updatedGroup = null;

            lock (_lock)
            {
                LastSetVolumeIsTransient = isTransient;
                if (isTransient)
                {
                    TransientVolumeCallsCount++;
                }

                if (_groups.TryGetValue(groupKey, out var old))
                {
                    updatedGroup = old with { Volume = clamped };
                    _groups[groupKey] = updatedGroup;
                    _volumeHistory.Add((groupKey, clamped, DateTime.UtcNow));
                }
            }

            if (updatedGroup != null)
            {
                SessionVolumeChanged?.Invoke(this, (groupKey, clamped, updatedGroup.IsMuted));
            }
        }

        public void SetSessionMute(string groupKey, bool isMuted)
        {
            AudioSessionGroupInfo? updatedGroup = null;

            lock (_lock)
            {
                if (_groups.TryGetValue(groupKey, out var old))
                {
                    updatedGroup = old with { IsMuted = isMuted };
                    _groups[groupKey] = updatedGroup;
                }
            }

            if (updatedGroup != null)
            {
                SessionVolumeChanged?.Invoke(this, (groupKey, updatedGroup.Volume, isMuted));
            }
        }

        public void AdjustSessionVolumeByProcessId(int processId, float deltaPercent)
        {
            float deltaLinear = deltaPercent;
            var group = GetSessionByProcessId(processId);
            if (group != null)
            {
                SetSessionVolume(group.GroupKey, group.Volume + deltaLinear);
            }
            else
            {
                // Inactive session caching (Edge Case 5)
                string processKey = ResolveProcessName(processId);
                _pendingVolumeMap.AddOrUpdate(
                    processKey,
                    Math.Clamp(1.0f + deltaLinear, 0.0f, 1.0f),
                    (_, cur) => Math.Clamp(cur + deltaLinear, 0.0f, 1.0f)
                );
            }
        }

        private string ResolveProcessName(int pid)
        {
            if (_registeredProcessNames.TryGetValue(pid, out var registered))
            {
                return registered;
            }

            try
            {
                using var proc = Process.GetProcessById(pid);
                return proc.ProcessName.ToLowerInvariant();
            }
            catch
            {
                return $"process_{pid}";
            }
        }

        public void SimulateSessionCreated(string processName, int pid, float defaultVol = 1.0f)
        {
            AddSession(processName, pid, processName, defaultVol);
        }

        public void StartPeakMonitoring()
        {
            lock (_lock) { _peakUsers++; IsPeakMonitoringActive = true; }
        }

        public void StopPeakMonitoring()
        {
            lock (_lock)
            {
                if (_peakUsers > 0) _peakUsers--;
                IsPeakMonitoringActive = _peakUsers > 0;
            }
        }

        public void Dispose() { lock (_lock) { _peakUsers = 0; IsPeakMonitoringActive = false; } }
    }
}
