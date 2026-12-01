using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services;

public class GlobalHotkeyService : IGlobalHotkeyService
{
    public const int HOTKEY_FLYOUT_ID = 1001;
    public const int HOTKEY_CYCLE_PLAYBACK_ID = 1002;
    public const int HOTKEY_CYCLE_CAPTURE_ID = 1003;
    public const int HOTKEY_MIC_MUTE_ID = 1004;
    public const int HOTKEY_SWAP_PLAYBACK_ID = 1005;
    public const int HOTKEY_FOCUS_MODE_ID = 1006;
    public const int HOTKEY_COMMAND_PALETTE_ID = 1007;
    public const int HOTKEY_RADIAL_WHEEL_ID = 1008;
    public const int HOTKEY_ISLAND_SWITCH_ID = 1009;
    public const int HOTKEY_GAME_CHAT_ID = 1010;

    public const string HOTKEY_NAME_FLYOUT = "OpenFlyout";
    public const string HOTKEY_NAME_CYCLE_PLAYBACK = "CyclePlayback";
    public const string HOTKEY_NAME_CYCLE_CAPTURE = "CycleCapture";
    public const string HOTKEY_NAME_MIC_MUTE = "MicMute";
    public const string HOTKEY_NAME_SWAP_PLAYBACK = "SwapPlayback";
    public const string HOTKEY_NAME_FOCUS_MODE = "FocusMode";
    public const string HOTKEY_NAME_COMMAND_PALETTE = "CommandPalette";
    public const string HOTKEY_NAME_RADIAL_WHEEL = "RadialWheel";
    public const string HOTKEY_NAME_ISLAND_SWITCH = "IslandQuickSwitch";

    private readonly object _syncLock = new();
    private readonly ConcurrentDictionary<string, bool> _registeredHotkeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, HotkeyStatus> _hotkeyDetails = new(StringComparer.OrdinalIgnoreCase);
    private readonly ManualResetEventSlim _initSignal = new(false);

    private HotkeysSettings _settings;
    private Thread? _messageThread;
    private nint _messageHwnd = nint.Zero;
    private Win32Native.WndProcDelegate? _wndProcDelegate;
    private string? _windowClassName;
    private bool _isExternalHwnd;
    private bool _disposed;

    public event EventHandler? FlyoutShortcutTriggered;
    public event EventHandler? CyclePlaybackShortcutTriggered;
    public event EventHandler? CycleCaptureShortcutTriggered;
    public event EventHandler? MicMuteShortcutTriggered;
    public event EventHandler? SwapPlaybackShortcutTriggered;
    public event EventHandler? FocusModeShortcutTriggered;
    public event EventHandler? CommandPaletteShortcutTriggered;
    public event EventHandler? RadialWheelShortcutTriggered;
    public event EventHandler? IslandSwitchShortcutTriggered;
    public event EventHandler? GameChatPriorityShortcutTriggered;

    public IReadOnlyDictionary<string, bool> RegisteredHotkeys => _registeredHotkeys;
    public IReadOnlyDictionary<string, HotkeyStatus> HotkeyDetails => _hotkeyDetails;

    public GlobalHotkeyService(HotkeysSettings? settings = null)
    {
        _settings = settings ?? new HotkeysSettings();
        PopulateInitialStatuses();
    }

    public bool Initialize(nint windowHandle = 0)
    {
        lock (_syncLock)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(GlobalHotkeyService));

            if (_messageThread != null || _messageHwnd != nint.Zero)
                return true;

            if (windowHandle != nint.Zero)
            {
                _isExternalHwnd = true;
                _messageHwnd = windowHandle;
                return RegisterAllInternal();
            }

            _initSignal.Reset();
            _messageThread = new Thread(MessageLoopWorker)
            {
                Name = "QAS-Hotkey-Pump",
                IsBackground = true
            };
            _messageThread.SetApartmentState(ApartmentState.STA);
            _messageThread.Start();

