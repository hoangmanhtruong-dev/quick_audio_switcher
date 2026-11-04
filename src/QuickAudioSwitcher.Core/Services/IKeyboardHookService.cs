using System;

namespace QuickAudioSwitcher.Core.Services;

public interface IKeyboardHookService : IDisposable
{
    bool IsHookInstalled { get; }
    uint TargetVkCode { get; set; }
    bool SuppressTargetKey { get; set; }
    bool Start();
    void Stop();
    event EventHandler<uint>? KeyDown;
    event EventHandler<uint>? KeyUp;
    void SimulateKeyEvent(uint vkCode, bool isDown);
}
