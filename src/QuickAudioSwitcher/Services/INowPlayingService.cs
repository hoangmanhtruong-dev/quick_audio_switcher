using System;
using System.Threading.Tasks;

namespace QuickAudioSwitcher.Services
{
    /// <summary>What the system media session (Spotify, browser, YouTube Music...) is playing right now.</summary>
    public sealed record NowPlayingInfo(
        string Title,
        string Artist,
        string SourceApp,
        bool IsPlaying,
        bool CanPrevious,
        bool CanNext);

    /// <summary>Reads and controls the Windows media session (SMTC). Abstracted so the Island can be tested without WinRT.</summary>
    public interface INowPlayingService : IDisposable
    {
        /// <summary>Raised (on a background thread) whenever the track or play state changes.</summary>
        event EventHandler? Changed;

        /// <summary>The session to show: a playing one if any, otherwise the system's current one; null when there is none.</summary>
        NowPlayingInfo? Current { get; }

        Task StartAsync();
        Task TogglePlayPauseAsync();
        Task NextAsync();
        Task PreviousAsync();

        /// <summary>Pauses every playing session (used when the output device disappears).</summary>
        Task PauseAllAsync();
    }
}
