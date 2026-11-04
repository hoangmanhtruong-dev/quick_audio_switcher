using System;
using System.Collections.Generic;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services;

public interface IForegroundWindowResolver
{
    (nint Hwnd, int ProcessId, string ProcessName) GetForegroundWindowInfo();
    int ResolveActiveSessionProcessId(IReadOnlyList<AudioSessionGroupInfo> activeSessions);
}
