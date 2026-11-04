using System;
using System.Collections.Generic;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services
{
    public enum DuckingState
    {
        Idle,
        FadingOut,
        Ducked,
        SilenceCooldown,
        FadingIn
    }

    public interface ISmartDuckingEngine : IDisposable
    {
        void Start();
        void Stop();
        bool IsRunning { get; }
        bool IsDuckingActive { get; }
        DuckingState CurrentState { get; }
        IReadOnlyDictionary<string, int> BaselineVolumes { get; }
        IReadOnlyDictionary<string, int> DuckedVolumes { get; }
        event EventHandler<DuckingState>? StateChanged;

        void UpdateSettings(SmartDuckingSettings settings);
        void Step(TimeSpan delta, float? simulatedVoicePeak = null);
        void NotifyVoiceActivity(bool isSpeechActive, float peakValue = 0f);
    }
}
