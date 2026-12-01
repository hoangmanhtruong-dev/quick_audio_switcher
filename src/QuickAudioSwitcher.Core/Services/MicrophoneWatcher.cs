using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using QuickAudioSwitcher.Core.Interop;

namespace QuickAudioSwitcher.Core.Services;

public class MicrophoneWatcher : IMicrophoneWatcher
{
    private const string ConsentStorePath = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone";
    private readonly IAudioDeviceService? _deviceService;
    private readonly IMMDeviceEnumerator? _deviceEnumerator;
    private readonly object _syncLock = new();
    private CancellationTokenSource? _pollCts;
    private Task? _pollTask;
    private bool _isMicActive;
    private bool _disposed;

    // Polling fast path: re-activating the capture session manager and re-reading ~15 registry keys every
    // 500 ms cost about 3 ms per poll. The manager is kept while the default microphone stays the same, and the
    // consent store (a slower, secondary source) is read every few polls.
    private const int RegistryEveryNPolls = 4;
    private int _pollCount;
    private List<string> _lastRegistryApps = [];
    private string? _cachedCaptureId;
    private IAudioSessionManager2? _cachedSessionManager;

    public bool IsRunning => _pollTask != null && !_pollTask.IsCompleted;
    public bool IsMicActive => _isMicActive;
    public IReadOnlyList<string> ActiveMicProcesses { get; private set; } = [];
    public string? PrimaryActiveProcessName => ActiveMicProcesses.FirstOrDefault();

    public event EventHandler<bool>? MicActiveStateChanged;
    public event EventHandler<IReadOnlyList<string>>? ActiveProcessesChanged;

    public MicrophoneWatcher(
        IAudioDeviceService? deviceService = null,
        IMMDeviceEnumerator? deviceEnumerator = null)
    {
        _deviceService = deviceService;
        _deviceEnumerator = deviceEnumerator ?? CreateDefaultEnumeratorSafe();
    }

    private static IMMDeviceEnumerator? CreateDefaultEnumeratorSafe()
    {
        try
        {
            return (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
        }
        catch (System.Exception swallowedEx4)
        {
            QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx4);
            return null; // Environments where COM is uninitialized or mocked
        }
    }

    public void Start()
    {
        lock (_syncLock)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(MicrophoneWatcher));
            if (IsRunning) return;

            _pollCts = new CancellationTokenSource();
            _pollTask = Task.Run(() => PollingLoopAsync(_pollCts.Token));

