using System;
using System.Collections.Generic;
using System.IO;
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
        private const int MaxArtBytes = 2 * 1024 * 1024;

        private sealed class Subscription
        {
            public required GlobalSystemMediaTransportControlsSession Session { get; init; }
            public required Windows.Foundation.TypedEventHandler<GlobalSystemMediaTransportControlsSession, PlaybackInfoChangedEventArgs> OnPlayback { get; init; }
            public required Windows.Foundation.TypedEventHandler<GlobalSystemMediaTransportControlsSession, MediaPropertiesChangedEventArgs> OnProperties { get; init; }
            public required Windows.Foundation.TypedEventHandler<GlobalSystemMediaTransportControlsSession, TimelinePropertiesChangedEventArgs> OnTimeline { get; init; }
        }

        private readonly SemaphoreSlim _gate = new(1, 1);
        private readonly List<Subscription> _subscriptions = [];
        private readonly object _stateLock = new();
        private GlobalSystemMediaTransportControlsSessionManager? _manager;
        private GlobalSystemMediaTransportControlsSession? _selected;
        private string? _preferredSessionId;
        private NowPlayingInfo? _current;
        private IReadOnlyList<MediaSessionSummary> _sessions = Array.Empty<MediaSessionSummary>();
        private volatile bool _dirty;
        private bool _started;
        private bool _disposed;

        public event EventHandler? Changed;

        public NowPlayingInfo? Current
        {
            get { lock (_stateLock) return _current; }
        }

        public IReadOnlyList<MediaSessionSummary> Sessions
        {
            get { lock (_stateLock) return _sessions; }
        }

        public void SelectSession(string sessionId)
        {
            if (string.IsNullOrWhiteSpace(sessionId)) return;
            lock (_stateLock) _preferredSessionId = sessionId;
            _ = RefreshAsync();
        }

        public void CycleSession()
        {
            string? nextId = null;
            lock (_stateLock)
            {
                if (_sessions.Count < 2) return;
                int idx = -1;
                for (int i = 0; i < _sessions.Count; i++)
                {
                    if (_sessions[i].IsSelected) { idx = i; break; }
                }
                int nextIdx = (idx + 1) % _sessions.Count;
                nextId = _sessions[nextIdx].Id;
                _preferredSessionId = nextId;
            }
            if (nextId != null) _ = RefreshAsync();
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
                    OnTimeline = (_, _) => _ = RefreshAsync(),
                };
                session.PlaybackInfoChanged += sub.OnPlayback;
                session.MediaPropertiesChanged += sub.OnProperties;
                session.TimelinePropertiesChanged += sub.OnTimeline;
                _subscriptions.Add(sub);
            }
        }

        private void Unsubscribe(Subscription sub)
        {
            try
            {
                sub.Session.PlaybackInfoChanged -= sub.OnPlayback;
                sub.Session.MediaPropertiesChanged -= sub.OnProperties;
                sub.Session.TimelinePropertiesChanged -= sub.OnTimeline;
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
            var summaries = new List<MediaSessionSummary>();
            try
            {
                var sessions = _manager!.GetSessions();
                SyncSubscriptions(sessions);

                string? preferredId;
                lock (_stateLock) preferredId = _preferredSessionId;

                GlobalSystemMediaTransportControlsSession? chosen = null;
                if (!string.IsNullOrWhiteSpace(preferredId))
                {
                    chosen = sessions.FirstOrDefault(s => string.Equals(s.SourceAppUserModelId, preferredId, StringComparison.OrdinalIgnoreCase));
                    if (chosen == null)
                    {
                        lock (_stateLock) _preferredSessionId = null;
                    }
                }

                if (chosen == null)
                {
                    var playing = sessions.FirstOrDefault(s =>
                        s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing);
                    chosen = playing ?? _manager.GetCurrentSession();
                }

                lock (_stateLock) _selected = chosen;

                // Collect summaries for multi-source switching (deduped by AUMID).
                var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var s in sessions)
                {
                    string id = s.SourceAppUserModelId ?? "";
                    if (string.IsNullOrWhiteSpace(id) || !seenIds.Add(id)) continue;
                    try
                    {
                        var spb = s.GetPlaybackInfo();
                        bool isPlaying = spb?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                        string sTitle = "";
                        try
                        {
                            var sp = await s.TryGetMediaPropertiesAsync();
                            sTitle = (sp?.Title ?? "").Trim();
                        }
                        catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }

                        if (string.IsNullOrWhiteSpace(sTitle) && !isPlaying && !ReferenceEquals(s, chosen)) continue;
                        bool isSel = chosen != null && string.Equals(id, chosen.SourceAppUserModelId, StringComparison.OrdinalIgnoreCase);
                        summaries.Add(new MediaSessionSummary(id, FriendlySource(id), sTitle, isPlaying, isSel));
                    }
                    catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }
                }

                if (chosen != null)
                {
                    var props = await chosen.TryGetMediaPropertiesAsync();
                    var pb = chosen.GetPlaybackInfo();
                    string title = (props?.Title ?? "").Trim();
                    if (!string.IsNullOrWhiteSpace(title) && pb != null)
                    {
                        string artist = (props?.Artist ?? "").Trim();
                        string source = FriendlySource(chosen.SourceAppUserModelId);

                        // Timeline: where in the track we are (and when that was measured, to extrapolate).
                        TimeSpan duration = default, position = default;
                        DateTime positionAt = default;
                        try
                        {
                            var tl = chosen.GetTimelineProperties();
                            if (tl != null)
                            {
                                duration = tl.EndTime - tl.StartTime;
                                position = tl.Position - tl.StartTime;
                                positionAt = tl.LastUpdatedTime.UtcDateTime;
                                if (duration < TimeSpan.Zero) duration = default;
                            }
                        }
                        catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }

                        // Fetch the cover only when the track changed (it is a stream read).
                        byte[]? art;
                        var previous = Current;
                        if (previous != null && previous.Title == title && previous.Artist == artist && previous.SourceApp == source)
                            art = previous.Art;
                        else
                            art = await ReadArtAsync(props);

                        info = new NowPlayingInfo(
                            title, artist, source,
                            pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                            pb.Controls?.IsPreviousEnabled ?? false,
                            pb.Controls?.IsNextEnabled ?? false,
                            art, duration, position, positionAt,
                            (pb.Controls?.IsPlaybackPositionEnabled ?? false) && duration > TimeSpan.Zero);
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
                bool sessionsChanged = _sessions.Count != summaries.Count || !_sessions.SequenceEqual(summaries);
                changed = !Equals(_current, info) || sessionsChanged;
                _current = info;
                _sessions = summaries;
            }
            if (changed) Changed?.Invoke(this, EventArgs.Empty);
        }

        private static async Task<byte[]?> ReadArtAsync(GlobalSystemMediaTransportControlsSessionMediaProperties? props)
        {
            try
            {
                var thumb = props?.Thumbnail;
                if (thumb == null) return null;
                using var stream = await thumb.OpenReadAsync();
                if (stream == null || stream.Size == 0 || stream.Size > MaxArtBytes) return null;
                using var read = stream.AsStreamForRead();
                using var ms = new MemoryStream((int)stream.Size);
                await read.CopyToAsync(ms);
                return ms.ToArray();
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogSwallowed(ex);
                return null;
            }
        }

        internal static string FriendlySource(string? appUserModelId)
        {
            if (string.IsNullOrWhiteSpace(appUserModelId)) return "";
            string raw = appUserModelId.Trim();
            string lower = raw.ToLowerInvariant();

            // Known browser & media app AUMIDs (avoids Chrome's "Chrome.Profile1" -> "Profile1" bug).
            if (lower.Contains("youtubemusic") || lower.Contains("youtube music")) return "YT Music";
            if (lower.Contains("spotify")) return "Spotify";
            if (lower.Contains("applemusic") || lower.Contains("appleinc.applemusic")) return "Apple Music";
            if (lower.Contains("coccoc")) return "CocCoc";
            if (lower.Contains("chrome")) return "Chrome";
            if (lower.Contains("msedge") || lower.Contains("microsoftedge")) return "Edge";
            if (lower.Contains("brave")) return "Brave";
            if (lower.Contains("firefox")) return "Firefox";
            if (lower.Contains("opera")) return "Opera";
            if (lower.Contains("vivaldi")) return "Vivaldi";
            if (lower.Contains("arc.exe") || lower.Contains("thebrowsercompany")) return "Arc";
            if (lower.Contains("zunemusic") || lower.Contains("windowsmediaplayer")) return "Media Player";
            if (lower.Contains("vlc")) return "VLC";
            if (lower.Contains("foobar2000")) return "foobar2000";
            if (lower.Contains("potplayer")) return "PotPlayer";
            if (lower.Contains("tidal")) return "TIDAL";
            if (lower.Contains("discord")) return "Discord";
            if (lower.Contains("telegram")) return "Telegram";
            if (lower.Contains("zalo")) return "Zalo";

            string s = raw;
            int bang = s.IndexOf('!');
            if (bang > 0) s = s[..bang];
            if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s[..^4];

            // Split dotted identifiers and skip meaningless trailing profile/default segments.
            var parts = s.Split('.', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > 1)
            {
                for (int i = parts.Length - 1; i >= 0; i--)
                {
                    string seg = parts[i];
                    if (seg.StartsWith("Profile", StringComparison.OrdinalIgnoreCase) ||
                        seg.Equals("Default", StringComparison.OrdinalIgnoreCase) ||
                        seg.All(char.IsDigit))
                        continue;
                    return seg;
                }
            }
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

        public async Task SeekAsync(TimeSpan position)
        {
            try
            {
                if (Selected is not { } s || Current is not { CanSeek: true }) return;
                // The position is relative to the timeline start, which the media app reports as 0 in practice.
                await s.TryChangePlaybackPositionAsync(position.Ticks);
            }
            catch (Exception ex) { DiagnosticLogger.Instance.LogError("[NowPlaying] Seek failed", ex); }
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
