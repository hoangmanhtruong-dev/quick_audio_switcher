using System;
using Microsoft.Win32;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services;

public sealed class SessionLockWatcher : ISessionLockWatcher
{
    private readonly IAudioDeviceService _deviceService;
    private readonly SettingsManager _settingsManager;
    private readonly IPushToTalkService? _pttService;
    private readonly object _syncLock = new();

    private bool _wasMutedBeforeLock = true;
    private bool _isRunning;
    private bool _disposed;

    public bool IsRunning => _isRunning;
    public bool WasMutedBeforeLock => _wasMutedBeforeLock;

    public event EventHandler? SessionLocked;
    public event EventHandler? SessionUnlocked;

    public SessionLockWatcher(
        IAudioDeviceService deviceService,
        SettingsManager settingsManager,
        IPushToTalkService? pttService = null)
    {
        _deviceService = deviceService ?? throw new ArgumentNullException(nameof(deviceService));
        _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
        _pttService = pttService;
    }

    public void Start()
    {
        lock (_syncLock)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(SessionLockWatcher));

            if (_isRunning)
                return;

            _isRunning = true;
            try
            {
                SystemEvents.SessionSwitch += OnSessionSwitch;
            }
            catch (System.Exception swallowedEx2)
            {
                QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx2);
                // In non-interactive or testing environments where SystemEvents might fail
            }
        }
    }

    public void Stop()
    {
        lock (_syncLock)
        {
            if (!_isRunning)
                return;

            _isRunning = false;
            try
            {
                SystemEvents.SessionSwitch -= OnSessionSwitch;
            }
            catch (System.Exception swallowedEx1) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx1); }
        }
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        HandleSessionSwitchReason(e.Reason);
    }

    public void SimulateSessionSwitch(SessionSwitchReason reason)
    {
        HandleSessionSwitchReason(reason);
    }

    private void HandleSessionSwitchReason(SessionSwitchReason reason)
    {
        var settings = _settingsManager.CurrentSettings;

        if (reason == SessionSwitchReason.SessionLock || reason == SessionSwitchReason.ConsoleDisconnect)
        {
            if (settings.General.AutoMuteOnLock)
            {
                // 1. Force reset PTT state if user was pressing key when locking
                _pttService?.ResetState();

                // 2. Query current mic state and immediately mute
                var mic = _deviceService.GetDefaultDevice(EDataFlow.eCapture, ERole.eCommunications)
                       ?? _deviceService.GetDefaultDevice(EDataFlow.eCapture, ERole.eConsole);

                if (mic != null)
                {
                    _wasMutedBeforeLock = mic.IsMuted;
                    _deviceService.SetMasterMute(mic.Id, true);
                }

                SessionLocked?.Invoke(this, EventArgs.Empty);
            }
        }
        else if (reason == SessionSwitchReason.SessionUnlock || reason == SessionSwitchReason.ConsoleConnect)
        {
            if (settings.General.AutoMuteOnLock)
            {
                // Conflict Resolution: If PTT is enabled, microphone MUST REMAIN MUTED
                bool isPttActiveOrEnabled = (_pttService != null && _pttService.IsEnabled)
                                         || settings.Hotkeys.PushToTalk.Enabled;

                if (!isPttActiveOrEnabled && settings.General.RestoreMicOnUnlock)
                {
                    var mic = _deviceService.GetDefaultDevice(EDataFlow.eCapture, ERole.eCommunications)
                           ?? _deviceService.GetDefaultDevice(EDataFlow.eCapture, ERole.eConsole);

                    // Only restore if the mic was NOT muted prior to lock
                    if (mic != null && !_wasMutedBeforeLock)
                    {
                        _deviceService.SetMasterMute(mic.Id, false);
                    }
                }

                SessionUnlocked?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public void Dispose()
    {
        lock (_syncLock)
        {
            if (_disposed) return;
            _disposed = true;
            Stop();
        }
        GC.SuppressFinalize(this);
    }
}
