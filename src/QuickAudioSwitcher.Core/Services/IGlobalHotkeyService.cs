using System;
using System.Collections.Generic;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services;

public record HotkeyStatus(
    string Name,
    string KeyCombination,
    bool IsRegistered,
    int LastWin32Error = 0,
    string? ErrorDescription = null
);

public interface IGlobalHotkeyService : IDisposable
{
    event EventHandler? FlyoutShortcutTriggered;
    event EventHandler? CyclePlaybackShortcutTriggered;
    event EventHandler? CycleCaptureShortcutTriggered;
    event EventHandler? MicMuteShortcutTriggered;
    event EventHandler? SwapPlaybackShortcutTriggered;
    event EventHandler? FocusModeShortcutTriggered;
    event EventHandler? CommandPaletteShortcutTriggered;
    event EventHandler? RadialWheelShortcutTriggered;
    event EventHandler? IslandSwitchShortcutTriggered;
    event EventHandler? GameChatPriorityShortcutTriggered { add { } remove { } }

    IReadOnlyDictionary<string, bool> RegisteredHotkeys { get; }
    IReadOnlyDictionary<string, HotkeyStatus> HotkeyDetails { get; }

    bool Initialize(nint windowHandle = 0);
    bool RegisterAll();
    void UnregisterAll();
    void Rebind(HotkeysSettings settings);
    void TriggerHotkey(int hotkeyId);
    bool ProcessWindowMessage(nint hwnd, int msg, nint wParam, nint lParam);
}
