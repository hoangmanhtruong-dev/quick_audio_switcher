using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Tests.E2E.Simulators
{
    public class MockAudioPolicyConfigWrapper : IAudioPolicyConfigWrapper
    {
        public const string IID_WIN10_1803 = "2A59116D-6C4F-45E0-A74F-707E3F32BB9E";
        public const string IID_WIN10_21H2_WIN11_22000 = "ab21acdc-e1c1-4532-8431-5079a2648324";
        public const string IID_WIN11_22631 = "c8adbd64-e71e-48a0-a4de-185c395da317";
        public const int E_NOTIMPL = unchecked((int)0x80004001);

        private readonly ConcurrentDictionary<(uint Pid, ERole Role), string> _routingTable = new();
        public bool IsDisposed { get; private set; }
        public bool IsSupported { get; }
        public string CurrentIid { get; }
        public int CurrentBuildNumber { get; }

        public MockAudioPolicyConfigWrapper(int buildNumber = 22631)
        {
            CurrentBuildNumber = buildNumber;
            if (buildNumber >= 22631)
            {
                IsSupported = true;
                CurrentIid = IID_WIN11_22631;
            }
            else if (buildNumber >= 19045 || (buildNumber >= 22000 && buildNumber <= 22621))
            {
                IsSupported = true;
                CurrentIid = IID_WIN10_21H2_WIN11_22000;
            }
            else if (buildNumber >= 17134 && buildNumber <= 19044)
            {
                IsSupported = true;
                CurrentIid = IID_WIN10_1803;
            }
            else
            {
                IsSupported = false;
                CurrentIid = string.Empty;
            }
        }

        public int SetPersistedDefaultAudioEndpoint(uint processId, string deviceId, ERole role = ERole.eMultimedia)
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(MockAudioPolicyConfigWrapper));
            if (!IsSupported) return E_NOTIMPL;
            if (processId == 0) return AudioHResults.E_INVALIDARG;

            _routingTable[(processId, role)] = deviceId ?? string.Empty;
            return AudioHResults.S_OK;
        }

        public int ClearPersistedDefaultAudioEndpoint(uint processId, ERole role = ERole.eMultimedia)
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(MockAudioPolicyConfigWrapper));
            if (!IsSupported) return E_NOTIMPL;
            if (processId == 0) return AudioHResults.E_INVALIDARG;

            _routingTable.TryRemove((processId, role), out _);
            return AudioHResults.S_OK;
        }

        public string? GetPersistedDefaultAudioEndpoint(uint processId, ERole role = ERole.eMultimedia)
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(MockAudioPolicyConfigWrapper));
            if (!IsSupported) return null;

            return _routingTable.TryGetValue((processId, role), out var deviceId) ? deviceId : null;
        }

        public void Dispose()
        {
            IsDisposed = true;
            _routingTable.Clear();
        }
    }

    public class SimulatedAudioRoutingService : IAudioRoutingService
    {
        private readonly IAudioPolicyConfigWrapper _policyConfig;
        private readonly ConcurrentDictionary<string, List<uint>> _processGroups = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<uint, string> _pidToProcessName = new();
        private readonly ConcurrentDictionary<string, string> _configuredRoutes = new(StringComparer.OrdinalIgnoreCase);
        private readonly AppSettings _settings;

        public bool IsRoutingSupported => _policyConfig.IsSupported;

        public SimulatedAudioRoutingService(IAudioPolicyConfigWrapper policyConfig, AppSettings? settings = null)
        {
            _policyConfig = policyConfig;
            _settings = settings ?? new AppSettings();
        }

        public void RegisterProcess(uint pid, string processName, string? groupName = null)
        {
            _pidToProcessName[pid] = processName;
            string key = groupName ?? processName;
            _processGroups.AddOrUpdate(key,
                _ => [pid],
                (_, list) =>
                {
                    lock (list)
                    {
                        if (!list.Contains(pid)) list.Add(pid);
                    }
                    return list;
                });
        }

        public void UnregisterProcess(uint pid)
        {
            if (_pidToProcessName.TryRemove(pid, out var procName))
            {
                foreach (var kvp in _processGroups)
                {
                    lock (kvp.Value)
                    {
                        kvp.Value.Remove(pid);
                    }
                }
            }
        }

        public void RouteProcess(string processNameOrGroup, string deviceId)
        {
            if (!IsRoutingSupported) return;
            _configuredRoutes[processNameOrGroup] = deviceId;

            // Apply to all associated worker PIDs
            if (_processGroups.TryGetValue(processNameOrGroup, out var pids))
            {
                lock (pids)
                {
                    foreach (var pid in pids)
                    {
                        _policyConfig.SetPersistedDefaultAudioEndpoint(pid, deviceId);
                    }
                }
            }

            // Persist to PerAppMemory
            int currentVolume = _settings.PerAppMemory.TryGetValue(processNameOrGroup, out var mem) 
                ? mem.LastVolumePercent : 100;
            _settings.PerAppMemory[processNameOrGroup] = new AppMemoryEntry(currentVolume, deviceId);
        }

        public void RouteProcessId(uint processId, string deviceId)
        {
            if (!IsRoutingSupported) return;
            _policyConfig.SetPersistedDefaultAudioEndpoint(processId, deviceId);
            if (_pidToProcessName.TryGetValue(processId, out var procName))
            {
                _configuredRoutes[procName] = deviceId;
            }
        }

        public void UnrouteProcess(string processNameOrGroup)
        {
            if (!IsRoutingSupported) return;
            _configuredRoutes.TryRemove(processNameOrGroup, out _);

            if (_processGroups.TryGetValue(processNameOrGroup, out var pids))
            {
                lock (pids)
                {
                    foreach (var pid in pids)
                    {
                        _policyConfig.ClearPersistedDefaultAudioEndpoint(pid);
                    }
                }
            }

            if (_settings.PerAppMemory.TryGetValue(processNameOrGroup, out var mem))
            {
                _settings.PerAppMemory[processNameOrGroup] = new AppMemoryEntry(mem.LastVolumePercent, string.Empty);
            }
        }

        public void UnrouteProcessId(uint processId)
        {
            if (!IsRoutingSupported) return;
            _policyConfig.ClearPersistedDefaultAudioEndpoint(processId);
        }

        public string? GetProcessRoute(string processNameOrGroup)
        {
            if (_configuredRoutes.TryGetValue(processNameOrGroup, out var devId))
            {
                return devId;
            }
            if (_settings.PerAppMemory.TryGetValue(processNameOrGroup, out var mem) && !string.IsNullOrEmpty(mem.PreferredRenderDeviceId))
            {
                return mem.PreferredRenderDeviceId;
            }
            return null;
        }

        public string? GetProcessIdRoute(uint processId)
        {
            return _policyConfig.GetPersistedDefaultAudioEndpoint(processId);
        }

        public void ClearAllRoutes()
        {
            foreach (var kvp in _configuredRoutes)
            {
                UnrouteProcess(kvp.Key);
            }
            _configuredRoutes.Clear();
        }

        public IReadOnlyList<uint> GetAggregatedPids(string processNameOrGroup)
        {
            if (_processGroups.TryGetValue(processNameOrGroup, out var pids))
            {
                lock (pids)
                {
                    return pids.ToList();
                }
            }
            return Array.Empty<uint>();
        }
    }
}
