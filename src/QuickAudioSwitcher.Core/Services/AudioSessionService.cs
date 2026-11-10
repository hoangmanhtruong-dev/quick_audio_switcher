using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services
{
    public sealed class AudioSessionService : IAudioSessionService, IAudioSessionNotification
    {
        private readonly IAudioDeviceService _deviceService;
        private readonly SettingsManager _settingsManager;
        private readonly IMMDeviceEnumerator _deviceEnumerator;
        private readonly ConcurrentDictionary<string, float> _pendingVolumeMap = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, SessionGroupHolder> _activeGroups = new(StringComparer.OrdinalIgnoreCase);
        private readonly object _refreshLock = new();
        private readonly object _peakLock = new();

        // Serializes swapping the session manager. Never taken by COM callbacks (see OnSessionCreated), so it
        // can be held while UnregisterSessionNotification waits for in-flight callbacks to finish.
        private readonly object _managerSwapLock = new();
        private int _sessionRefreshQueued;
        private int _managerRefreshQueued;

        private readonly ConcurrentDictionary<string, int> _dirtyAppMemory = new(StringComparer.OrdinalIgnoreCase);
        private readonly System.Threading.Timer _saveDebounceTimer;
        private IAudioSessionManager2? _currentSessionManager;
        private CancellationTokenSource? _peakCts;
        private bool _isMonitoringPeak;
        /// <summary>How many parts of the app currently need live peak levels (the flyout, smart ducking...).</summary>
        private int _peakUsers;
        private bool _disposed;

        public event EventHandler? SessionsChanged;
        public event EventHandler<(string GroupKey, float Volume, bool IsMuted)>? SessionVolumeChanged;

        public AudioSessionService(IAudioDeviceService deviceService, SettingsManager? settingsManager = null)
        {
            _deviceService = deviceService;
            _settingsManager = settingsManager ?? new SettingsManager();
            // Create the enumerator (and therefore every session object) in the MTA: refreshes run on the thread
            // pool and keeping every session object in one apartment avoids cross-apartment marshaling surprises.
            _deviceEnumerator = Task.Run(() => (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject()).GetAwaiter().GetResult();
            _saveDebounceTimer = new System.Threading.Timer(_ => FlushSettings(), null, Timeout.Infinite, Timeout.Infinite);

            _deviceService.DefaultDeviceChanged += OnDefaultDeviceChanged;
            _deviceService.DevicesChanged += OnDevicesChanged;

            if (NeedsMta) Task.Run(RefreshSessionManager).GetAwaiter().GetResult();
            else RefreshSessionManager();
        }

        private static bool NeedsMta => Thread.CurrentThread.GetApartmentState() == ApartmentState.STA;

        // Device changes arrive on the UI thread (SetDefaultDevice) or inside IMMNotificationClient callbacks.
        // Re-binding the session manager there is unsafe (it can wait on audio callbacks), so do it in the background.
        private void OnDefaultDeviceChanged(object? sender, (string DeviceId, ERole Role) e)
        {
            if (e.Role == ERole.eMultimedia || e.Role == ERole.eConsole)
            {
                QueueManagerRefresh();
            }
        }

        private void OnDevicesChanged(object? sender, EventArgs e) => QueueManagerRefresh();

        private void QueueManagerRefresh()
        {
            if (Interlocked.Exchange(ref _managerRefreshQueued, 1) == 1) return; // a refresh is already pending
            Task.Run(() =>
            {
                Interlocked.Exchange(ref _managerRefreshQueued, 0);
                if (_disposed) return;
                try
                {
                    RefreshSessionManager();
                    SessionsChanged?.Invoke(this, EventArgs.Empty);
                }
                catch (Exception ex)
                {
                    DiagnosticLogger.Instance.LogError("[AudioSessionService] Session manager refresh failed", ex);
                }
            });
        }

        /// <summary>Re-enumerate sessions in the background (used from COM callbacks, which must not block).</summary>
        private void QueueSessionRefresh()
        {
            if (Interlocked.Exchange(ref _sessionRefreshQueued, 1) == 1) return;
            Task.Run(() =>
            {
                Interlocked.Exchange(ref _sessionRefreshQueued, 0);
                if (_disposed) return;
                try
                {
                    lock (_refreshLock)
                    {
                        RefreshActiveSessionsInternal();
                    }
                    SessionsChanged?.Invoke(this, EventArgs.Empty);
                }
                catch (Exception ex)
                {
                    DiagnosticLogger.Instance.LogError("[AudioSessionService] Session refresh failed", ex);
                }
            });
        }

        private void RefreshSessionManager()
        {
            lock (_managerSwapLock)
            {
                // 1. Detach the old manager OUTSIDE _refreshLock: UnregisterSessionNotification blocks until running
                //    OnSessionCreated callbacks return, and those must never wait on a lock we hold (deadlock = app hang).
                IAudioSessionManager2? old;
                lock (_refreshLock)
                {
                    old = _currentSessionManager;
                    _currentSessionManager = null;
                }
                if (old != null)
                {
                    try { old.UnregisterSessionNotification(this); } catch (System.Exception swallowedEx1) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx1); }
                    try { Marshal.ReleaseComObject(old); } catch (System.Exception releaseEx) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(releaseEx); }
                }

                lock (_refreshLock)
                {
                int hr = _deviceEnumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out var device);
                if (AudioHResults.IsSuccess(hr) && device != null)
                {
                    try
                    {
                        Guid iid = typeof(IAudioSessionManager2).GUID;
                        hr = device.Activate(ref iid, ClsCtx.CLSCTX_ALL, IntPtr.Zero, out object sessionMgrObj);
                        if (AudioHResults.IsSuccess(hr) && sessionMgrObj != null)
                        {
                            _currentSessionManager = (IAudioSessionManager2)sessionMgrObj;
                            _currentSessionManager.RegisterSessionNotification(this);
                        }
                    }
                    catch (System.Exception swallowedEx9)
                    {
                        QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx9);
                        // Endpoint invalidated
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(device);
                    }
                }

                RefreshActiveSessionsInternal();
                }
            }
        }

        private void RefreshActiveSessionsInternal()
        {
            if (_currentSessionManager == null)
            {
                DisposeActiveGroups();
                return;
            }

            int hr = _currentSessionManager.GetSessionEnumerator(out var sessionEnum);
            if (!AudioHResults.IsSuccess(hr) || sessionEnum == null)
            {
                DisposeActiveGroups();
                return;
            }

            try
            {
                hr = sessionEnum.GetCount(out int count);
                if (!AudioHResults.IsSuccess(hr))
                {
                    DisposeActiveGroups();
                    return;
                }

                var newGroups = new Dictionary<string, SessionGroupHolder>(StringComparer.OrdinalIgnoreCase);

                for (int i = 0; i < count; i++)
                {
                    hr = sessionEnum.GetSession(i, out var sessionControl);
                    if (!AudioHResults.IsSuccess(hr) || sessionControl == null) continue;

                    sessionControl.GetState(out var state);
                    if (state == AudioSessionState.AudioSessionStateExpired)
                    {
                        Marshal.ReleaseComObject(sessionControl);
                        continue;
                    }

                    int pid = 0;
                    bool isSystemSounds = false;

                    if (sessionControl is IAudioSessionControl2 control2)
                    {
                        control2.GetProcessId(out uint rawPid);
                        pid = (int)rawPid;
                        isSystemSounds = (control2.IsSystemSoundsSession() == 0);
                    }

                    string groupKey;
                    string procName;
                    string dispName;
                    string? iconPath = null;

                    if (isSystemSounds || pid == 0)
                    {
                        groupKey = "#systemsounds";
                        procName = "System Sounds";
                        dispName = CoreText.Get("Core_SystemSounds", "System sounds");
                    }
                    else
                    {
                        var info = ResolveProcessInfo(pid);
                        procName = info.ProcName;
                        groupKey = procName;
                        dispName = info.DispName;
                        iconPath = info.IconPath;
                    }

                    float volume = 1.0f;
                    bool isMuted = false;
                    ISimpleAudioVolume? simpleVol = sessionControl as ISimpleAudioVolume;
                    if (simpleVol != null)
                    {
                        simpleVol.GetMasterVolume(out volume);
                        simpleVol.GetMute(out isMuted);
                    }

                    IAudioMeterInformation? meter = sessionControl as IAudioMeterInformation;

                    if (!newGroups.TryGetValue(groupKey, out var holder))
                    {
                        float existingPeak = 0.0f;
                        if (_activeGroups.TryGetValue(groupKey, out var existingHolder))
                        {
                            existingPeak = existingHolder.SmoothedPeak;
                        }

                        holder = new SessionGroupHolder
                        {
                            GroupKey = groupKey,
                            PrimaryProcessId = pid,
                            ProcessName = procName,
                            DisplayName = dispName,
                            IconPath = iconPath,
                            Volume = volume,
                            IsMuted = isMuted,
                            SmoothedPeak = existingPeak
                        };
                        newGroups[groupKey] = holder;
                    }

                    if (pid != 0 && !holder.ProcessIds.Contains(pid))
                    {
                        holder.ProcessIds.Add(pid);
                    }

                    if (simpleVol != null)
                    {
                        holder.Volumes.Add(simpleVol);
                    }

                    if (meter != null)
                    {
                        holder.AddMeter(meter);
                    }

                    holder.Controls.Add(sessionControl);
                }

                // Swap groups cleanly
                DisposeActiveGroups();
                foreach (var kvp in newGroups)
                {
                    _activeGroups[kvp.Key] = kvp.Value;
                }
            }
            finally
            {
                Marshal.ReleaseComObject(sessionEnum);
            }
        }

        private void DisposeActiveGroups()
        {
            foreach (var g in _activeGroups.Values)
            {
                g.Dispose();
            }
            _activeGroups.Clear();
        }

        public IReadOnlyList<AudioSessionGroupInfo> GetActiveSessions()
        {
            return _activeGroups.Values.Select(g => new AudioSessionGroupInfo(
                GroupKey: g.GroupKey,
                PrimaryProcessId: g.PrimaryProcessId,
                ProcessName: g.ProcessName,
                DisplayName: g.DisplayName,
                IconPath: g.IconPath,
                Volume: g.Volume,
                IsMuted: g.IsMuted,
                PeakValue: g.SmoothedPeak
            )).ToList();
        }

        public AudioSessionGroupInfo? GetSessionByProcessId(int processId)
        {
            var group = _activeGroups.Values.FirstOrDefault(g => g.PrimaryProcessId == processId || g.ProcessIds.Contains(processId));
            if (group != null)
            {
                return new AudioSessionGroupInfo(
                    GroupKey: group.GroupKey,
                    PrimaryProcessId: group.PrimaryProcessId,
                    ProcessName: group.ProcessName,
                    DisplayName: group.DisplayName,
                    IconPath: group.IconPath,
                    Volume: group.Volume,
                    IsMuted: group.IsMuted,
                    PeakValue: group.SmoothedPeak
                );
            }
            return null;
        }

        public void SetSessionVolume(string groupKey, float volumeLinear, bool isTransient = false)
        {
            if (NeedsMta) { Task.Run(() => SetSessionVolume(groupKey, volumeLinear, isTransient)).GetAwaiter().GetResult(); return; }
            float clamped = Math.Clamp(volumeLinear, 0.0f, 1.0f);
            lock (_refreshLock)
            {
                if (_activeGroups.TryGetValue(groupKey, out var group))
                {
                    group.Volume = clamped;
                    Guid eventContext = Guid.Empty;
                    foreach (var vol in group.Volumes)
                    {
                        try
                        {
                            vol.SetMasterVolume(clamped, ref eventContext);
                        }
                        catch (System.Exception swallowedEx2) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx2); }
                    }

                    // Fix SVC-02: Transient ducking volume should not be scheduled for disk persistence
                    if (!isTransient)
                    {
                        ScheduleAppMemorySave(groupKey, AudioMath.AmplitudeToPercent(clamped));
                    }

                    SessionVolumeChanged?.Invoke(this, (groupKey, clamped, group.IsMuted));
                }
                else
                {
                    // Cache pending volume for inactive session
                    _pendingVolumeMap[groupKey] = clamped;
                    if (!isTransient)
                    {
                        ScheduleAppMemorySave(groupKey, AudioMath.AmplitudeToPercent(clamped));
                    }
                }
            }
        }

        public void SetSessionMute(string groupKey, bool isMuted)
        {
            if (NeedsMta) { Task.Run(() => SetSessionMute(groupKey, isMuted)).GetAwaiter().GetResult(); return; }
            lock (_refreshLock)
            {
                if (_activeGroups.TryGetValue(groupKey, out var group))
                {
                    group.IsMuted = isMuted;
                    Guid eventContext = Guid.Empty;
                    foreach (var vol in group.Volumes)
                    {
                        try
                        {
                            vol.SetMute(isMuted, ref eventContext);
                        }
                        catch (System.Exception swallowedEx3) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx3); }
                    }

                    SessionVolumeChanged?.Invoke(this, (groupKey, group.Volume, isMuted));
                }
            }
        }

        public void AdjustSessionVolumeByProcessId(int processId, float deltaPercent)
        {
            if (NeedsMta) { Task.Run(() => AdjustSessionVolumeByProcessId(processId, deltaPercent)).GetAwaiter().GetResult(); return; }
            float deltaLinear = deltaPercent;
            var group = GetSessionByProcessId(processId);
            if (group != null)
            {
                float newVolume = Math.Clamp(group.Volume + deltaLinear, 0.0f, 1.0f);
                SetSessionVolume(group.GroupKey, newVolume);
            }
            else
            {
                // Inactive session caching (EC-5) with atomic delta aggregation
                string? procName = ResolveProcessName(processId);
                string groupKey = !string.IsNullOrEmpty(procName) ? procName : $"process_{processId}";

                float newVol = _pendingVolumeMap.AddOrUpdate(
                    groupKey,
                    _ =>
                    {
                        float baseVol = 1.0f;
                        try
                        {
                            var s = _settingsManager.CurrentSettings;
                            if (s.PerAppMemory.TryGetValue(groupKey, out var mem))
                            {
                                baseVol = AudioMath.PercentToAmplitude(mem.LastVolumePercent);
                            }
                        }
                        catch (System.Exception swallowedEx4) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx4); }
                        return Math.Clamp(baseVol + deltaLinear, 0.0f, 1.0f);
                    },
                    (_, current) => Math.Clamp(current + deltaLinear, 0.0f, 1.0f)
                );

                ScheduleAppMemorySave(groupKey, AudioMath.AmplitudeToPercent(newVol));
            }
        }

        private void ScheduleAppMemorySave(string groupKey, int volumePercent)
        {
            _dirtyAppMemory[groupKey] = volumePercent;
            _saveDebounceTimer.Change(350, Timeout.Infinite);
        }

        public void FlushSettings()
        {
            if (_dirtyAppMemory.IsEmpty) return;

            lock (_refreshLock)
            {
                try
                {
                    var settings = _settingsManager.CurrentSettings;
                    bool changed = false;
                    foreach (var kvp in _dirtyAppMemory)
                    {
                        string existingDeviceId = "";
                        if (settings.PerAppMemory.TryGetValue(kvp.Key, out var existing))
                        {
                            existingDeviceId = existing.PreferredRenderDeviceId;
                        }
                        settings.PerAppMemory[kvp.Key] = new AppMemoryEntry(kvp.Value, existingDeviceId);
                        changed = true;
                    }
                    if (changed)
                    {
                        _settingsManager.SaveSettings(settings);
                    }
                    _dirtyAppMemory.Clear();
                }
                catch (System.Exception swallowedEx5) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx5); }
            }
        }

        public void StartPeakMonitoring()
        {
            lock (_peakLock)
            {
                _peakUsers++;
                if (_isMonitoringPeak) return;
                _isMonitoringPeak = true;
                _peakCts = new CancellationTokenSource();
                _ = RunPeakMonitoringLoopAsync(_peakCts.Token);
            }
        }

        public void StopPeakMonitoring()
        {
            lock (_peakLock)
            {
                // Reference counted: closing the flyout must not stop the measuring that smart ducking still needs.
                if (_peakUsers > 0) _peakUsers--;
                if (_peakUsers > 0) return;
                if (!_isMonitoringPeak) return;
                _isMonitoringPeak = false;
                _peakCts?.Cancel();
                _peakCts?.Dispose();
                _peakCts = null;

                foreach (var group in _activeGroups.Values)
                {
                    group.SmoothedPeak = 0.0f;
                }
            }
        }

        private async Task RunPeakMonitoringLoopAsync(CancellationToken ct)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(16.666));
            try
            {
                while (await timer.WaitForNextTickAsync(ct))
                {
                    try
                    {
                        var groups = _activeGroups.Values.ToArray();
                        foreach (var group in groups)
                        {
                            float maxRaw = 0.0f;
                            var meters = group.GetMetersSnapshot();
                            foreach (var meter in meters)
                            {
                                try
                                {
                                    if (meter.GetPeakValue(out float raw) == 0 && raw > maxRaw)
                                    {
                                        maxRaw = raw;
                                    }
                                }
                                catch (System.Exception swallowedEx10)
                                {
                                    QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx10);
                                    // COM error or session ended
                                }
                            }
                            group.SmoothedPeak = AudioMath.SmoothPeakValue(maxRaw, group.SmoothedPeak);
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (Exception)
                    {
                        // Defensive catch prevents background timer crash from COM or collection anomalies
                    }
                }
            }
            catch (OperationCanceledException) { }
        }

        public int OnSessionCreated(IAudioSessionControl newSession)
        {
            if (newSession is IAudioSessionControl2 control2)
            {
                if (control2.GetProcessId(out uint pid) == 0 && pid != 0)
                {
                    string? procName = ResolveProcessName((int)pid);
                    if (!string.IsNullOrEmpty(procName) && _pendingVolumeMap.TryRemove(procName, out float targetVol))
                    {
                        if (newSession is ISimpleAudioVolume simpleVol)
                        {
                            Guid eventContext = Guid.Empty;
                            simpleVol.SetMasterVolume(targetVol, ref eventContext);
                        }
                    }
                }
            }

            // Never block inside this COM callback (UnregisterSessionNotification waits for it to return).
            QueueSessionRefresh();
            return AudioHResults.S_OK;
        }

        private static readonly ConcurrentDictionary<int, (string ProcName, string DispName, string? IconPath)> _processInfoCache = new();

        private static (string ProcName, string DispName, string? IconPath) ResolveProcessInfo(int pid)
        {
            if (pid <= 0) return ($"process_{pid}", $"process_{pid}", null);

            if (_processInfoCache.TryGetValue(pid, out var cached))
            {
                return cached;
            }

            string procName = $"process_{pid}";
            string dispName = procName;
            string? iconPath = null;

            try
            {
                // Query image path using PROCESS_QUERY_LIMITED_INFORMATION
                // Safe kernel query: works on protected/elevated processes, zero window messages, never hangs.
                nint hProcess = Win32Native.OpenProcess(Win32Native.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
                if (hProcess != nint.Zero)
                {
                    try
                    {
                        var sb = new System.Text.StringBuilder(1024);
                        uint size = (uint)sb.Capacity;
                        if (Win32Native.QueryFullProcessImageName(hProcess, 0, sb, ref size))
                        {
                            iconPath = sb.ToString();
                        }
                    }
                    finally
                    {
                        Win32Native.CloseHandle(hProcess);
                    }
                }

                if (!string.IsNullOrEmpty(iconPath))
                {
                    procName = System.IO.Path.GetFileNameWithoutExtension(iconPath).ToLowerInvariant();
                    dispName = System.IO.Path.GetFileNameWithoutExtension(iconPath);

                    if (System.IO.File.Exists(iconPath))
                    {
                        try
                        {
                            var fvi = System.Diagnostics.FileVersionInfo.GetVersionInfo(iconPath);
                            if (!string.IsNullOrWhiteSpace(fvi.FileDescription))
                            {
                                dispName = fvi.FileDescription;
                            }
                        }
                        catch (System.Exception swallowedEx6) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx6); }
                    }
                }
                else
                {
                    using var proc = Process.GetProcessById(pid);
                    procName = proc.ProcessName.ToLowerInvariant();
                    dispName = proc.ProcessName;
                }
            }
            catch (System.Exception swallowedEx11)
            {
                QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx11);
                // Process protected or terminated
            }

            if (_processInfoCache.Count > 256)
            {
                _processInfoCache.Clear();
            }

            var result = (procName, dispName, iconPath);
            _processInfoCache[pid] = result;
            return result;
        }

        private static string? ResolveProcessName(int pid)
        {
            if (pid <= 0) return null;
            return ResolveProcessInfo(pid).ProcName;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            lock (_peakLock) { _peakUsers = 0; }
            StopPeakMonitoring();

            FlushSettings();
            _saveDebounceTimer.Dispose();

            _deviceService.DefaultDeviceChanged -= OnDefaultDeviceChanged;
            _deviceService.DevicesChanged -= OnDevicesChanged;

            lock (_refreshLock)
            {
                if (_currentSessionManager != null)
                {
                    try { _currentSessionManager.UnregisterSessionNotification(this); } catch (System.Exception swallowedEx7) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx7); }
                    Marshal.ReleaseComObject(_currentSessionManager);
                    _currentSessionManager = null;
                }

                DisposeActiveGroups();
            }

            Marshal.ReleaseComObject(_deviceEnumerator);
        }

        private sealed class SessionGroupHolder : IDisposable
        {
            public string GroupKey { get; set; } = "";
            public int PrimaryProcessId { get; set; }
            public string ProcessName { get; set; } = "";
            public string DisplayName { get; set; } = "";
            public string? IconPath { get; set; }
            public float Volume { get; set; } = 1.0f;
            public bool IsMuted { get; set; }
            public float SmoothedPeak { get; set; }

            public object MeterLock { get; } = new();
            public List<ISimpleAudioVolume> Volumes { get; } = [];
            public List<IAudioMeterInformation> Meters { get; } = [];
            public List<IAudioSessionControl> Controls { get; } = [];
            public List<int> ProcessIds { get; } = [];

            public void AddMeter(IAudioMeterInformation meter)
            {
                lock (MeterLock)
                {
                    Meters.Add(meter);
                }
            }

            public IAudioMeterInformation[] GetMetersSnapshot()
            {
                lock (MeterLock)
                {
                    return Meters.ToArray();
                }
            }

            public void Dispose()
            {
                foreach (var c in Controls)
                {
                    try { Marshal.ReleaseComObject(c); } catch (System.Exception swallowedEx8) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx8); }
                }
                Controls.Clear();
                Volumes.Clear();
                lock (MeterLock)
                {
                    Meters.Clear();
                }
            }
        }
    }
}
