using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Interop;

namespace QuickAudioSwitcher.Core.Services
{
    /// <summary>
    /// Pro: "home" output device. When Windows or a driver (a Bluetooth headset that connects, a monitor that wakes
    /// up, a game controller) switches the default playback device to something else on its own, switch back to the
    /// pinned device.
    ///
    /// Changes made through Quick Audio Switcher (flyout, hotkeys, profiles, rules) are the user's own choice and are
    /// never undone. If something keeps fighting the pin, it backs off instead of looping.
    /// </summary>
    public sealed class DefaultDevicePin : IDisposable
    {
        /// <summary>A default change this soon after the app itself set one is treated as the app's own doing.</summary>
        public static readonly TimeSpan AppChangeGrace = TimeSpan.FromSeconds(2);
        /// <summary>Wait for Windows to settle (it often changes the default several times in a row).</summary>
        public static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(700);
        public const int MaxRevertsPerMinute = 5;

        private readonly IAudioDeviceService _devices;
        private readonly SettingsManager _settingsManager;
        private readonly ILicenseService? _license;
        private readonly Action<TimeSpan, Action> _schedule;
        private readonly Func<DateTime> _clock;
        private readonly object _lock = new();
        private readonly Queue<DateTime> _reverts = new();
        private DateTime _ourStamp = DateTime.MinValue;
        private bool _pinnedWasActive;
        private bool _started;

        /// <summary>Raised after the default was put back on the pinned device (pinnedId, replacedId).</summary>
        public event EventHandler<(string PinnedId, string? ReplacedId)>? Reverted;

        public DefaultDevicePin(IAudioDeviceService devices, SettingsManager settingsManager, ILicenseService? license = null,
            Action<TimeSpan, Action>? schedule = null, Func<DateTime>? clock = null)
        {
            _devices = devices ?? throw new ArgumentNullException(nameof(devices));
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
            _license = license;
            _clock = clock ?? (() => DateTime.UtcNow);
            _schedule = schedule ?? ((delay, action) => Task.Delay(delay).ContinueWith(_ => action(), TaskScheduler.Default));
        }

        public string? PinnedId
        {
            get
            {
                string? id = _settingsManager.CurrentSettings.Devices.PinnedPlaybackDeviceId;
                return string.IsNullOrWhiteSpace(id) ? null : id;
            }
        }

        public bool IsEnabled => PinnedId != null && (_license == null || _license.IsPro);

        public void Start()
        {
            lock (_lock)
            {
                if (_started) return;
                _started = true;
                _pinnedWasActive = IsPinnedActive();
            }
            _devices.DefaultDeviceChanged += OnDefaultChanged;
            _devices.DevicesChanged += OnDevicesChanged;
            _settingsManager.SettingsChanged += OnSettingsChanged;
            if (IsEnabled) _schedule(Settle, Enforce);
        }

        private bool IsPinnedActive()
        {
            string? pinned = PinnedId;
            return pinned != null && _devices.GetActiveDevices(EDataFlow.eRender)
                .Any(d => string.Equals(d.Id, pinned, StringComparison.OrdinalIgnoreCase));
        }

        private bool AppChangedRecently()
        {
            // Our own revert also stamps the service; only a NEWER stamp is another part of the app choosing.
            DateTime stamp = _devices.LastDefaultSetByAppUtc;
            return stamp > _ourStamp && _clock() - stamp < AppChangeGrace;
        }

        private void OnSettingsChanged(object? sender, Models.AppSettings e)
        {
            if (IsEnabled) _schedule(Settle, Enforce);
        }

        private void OnDefaultChanged(object? sender, (string DeviceId, ERole Role) e)
        {
            if (!IsEnabled) return;
            if (e.Role != ERole.eMultimedia && e.Role != ERole.eConsole) return;
            if (string.Equals(e.DeviceId, PinnedId, StringComparison.OrdinalIgnoreCase)) return;
            // Only playback devices matter (the event does not say which kind it was).
            if (!_devices.GetActiveDevices(EDataFlow.eRender).Any(d => string.Equals(d.Id, e.DeviceId, StringComparison.OrdinalIgnoreCase))) return;
            if (AppChangedRecently()) return;
            _schedule(Settle, Enforce);
        }

        private void OnDevicesChanged(object? sender, EventArgs e)
        {
            if (!IsEnabled) return;
            bool active = IsPinnedActive();
            bool justAppeared;
            lock (_lock)
            {
                justAppeared = active && !_pinnedWasActive;
                _pinnedWasActive = active;
            }
            if (justAppeared) _schedule(Settle, Enforce);
        }

        /// <summary>Puts the default back on the pinned device if something else changed it. Public for tests.</summary>
        public void Enforce()
        {
            try
            {
                if (!IsEnabled) return;
                string pinned = PinnedId!;
                if (!IsPinnedActive()) return;
                var current = _devices.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia);
                if (current != null && string.Equals(current.Id, pinned, StringComparison.OrdinalIgnoreCase)) return;
                if (AppChangedRecently()) return;

                var now = _clock();
                lock (_lock)
                {
                    while (_reverts.Count > 0 && now - _reverts.Peek() > TimeSpan.FromMinutes(1)) _reverts.Dequeue();
                    if (_reverts.Count >= MaxRevertsPerMinute)
                    {
                        DiagnosticLogger.Instance.LogInfo("[DevicePin] Something keeps changing the default device; not switching back again for now.");
                        return;
                    }
                    _reverts.Enqueue(now);
                }

                string? replaced = current?.Id;
                _devices.SetDefaultDevice(pinned, ERole.eMultimedia);
                _ourStamp = _devices.LastDefaultSetByAppUtc;
                Reverted?.Invoke(this, (pinned, replaced));
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogError("[DevicePin] Enforce failed", ex);
            }
        }

        public void Dispose()
        {
            _devices.DefaultDeviceChanged -= OnDefaultChanged;
            _devices.DevicesChanged -= OnDevicesChanged;
            _settingsManager.SettingsChanged -= OnSettingsChanged;
        }
    }
}
