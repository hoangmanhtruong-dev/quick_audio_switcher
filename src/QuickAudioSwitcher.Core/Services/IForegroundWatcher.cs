using System;

namespace QuickAudioSwitcher.Core.Services;

public readonly record struct ForegroundProcessChangedEventArgs(
    nint Hwnd,
    int ProcessId,
    string ProcessName);

public interface IForegroundWatcher : IDisposable
{
    bool IsRunning { get; }
    string? CurrentForegroundProcess { get; }
    int CurrentForegroundProcessId { get; }
    nint CurrentForegroundHwnd { get; }
    event EventHandler<ForegroundProcessChangedEventArgs>? ForegroundProcessChanged;
    void Start();
    void Stop();
}
