using System;
using System.Collections.Generic;
using System.Linq;
using QuickAudioSwitcher.Core.Interop;

namespace QuickAudioSwitcher.Tests.Mocks
{
    public class MockAudioPolicyConfigWrapper : IAudioPolicyConfigWrapper
    {
        public const string IID_WIN10_1803 = "2A59116D-6C4F-45E0-A74F-707E3F32BB9E";
        public const string IID_WIN10_21H2_WIN11_22000 = "ab21acdc-e1c1-4532-8431-5079a2648324";
        public const string IID_WIN11_22631 = "c8adbd64-e71e-48a0-a4de-185c395da317";

        private readonly object _lock = new();
        private readonly Dictionary<(uint Pid, ERole Role), string> _routes = new();
        private readonly List<(string Operation, uint Pid, string? DeviceId, ERole Role, DateTime Timestamp)> _callHistory = new();

        public bool IsSupported { get; set; } = true;
        public int SimulatedHResult { get; set; } = 0; // 0 = S_OK
        public bool SimulateDeviceInvalidatedOnSet { get; set; } = false;
        public bool IsDisposed { get; private set; }

        public string CurrentIid { get; set; } = IID_WIN11_22631;
        public int CurrentBuildNumber { get; set; } = 22631;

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

        public IReadOnlyList<(string Operation, uint Pid, string? DeviceId, ERole Role, DateTime Timestamp)> CallHistory
        {
            get { lock (_lock) return _callHistory.ToList(); }
        }

        public IReadOnlyDictionary<(uint Pid, ERole Role), string> ActiveRoutes
        {
            get { lock (_lock) return new Dictionary<(uint Pid, ERole Role), string>(_routes); }
        }

        public int SetPersistedDefaultAudioEndpoint(uint processId, string? deviceId, ERole role = ERole.eMultimedia)
        {
            return SetPersistedDefaultAudioEndpoint(processId, deviceId, role, EDataFlow.eRender);
        }

        public int SetPersistedDefaultAudioEndpoint(uint processId, string? deviceId, ERole role, EDataFlow flow)
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(MockAudioPolicyConfigWrapper));
            if (!IsSupported) return AudioHResults.E_NOTIMPL;
            if (SimulateDeviceInvalidatedOnSet) return AudioHResults.AUDCLNT_E_DEVICE_INVALIDATED;
            if (SimulatedHResult != 0) return SimulatedHResult;
            if (processId == 0) return AudioHResults.E_INVALIDARG;

            lock (_lock)
            {
                if (string.IsNullOrEmpty(deviceId))
                {
                    _routes.Remove((processId, role));
                    _callHistory.Add(("Clear", processId, null, role, DateTime.UtcNow));
                }
                else
                {
                    _routes[(processId, role)] = deviceId;
                    _callHistory.Add(("Set", processId, deviceId, role, DateTime.UtcNow));
                }
            }
            return AudioHResults.S_OK;
        }

        public int ClearPersistedDefaultAudioEndpoint(uint processId, ERole role = ERole.eMultimedia)
        {
            return ClearPersistedDefaultAudioEndpoint(processId, role, EDataFlow.eRender);
        }

        public int ClearPersistedDefaultAudioEndpoint(uint processId, ERole role, EDataFlow flow)
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(MockAudioPolicyConfigWrapper));
            if (!IsSupported) return AudioHResults.E_NOTIMPL;
            if (SimulatedHResult != 0) return SimulatedHResult;
            if (processId == 0) return AudioHResults.E_INVALIDARG;

            lock (_lock)
            {
                _routes.Remove((processId, role));
                _callHistory.Add(("Clear", processId, null, role, DateTime.UtcNow));
            }
            return AudioHResults.S_OK;
        }

        public string? GetPersistedDefaultAudioEndpoint(uint processId, ERole role = ERole.eMultimedia)
        {
            return GetPersistedDefaultAudioEndpoint(processId, role, EDataFlow.eRender);
        }

        public string? GetPersistedDefaultAudioEndpoint(uint processId, ERole role, EDataFlow flow)
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(MockAudioPolicyConfigWrapper));
            if (!IsSupported) return null;
            if (processId == 0) return null;

            lock (_lock)
            {
                return _routes.TryGetValue((processId, role), out var devId) ? devId : null;
            }
        }

        public int ClearAllPersistedDefaultAudioEndpoints()
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(MockAudioPolicyConfigWrapper));
            if (!IsSupported) return AudioHResults.E_NOTIMPL;

            lock (_lock)
            {
                _routes.Clear();
                _callHistory.Add(("ClearAll", 0, null, ERole.eMultimedia, DateTime.UtcNow));
            }
            return AudioHResults.S_OK;
        }

        public void Dispose()
        {
            IsDisposed = true;
        }

        public void Reset()
        {
            lock (_lock)
            {
                _routes.Clear();
                _callHistory.Clear();
                IsSupported = true;
                SimulatedHResult = 0;
                SimulateDeviceInvalidatedOnSet = false;
                IsDisposed = false;
            }
        }
    }
}
