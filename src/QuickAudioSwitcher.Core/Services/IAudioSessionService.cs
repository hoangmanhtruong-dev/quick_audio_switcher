using System;
using System.Collections.Generic;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services
{
    public interface IAudioSessionService : IDisposable
    {
        event EventHandler? SessionsChanged;
        event EventHandler<(string GroupKey, float Volume, bool IsMuted)>? SessionVolumeChanged;

        IReadOnlyList<AudioSessionGroupInfo> GetActiveSessions();
        AudioSessionGroupInfo? GetSessionByProcessId(int processId);
        void SetSessionVolume(string groupKey, float volumeLinear, bool isTransient = false);
        void SetSessionMute(string groupKey, bool isMuted);
        void AdjustSessionVolumeByProcessId(int processId, float deltaPercent);
        void StartPeakMonitoring();
        void StopPeakMonitoring();
    }
}
