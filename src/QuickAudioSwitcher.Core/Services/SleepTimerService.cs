using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Interop;

namespace QuickAudioSwitcher.Core.Services
{
    public enum SleepTimerState { Idle, Waiting, Fading }

    /// <summary>
    /// Pro: Sleep Timer. After the chosen time the volume of the default output fades out over the last stretch
    /// (30 s, less for short timers), the media is paused, and the original volume is put back so that tomorrow's first
    /// song is not silent. Touching the volume while it fades means you are still awake: the timer is cancelled and the
    /// volume stays exactly where you set it.
    ///
    /// The timer is a small state machine driven by <see cref="Tick"/>, called twice a second only while a timer is
    /// running (no polling when idle); tests drive it with a fake clock.
    /// </summary>
    public sealed class SleepTimerService : IDisposable
    {
        public static readonly TimeSpan MaxFade = TimeSpan.FromSeconds(30);
        public static readonly TimeSpan MinDuration = TimeSpan.FromSeconds(10);
        public static readonly TimeSpan MaxDuration = TimeSpan.FromHours(12);
        /// <summary>A volume change this far from where the fade is means the user is awake.</summary>
        public const float UserTookOverMargin = 0.06f;

        private readonly IAudioDeviceService _devices;
        private readonly Func<Task> _pauseMedia;
        private readonly ILicenseService? _license;
        private readonly Func<DateTime> _clock;
        private readonly bool _autoTick;
        private readonly object _lock = new();
        private readonly Queue<float> _recentSets = new();
        private Timer? _tickTimer;
        private DateTime _endsAt;
        private TimeSpan _fadeLength;
        private string? _fadeDeviceId;
        private float _baseVolume;
        private IDisposable? _rampGuard;
        private volatile bool _userTookOver;
        private SleepTimerState _state = SleepTimerState.Idle;

        /// <summary>Raised on every state change (started, fading, back to idle).</summary>
        public event EventHandler<SleepTimerState>? StateChanged;
        /// <summary>Raised when the timer ran to its end and paused the media (as opposed to being cancelled).</summary>
        public event EventHandler? Finished;

        public SleepTimerService(IAudioDeviceService devices, Func<Task> pauseMedia, ILicenseService? license = null,
            Func<DateTime>? clock = null, bool autoTick = true)
        {
            _devices = devices ?? throw new ArgumentNullException(nameof(devices));
            _pauseMedia = pauseMedia ?? throw new ArgumentNullException(nameof(pauseMedia));
            _license = license;
            _clock = clock ?? (() => DateTime.UtcNow);
            _autoTick = autoTick;
            _devices.DeviceVolumeChanged += OnVolumeChanged;
        }

        public SleepTimerState State { get { lock (_lock) return _state; } }
        public bool IsActive => State != SleepTimerState.Idle;

        /// <summary>When the audio will have stopped (UTC), or null when no timer runs.</summary>
        public DateTime? EndsAtUtc { get { lock (_lock) return _state == SleepTimerState.Idle ? null : _endsAt; } }

        public TimeSpan Remaining
        {
            get
            {
                lock (_lock)
                {
                    if (_state == SleepTimerState.Idle) return TimeSpan.Zero;
                    var left = _endsAt - _clock();
                    return left > TimeSpan.Zero ? left : TimeSpan.Zero;
                }
            }
        }

        /// <summary>Starts (or restarts) the timer. False when the licence does not allow it.</summary>
        public bool Start(TimeSpan duration)
        {
            if (_license != null && !_license.IsPro) return false;
            if (duration < MinDuration) duration = MinDuration;
            if (duration > MaxDuration) duration = MaxDuration;

            Cancel(restoreVolume: true, quiet: true);
            lock (_lock)
            {
                _endsAt = _clock() + duration;
                _fadeLength = TimeSpan.FromTicks(Math.Min(MaxFade.Ticks, duration.Ticks / 3));
                _state = SleepTimerState.Waiting;
                _userTookOver = false;
                if (_autoTick) _tickTimer = new Timer(_ => Tick(_clock()), null, TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(500));
            }
            StateChanged?.Invoke(this, SleepTimerState.Waiting);
            return true;
        }

        /// <summary>Cancels the timer; a fade in progress is undone so the volume is not left half-way.</summary>
        public void Cancel() => Cancel(restoreVolume: true, quiet: false);

