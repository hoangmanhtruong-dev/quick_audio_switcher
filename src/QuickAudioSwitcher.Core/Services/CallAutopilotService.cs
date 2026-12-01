using System;
using System.Threading;
using System.Threading.Tasks;

namespace QuickAudioSwitcher.Core.Services
{
    /// <summary>
    /// Pro Call Autopilot: automatically pauses playing media when a microphone call starts
    /// and resumes it after a configurable cooldown once the microphone becomes inactive.
    /// </summary>
    public sealed class CallAutopilotService : IDisposable
    {
        private static readonly TimeSpan DefaultResumeCooldown = TimeSpan.FromMilliseconds(1500);

        private readonly IMicrophoneWatcher _micWatcher;
        private readonly SettingsManager _settingsManager;
        private readonly Func<bool> _isMediaPlaying;
        private readonly Func<Task> _pauseMediaAsync;
        private readonly Func<Task> _resumeMediaAsync;
        private readonly ILicenseService? _licenseService;
        private readonly TimeSpan _resumeCooldown;
        private readonly object _sync = new();

        private bool _pausedByAutopilot;
        private CancellationTokenSource? _resumeCts;
        private bool _disposed;

        public event EventHandler? PausedForCall;
        public event EventHandler? ResumedAfterCall;

        public bool IsPro => _licenseService == null || _licenseService.IsPro;

        public bool IsPausedByAutopilot
        {
            get
            {
                lock (_sync) return _pausedByAutopilot;
            }
        }

        public CallAutopilotService(
            IMicrophoneWatcher micWatcher,
            SettingsManager settingsManager,
            Func<bool> isMediaPlaying,
            Func<Task> pauseMediaAsync,
            Func<Task> resumeMediaAsync,
            ILicenseService? licenseService = null,
            TimeSpan? resumeCooldown = null)
        {
            _micWatcher = micWatcher ?? throw new ArgumentNullException(nameof(micWatcher));
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
            _isMediaPlaying = isMediaPlaying ?? throw new ArgumentNullException(nameof(isMediaPlaying));
            _pauseMediaAsync = pauseMediaAsync ?? throw new ArgumentNullException(nameof(pauseMediaAsync));
            _resumeMediaAsync = resumeMediaAsync ?? throw new ArgumentNullException(nameof(resumeMediaAsync));
            _licenseService = licenseService;
            _resumeCooldown = resumeCooldown ?? DefaultResumeCooldown;

            _micWatcher.MicActiveStateChanged += OnMicWatcherStateChanged;
        }

        private void OnMicWatcherStateChanged(object? sender, bool isActive)
        {
            OnMicStateChanged(isActive);
        }

        /// <summary>
        /// Processes a microphone active/inactive transition. Exposed publicly for deterministic unit tests.
        /// </summary>
        public void OnMicStateChanged(bool isActive)
        {
            if (_disposed) return;

            var devices = _settingsManager.CurrentSettings.Devices;

            if (isActive)
            {
                CancelPendingResume();

                if (!IsPro || !devices.AutoPauseMusicOnCall) return;

                bool mediaPlaying;
                try
                {
                    mediaPlaying = _isMediaPlaying();
                }
                catch (Exception ex)
                {
                    DiagnosticLogger.Instance.LogSwallowed(ex);
                    return;
                }

                if (!mediaPlaying) return;

                lock (_sync)
                {
                    if (_pausedByAutopilot) return;
                    _pausedByAutopilot = true;
                }

                try
                {
                    var pauseTask = _pauseMediaAsync();
                    if (pauseTask != null)
                    {
                        _ = ObserveFaultAsync(pauseTask);
                    }
                    PausedForCall?.Invoke(this, EventArgs.Empty);
                }
                catch (Exception ex)
                {
                    DiagnosticLogger.Instance.LogSwallowed(ex);
                }
                return;
            }

            // Mic became inactive
            CancellationTokenSource? newCts = null;
            bool resumeImmediately = false;

            lock (_sync)
            {
                if (!_pausedByAutopilot) return;

                if (!IsPro || !devices.AutoResumeMusicAfterCall)
                {
                    _pausedByAutopilot = false;
                    return;
                }

                CancelPendingResumeLocked();

                if (_resumeCooldown <= TimeSpan.Zero)
                {
                    _pausedByAutopilot = false;
                    resumeImmediately = true;
                }
                else
                {
                    newCts = new CancellationTokenSource();
                    _resumeCts = newCts;
                }
            }

            if (resumeImmediately)
            {
                try
                {
                    var resumeTask = _resumeMediaAsync();
                    if (resumeTask != null)
                    {
                        _ = ObserveFaultAsync(resumeTask);
                    }
                    ResumedAfterCall?.Invoke(this, EventArgs.Empty);
                }
                catch (Exception ex)
                {
                    DiagnosticLogger.Instance.LogSwallowed(ex);
                }
                return;
            }

            if (newCts != null)
            {
                _ = ResumeAfterCooldownAsync(newCts);
            }
        }

        private async Task ResumeAfterCooldownAsync(CancellationTokenSource cts)
        {
            try
            {
                await Task.Delay(_resumeCooldown, cts.Token).ConfigureAwait(false);

                lock (_sync)
                {
                    if (_disposed || cts.IsCancellationRequested || !ReferenceEquals(_resumeCts, cts) || !_pausedByAutopilot)
                        return;

                    _resumeCts = null;

                    if (!IsPro || !_settingsManager.CurrentSettings.Devices.AutoResumeMusicAfterCall)
                    {
                        _pausedByAutopilot = false;
                        return;
                    }

                    _pausedByAutopilot = false;
                }

                await _resumeMediaAsync().ConfigureAwait(false);
                ResumedAfterCall?.Invoke(this, EventArgs.Empty);
            }
            catch (OperationCanceledException)
            {
                // Cancelled because mic became active again or service disposed
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogSwallowed(ex);
            }
            finally
            {
                cts.Dispose();
            }
        }

        private static async Task ObserveFaultAsync(Task task)
        {
            try
            {
                await task.ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogSwallowed(ex);
            }
        }

        private void CancelPendingResume()
        {
            lock (_sync)
            {
                CancelPendingResumeLocked();
            }
        }

        private void CancelPendingResumeLocked()
        {
            if (_resumeCts == null) return;
            var cts = _resumeCts;
            _resumeCts = null;
            try { cts.Cancel(); }
            catch (ObjectDisposedException) { }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _micWatcher.MicActiveStateChanged -= OnMicWatcherStateChanged;
            CancelPendingResume();
        }
    }
}
