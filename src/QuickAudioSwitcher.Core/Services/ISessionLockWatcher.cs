using System;
using Microsoft.Win32;

namespace QuickAudioSwitcher.Core.Services;

public interface ISessionLockWatcher : IDisposable
{
    bool IsRunning { get; }
    bool WasMutedBeforeLock { get; }
    void Start();
    void Stop();
    void SimulateSessionSwitch(SessionSwitchReason reason);
    event EventHandler? SessionLocked;
    event EventHandler? SessionUnlocked;
}