        private void Cancel(bool restoreVolume, bool quiet)
        {
            bool wasActive;
            string? deviceId;
            float baseVolume;
            bool wasFading;
            lock (_lock)
            {
                wasActive = _state != SleepTimerState.Idle;
                wasFading = _state == SleepTimerState.Fading;
                deviceId = _fadeDeviceId;
                baseVolume = _baseVolume;
                _state = SleepTimerState.Idle;
                _tickTimer?.Dispose();
                _tickTimer = null;
                _fadeDeviceId = null;
            }
            if (wasFading && restoreVolume && deviceId != null) SafeSetVolume(deviceId, baseVolume);
            _rampGuard?.Dispose();
            _rampGuard = null;
            if (wasActive && !quiet) StateChanged?.Invoke(this, SleepTimerState.Idle);
        }

        /// <summary>Advances the state machine. Called by the timer; public for tests.</summary>
        public void Tick(DateTime now)
        {
            SleepTimerState state;
            TimeSpan left;
            lock (_lock)
            {
                state = _state;
                left = _endsAt - now;
            }
            if (state == SleepTimerState.Idle) return;

            if (_userTookOver)
            {
                Cancel(restoreVolume: false, quiet: false);      // awake: leave their volume exactly as they set it
                return;
            }

            if (left <= TimeSpan.Zero)
            {
                Finish();
                return;
            }

            if (left <= _fadeLength)
            {
                if (state == SleepTimerState.Waiting) BeginFade();
                double progress = 1.0 - left.TotalSeconds / Math.Max(0.001, _fadeLength.TotalSeconds);
                float v = _baseVolume * (float)(1.0 - Math.Clamp(progress, 0.0, 1.0));
                Remember(v);
                if (_fadeDeviceId != null) SafeSetVolume(_fadeDeviceId, v);
            }
        }

        private void BeginFade()
        {
            var dev = _devices.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia);
            lock (_lock)
            {
                _state = SleepTimerState.Fading;
                _fadeDeviceId = dev?.Id;
                _baseVolume = dev?.MasterVolume ?? 0f;
                _recentSets.Clear();
                _recentSets.Enqueue(_baseVolume);
                _userTookOver = false;
            }
            if (dev != null) _rampGuard = VolumeRampGuard.Begin(dev.Id);   // volume memory must not record the fade
            StateChanged?.Invoke(this, SleepTimerState.Fading);
        }

        private void Finish()
        {
            string? deviceId;
            float baseVolume;
            lock (_lock)
            {
                deviceId = _fadeDeviceId;
                baseVolume = _baseVolume;
                _state = SleepTimerState.Idle;
                _tickTimer?.Dispose();
                _tickTimer = null;
                _fadeDeviceId = null;
            }

            try { _pauseMedia().Wait(TimeSpan.FromSeconds(3)); }
            catch (Exception ex) { DiagnosticLogger.Instance.LogError("[SleepTimer] Pausing the media failed", ex); }

            // Put the volume back so the next song is not silent (it is paused now, so nothing blares).
            if (deviceId != null) SafeSetVolume(deviceId, baseVolume);
            _rampGuard?.Dispose();
            _rampGuard = null;

            StateChanged?.Invoke(this, SleepTimerState.Idle);
            Finished?.Invoke(this, EventArgs.Empty);
        }

        private void OnVolumeChanged(object? sender, (string DeviceId, float Volume, bool IsMuted) e)
        {
            lock (_lock)
            {
                if (_state != SleepTimerState.Fading || _fadeDeviceId == null) return;
                if (!string.Equals(e.DeviceId, _fadeDeviceId, StringComparison.OrdinalIgnoreCase)) return;
                if (_recentSets.Count == 0) return;
                float low = _recentSets.Min(), high = _recentSets.Max();
                if (e.Volume < low - UserTookOverMargin || e.Volume > high + UserTookOverMargin) _userTookOver = true;
            }
        }

        private void Remember(float value)
        {
            lock (_lock)
            {
                _recentSets.Enqueue(value);
                while (_recentSets.Count > 12) _recentSets.Dequeue(); // ~6 s of half-second steps: covers late notifications
            }
        }

        private void SafeSetVolume(string deviceId, float volume)
        {
            try { _devices.SetMasterVolume(deviceId, Math.Clamp(volume, 0f, 1f)); }
            catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }
        }

        public void Dispose()
        {
            _devices.DeviceVolumeChanged -= OnVolumeChanged;
            Cancel(restoreVolume: true, quiet: true);
        }
    }
}