            // Initial immediate check via unified dual-path engine
            CheckActiveMicrophoneProcesses();
        }
    }

    public void Stop()
    {
        lock (_syncLock)
        {
            _pollCts?.Cancel();
            try
            {
                _pollTask?.Wait(TimeSpan.FromMilliseconds(200));
            }
            catch (System.Exception swallowedEx5)
            {
                QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx5);
                // Expected cancellation
            }
            _pollTask = null;
            _pollCts?.Dispose();
            _pollCts = null;
            ReleaseCachedSessionManager();
            _lastRegistryApps = [];
            _pollCount = 0;
            UpdateState(false, []);
        }
    }

    private async Task PollingLoopAsync(CancellationToken ct)
    {
        // 500 ms periodic timer guarantees sub-500ms reactive update to Mic Status Pill
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(500));
        while (!ct.IsCancellationRequested)
        {
            try
            {
                Poll();
                await timer.WaitForNextTickAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (System.Exception swallowedEx6)
            {
                QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx6);
                // Shield polling loop
            }
        }
    }

    /// <summary>One polling tick: cached WASAPI sessions every time, the registry every few ticks.</summary>
    public void Poll()
    {
        var activeApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var app in EnumerateWasapiCaptureSessions(useCache: true)) activeApps.Add(app);
        }
        catch (System.Exception ex)
        {
            QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(ex);
            ReleaseCachedSessionManager(); // start fresh next time
        }

        if (_pollCount++ % RegistryEveryNPolls == 0)
        {
            try { _lastRegistryApps = ReadConsentStoreRegistry(); }
            catch (System.Exception ex) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(ex); }
        }
        foreach (var app in _lastRegistryApps) activeApps.Add(app);

        var list = activeApps.ToList();
        UpdateState(list.Count > 0, list);
    }

    private void ReleaseCachedSessionManager()
    {
        var mgr = _cachedSessionManager;
        _cachedSessionManager = null;
        _cachedCaptureId = null;
        if (mgr != null)
        {
            try { Marshal.ReleaseComObject(mgr); }
            catch (System.Exception ex) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(ex); }
        }
    }

    /// <summary>
    /// Preserved for 100% backward compatibility with existing tests and SLA (&lt; 3000 ms for 1000 cycles).
    /// </summary>
    public void CheckConsentStoreRegistry()
    {
        var activeApps = ReadConsentStoreRegistry();
        bool active = activeApps.Count > 0;
        UpdateState(active, activeApps);
    }

    /// <summary>
    /// Unified dual-path resolution: WASAPI capture session enumeration + ConsentStore registry.
    /// </summary>
    public void CheckActiveMicrophoneProcesses()
    {
        var activeApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Path 1: Instant WASAPI Capture Session Enumeration
        try
        {
            var wasapiApps = EnumerateWasapiCaptureSessions();
            for (int i = 0; i < wasapiApps.Count; i++)
            {
                activeApps.Add(wasapiApps[i]);
            }
        }
        catch (System.Exception swallowedEx1) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx1); }

        // Path 2: Windows Privacy ConsentStore Registry (UWP + Win32)
        try
        {
            var consentApps = ReadConsentStoreRegistry();
            for (int i = 0; i < consentApps.Count; i++)
            {
                activeApps.Add(consentApps[i]);
            }
        }
        catch (System.Exception swallowedEx2) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx2); }

        var appList = activeApps.ToList();
        bool active = appList.Count > 0;
        UpdateState(active, appList);
    }

    public List<string> ReadConsentStoreRegistry()
    {
        var activeApps = new List<string>();
        try
        {
            using var baseKey = Registry.CurrentUser.OpenSubKey(ConsentStorePath);
            if (baseKey != null)
            {
                // 1. Packaged Store Apps
                foreach (var subKeyName in baseKey.GetSubKeyNames())
                {
                    if (string.Equals(subKeyName, "NonPackaged", StringComparison.OrdinalIgnoreCase))
                        continue;

                    using var appKey = baseKey.OpenSubKey(subKeyName);
                    if (appKey != null && IsSubKeyMicActive(appKey))
                    {
                        activeApps.Add(NormalizePackageName(subKeyName));
                    }
                }

                // 2. NonPackaged Win32 Apps
                using var nonPackagedKey = baseKey.OpenSubKey("NonPackaged");
                if (nonPackagedKey != null)
                {
                    foreach (var pathKeyName in nonPackagedKey.GetSubKeyNames())
                    {
                        using var appKey = nonPackagedKey.OpenSubKey(pathKeyName);
                        if (appKey != null && IsSubKeyMicActive(appKey))
                        {
                            string fileName = Path.GetFileName(pathKeyName.Replace('#', '\\'));
                            if (!string.Equals(fileName, "QuickAudioSwitcher.exe", StringComparison.OrdinalIgnoreCase))
                            {
                                activeApps.Add(fileName);
                            }
                        }
                    }
                }
            }
        }
        catch (System.Exception swallowedEx3) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx3); }

        return activeApps;
    }

    private List<string> EnumerateWasapiCaptureSessions(bool useCache = false)
    {
        var results = new List<string>();
        if (_deviceEnumerator == null) return results;

        int hr = _deviceEnumerator.GetDefaultAudioEndpoint(EDataFlow.eCapture, ERole.eCommunications, out var captureDev);
        if (!AudioHResults.IsSuccess(hr) || captureDev == null)
        {
            hr = _deviceEnumerator.GetDefaultAudioEndpoint(EDataFlow.eCapture, ERole.eConsole, out captureDev);
            if (!AudioHResults.IsSuccess(hr) || captureDev == null)
                return results;
        }

        try
        {
            IAudioSessionManager2? sessionMgr = null;
            bool owned = true; // true: released at the end of this call; false: the cached one stays alive

            if (useCache)
            {
                captureDev.GetId(out string captureId);
                if (_cachedSessionManager != null && string.Equals(_cachedCaptureId, captureId, StringComparison.Ordinal))
                {
                    sessionMgr = _cachedSessionManager;
                    owned = false;
                }
                else
                {
                    ReleaseCachedSessionManager();
                }
            }

            if (sessionMgr == null)
            {
                Guid iid = typeof(IAudioSessionManager2).GUID;
                hr = captureDev.Activate(ref iid, ClsCtx.CLSCTX_ALL, IntPtr.Zero, out object sessionMgrObj);
                if (AudioHResults.IsSuccess(hr) && sessionMgrObj is IAudioSessionManager2 activated)
                {
                    sessionMgr = activated;
                    if (useCache)
                    {
                        captureDev.GetId(out string newId);
                        _cachedSessionManager = activated;
                        _cachedCaptureId = newId;
                        owned = false;
                    }
                }
            }

            if (sessionMgr != null)
            {
                try
                {
                    hr = sessionMgr.GetSessionEnumerator(out var sessionEnum);
                    if (AudioHResults.IsSuccess(hr) && sessionEnum != null)
                    {
                        try
                        {
                            hr = sessionEnum.GetCount(out int count);
                            if (AudioHResults.IsSuccess(hr))
                            {
                                for (int i = 0; i < count; i++)
                                {
                                    hr = sessionEnum.GetSession(i, out var sessionControl);
                                    if (!AudioHResults.IsSuccess(hr) || sessionControl == null) continue;

                                    try
                                    {
                                        if (sessionControl is IAudioSessionControl2 ctrl2)
                                        {
                                            ctrl2.GetState(out AudioSessionState state);
                                            // Only sessions actively streaming audio are recording
                                            if (state == AudioSessionState.AudioSessionStateActive)
                                            {
                                                ctrl2.GetProcessId(out uint pid);
                                                if (pid > 0)
                                                {
                                                    string? procName = ResolveProcessNameSafe((int)pid);
                                                    if (!string.IsNullOrEmpty(procName) &&
                                                        !string.Equals(procName, "QuickAudioSwitcher.exe", StringComparison.OrdinalIgnoreCase))
                                                    {
                                                        results.Add(procName);
                                                    }
                                                }
                                            }
                                        }
                                    }
                                    finally
                                    {
                                        Marshal.ReleaseComObject(sessionControl);
                                    }
                                }
                            }
                        }
                        finally
                        {
                            Marshal.ReleaseComObject(sessionEnum);
                        }
                    }
                }
                finally
                {
                    if (owned) Marshal.ReleaseComObject(sessionMgr);
                }
            }
        }
        finally
        {
            Marshal.ReleaseComObject(captureDev);
        }

        return results;
    }

    private static string? ResolveProcessNameSafe(int pid)
    {
        if (pid <= 0) return null;
        try
        {
            using var proc = Process.GetProcessById(pid);
            string name = proc.ProcessName;
            if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                name += ".exe";
            return name;
        }
        catch (System.Exception swallowedEx7)
        {
            QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx7);
            return null;
        }
    }

    public static string NormalizePackageName(string packageKey)
    {
        if (string.IsNullOrWhiteSpace(packageKey)) return packageKey;
        int underscoreIdx = packageKey.IndexOf('_');
        string baseName = underscoreIdx > 0 ? packageKey[..underscoreIdx] : packageKey;
        if (baseName.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase))
            baseName = baseName["Microsoft.".Length..];
        if (baseName.EndsWith("App", StringComparison.OrdinalIgnoreCase))
            baseName = baseName[..^3];
        return baseName + ".exe";
    }

    private static bool IsSubKeyMicActive(RegistryKey key)
    {
        object? startObj = key.GetValue("LastUsedTimeStart");
        object? stopObj = key.GetValue("LastUsedTimeStop");
        if (startObj is long start && stopObj is long stop)
        {
            return stop == 0 || start > stop;
        }
        return false;
    }

    private void UpdateState(bool active, List<string> activeApps)
    {
        bool stateChanged = false;
        bool listChanged = false;
        IReadOnlyList<string> currentList;

        lock (_syncLock)
        {
            listChanged = ActiveMicProcesses.Count != activeApps.Count ||
                          !ActiveMicProcesses.SequenceEqual(activeApps, StringComparer.OrdinalIgnoreCase);

            if (_isMicActive != active)
            {
                _isMicActive = active;
                stateChanged = true;
            }

            if (listChanged || stateChanged)
            {
                ActiveMicProcesses = activeApps.AsReadOnly();
            }

            currentList = ActiveMicProcesses;
        }

        if (stateChanged)
        {
            MicActiveStateChanged?.Invoke(this, active);
        }

        if (listChanged)
        {
            ActiveProcessesChanged?.Invoke(this, currentList);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        GC.SuppressFinalize(this);
    }
}
