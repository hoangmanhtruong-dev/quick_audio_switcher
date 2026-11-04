using System;

namespace QuickAudioSwitcher.Core.Services;

/// <summary>
/// Provides zero-lag (&lt; 15 ms acoustic delay) in-memory synthesized audio feedback
/// for microphone mute/unmute and device switching events.
/// </summary>
public interface IAudioChimeService : IDisposable
{
    /// <summary>
    /// Plays descending dual-tone chime (40 ms @ 220 Hz + 40 ms @ 180 Hz) indicating microphone muted.
    /// </summary>
    void PlayMicMutedChime();

    /// <summary>
    /// Plays ascending dual-tone chime (40 ms @ 440 Hz + 40 ms @ 880 Hz) indicating microphone live/ready.
    /// </summary>
    void PlayMicUnmutedChime();

    /// <summary>
    /// Plays decaying click tone (30 ms @ 1000 Hz) indicating default audio device changed.
    /// </summary>
    void PlayDeviceSwitchedChime();
}
