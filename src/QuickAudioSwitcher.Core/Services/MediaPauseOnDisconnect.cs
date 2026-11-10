using System;
using System.Collections.Generic;
using System.Linq;
using QuickAudioSwitcher.Core.Interop;

namespace QuickAudioSwitcher.Core.Services
{
    /// <summary>
    /// Pro: when the playback device that was in use disappears (headphones unplugged, Bluetooth headphones switched off)
    /// pause whatever media is playing, so it does not suddenly blare out of the speakers.
    ///
    /// Switching to another device by hand never triggers it — only a device that is no longer active does.
    /// </summary>
    public sealed class MediaPauseOnDisconnect : IDisposable
    {
        private readonly IAudioDeviceService _devices;
        private readonly SettingsManager _settingsManager;
        private readonly ILicenseService? _license;
        private readonly Action _pauseMedia;
        private readonly Action<Action> _dispatch;
        private readonly object _lock = new();

        private string? _lastDefaultId;
        private bool _started;

        /// <summary>Raised after the pause request was issued (the UI can tell the user why the music stopped).</summary>
        public event EventHandler? Paused;

        public MediaPauseOnDisconnect(IAudioDeviceService devices, SettingsManager settingsManager,
            Action pauseMedia, ILicenseService? license = null, Action<Action>? dispatch = null)
        {
            _devices = devices ?? throw new ArgumentNullException(nameof(devices));
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
            _pauseMedia = pauseMedia ?? throw new ArgumentNullException(nameof(pauseMedia));
            _license = license;
            _dispatch = dispatch ?? (a => a());
        }

        public bool IsEnabled =>
            _settingsManager.CurrentSettings.Devices.PauseMediaOnOutputDisconnect && (_license == null || _license.IsPro);

        public void Start()
        {
            lock (_lock)
            {
                if (_started) return;
                _started = true;
                _lastDefaultId = _devices.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia)?.Id;
            }
            _devices.DevicesChanged += OnChanged;
            _devices.DefaultDeviceChanged += OnDefaultChanged;
        }

        private void OnChanged(object? sender, EventArgs e) => _dispatch(Evaluate);
        private void OnDefaultChanged(object? sender, (string DeviceId, ERole Role) e) => _dispatch(Evaluate);

        /// <summary>
        /// Compares the device that was the default with the devices that are active now. Windows often announces the
        /// new default before the removal, so the check runs for both events and always refreshes the remembered default.
        /// Public for tests.
        /// </summary>
        public void Evaluate()
        {
            bool gone;
            lock (_lock)
            {
                var active = new HashSet<string>(
                    _devices.GetActiveDevices(EDataFlow.eRender).Select(d => d.Id), StringComparer.OrdinalIgnoreCase);
                gone = _lastDefaultId != null && !active.Contains(_lastDefaultId);
                _lastDefaultId = _devices.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia)?.Id;
            }

            if (!gone || !IsEnabled) return;
            try
            {
                _pauseMedia();
                Paused?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogError("[MediaPause] Pause request failed", ex);
            }
        }

        public void Dispose()
        {
            _devices.DevicesChanged -= OnChanged;
            _devices.DefaultDeviceChanged -= OnDefaultChanged;
        }
    }
}
