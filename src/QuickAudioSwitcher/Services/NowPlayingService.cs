using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Services;
using Windows.Media.Control;

namespace QuickAudioSwitcher.Services
{
    /// <summary>
    /// <see cref="INowPlayingService"/> on top of the Windows System Media Transport Controls
    /// (<c>GlobalSystemMediaTransportControlsSessionManager</c>). Works the same packaged and unpackaged.
    /// All WinRT callbacks arrive on thread-pool threads; consumers must marshal to the UI thread.
    /// </summary>
    public sealed class NowPlayingService : INowPlayingService
    {
        private sealed class Subscription
        {
            public required GlobalSystemMediaTransportControlsSession Session { get; init; }
            public required Windows.Foundation.TypedEventHandler<GlobalSystemMediaTransportControlsSession, PlaybackInfoChangedEventArgs> OnPlayback { get; init; }
            public required Windows.Foundation.TypedEventHandler<GlobalSystemMediaTransportControlsSession, MediaPropertiesChangedEventArgs> OnProperties { get; init; }
        }

        private readonly SemaphoreSlim _gate = new(1, 1);
        private readonly List<Subscription> _subscriptions = [];
        private readonly object _stateLock = new();
        private GlobalSystemMediaTransportControlsSessionManager? _manager;
        private GlobalSystemMediaTransportControlsSession? _selected;
        private NowPlayingInfo? _current;
        private volatile bool _dirty;
        private bool _started;
        private bool _disposed;

        public event EventHandler? Changed;

        public NowPlayingInfo? Current
        {
            get { lock (_stateLock) return _current; }
        }

        public async Task StartAsync()
        {
            if (_started) return;
            _started = true;
            try
            {
                _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                _manager.SessionsChanged += (_, _) => _ = RefreshAsync();
                _manager.CurrentSessionChanged += (_, _) => _ = RefreshAsync();
                await RefreshAsync();
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogError("[NowPlaying] Media session manager unavailable", ex);
            }
        }

        private void SyncSubscriptions(IReadOnlyList<GlobalSystemMediaTransportControlsSession> sessions)
        {
            // Drop subscriptions for sessions that are gone, add the new ones.
            foreach (var sub in _subscriptions.ToList())
            {
                if (sessions.Any(s => ReferenceEquals(s, sub.Session) || s.SourceAppUserModelId == sub.Session.SourceAppUserModelId)) continue;
                Unsubscribe(sub);
            }
            foreach (var session in sessions)
            {
                if (_subscriptions.Any(s => s.Session.SourceAppUserModelId == session.SourceAppUserModelId)) continue;
                var sub = new Subscription
                {
                    Session = session,
                    OnPlayback = (_, _) => _ = RefreshAsync(),
                    OnProperties = (_, _) => _ = RefreshAsync(),
                };
                session.PlaybackInfoChanged += sub.OnPlayback;
                session.MediaPropertiesChanged += sub.OnProperties;
                _subscriptions.Add(sub);
            }
        }

        private void Unsubscribe(Subscription sub)
        {
            try
            {
                sub.Session.PlaybackInfoChanged -= sub.OnPlayback;
                sub.Session.MediaPropertiesChanged -= sub.OnProperties;
            }
            catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }
            _subscriptions.Remove(sub);
        }

        private async Task RefreshAsync()
        {
            if (_disposed || _manager == null) return;
            if (!await _gate.WaitAsync(0))
            {
                _dirty = true; // a refresh is running; it will run once more
                return;
            }
            try
            {
                do
                {
                    _dirty = false;
                    await ComputeAsync();
                } while (_dirty && !_disposed);
            }
            finally
            {
                _gate.Release();
            }
            if (_dirty && !_disposed) _ = RefreshAsync();
        }

        private async Task ComputeAsync()
        {
            NowPlayingInfo? info = null;
            try
            {
                var sessions = _manager!.GetSessions();
                SyncSubscriptions(sessions);

                var playing = sessions.FirstOrDefault(s =>
                    s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing);
                var chosen = playing ?? _manager.GetCurrentSession();
                lock (_stateLock) _selected = chosen;

                if (chosen != null)
                {
                    var props = await chosen.TryGetMediaPropertiesAsync();
                    var pb = chosen.GetPlaybackInfo();
                    string title = props?.Title ?? "";
                    if (!string.IsNullOrWhiteSpace(title) && pb != null)
                    {
                        info = new NowPlayingInfo(
                            title.Trim(),
                            (props?.Artist ?? "").Trim(),
                            FriendlySource(chosen.SourceAppUserModelId),
                            pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                            pb.Controls?.IsPreviousEnabled ?? false,
                            pb.Controls?.IsNextEnabled ?? false);
                    }
                }
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogError("[NowPlaying] Refresh failed", ex);
            }

            bool changed;
            lock (_stateLock)
            {
                changed = !Equals(_current, info);
                _current = info;
            }
            if (changed) Changed?.Invoke(this, EventArgs.Empty);
        }

        private static string FriendlySource(string? appUserModelId)
        {
            if (string.IsNullOrWhiteSpace(appUserModelId)) return "";
            string s = appUserModelId;
            int bang = s.IndexOf('!');
            if (bang > 0) s = s[..bang];
            int dot = s.LastIndexOf('.');
            if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s[..^4];
            else if (dot > 0 && dot < s.Length - 1) s = s[(dot + 1)..];
            return s;
        }

        private GlobalSystemMediaTransportControlsSession? Selected
        {
            get { lock (_stateLock) return _selected; }
        }

        public async Task TogglePlayPauseAsync()
        {
            try { if (Selected is { } s) await s.TryTogglePlayPauseAsync(); }
            catch (Exception ex) { DiagnosticLogger.Instance.LogError("[NowPlaying] Toggle failed", ex); }
        }

        public async Task NextAsync()
        {
            try { if (Selected is { } s) await s.TrySkipNextAsync(); }
            catch (Exception ex) { DiagnosticLogger.Instance.LogError("[NowPlaying] Next failed", ex); }
        }

        public async Task PreviousAsync()
        {
            try { if (Selected is { } s) await s.TrySkipPreviousAsync(); }
            catch (Exception ex) { DiagnosticLogger.Instance.LogError("[NowPlaying] Previous failed", ex); }
        }

        public async Task PauseAllAsync()
        {
            try
            {
                if (_manager == null) return;
                foreach (var s in _manager.GetSessions())
                {
                    if (s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                    {
                        await s.TryPauseAsync();
                    }
                }
            }
            catch (Exception ex) { DiagnosticLogger.Instance.LogError("[NowPlaying] Pause failed", ex); }
        }

        public void Dispose()
        {
            _disposed = true;
            foreach (var sub in _subscriptions.ToList()) Unsubscribe(sub);
        }
    }
}
