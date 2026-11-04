using System;
using System.Collections.Generic;

namespace QuickAudioSwitcher.Core.Services;

public interface IMicrophoneWatcher : IDisposable
{
    bool IsRunning { get; }
    bool IsMicActive { get; }
    IReadOnlyList<string> ActiveMicProcesses { get; }
    event EventHandler<bool>? MicActiveStateChanged;
    void Start();
    void Stop();
}
