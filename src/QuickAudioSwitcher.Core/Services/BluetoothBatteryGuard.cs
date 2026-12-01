using System;
using System.Linq;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services
{
    /// <summary>
    /// Pro Bluetooth Battery Guard: monitors the active default Bluetooth playback device and fires
    /// <see cref="LowBatteryDetected"/> once per discharge cycle when battery drops to or below the configured
    /// threshold, proposing a non-Bluetooth speaker fallback for 1-click switching.
    /// </summary>
    public sealed class BluetoothBatteryGuard : IDisposable
    {
        private const int HysteresisResetMarginPercent = 5;

        private readonly IAudioDeviceService _deviceService;
        private readonly SettingsManager _settingsManager;
        private readonly ILicenseService? _licenseService;
        private readonly object _sync = new();

        private string? _alertedDeviceId;
        private bool _disposed;

        public event EventHandler<(AudioDeviceInfo Device, AudioDeviceInfo? FallbackSpeaker)>? LowBatteryDetected;

        public bool IsPro => _licenseService == null || _licenseService.IsPro;

        public BluetoothBatteryGuard(
            IAudioDeviceService deviceService,
            SettingsManager settingsManager,
            ILicenseService? licenseService = null)
        {
            _deviceService = deviceService ?? throw new ArgumentNullException(nameof(deviceService));
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
            _licenseService = licenseService;

            _deviceService.DevicesChanged += OnDevicesChanged;
            _deviceService.DefaultDeviceChanged += OnDefaultDeviceChanged;
        }

        private void OnDevicesChanged(object? sender, EventArgs e) => CheckNow();

        private void OnDefaultDeviceChanged(object? sender, (string DeviceId, ERole Role) e) => CheckNow();

        /// <summary>
        /// Evaluates the current default playback Bluetooth device immediately and raises
        /// <see cref="LowBatteryDetected"/> if battery is at or below threshold (once per discharge cycle).
        /// </summary>
        public void CheckNow()
        {
            if (_disposed) return;

            var settings = _settingsManager.CurrentSettings.Devices;
            if (!IsPro || !settings.BluetoothLowBatteryAlertEnabled)
            {
                return;
            }

            AudioDeviceInfo? current;
            try
            {
                current = _deviceService.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia);
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogSwallowed(ex);
                return;
            }

            if (current == null || !current.IsBluetooth || !current.BatteryLevelPercent.HasValue)
            {
                lock (_sync)
                {
                    if (current == null || !string.Equals(current.Id, _alertedDeviceId, StringComparison.OrdinalIgnoreCase))
                    {
                        _alertedDeviceId = null;
                    }
                }
                return;
            }

            int battery = current.BatteryLevelPercent.Value;
            int threshold = Math.Clamp(settings.BluetoothLowBatteryThresholdPercent, 1, 99);

            lock (_sync)
            {
                if (_alertedDeviceId != null && !string.Equals(_alertedDeviceId, current.Id, StringComparison.OrdinalIgnoreCase))
                {
                    _alertedDeviceId = null;
                }

                if (battery > threshold + HysteresisResetMarginPercent)
                {
                    if (string.Equals(_alertedDeviceId, current.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        _alertedDeviceId = null;
                    }
                    return;
                }

                if (battery > threshold)
                {
                    return;
                }

                if (string.Equals(_alertedDeviceId, current.Id, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                _alertedDeviceId = current.Id;
            }

            AudioDeviceInfo? fallback = null;
            try
            {
                fallback = _deviceService
                    .GetActiveDevices(EDataFlow.eRender)
                    .Where(d => !d.IsBluetooth && !d.IsHidden && !string.Equals(d.Id, current.Id, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(IsSpeakerLike)
                    .FirstOrDefault();
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogSwallowed(ex);
            }

            LowBatteryDetected?.Invoke(this, (current, fallback));
        }

        private static bool IsSpeakerLike(AudioDeviceInfo device)
        {
            if (string.Equals(device.CustomIcon, "Speaker", StringComparison.OrdinalIgnoreCase))
                return true;

            string text = $"{device.DisplayName} {device.Name}";
            return text.Contains("speaker", StringComparison.OrdinalIgnoreCase)
                || text.Contains("realtek", StringComparison.OrdinalIgnoreCase)
                || text.Contains("loa", StringComparison.OrdinalIgnoreCase);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _deviceService.DevicesChanged -= OnDevicesChanged;
            _deviceService.DefaultDeviceChanged -= OnDefaultDeviceChanged;
        }
    }
}