            return _initSignal.Wait(TimeSpan.FromSeconds(3));
        }
    }

    private void MessageLoopWorker()
    {
        _windowClassName = $"QuickAudioSwitcher_HotkeyWin_{Guid.NewGuid():N}";
        _wndProcDelegate = WndProc;

        var wc = new Win32Native.WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<Win32Native.WNDCLASSEX>(),
            lpfnWndProc = _wndProcDelegate,
            hInstance = Win32Native.GetModuleHandle(null),
            lpszClassName = _windowClassName
        };

        Win32Native.RegisterClassEx(ref wc);

        _messageHwnd = Win32Native.CreateWindowEx(
            0,
            _windowClassName,
            "QAS_Hotkey_Window",
            0,
            0, 0, 0, 0,
            Win32Native.HWND_MESSAGE,
            nint.Zero,
            wc.hInstance,
            nint.Zero);

        RegisterAllInternal();

        _initSignal.Set();

        while (Win32Native.GetMessage(out var msg, nint.Zero, 0, 0))
        {
            Win32Native.TranslateMessage(ref msg);
            Win32Native.DispatchMessage(ref msg);
        }

        UnregisterAllInternal();

        if (_messageHwnd != nint.Zero)
        {
            Win32Native.DestroyWindow(_messageHwnd);
            _messageHwnd = nint.Zero;
        }

        if (!string.IsNullOrEmpty(_windowClassName))
        {
            Win32Native.UnregisterClass(_windowClassName, wc.hInstance);
        }
    }

    private nint WndProc(nint hWnd, uint msg, nint wParam, nint lParam)
    {
        if (msg == Win32Native.WM_HOTKEY)
        {
            DispatchHotkey((int)wParam);
            return nint.Zero;
        }

        if (msg == Win32Native.WM_CLOSE)
        {
            Win32Native.DestroyWindow(hWnd);
            return nint.Zero;
        }

        if (msg == Win32Native.WM_DESTROY)
        {
            Win32Native.PostQuitMessage(0);
            return nint.Zero;
        }

        return Win32Native.DefWindowProc(hWnd, msg, wParam, lParam);
    }

    public bool ProcessWindowMessage(nint hwnd, int msg, nint wParam, nint lParam)
    {
        if (msg == Win32Native.WM_HOTKEY)
        {
            DispatchHotkey((int)wParam);
            return true;
        }
        return false;
    }

    public void TriggerHotkey(int hotkeyId)
    {
        DispatchHotkey(hotkeyId);
    }

    private void DispatchHotkey(int id)
    {
        switch (id)
        {
            case HOTKEY_FLYOUT_ID:
                Task.Run(() => FlyoutShortcutTriggered?.Invoke(this, EventArgs.Empty));
                break;
            case HOTKEY_CYCLE_PLAYBACK_ID:
                Task.Run(() => CyclePlaybackShortcutTriggered?.Invoke(this, EventArgs.Empty));
                break;
            case HOTKEY_CYCLE_CAPTURE_ID:
                Task.Run(() => CycleCaptureShortcutTriggered?.Invoke(this, EventArgs.Empty));
                break;
            case HOTKEY_MIC_MUTE_ID:
                Task.Run(() => MicMuteShortcutTriggered?.Invoke(this, EventArgs.Empty));
                break;
            case HOTKEY_SWAP_PLAYBACK_ID:
                Task.Run(() => SwapPlaybackShortcutTriggered?.Invoke(this, EventArgs.Empty));
                break;
            case HOTKEY_FOCUS_MODE_ID:
                Task.Run(() => FocusModeShortcutTriggered?.Invoke(this, EventArgs.Empty));
                break;
            case HOTKEY_COMMAND_PALETTE_ID:
                Task.Run(() => CommandPaletteShortcutTriggered?.Invoke(this, EventArgs.Empty));
                break;
            case HOTKEY_RADIAL_WHEEL_ID:
                Task.Run(() => RadialWheelShortcutTriggered?.Invoke(this, EventArgs.Empty));
                break;
            case HOTKEY_GAME_CHAT_ID:
                Task.Run(() => GameChatPriorityShortcutTriggered?.Invoke(this, EventArgs.Empty));
                break;
            case HOTKEY_ISLAND_SWITCH_ID:
                Task.Run(() => IslandSwitchShortcutTriggered?.Invoke(this, EventArgs.Empty));
                break;
        }
    }

    public bool RegisterAll()
    {
        lock (_syncLock)
        {
            return RegisterAllInternal();
        }
    }

    private bool RegisterAllInternal()
    {
        if (_messageHwnd == nint.Zero)
            return false;

        bool allOk = true;

        allOk &= RegisterSingleHotkey(HOTKEY_NAME_FLYOUT, HOTKEY_FLYOUT_ID, _settings.OpenFlyout);
        allOk &= RegisterSingleHotkey(HOTKEY_NAME_CYCLE_PLAYBACK, HOTKEY_CYCLE_PLAYBACK_ID, _settings.CycleOutputDevices);
        allOk &= RegisterSingleHotkey(HOTKEY_NAME_CYCLE_CAPTURE, HOTKEY_CYCLE_CAPTURE_ID, _settings.CycleInputDevices);
        allOk &= RegisterSingleHotkey(HOTKEY_NAME_MIC_MUTE, HOTKEY_MIC_MUTE_ID, _settings.ToggleGlobalMicMute);
        if (_settings.SwapPreviousPlayback != null)
        {
            // Optional hotkey: a conflict with another app must not mark the core hotkeys as failed.
            RegisterSingleHotkey(HOTKEY_NAME_SWAP_PLAYBACK, HOTKEY_SWAP_PLAYBACK_ID, _settings.SwapPreviousPlayback);
        }
        if (_settings.FocusMode != null)
        {
            RegisterSingleHotkey(HOTKEY_NAME_FOCUS_MODE, HOTKEY_FOCUS_MODE_ID, _settings.FocusMode);
        }
        if (_settings.CommandPalette != null)
        {
            RegisterSingleHotkey(HOTKEY_NAME_COMMAND_PALETTE, HOTKEY_COMMAND_PALETTE_ID, _settings.CommandPalette);
        }
        if (_settings.RadialWheel != null)
        {
            RegisterSingleHotkey(HOTKEY_NAME_RADIAL_WHEEL, HOTKEY_RADIAL_WHEEL_ID, _settings.RadialWheel);
        }
        if (_settings.IslandQuickSwitch != null)
        {
            RegisterSingleHotkey(HOTKEY_NAME_ISLAND_SWITCH, HOTKEY_ISLAND_SWITCH_ID, _settings.IslandQuickSwitch);
        }

        if (_settings.GameChatPriority != null)
            RegisterSingleHotkey("GameChatPriority", HOTKEY_GAME_CHAT_ID, _settings.GameChatPriority);

        return allOk;
    }

    private bool RegisterSingleHotkey(string name, int id, HotkeyBinding binding)
    {
        string comboStr = FormatBinding(binding);

        if (!binding.Enabled)
        {
            _registeredHotkeys[name] = false;
            _hotkeyDetails[name] = new HotkeyStatus(name, comboStr, false, 0, "Disabled in settings");
            return false;
        }

        if (!TryParseBinding(binding, out uint modifiers, out uint vk))
        {
            _registeredHotkeys[name] = false;
            _hotkeyDetails[name] = new HotkeyStatus(name, comboStr, false, 87, "Invalid key combination");
            return false;
        }

        // Unregister first if previously registered
        Win32Native.UnregisterHotKey(_messageHwnd, id);

        bool success = Win32Native.RegisterHotKey(_messageHwnd, id, modifiers, vk);
        if (success)
        {
            _registeredHotkeys[name] = true;
            _hotkeyDetails[name] = new HotkeyStatus(name, comboStr, true, 0, null);
            return true;
        }

        int lastError = Marshal.GetLastWin32Error();
        _registeredHotkeys[name] = false;
        _hotkeyDetails[name] = new HotkeyStatus(name, comboStr, false, lastError, $"Failed to register hotkey '{comboStr}' (Error {lastError})");
        return false;
    }

    public void UnregisterAll()
    {
        lock (_syncLock)
        {
            UnregisterAllInternal();
        }
    }

    private void UnregisterAllInternal()
    {
        if (_messageHwnd == nint.Zero)
            return;

        Win32Native.UnregisterHotKey(_messageHwnd, HOTKEY_FLYOUT_ID);
        Win32Native.UnregisterHotKey(_messageHwnd, HOTKEY_CYCLE_PLAYBACK_ID);
        Win32Native.UnregisterHotKey(_messageHwnd, HOTKEY_CYCLE_CAPTURE_ID);
        Win32Native.UnregisterHotKey(_messageHwnd, HOTKEY_MIC_MUTE_ID);
        Win32Native.UnregisterHotKey(_messageHwnd, HOTKEY_SWAP_PLAYBACK_ID);
        Win32Native.UnregisterHotKey(_messageHwnd, HOTKEY_FOCUS_MODE_ID);
        Win32Native.UnregisterHotKey(_messageHwnd, HOTKEY_COMMAND_PALETTE_ID);
        Win32Native.UnregisterHotKey(_messageHwnd, HOTKEY_RADIAL_WHEEL_ID);
        Win32Native.UnregisterHotKey(_messageHwnd, HOTKEY_ISLAND_SWITCH_ID);
        Win32Native.UnregisterHotKey(_messageHwnd, HOTKEY_GAME_CHAT_ID);

        foreach (var key in _registeredHotkeys.Keys)
        {
            _registeredHotkeys[key] = false;
        }
    }

    public void Rebind(HotkeysSettings settings)
    {
        lock (_syncLock)
        {
            _settings = settings ?? new HotkeysSettings();
            PopulateInitialStatuses();
            if (_messageHwnd != nint.Zero)
            {
                UnregisterAllInternal();
                RegisterAllInternal();
            }
        }
    }

    private void PopulateInitialStatuses()
    {
        SetInitialStatus(HOTKEY_NAME_FLYOUT, _settings.OpenFlyout);
        SetInitialStatus(HOTKEY_NAME_CYCLE_PLAYBACK, _settings.CycleOutputDevices);
        SetInitialStatus(HOTKEY_NAME_CYCLE_CAPTURE, _settings.CycleInputDevices);
        SetInitialStatus(HOTKEY_NAME_MIC_MUTE, _settings.ToggleGlobalMicMute);
        if (_settings.SwapPreviousPlayback != null) SetInitialStatus(HOTKEY_NAME_SWAP_PLAYBACK, _settings.SwapPreviousPlayback);
        if (_settings.FocusMode != null) SetInitialStatus(HOTKEY_NAME_FOCUS_MODE, _settings.FocusMode);
        if (_settings.CommandPalette != null) SetInitialStatus(HOTKEY_NAME_COMMAND_PALETTE, _settings.CommandPalette);
        if (_settings.RadialWheel != null) SetInitialStatus(HOTKEY_NAME_RADIAL_WHEEL, _settings.RadialWheel);
        if (_settings.GameChatPriority != null) SetInitialStatus("GameChatPriority", _settings.GameChatPriority);
        if (_settings.IslandQuickSwitch != null) SetInitialStatus(HOTKEY_NAME_ISLAND_SWITCH, _settings.IslandQuickSwitch);
    }

    private void SetInitialStatus(string name, HotkeyBinding binding)
    {
        string comboStr = FormatBinding(binding);
        if (!binding.Enabled)
        {
            _registeredHotkeys[name] = false;
            _hotkeyDetails[name] = new HotkeyStatus(name, comboStr, false, 0, "Disabled in settings");
        }
        else
        {
            _registeredHotkeys[name] = false;
            _hotkeyDetails[name] = new HotkeyStatus(name, comboStr, false, 0, "Not registered");
        }
    }

    public static bool TryParseBinding(HotkeyBinding binding, out uint modifiers, out uint vk)
    {
        modifiers = Win32Native.MOD_NOREPEAT; // Mandatory to avoid repeat key strobing
        vk = 0;

        if (binding.Modifiers != null)
        {
            foreach (var mod in binding.Modifiers)
            {
                if (string.Equals(mod, "Win", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(mod, "Windows", StringComparison.OrdinalIgnoreCase))
                {
                    modifiers |= Win32Native.MOD_WIN;
                }
                else if (string.Equals(mod, "Alt", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(mod, "Menu", StringComparison.OrdinalIgnoreCase))
                {
                    modifiers |= Win32Native.MOD_ALT;
                }
                else if (string.Equals(mod, "Ctrl", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(mod, "Control", StringComparison.OrdinalIgnoreCase))
                {
                    modifiers |= Win32Native.MOD_CONTROL;
                }
                else if (string.Equals(mod, "Shift", StringComparison.OrdinalIgnoreCase))
                {
                    modifiers |= Win32Native.MOD_SHIFT;
                }
            }
        }

        if (string.IsNullOrWhiteSpace(binding.Key))
            return false;

        string key = binding.Key.Trim();

        if (key.Length == 1)
        {
            char c = char.ToUpperInvariant(key[0]);
            if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
            {
                vk = c;
                return true;
            }
        }

        if (key.StartsWith("F", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(key.Substring(1), out int fNum) && fNum >= 1 && fNum <= 24)
        {
            vk = (uint)(0x70 + (fNum - 1));
            return true;
        }

        vk = key.ToUpperInvariant() switch
        {
            "SPACE" => 0x20,
            "ESC" or "ESCAPE" => 0x1B,
            "ENTER" or "RETURN" => 0x0D,
            "TAB" => 0x09,
            "BACK" or "BACKSPACE" => 0x08,
            "PAUSE" => 0x13,
            "CAPS" or "CAPSLOCK" or "CAPITAL" => 0x14,
            "PAGEUP" => 0x21,
            "PAGEDOWN" or "NEXT" => 0x22,
            "END" => 0x23,
            "HOME" => 0x24,
            "LEFT" => 0x25,
            "UP" => 0x26,
            "RIGHT" => 0x27,
            "DOWN" => 0x28,
            "INSERT" => 0x2D,
            "DELETE" => 0x2E,
            _ => 0
        };

        return vk != 0;
    }

    private static string FormatBinding(HotkeyBinding binding)
    {
        var parts = new List<string>();
        if (binding.Modifiers != null)
        {
            parts.AddRange(binding.Modifiers);
        }
        if (!string.IsNullOrEmpty(binding.Key))
        {
            parts.Add(binding.Key);
        }
        return string.Join("+", parts);
    }

    public void Dispose()
    {
        lock (_syncLock)
        {
            if (_disposed) return;
            _disposed = true;

            if (_messageHwnd != nint.Zero)
            {
                if (!_isExternalHwnd)
                {
                    Win32Native.PostMessage(_messageHwnd, Win32Native.WM_CLOSE, 0, 0);
                    if (_messageThread != null && _messageThread.IsAlive)
                    {
                        _messageThread.Join(TimeSpan.FromSeconds(2));
                    }
                }
                else
                {
                    UnregisterAllInternal();
                    _messageHwnd = nint.Zero;
                }
            }

            _initSignal.Dispose();
        }
        GC.SuppressFinalize(this);
    }
}
