using System;
using System.Collections.Generic;
using System.Threading;
using QuickAudioSwitcher.Core.Interop;

namespace QuickAudioSwitcher.Core.Services
{
    /// <summary>
    /// Pro: keeps the default microphone at a chosen input level. Conferencing apps and some drivers "auto-adjust" the
    /// mic gain, so the level slowly drifts away from what you set; this puts it back.
    ///
    /// Safety: it only ever touches the default capture device, ignores changes within 1%, and if something keeps
    /// fighting it (many corrections in a few seconds) it backs off for a while instead of looping forever.
    /// </summary>
    public sealed class MicLevelLock : IDisposable
    {
        public const int MaxCorrectionsPerWindow = 8;
        /// <summary>Within this distance of the target the level counts as "there" (devices move in discrete steps).</summary>
        public const float Tolerance = 0.02f;
        /// <summary>A device that stays put this close to the target after we asked for the target simply cannot go closer.</summary>
        public const float StuckWindow = 0.06f;
        public static readonly TimeSpan CorrectionWindow = TimeSpan.FromSeconds(5);
        public static readonly TimeSpan BackOff = TimeSpan.FromSeconds(30);

        private readonly IAudioDeviceService _devices;
        private readonly SettingsManager _settingsManager;
        private readonly ILicenseService? _license;
        private readonly TimeSpan _debounce;
        private readonly Func<DateTime> _clock;
        private readonly object _lock = new();
        private readonly Queue<DateTime> _corrections = new();
        private Timer? _timer;
        private DateTime _suspendedUntil = DateTime.MinValue;
        private float _lastObservedBeforeSet = -1f;
        private float _lastTargetSet = -1f;
        private bool _started;

        /// <summary>Number of times the level was put back (for tests and diagnostics).</summary>
        public int CorrectionCount { get; private set; }

        public MicLevelLock(IAudioDeviceService devices, SettingsManager settingsManager, ILicenseService? license = null,
            TimeSpan? debounce = null, Func<DateTime>? clock = null)
        {
            _devices = devices ?? throw new ArgumentNullException(nameof(devices));
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
            _license = license;
            _debounce = debounce ?? TimeSpan.FromMilliseconds(250);
            _clock = clock ?? (() => DateTime.UtcNow);
        }

        public bool IsEnabled =>
            _settingsManager.CurrentSettings.Devices.MicLockEnabled && (_license == null || _license.IsPro);

        public float TargetLevel =>
            Math.Clamp(_settingsManager.CurrentSettings.Devices.MicLockLevelPercent, 1, 100) / 100f;

        public void Start()
        {
            lock (_lock)
            {
                if (_started) return;
                _started = true;
            }
            _devices.DeviceVolumeChanged += OnVolumeChanged;
            _devices.DefaultDeviceChanged += OnDefaultChanged;
            _settingsManager.SettingsChanged += OnSettingsChanged;
            Schedule();
        }

        private void OnSettingsChanged(object? sender, Models.AppSettings e) => Schedule();

        private void OnDefaultChanged(object? sender, (string DeviceId, ERole Role) e)
        {
            if (e.Role == ERole.eMultimedia || e.Role == ERole.eConsole) Schedule();
        }

        private void OnVolumeChanged(object? sender, (string DeviceId, float Volume, bool IsMuted) e)
        {
            if (!IsEnabled) return;
            var mic = _devices.GetDefaultDevice(EDataFlow.eCapture, ERole.eMultimedia);
            if (mic == null || !string.Equals(mic.Id, e.DeviceId, StringComparison.OrdinalIgnoreCase)) return;
            if (Math.Abs(e.Volume - TargetLevel) <= Tolerance) return;
            Schedule();
        }

        private void Schedule()
        {
            lock (_lock)
            {
                _timer?.Dispose();
                _timer = new Timer(_ => Enforce(), null, _debounce, Timeout.InfiniteTimeSpan);
            }
        }

        /// <summary>Puts the default mic back at the target level if it drifted. Public for tests.</summary>
        public void Enforce()
        {
            try
            {
                if (!IsEnabled) return;
                var now = _clock();
                lock (_lock)
                {
                    if (now < _suspendedUntil) return;
                    while (_corrections.Count > 0 && now - _corrections.Peek() > CorrectionWindow) _corrections.Dequeue();
                    if (_corrections.Count >= MaxCorrectionsPerWindow)
                    {
                        _suspendedUntil = now + BackOff;
                        _corrections.Clear();
                        DiagnosticLogger.Instance.LogInfo("[MicLock] Something keeps changing the mic level; pausing the lock for 30 s.");
                        return;
                    }
                }

                var mic = _devices.GetDefaultDevice(EDataFlow.eCapture, ERole.eMultimedia);
                if (mic == null) return;
                float target = TargetLevel;
                float observed = mic.MasterVolume;
                if (Math.Abs(observed - target) <= Tolerance) return;

                // Many microphones only accept discrete steps: ask for 80% and it reads back 77%. If our last correction
                // towards this very target left the level exactly where it is now (and close to it), there is nothing
                // left to fix — chasing it would loop until the back-off kicks in.
                float distance = Math.Abs(observed - target);
                if (distance <= StuckWindow &&
                    Math.Abs(_lastTargetSet - target) < 0.0001f &&
                    Math.Abs(_lastObservedBeforeSet - observed) < 0.0015f)
                {
                    return;
                }

                _lastObservedBeforeSet = observed;
                _lastTargetSet = target;
                _devices.SetMasterVolume(mic.Id, target);
                lock (_lock)
                {
                    _corrections.Enqueue(now);
                    CorrectionCount++;
                }
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogError("[MicLock] Enforce failed", ex);
            }
        }

        public void Dispose()
        {
            _devices.DeviceVolumeChanged -= OnVolumeChanged;
            _devices.DefaultDeviceChanged -= OnDefaultChanged;
            _settingsManager.SettingsChanged -= OnSettingsChanged;
            lock (_lock)
            {
                _timer?.Dispose();
                _timer = null;
            }
        }
    }
}
