using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services
{
    /// <summary>Tells headphones, headsets and earbuds (sound inches from the ear) from speakers.</summary>
    public static class DeviceKinds
    {
        private static readonly string[] PersonalWords =
            ["headphone", "headset", "earphone", "earbud", "airpod", "buds", "in-ear", "tai nghe", "hands-free"];
        private static readonly string[] SpeakerWords =
            ["speaker", "soundbar", "boom", "party", "loa", "echo", "home", "stereo mix", "hdmi", "displayport", "tv", "monitor"];

        public static bool IsPersonalAudio(AudioDeviceInfo? device)
        {
            if (device == null || device.DataFlow != EDataFlow.eRender) return false;

            string icon = (device.CustomIcon ?? "").ToLowerInvariant();
            if (icon is "headset" or "headphones") return true;           // the user said so
            if (icon is "speaker" or "speakers" or "tv" or "monitor") return false;

            string name = ((device.CustomAlias ?? "") + " " + device.DisplayName + " " + device.Name).ToLowerInvariant();
            if (PersonalWords.Any(name.Contains)) return true;
            // A Bluetooth output is usually a headset; Bluetooth speakers name themselves "speaker", "boom"...
            return device.IsBluetooth && !SpeakerWords.Any(name.Contains);
        }
    }

    /// <summary>Marks devices whose volume the app itself is moving, so other features do not mistake it for the user.</summary>
    public static class VolumeRampGuard
    {
        private static readonly ConcurrentDictionary<string, int> Active = new(StringComparer.OrdinalIgnoreCase);

        public static bool IsRamping(string deviceId) => Active.ContainsKey(deviceId);

        public static IDisposable Begin(string deviceId)
        {
            Active.AddOrUpdate(deviceId, 1, (_, n) => n + 1);
            return new Releaser(deviceId);
        }

        private sealed class Releaser(string id) : IDisposable
        {
            private int _done;
            public void Dispose()
            {
                if (Interlocked.Exchange(ref _done, 1) != 0) return;
                Active.AddOrUpdate(id, 0, (_, n) => n - 1);
                if (Active.TryGetValue(id, out int left) && left <= 0) Active.TryRemove(id, out _);
            }
        }
    }

    /// <summary>
    /// Pro: Safe Acoustic Transition. Switching from speakers (where you listen at a loud level) to headphones used to
    /// play at that same level straight into your ears. Now the volume starts at zero and fades in over about 1.5 s on an
    /// ease-out curve, up to the level you had. If you touch the volume yourself during the fade, it stops at once.
    ///
    /// It acts only on a switch between devices that were already connected: a device that has just appeared is the
    /// business of <see cref="VolumeMemory"/>. It also waits for the one-time notice (<c>SafeTransitionNoticeShown</c>).
    /// </summary>
    public sealed class SafeTransition : IDisposable
    {
        public const double RampSeconds = 1.5;
        public const int StepMs = 16;
        /// <summary>A device that appeared this recently is handled by volume memory, not by a fade.</summary>
        public static readonly TimeSpan JustAppeared = TimeSpan.FromSeconds(6);
        /// <summary>A volume change this far from where the fade is means the user took over.</summary>
        public const float UserTookOverMargin = 0.06f;

        private readonly IAudioDeviceService _devices;
        private readonly SettingsManager _settingsManager;
        private readonly ILicenseService? _license;
        private readonly Action<Action> _runBackground;
        private readonly Func<DateTime> _clock;
        private readonly Func<double> _elapsedSeconds;
        private readonly Action<int> _wait;
        private readonly object _lock = new();
        private readonly Dictionary<string, DateTime> _appearedAt = new(StringComparer.OrdinalIgnoreCase);
        private HashSet<string> _knownIds = new(StringComparer.OrdinalIgnoreCase);
        private string? _lastDefaultId;
        private CancellationTokenSource? _cts;
        private string? _rampingId;
        // Volume notifications arrive a few steps late, so "did the user touch it" compares against the values we
        // set during the last fraction of a second, not just the latest one.
        private readonly Queue<float> _recentSets = new();
        private const int RecentSetsKept = 24;
        private volatile bool _userTookOver;
        private bool _started;

        /// <summary>Raised when a fade-in finished (deviceId, target volume).</summary>
        public event EventHandler<(string DeviceId, float Target)>? Completed;

        public SafeTransition(IAudioDeviceService devices, SettingsManager settingsManager, ILicenseService? license = null,
            Action<Action>? runBackground = null, Func<DateTime>? clock = null, Func<double>? elapsedSeconds = null, Action<int>? wait = null)
        {
            _devices = devices ?? throw new ArgumentNullException(nameof(devices));
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
            _license = license;
            _runBackground = runBackground ?? (a => Task.Run(a));
            _clock = clock ?? (() => DateTime.UtcNow);
            var sw = Stopwatch.StartNew();
            _elapsedSeconds = elapsedSeconds ?? (() => sw.Elapsed.TotalSeconds);
            _wait = wait ?? (ms => Thread.Sleep(ms));
        }

        /// <summary>True when a fade may run: setting on, notice shown, Pro/trial.</summary>
        public bool CanRun
        {
            get
            {
                var d = _settingsManager.CurrentSettings.Devices;
                return d.SafeTransitionEnabled && d.SafeTransitionNoticeShown && (_license == null || _license.IsPro);
            }
        }

        /// <summary>The curve: 0 -> 1 with a quick start that settles gently (what the ear perceives as smooth).</summary>
        public static double Curve(double t) => AudioMath.EaseOutCubic(t);

        public void Start()
        {
            lock (_lock)
            {
                if (_started) return;
                _started = true;
                _knownIds = new HashSet<string>(_devices.GetActiveDevices(EDataFlow.eRender).Select(d => d.Id), StringComparer.OrdinalIgnoreCase);
                _lastDefaultId = _devices.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia)?.Id;
            }
            _devices.DefaultDeviceChanged += OnDefaultChanged;
            _devices.DevicesChanged += OnDevicesChanged;
            _devices.DeviceVolumeChanged += OnVolumeChanged;
        }

        private void OnDevicesChanged(object? sender, EventArgs e)
        {
            lock (_lock)
            {
                var now = new HashSet<string>(_devices.GetActiveDevices(EDataFlow.eRender).Select(d => d.Id), StringComparer.OrdinalIgnoreCase);
                var stamp = _clock();
                foreach (var id in now.Where(id => !_knownIds.Contains(id))) _appearedAt[id] = stamp;
                _knownIds = now;
            }
        }

        private void OnDefaultChanged(object? sender, (string DeviceId, ERole Role) e)
        {
            if (e.Role != ERole.eMultimedia && e.Role != ERole.eConsole) return;
            var active = _devices.GetActiveDevices(EDataFlow.eRender);
            var to = active.FirstOrDefault(d => string.Equals(d.Id, e.DeviceId, StringComparison.OrdinalIgnoreCase));
            if (to == null) return;                                   // not a playback device

            string? previousId;
            lock (_lock)
            {
                previousId = _lastDefaultId;
                if (string.Equals(previousId, e.DeviceId, StringComparison.OrdinalIgnoreCase)) return; // role echo, same device
                _lastDefaultId = e.DeviceId;
            }
            if (previousId == null || !CanRun) return;

            var from = active.FirstOrDefault(d => string.Equals(d.Id, previousId, StringComparison.OrdinalIgnoreCase));
            if (!DeviceKinds.IsPersonalAudio(to) || DeviceKinds.IsPersonalAudio(from)) return;   // only loud room -> ear
            lock (_lock)
            {
                if (_appearedAt.TryGetValue(to.Id, out var at) && _clock() - at < JustAppeared) return;
            }
            if (to.IsMuted || to.MasterVolume < 0.03f) return;        // nothing loud to protect against

            StartFade(to.Id, to.MasterVolume);
        }

        private void OnVolumeChanged(object? sender, (string DeviceId, float Volume, bool IsMuted) e)
        {
            lock (_lock)
            {
                if (_rampingId == null || !string.Equals(_rampingId, e.DeviceId, StringComparison.OrdinalIgnoreCase)) return;
                if (_recentSets.Count == 0) return;
                float low = _recentSets.Min(), high = _recentSets.Max();
                if (e.Volume < low - UserTookOverMargin || e.Volume > high + UserTookOverMargin) _userTookOver = true;
            }
        }

        private void StartFade(string deviceId, float target)
        {
            CancellationTokenSource cts;
            lock (_lock)
            {
                _cts?.Cancel();
                _cts = cts = new CancellationTokenSource();
            }
            _runBackground(() => RunFade(deviceId, target, cts.Token));
        }

        /// <summary>The fade itself: zero immediately, then up to <paramref name="target"/>. Public for tests.</summary>
        public void RunFade(string deviceId, float target, CancellationToken ct = default)
        {
            using var guard = VolumeRampGuard.Begin(deviceId);
            try
            {
                lock (_lock) { _rampingId = deviceId; _userTookOver = false; _recentSets.Clear(); _recentSets.Enqueue(0f); }
                _devices.SetMasterVolume(deviceId, 0f);               // first: no blast while we work out the curve

                double started = _elapsedSeconds();
                while (!ct.IsCancellationRequested && !_userTookOver)
                {
                    double t = (_elapsedSeconds() - started) / RampSeconds;
                    if (t >= 1.0) break;
                    float v = (float)(target * Curve(t));
                    Remember(v);
                    _devices.SetMasterVolume(deviceId, v);
                    _wait(StepMs);
                }

                if (ct.IsCancellationRequested || _userTookOver) return;   // the user (or a newer switch) has the wheel
                Remember(target);
                _devices.SetMasterVolume(deviceId, target);
                Completed?.Invoke(this, (deviceId, target));
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogError("[SafeTransition] Fade failed", ex);
                try { _devices.SetMasterVolume(deviceId, target); } catch { /* best effort: never leave the device silent */ }
            }
            finally
            {
                lock (_lock) { if (string.Equals(_rampingId, deviceId, StringComparison.OrdinalIgnoreCase)) _rampingId = null; }
            }
        }

        private void Remember(float value)
        {
            lock (_lock)
            {
                _recentSets.Enqueue(value);
                while (_recentSets.Count > RecentSetsKept) _recentSets.Dequeue();
            }
        }

        public void Dispose()
        {
            _devices.DefaultDeviceChanged -= OnDefaultChanged;
            _devices.DevicesChanged -= OnDevicesChanged;
            _devices.DeviceVolumeChanged -= OnVolumeChanged;
            lock (_lock) { _cts?.Cancel(); }
        }
    }
}
