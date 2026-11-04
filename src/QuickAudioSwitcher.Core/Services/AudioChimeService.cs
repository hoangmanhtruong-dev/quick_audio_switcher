using System;
using System.Runtime.InteropServices;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services;

public sealed class AudioChimeService : IAudioChimeService
{
    private readonly SettingsManager? _settingsManager;
    private readonly Func<bool>? _isMuteChimeEnabled;
    private readonly Func<bool>? _isSwitchChimeEnabled;

    private readonly byte[] _muteChimeWav;
    private readonly byte[] _unmuteChimeWav;
    private readonly byte[] _deviceSwitchedChimeWav;

    private GCHandle _muteHandle;
    private GCHandle _unmuteHandle;
    private GCHandle _switchHandle;

    private readonly nint _mutePtr;
    private readonly nint _unmutePtr;
    private readonly nint _switchPtr;

    private bool _disposed;

    public AudioChimeService(
        SettingsManager? settingsManager = null,
        Func<bool>? isMuteChimeEnabled = null,
        Func<bool>? isSwitchChimeEnabled = null)
    {
        _settingsManager = settingsManager;
        _isMuteChimeEnabled = isMuteChimeEnabled;
        _isSwitchChimeEnabled = isSwitchChimeEnabled;

        // 1. Pre-synthesize in-memory PCM WAV buffers (< 0.2 ms CPU, ~16.5 KB RAM)
        _muteChimeWav = AudioToneSynthesizer.GenerateDualToneWav(freq1: 220, freq2: 180, durationMs1: 40, durationMs2: 40);
        _unmuteChimeWav = AudioToneSynthesizer.GenerateDualToneWav(freq1: 440, freq2: 880, durationMs1: 40, durationMs2: 40);
        _deviceSwitchedChimeWav = AudioToneSynthesizer.GenerateDecayingToneWav(freq: 1000, durationMs: 30);

        // 2. Pin memory permanently to guarantee GC does not move buffers during async Win32 playback
        _muteHandle = GCHandle.Alloc(_muteChimeWav, GCHandleType.Pinned);
        _unmuteHandle = GCHandle.Alloc(_unmuteChimeWav, GCHandleType.Pinned);
        _switchHandle = GCHandle.Alloc(_deviceSwitchedChimeWav, GCHandleType.Pinned);

        _mutePtr = _muteHandle.AddrOfPinnedObject();
        _unmutePtr = _unmuteHandle.AddrOfPinnedObject();
        _switchPtr = _switchHandle.AddrOfPinnedObject();
    }

    public void PlayMicMutedChime()
    {
        if (!IsMuteChimeActive()) return;
        PlayAsyncInternal(_mutePtr);
    }

    public void PlayMicUnmutedChime()
    {
        if (!IsMuteChimeActive()) return;
        PlayAsyncInternal(_unmutePtr);
    }

    public void PlayDeviceSwitchedChime()
    {
        if (!IsSwitchChimeActive()) return;
        PlayAsyncInternal(_switchPtr);
    }

    private void PlayAsyncInternal(nint bufferPtr)
    {
        if (_disposed || bufferPtr == nint.Zero) return;
        try
        {
            Win32Native.PlaySound(bufferPtr, nint.Zero, Win32Native.SND_CHIME_FLAGS);
        }
        catch (System.Exception swallowedEx2)
        {
            QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx2);
            // Shield against environments where winmm is mocked or unavailable
        }
    }

    private bool IsMuteChimeActive()
    {
        if (_isMuteChimeEnabled != null)
            return _isMuteChimeEnabled();

        if (_settingsManager != null)
            return _settingsManager.CurrentSettings.General.PlayChimeOnMuteToggle;

        return true;
    }

    private bool IsSwitchChimeActive()
    {
        if (_isSwitchChimeEnabled != null)
            return _isSwitchChimeEnabled();

        if (_settingsManager != null)
            return _settingsManager.CurrentSettings.Osd.PlayAudioCueOnSwitch;

        return true;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        // Abort any ongoing sound playback immediately
        try
        {
            Win32Native.PlaySound(nint.Zero, nint.Zero, Win32Native.SND_PURGE);
        }
        catch (System.Exception swallowedEx1) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx1); }

        if (_muteHandle.IsAllocated) _muteHandle.Free();
        if (_unmuteHandle.IsAllocated) _unmuteHandle.Free();
        if (_switchHandle.IsAllocated) _switchHandle.Free();

        GC.SuppressFinalize(this);
    }
}
