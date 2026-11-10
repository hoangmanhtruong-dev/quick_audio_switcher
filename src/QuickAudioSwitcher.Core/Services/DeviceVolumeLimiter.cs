using System;
using System.Collections.Generic;
using System.Linq;
using QuickAudioSwitcher.Core.Interop;

namespace QuickAudioSwitcher.Core.Services
{
    /// <summary>
    /// Pro: a maximum volume per playback device ("headphones never above 60%"), like the safe-listening limit on a phone.
    /// Whoever raises the volume past it (the slider, the Windows keys, an app, a Bluetooth device that resets to 100%),
    /// it is brought back to the limit right away. Devices without a limit are never touched.
    /// </summary>
    public sealed class DeviceVolumeLimiter : IDisposable
    {
        private readonly IAudioDeviceService _devices;
        private readonly SettingsManager _settingsManager;
        private readonly ILicenseService? _license;
        private bool _started;

        /// <summary>Raised after a volume was clamped (deviceId, from, to).</summary>
        public event EventHandler<(string DeviceId, float From, float To)>? Limited;

        public DeviceVolumeLimiter(IAudioDeviceService devices, SettingsManager settingsManager, ILicenseService? license = null)
        {
            _devices = devices ?? throw new ArgumentNullException(nameof(devices));
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
            _license = license;
        }

        public bool IsEnabled => _license == null || _license.IsPro;

        /// <summary>The limit of a device as 0..1, or null when it has none.</summary>
        public float? GetLimit(string deviceId)
        {
            var caps = _settingsManager.CurrentSettings.Devices.DeviceVolumeCaps;
            foreach (var pair in caps)
            {
                if (string.Equals(pair.Key, deviceId, StringComparison.OrdinalIgnoreCase) && pair.Value is >= 1 and < 100)
                    return pair.Value / 100f;
            }
            return null;
        }

        public void Start()
        {
            if (_started) return;
            _started = true;
            _devices.DeviceVolumeChanged += OnVolumeChanged;
            _devices.DevicesChanged += OnDevicesChanged;
            _devices.DefaultDeviceChanged += OnDefaultChanged;
            _settingsManager.SettingsChanged += OnSettingsChanged;
            EnforceAll();
        }

        private void OnDevicesChanged(object? sender, EventArgs e) => EnforceAll();
        private void OnDefaultChanged(object? sender, (string DeviceId, ERole Role) e) => EnforceAll();
        private void OnSettingsChanged(object? sender, Models.AppSettings e) => EnforceAll();

        private void OnVolumeChanged(object? sender, (string DeviceId, float Volume, bool IsMuted) e)
        {
            if (!IsEnabled) return;
            float? limit = GetLimit(e.DeviceId);
            if (limit == null || e.Volume <= limit.Value + 0.005f) return;
            Clamp(e.DeviceId, e.Volume, limit.Value);
        }

        /// <summary>Clamps every limited playback device that is above its limit. Public for tests.</summary>
        public void EnforceAll()
        {
            if (!IsEnabled) return;
            try
            {
                var caps = _settingsManager.CurrentSettings.Devices.DeviceVolumeCaps;
                if (caps.Count == 0) return;
                foreach (var dev in _devices.GetActiveDevices(EDataFlow.eRender))
                {
                    float? limit = GetLimit(dev.Id);
                    if (limit != null && dev.MasterVolume > limit.Value + 0.005f) Clamp(dev.Id, dev.MasterVolume, limit.Value);
                }
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogError("[VolumeLimiter] Enforce failed", ex);
            }
        }

        private void Clamp(string deviceId, float from, float to)
        {
            try
            {
                _devices.SetMasterVolume(deviceId, to);
                Limited?.Invoke(this, (deviceId, from, to));
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogError("[VolumeLimiter] Clamp failed", ex);
            }
        }

        public void Dispose()
        {
            _devices.DeviceVolumeChanged -= OnVolumeChanged;
            _devices.DevicesChanged -= OnDevicesChanged;
            _devices.DefaultDeviceChanged -= OnDefaultChanged;
            _settingsManager.SettingsChanged -= OnSettingsChanged;
        }
    }
}
