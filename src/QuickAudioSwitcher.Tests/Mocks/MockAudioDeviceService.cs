using System;
using System.Collections.Generic;
using System.Linq;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;

namespace QuickAudioSwitcher.Tests.Mocks
{
    public class MockAudioDeviceService : IAudioDeviceService
    {
        private readonly object _syncLock = new();
        private readonly Dictionary<string, AudioDeviceInfo> _devices = new(StringComparer.OrdinalIgnoreCase);
        private string? _defaultRenderConsoleId;
        private string? _defaultRenderCommsId;
        private string? _defaultCaptureConsoleId;

        public event EventHandler? DevicesChanged;
        public event EventHandler<(string DeviceId, float Volume, bool IsMuted)>? DeviceVolumeChanged;
        public event EventHandler<(string DeviceId, ERole Role)>? DefaultDeviceChanged;

        public void AddDevice(AudioDeviceInfo device)
        {
            lock (_syncLock)
            {
                _devices[device.Id] = device;
                if (device.IsDefaultConsole && device.DataFlow == EDataFlow.eRender) _defaultRenderConsoleId = device.Id;
                if (device.IsDefaultCommunications && device.DataFlow == EDataFlow.eRender) _defaultRenderCommsId = device.Id;
                if (device.IsDefaultConsole && device.DataFlow == EDataFlow.eCapture) _defaultCaptureConsoleId = device.Id;
            }
            DevicesChanged?.Invoke(this, EventArgs.Empty);
        }

