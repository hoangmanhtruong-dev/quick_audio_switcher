using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Interop;

namespace QuickAudioSwitcher.Core.Services
{
    /// <summary>
    /// Pro: Windows already keeps one volume per playback device. What it does not protect you from is a Bluetooth or USB
    /// device that comes back at 100% when it reconnects. This remembers the volume you had each device at and, if the
    /// device reappears LOUDER than that, puts it back down. It never raises a volume.
    ///
    /// Remembering is passive and always on. Changing a volume needs: the setting, Pro/trial, and the one-time notice
    /// having been shown (so nothing starts touching the user's volume without them knowing).
    /// </summary>
    public sealed class VolumeMemory : IDisposable
    {
        /// <summary>A device that is louder than remembered by more than this is brought down.</summary>
        public const float Margin = 0.03f;
        /// <summary>Volume reports this soon after a device appeared are the device's own reset, not the user.</summary>
        public static readonly TimeSpan ConnectGrace = TimeSpan.FromSeconds(4);

        private readonly IAudioDeviceService _devices;
        private readonly SettingsManager _settingsManager;
        private readonly ILicenseService? _license;
        private readonly Action<TimeSpan, Action> _schedule;
        private readonly Func<DateTime> _clock;
        private readonly object _lock = new();
        private readonly Dictionary<string, DateTime> _appearedAt = new(StringComparer.OrdinalIgnoreCase);
        private HashSet<string> _renderIds = new(StringComparer.OrdinalIgnoreCase);
        private Timer? _saveTimer;
        private bool _started;

        /// <summary>Raised after a volume was brought down (deviceId, from, to).</summary>
        public event EventHandler<(string DeviceId, float From, float To)>? Restored;

        public VolumeMemory(IAudioDeviceService devices, SettingsManager settingsManager, ILicenseService? license = null,
            Action<TimeSpan, Action>? schedule = null, Func<DateTime>? clock = null)
        {
            _devices = devices ?? throw new ArgumentNullException(nameof(devices));
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
            _license = license;
            _clock = clock ?? (() => DateTime.UtcNow);
            _schedule = schedule ?? ((delay, action) =>
                Task.Delay(delay).ContinueWith(_ => action(), TaskScheduler.Default));
        }

        /// <summary>True when the feature may change a device's volume.</summary>
        public bool CanRestore
        {
            get
            {
                var d = _settingsManager.CurrentSettings.Devices;
                return d.RememberVolumeOnReconnect && d.VolumeMemoryNoticeShown && (_license == null || _license.IsPro);
            }
        }

        public void Start()
        {
            lock (_lock)
            {
                if (_started) return;
                _started = true;
                _renderIds = ActiveRenderIds();
            }
            // Seed devices we have never seen so there is something to compare against after the first reconnect.
            foreach (var dev in _devices.GetActiveDevices(EDataFlow.eRender))
            {
                if (dev.MasterVolume > 0.005f && !_settingsManager.CurrentSettings.Devices.RememberedVolumes.ContainsKey(dev.Id))
                    Remember(dev.Id, dev.MasterVolume);
            }
            _devices.DevicesChanged += OnDevicesChanged;
            _devices.DeviceVolumeChanged += OnVolumeChanged;
        }

        private HashSet<string> ActiveRenderIds() =>
            new(_devices.GetActiveDevices(EDataFlow.eRender).Select(d => d.Id), StringComparer.OrdinalIgnoreCase);

        private void OnDevicesChanged(object? sender, EventArgs e) => Evaluate();

        /// <summary>Notices devices that (re)appeared and brings a too-loud one down. Public for tests.</summary>
        public void Evaluate()
        {
            List<string> appeared;
            lock (_lock)
            {
                var now = ActiveRenderIds();
                appeared = now.Where(id => !_renderIds.Contains(id)).ToList();
                _renderIds = now;
                var stamp = _clock();
                foreach (var id in appeared) _appearedAt[id] = stamp;
            }

            foreach (var id in appeared)
            {
                // Drivers often reset the level a moment AFTER the endpoint appears, so look again a little later too.
                string captured = id;
                RestoreIfLouder(captured);
                _schedule(TimeSpan.FromMilliseconds(600), () => RestoreIfLouder(captured));
                _schedule(TimeSpan.FromMilliseconds(2000), () => RestoreIfLouder(captured));
            }
        }

        /// <summary>Brings the device down to its remembered volume if it is louder. Never raises. Public for tests.</summary>
        public void RestoreIfLouder(string deviceId)
        {
            try
            {
                if (!CanRestore) return;
                var map = _settingsManager.CurrentSettings.Devices.RememberedVolumes;
                if (!map.TryGetValue(deviceId, out float remembered)) return;

                var dev = _devices.GetActiveDevices(EDataFlow.eRender)
                    .FirstOrDefault(d => string.Equals(d.Id, deviceId, StringComparison.OrdinalIgnoreCase));
                if (dev == null) return;
                if (dev.MasterVolume <= remembered + Margin) return;   // not louder: leave it alone

                float from = dev.MasterVolume;
                _devices.SetMasterVolume(deviceId, remembered);
                Restored?.Invoke(this, (deviceId, from, remembered));
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogError("[VolumeMemory] Restore failed", ex);
            }
        }

        private void OnVolumeChanged(object? sender, (string DeviceId, float Volume, bool IsMuted) e)
        {
            try
            {
                if (VolumeRampGuard.IsRamping(e.DeviceId)) return;              // the app is fading it, not the user
                lock (_lock)
                {
                    if (!_renderIds.Contains(e.DeviceId)) return;               // not a playback device (or not active)
                    if (_appearedAt.TryGetValue(e.DeviceId, out var at) && _clock() - at < ConnectGrace) return; // device's own reset
                }
                if (e.Volume <= 0.005f && !e.IsMuted) return;                   // a failed read is not a choice of the user

                var map = _settingsManager.CurrentSettings.Devices.RememberedVolumes;
                if (map.TryGetValue(e.DeviceId, out float old) && Math.Abs(old - e.Volume) < 0.005f) return;
                Remember(e.DeviceId, e.Volume);
                ScheduleSave();
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogSwallowed(ex);
            }
        }

        /// <summary>
        /// Volume reports arrive on COM callback threads while the settings are serialized on another one, so the
        /// dictionary is never edited in place: a changed copy replaces it.
        /// </summary>
        private void Remember(string deviceId, float volume)
        {
            lock (_lock)
            {
                var devices = _settingsManager.CurrentSettings.Devices;
                var copy = new Dictionary<string, float>(devices.RememberedVolumes, StringComparer.OrdinalIgnoreCase)
                {
                    [deviceId] = volume
                };
                devices.RememberedVolumes = copy;
            }
        }

        private void ScheduleSave()
        {
            lock (_lock)
            {
                _saveTimer?.Dispose();
                _saveTimer = new Timer(_ =>
                {
                    try { _ = _settingsManager.SaveSettingsAsync(_settingsManager.CurrentSettings); }
                    catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }
                }, null, TimeSpan.FromSeconds(3), Timeout.InfiniteTimeSpan);
            }
        }

        public void Dispose()
        {
            _devices.DevicesChanged -= OnDevicesChanged;
            _devices.DeviceVolumeChanged -= OnVolumeChanged;
            lock (_lock)
            {
                _saveTimer?.Dispose();
                _saveTimer = null;
            }
        }
    }
}
