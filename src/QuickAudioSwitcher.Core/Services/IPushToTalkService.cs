using System;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services;

public interface IPushToTalkService : IDisposable
{
    bool IsPttActive { get; }
    bool IsEnabled { get; }
    bool Start();
    void Stop();
    void UpdateSettings(PushToTalkSettings settings);
    void ResetState();
    event EventHandler<bool>? PttStateChanged;
}