        public void RemoveDevice(string deviceId)
        {
            bool removed;
            lock (_syncLock)
            {
                removed = _devices.Remove(deviceId);
                if (string.Equals(_defaultRenderConsoleId, deviceId, StringComparison.OrdinalIgnoreCase)) _defaultRenderConsoleId = null;
                if (string.Equals(_defaultRenderCommsId, deviceId, StringComparison.OrdinalIgnoreCase)) _defaultRenderCommsId = null;
                if (string.Equals(_defaultCaptureConsoleId, deviceId, StringComparison.OrdinalIgnoreCase)) _defaultCaptureConsoleId = null;
            }
            if (removed)
            {
                DevicesChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public IReadOnlyList<AudioDeviceInfo> GetActiveDevices(EDataFlow dataFlow)
        {
            List<AudioDeviceInfo> activeList;
            lock (_syncLock)
            {
                activeList = _devices.Values
                    .Where(d => (dataFlow == EDataFlow.eAll || d.DataFlow == dataFlow) && d.State == DeviceState.Active)
                    .ToList();
            }

            // EC-10: Disambiguate duplicate friendly names
            var nameCounts = activeList.GroupBy(x => x.Name).ToDictionary(g => g.Key, g => g.Count());
            var nameTracker = new Dictionary<string, int>();
            var disambiguated = new List<AudioDeviceInfo>(activeList.Count);

            foreach (var item in activeList)
            {
                string displayName;
                if (!string.IsNullOrWhiteSpace(item.CustomAlias))
                {
                    displayName = item.CustomAlias;
                }
                else if (nameCounts.TryGetValue(item.Name, out int cnt) && cnt > 1)
                {
                    int currentIdx = nameTracker.GetValueOrDefault(item.Name, 0) + 1;
                    nameTracker[item.Name] = currentIdx;
                    displayName = $"{item.Name} ({currentIdx})";
                }
                else
                {
                    displayName = item.DisplayName ?? item.Name;
                }

                disambiguated.Add(item with { DisplayName = displayName });
            }

            return disambiguated;
        }

        public AudioDeviceInfo? GetDefaultDevice(EDataFlow dataFlow, ERole role = ERole.eMultimedia)
        {
            lock (_syncLock)
            {
                string? targetId = (dataFlow, role) switch
                {
                    (EDataFlow.eRender, ERole.eCommunications) => _defaultRenderCommsId ?? _defaultRenderConsoleId,
                    (EDataFlow.eRender, _) => _defaultRenderConsoleId,
                    (EDataFlow.eCapture, _) => _defaultCaptureConsoleId,
                    _ => null
                };

                if (targetId != null && _devices.TryGetValue(targetId, out var targetDev))
                {
                    return targetDev;
                }

                return _devices.Values.FirstOrDefault(d => d.DataFlow == dataFlow && d.State == DeviceState.Active);
            }
        }

        private DateTime _lastDefaultSetByApp = DateTime.MinValue;
        public DateTime LastDefaultSetByAppUtc => _lastDefaultSetByApp;

        /// <summary>Windows or a driver changes the default on its own (the app did not ask for it).</summary>
        public void SimulateExternalDefaultChange(string deviceId)
        {
            lock (_syncLock)
            {
                if (!_devices.TryGetValue(deviceId, out var device)) throw new InvalidOperationException($"Device not found: {deviceId}");
                if (device.DataFlow == EDataFlow.eRender) _defaultRenderConsoleId = deviceId; else _defaultCaptureConsoleId = deviceId;
            }
            DefaultDeviceChanged?.Invoke(this, (deviceId, ERole.eMultimedia));
        }

        public void SetDefaultDevice(string deviceId, ERole role = ERole.eMultimedia)
        {
            _lastDefaultSetByApp = DateTime.UtcNow;
            lock (_syncLock)
            {
                if (!_devices.TryGetValue(deviceId, out var device))
                {
                    throw new InvalidOperationException($"Device not found: {deviceId}");
                }

                if (device.DataFlow == EDataFlow.eRender)
                {
                    if (role == ERole.eCommunications) _defaultRenderCommsId = deviceId;
                    else _defaultRenderConsoleId = deviceId;
                }
                else
                {
                    _defaultCaptureConsoleId = deviceId;
                }
            }

            DefaultDeviceChanged?.Invoke(this, (deviceId, role));
        }

        public void SetMasterVolume(string deviceId, float volumeLinear)
        {
            float clamped = Math.Clamp(volumeLinear, 0.0f, 1.0f);
            AudioDeviceInfo? old = null;

            lock (_syncLock)
            {
                if (_devices.TryGetValue(deviceId, out var dev))
                {
                    old = dev;
                    _devices[deviceId] = dev with { MasterVolume = clamped };
                }
            }

            if (old != null)
            {
                DeviceVolumeChanged?.Invoke(this, (deviceId, clamped, old.IsMuted));
            }
        }

        public void SetMasterMute(string deviceId, bool isMuted)
        {
            AudioDeviceInfo? old = null;

            lock (_syncLock)
            {
                if (_devices.TryGetValue(deviceId, out var dev))
                {
                    old = dev;
                    _devices[deviceId] = dev with { IsMuted = isMuted };
                }
            }

            if (old != null)
            {
                DeviceVolumeChanged?.Invoke(this, (deviceId, old.MasterVolume, isMuted));
            }
        }

        public bool ToggleMasterMute(string deviceId)
        {
            AudioDeviceInfo? dev = null;
            bool newMute = false;

            lock (_syncLock)
            {
                if (_devices.TryGetValue(deviceId, out dev))
                {
                    newMute = !dev.IsMuted;
                    _devices[deviceId] = dev with { IsMuted = newMute };
                }
            }

            if (dev != null)
            {
                DeviceVolumeChanged?.Invoke(this, (deviceId, dev.MasterVolume, newMute));
            }
            return newMute;
        }

        public bool ToggleDefaultMicMute()
        {
            string? micId = null;
            lock (_syncLock)
            {
                var mic = (_defaultCaptureConsoleId != null && _devices.TryGetValue(_defaultCaptureConsoleId, out var d))
                    ? d
                    : _devices.Values.FirstOrDefault(dev => dev.DataFlow == EDataFlow.eCapture && dev.State == DeviceState.Active);
                micId = mic?.Id;
            }

            if (micId != null)
            {
                return ToggleMasterMute(micId);
            }
            return false;
        }

        public void SetDeviceAlias(string deviceId, string? alias)
        {
            bool updated = false;
            lock (_syncLock)
            {
                if (_devices.TryGetValue(deviceId, out var dev))
                {
                    _devices[deviceId] = dev with { CustomAlias = alias, DisplayName = alias ?? dev.Name };
                    updated = true;
                }
            }

            if (updated)
            {
                DevicesChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public void SetDeviceHidden(string deviceId, bool isHidden)
        {
            bool updated = false;
            lock (_syncLock)
            {
                if (_devices.TryGetValue(deviceId, out var dev))
                {
                    _devices[deviceId] = dev with { IsHidden = isHidden };
                    updated = true;
                }
            }

            if (updated)
            {
                DevicesChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        private readonly Dictionary<string, float> _devicePeaks = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, float> _stereoBalances = new(StringComparer.OrdinalIgnoreCase);
        public void SetDevicePeak(string deviceId, float peak) => _devicePeaks[deviceId] = peak;
        public float GetDevicePeak(string deviceId) => _devicePeaks.TryGetValue(deviceId, out var p) ? p : 0f;

        public float GetStereoBalance(string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId)) return 0f;
            lock (_syncLock)
            {
                return _stereoBalances.TryGetValue(deviceId, out var balance) ? balance : 0f;
            }
        }

        public void SetStereoBalance(string deviceId, float balance)
        {
            if (string.IsNullOrEmpty(deviceId)) return;
            float clamped = float.IsNaN(balance) ? 0f : Math.Clamp(balance, -1f, 1f);
            lock (_syncLock)
            {
                _stereoBalances[deviceId] = clamped;
            }
        }

        public void Dispose() { }
    }
}
