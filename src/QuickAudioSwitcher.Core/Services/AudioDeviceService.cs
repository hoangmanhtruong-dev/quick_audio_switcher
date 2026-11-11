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
    public sealed class AudioDeviceService : IAudioDeviceService, IMMNotificationClient
    {
        private readonly SettingsManager _settingsManager;
        private readonly IDeviceHijackGuard _hijackGuard;
        private readonly IBluetoothBatteryService? _batteryService;
        private readonly IMMDeviceEnumerator _enumerator;
        private readonly ConcurrentDictionary<string, VolumeCallbackWrapper> _volumeCallbacks = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, IAudioMeterInformation> _endpointMeters = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, (float Volume, bool IsMuted)> _lastKnownVolume = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, string> _deviceNameCache = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<EDataFlow, IReadOnlyList<AudioDeviceInfo>> _cachedDevices = new();
        private readonly object _deviceTrackerLock = new();
        private string? _lastUserPlaybackDeviceId;
        private string? _lastUserCaptureDeviceId;
        private string? _lastUserNonBluetoothCaptureDeviceId;
        private bool _disposed;

        public event EventHandler? DevicesChanged;
        public event EventHandler<(string DeviceId, float Volume, bool IsMuted)>? DeviceVolumeChanged;
        public event EventHandler<(string DeviceId, ERole Role)>? DefaultDeviceChanged;

        public AudioDeviceService(SettingsManager? settingsManager = null, IDeviceHijackGuard? hijackGuard = null, IBluetoothBatteryService? batteryService = null)
        {
            _settingsManager = settingsManager ?? new SettingsManager();
            _hijackGuard = hijackGuard ?? new DeviceHijackGuard(_settingsManager, this);
            _batteryService = batteryService;
            if (_batteryService != null)
            {
                _batteryService.BatteryLevelChanged += (s, e) => DevicesChanged?.Invoke(this, EventArgs.Empty);
            }
            // Bind IMMDeviceEnumerator to MTA thread pool to eliminate UI STA marshaling deadlocks (COM-01)
            _enumerator = Task.Run(() => (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject()).GetAwaiter().GetResult();
            _enumerator.RegisterEndpointNotificationCallback(this);

            // Volume-change callbacks must be registered from the MTA (see NeedsMta).
            if (NeedsMta) Task.Run(InitializeDefaultDeviceTrackers).GetAwaiter().GetResult();
            else InitializeDefaultDeviceTrackers();
        }

        /// <summary>
        /// Live peak level (0..1) of an endpoint from its IAudioMeterInformation. Meters are cached per device
        /// and dropped when the device goes away. Capture endpoints only report a level while some app is
        /// actually recording from them (that is how Windows exposes it).
        /// </summary>
        /// <summary>
        /// Endpoint work runs on a thread-pool (MTA) thread so COM calls never depend on the WPF STA's message pump
        /// or on cross-apartment marshaling. (The v2.x "volume snaps to 100%" bug was a wrong IAudioEndpointVolume
        /// IID, which made every Activate fail with E_NOINTERFACE; this routing is defensive, not that fix.)
        /// Event handlers raised from these threads must not block on the UI thread.
        /// </summary>
        private static bool NeedsMta => Thread.CurrentThread.GetApartmentState() == ApartmentState.STA;

        private static T RunOnMta<T>(Func<T> work) => Task.Run(work).GetAwaiter().GetResult();

        public float GetDevicePeak(string deviceId)
        {
            if (NeedsMta) return RunOnMta(() => GetDevicePeak(deviceId));
            if (string.IsNullOrEmpty(deviceId)) return 0f;
            try
            {
                if (!_endpointMeters.TryGetValue(deviceId, out var meter))
                {
                    if (_enumerator.GetDevice(deviceId, out var device) != 0 || device == null) return 0f;
                    Guid iid = typeof(IAudioMeterInformation).GUID;
                    int hr = device.Activate(ref iid, ClsCtx.CLSCTX_ALL, IntPtr.Zero, out object meterObj);
                    if (!AudioHResults.IsSuccess(hr) || meterObj is not IAudioMeterInformation activated) return 0f;
                    meter = _endpointMeters.GetOrAdd(deviceId, activated);
                }

                return meter.GetPeakValue(out float peak) == 0 ? Math.Clamp(peak, 0f, 1f) : 0f;
            }
            catch (Exception ex)
            {
                _endpointMeters.TryRemove(deviceId, out _);
                DiagnosticLogger.Instance.LogSwallowed(ex);
                return 0f;
            }
        }

        private void EnsureVolumeCallbackRegistered(IMMDevice device, string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId) || _volumeCallbacks.ContainsKey(deviceId)) return;

            try
            {
                Guid iid = typeof(IAudioEndpointVolume).GUID;
                int hr = device.Activate(ref iid, ClsCtx.CLSCTX_ALL, IntPtr.Zero, out object epVolObj);
                if (AudioHResults.IsSuccess(hr) && epVolObj != null)
                {
                    var epVol = (IAudioEndpointVolume)epVolObj;
                    var wrapper = new VolumeCallbackWrapper(deviceId, epVol, this);
                    if (!_volumeCallbacks.TryAdd(deviceId, wrapper))
                    {
                        wrapper.Dispose();
                    }
                }
            }
            catch (System.Exception swallowedEx8)
            {
                QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx8);
                // Device might not support endpoint volume or is being initialized
            }
        }

        private void EnsureVolumeCallbackRegistered(string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId) || _volumeCallbacks.ContainsKey(deviceId)) return;

            try
            {
                int hr = _enumerator.GetDevice(deviceId, out var device);
                if (AudioHResults.IsSuccess(hr) && device != null)
                {
                    try
                    {
                        EnsureVolumeCallbackRegistered(device, deviceId);
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(device);
                    }
                }
            }
            catch (System.Exception swallowedEx1) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx1); }
        }

        private void InitializeDefaultDeviceTrackers()
        {
            try
            {
                if (_enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out var renderDev) == 0 && renderDev != null)
                {
                    try
                    {
                        if (renderDev.GetId(out string id) == 0)
                        {
                            lock (_deviceTrackerLock) { _lastUserPlaybackDeviceId = id; }
                            EnsureVolumeCallbackRegistered(renderDev, id);
                            ExtractDeviceFriendlyName(renderDev, id);
                        }
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(renderDev);
                    }
                }

                if (_enumerator.GetDefaultAudioEndpoint(EDataFlow.eCapture, ERole.eCommunications, out var captureDev) == 0 && captureDev != null)
                {
                    try
                    {
                        if (captureDev.GetId(out string id) == 0)
                        {
                            string name = ExtractDeviceFriendlyName(captureDev, id);
                            lock (_deviceTrackerLock)
                            {
                                _lastUserCaptureDeviceId = id;
                                if (!_hijackGuard.IsBluetoothDevice(id, name))
                                {
                                    _lastUserNonBluetoothCaptureDeviceId = id;
                                }
                            }
                            EnsureVolumeCallbackRegistered(captureDev, id);
                        }
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(captureDev);
                    }
                }
            }
            catch (System.Exception swallowedEx9)
            {
                QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx9);
                // Audio service might be inactive or no endpoints available
            }
        }

        public IReadOnlyList<AudioDeviceInfo> GetActiveDevices(EDataFlow dataFlow)
        {
            if (NeedsMta) return RunOnMta(() => GetActiveDevices(dataFlow));
            var devices = EnumerateActiveDevicesWithWatchdog(dataFlow, timeoutMs: 1500);
            if (devices != null && devices.Count > 0)
            {
                _cachedDevices[dataFlow] = devices;
            }
            return devices ?? (_cachedDevices.TryGetValue(dataFlow, out var cached) ? cached : Array.Empty<AudioDeviceInfo>());
        }

        private IReadOnlyList<AudioDeviceInfo> EnumerateActiveDevicesWithWatchdog(EDataFlow dataFlow, int timeoutMs)
        {
            try
            {
                // Execute directly without synchronous Task.Wait(1500) to eliminate UI thread hangs (COM-01)
                return EnumerateActiveDevicesDirect(dataFlow);
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogError($"AudioDeviceService: EnumerateActiveDevices error for {dataFlow}", ex);
                return _cachedDevices.TryGetValue(dataFlow, out var cached) ? cached : Array.Empty<AudioDeviceInfo>();
            }
        }

        private IReadOnlyList<AudioDeviceInfo> EnumerateActiveDevicesDirect(EDataFlow dataFlow)
        {
            var result = new List<AudioDeviceInfo>();

            int hr = _enumerator.EnumAudioEndpoints(dataFlow, DeviceState.Active, out var collection);
            if (!AudioHResults.IsSuccess(hr) || collection == null)
            {
                return result;
            }

            string? defaultConsoleId = GetDefaultDeviceId(dataFlow, ERole.eConsole);
            string? defaultCommsId = GetDefaultDeviceId(dataFlow, ERole.eCommunications);
            var settings = _settingsManager.CurrentSettings;

            try
            {
                hr = collection.GetCount(out uint count);
                if (!AudioHResults.IsSuccess(hr)) return result;

                var rawList = new List<(string Id, string Name, EDataFlow Flow, DeviceState State, bool IsDefConsole, bool IsDefComms, float Volume, bool IsMuted, bool IsBluetooth, string? InstanceId)>();

                for (uint i = 0; i < count; i++)
                {
                    hr = collection.Item(i, out var device);
                    if (!AudioHResults.IsSuccess(hr) || device == null) continue;

                    try
                    {
                        if (device.GetId(out string devId) != 0 || string.IsNullOrEmpty(devId))
                            continue;

                        EnsureVolumeCallbackRegistered(device, devId);

                        device.GetState(out var state);
                        string friendlyName = ExtractDeviceFriendlyName(device, devId);

                        string? instanceId = null;
                        string? enumeratorName = null;
                        try
                        {
                            if (device.OpenPropertyStore(StorageAccessMode.STGM_READ, out var store) == 0 && store != null)
                            {
                                try
                                {
                                    PROPERTYKEY instanceKey = PropertyKeys.PKEY_Device_InstanceId;
                                    if (store.GetValue(ref instanceKey, out var pvInstance) == 0)
                                    {
                                        try { instanceId = pvInstance.GetString(); }
                                        finally { Ole32.PropVariantClear(ref pvInstance); }
                                    }

                                    PROPERTYKEY enumKey = PropertyKeys.PKEY_Device_EnumeratorName;
                                    if (store.GetValue(ref enumKey, out var pvEnum) == 0)
                                    {
                                        try { enumeratorName = pvEnum.GetString(); }
                                        finally { Ole32.PropVariantClear(ref pvEnum); }
                                    }
                                }
                                finally
                                {
                                    Marshal.ReleaseComObject(store);
                                }
                            }
                        }
                        catch (System.Exception swallowedEx2) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx2); }

                        bool isBluetooth = _hijackGuard.IsBluetoothDevice(devId, friendlyName, instanceId, enumeratorName);

                        GetDeviceVolumeAndMute(devId, device, out float masterVolume, out bool isMuted);

                        bool isConsole = string.Equals(devId, defaultConsoleId, StringComparison.OrdinalIgnoreCase);
                        bool isComms = string.Equals(devId, defaultCommsId, StringComparison.OrdinalIgnoreCase);

                        rawList.Add((devId, friendlyName, dataFlow, state, isConsole, isComms, masterVolume, isMuted, isBluetooth, instanceId));
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(device);
                    }
                }

                // Disambiguate duplicate friendly names (EC-10)
                var nameCounts = rawList.GroupBy(x => x.Name).ToDictionary(g => g.Key, g => g.Count());
                var nameTracker = new Dictionary<string, int>();

                foreach (var item in rawList)
                {
                    bool isHidden = settings.Devices.HiddenDeviceIds.Contains(item.Id);
                    settings.Devices.DeviceMetadata.TryGetValue(item.Id, out var meta);

                    string displayName;
                    if (!string.IsNullOrWhiteSpace(meta?.CustomAlias))
                    {
                        displayName = meta.CustomAlias;
                    }
                    else if (nameCounts.TryGetValue(item.Name, out int cnt) && cnt > 1)
                    {
                        int currentIdx = nameTracker.GetValueOrDefault(item.Name, 0) + 1;
                        nameTracker[item.Name] = currentIdx;
                        displayName = $"{item.Name} ({currentIdx})";
                    }
                    else
                    {
                        displayName = item.Name;
                    }

                    string customIcon = !string.IsNullOrWhiteSpace(meta?.CustomIcon)
                        ? meta.CustomIcon
                        : (item.Flow == EDataFlow.eCapture ? "Microphone" : "Speaker");

                    int? batteryLevel = item.IsBluetooth ? _batteryService?.GetCachedBatteryLevel(item.Name) : null;

                    result.Add(new AudioDeviceInfo(
                        Id: item.Id,
                        Name: item.Name,
                        DisplayName: displayName,
                        DataFlow: item.Flow,
                        State: item.State,
                        IsDefaultConsole: item.IsDefConsole,
                        IsDefaultCommunications: item.IsDefComms,
                        MasterVolume: item.Volume,
                        IsMuted: item.IsMuted,
                        IsHidden: isHidden,
                        CustomAlias: meta?.CustomAlias,
                        CustomIcon: customIcon,
                        IsBluetooth: item.IsBluetooth,
                        InstanceId: item.InstanceId,
                        BatteryLevelPercent: batteryLevel
                    ));
                }
            }
            finally
            {
                Marshal.ReleaseComObject(collection);
            }

            return result;
        }

        public AudioDeviceInfo? GetDefaultDevice(EDataFlow dataFlow, ERole role = ERole.eMultimedia)
        {
            if (NeedsMta) return RunOnMta(() => GetDefaultDevice(dataFlow, role));
            string? defId = GetDefaultDeviceId(dataFlow, role);
            if (string.IsNullOrEmpty(defId)) return null;

            var activeList = GetActiveDevices(dataFlow);
            return activeList.FirstOrDefault(d => string.Equals(d.Id, defId, StringComparison.OrdinalIgnoreCase));
        }

        private string? GetDefaultDeviceId(EDataFlow dataFlow, ERole role)
        {
            int hr = _enumerator.GetDefaultAudioEndpoint(dataFlow, role, out var dev);
            if (!AudioHResults.IsSuccess(hr) || dev == null) return null;

            try
            {
                if (dev.GetId(out string id) == 0)
                {
                    return id;
                }
            }
            catch (System.Exception swallowedEx10)
            {
                QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx10);
                // Endpoint could be missing or invalidated
            }
            finally
            {
                Marshal.ReleaseComObject(dev);
            }
            return null;
        }

        private long _lastDefaultSetTicks;

        public DateTime LastDefaultSetByAppUtc => new(System.Threading.Interlocked.Read(ref _lastDefaultSetTicks), DateTimeKind.Utc);

        public void SetDefaultDevice(string deviceId, ERole role = ERole.eMultimedia)
        {
            System.Threading.Interlocked.Exchange(ref _lastDefaultSetTicks, DateTime.UtcNow.Ticks);
            if (string.IsNullOrWhiteSpace(deviceId))
                throw new ArgumentException("Device ID cannot be null or empty.", nameof(deviceId));

            var client = new PolicyConfigClient();
            if (client is not IPolicyConfig policyConfig)
                throw new InvalidOperationException("Failed to obtain IPolicyConfig interface.");

            try
            {
                if (role == ERole.eMultimedia)
                {
                    int hrConsole = policyConfig.SetDefaultEndpoint(deviceId, ERole.eConsole);
                    if (hrConsole < 0)
                    {
                        Debug.WriteLine($"[AudioDeviceService] SetDefaultEndpoint (eConsole) failed: 0x{hrConsole:X8}");
                    }
                    int hrMulti = policyConfig.SetDefaultEndpoint(deviceId, ERole.eMultimedia);
                    if (hrMulti < 0)
                    {
                        Debug.WriteLine($"[AudioDeviceService] SetDefaultEndpoint (eMultimedia) failed: 0x{hrMulti:X8}");
                        Marshal.ThrowExceptionForHR(hrMulti);
                    }
                }
                else
                {
                    int hr = policyConfig.SetDefaultEndpoint(deviceId, role);
                    if (hr < 0)
                    {
                        Debug.WriteLine($"[AudioDeviceService] SetDefaultEndpoint ({role}) failed: 0x{hr:X8}");
                        Marshal.ThrowExceptionForHR(hr);
                    }
                }

                // Update preferred tracking
                if (IsRenderDevice(deviceId))
                {
                    lock (_deviceTrackerLock) { _lastUserPlaybackDeviceId = deviceId; }
                }
                else
                {
                    lock (_deviceTrackerLock)
                    {
                        _lastUserCaptureDeviceId = deviceId;
                        if (!_hijackGuard.IsBluetoothDevice(deviceId, GetFriendlyName(deviceId)))
                        {
                            _lastUserNonBluetoothCaptureDeviceId = deviceId;
                        }
                    }
                }

                DefaultDeviceChanged?.Invoke(this, (deviceId, role));
                DevicesChanged?.Invoke(this, EventArgs.Empty);
            }
            finally
            {
                Marshal.ReleaseComObject(policyConfig);
            }
        }

        private bool IsRenderDevice(string deviceId)
        {
            try
            {
                if (_enumerator.GetDevice(deviceId, out var dev) == 0 && dev != null)
                {
                    try
                    {
                        var list = GetActiveDevices(EDataFlow.eRender);
                        return list.Any(d => string.Equals(d.Id, deviceId, StringComparison.OrdinalIgnoreCase));
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(dev);
                    }
                }
            }
            catch (System.Exception swallowedEx3) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx3); }
            return true;
        }

        public void SetMasterVolume(string deviceId, float volumeLinear)
        {
            if (NeedsMta) { RunOnMta(() => { SetMasterVolume(deviceId, volumeLinear); return 0; }); return; }
            float clamped = Math.Clamp(volumeLinear, 0.0f, 1.0f);
            ExecuteOnEndpointVolume(deviceId, (epVol) =>
            {
                Guid eventContext = Guid.Empty;
                epVol.SetMasterVolumeLevelScalar(clamped, ref eventContext);
                if (clamped > 0.0001f)
                {
                    if (epVol.GetMute(out bool wasMuted) == 0 && wasMuted)
                    {
                        epVol.SetMute(false, ref eventContext);
                    }
                }
                epVol.GetMute(out bool isMuted);
                DeviceVolumeChanged?.Invoke(this, (deviceId, clamped, isMuted));
            });
        }

        public void SetMasterMute(string deviceId, bool isMuted)
        {
            if (NeedsMta) { RunOnMta(() => { SetMasterMute(deviceId, isMuted); return 0; }); return; }
            ExecuteOnEndpointVolume(deviceId, (epVol) =>
            {
                Guid eventContext = Guid.Empty;
                epVol.SetMute(isMuted, ref eventContext);
                epVol.GetMasterVolumeLevelScalar(out float vol);
                DeviceVolumeChanged?.Invoke(this, (deviceId, vol, isMuted));
            });
        }

        public bool ToggleMasterMute(string deviceId)
        {
            if (NeedsMta) return RunOnMta(() => ToggleMasterMute(deviceId));
            bool newMute = false;
            ExecuteOnEndpointVolume(deviceId, (epVol) =>
            {
                if (epVol.GetMute(out bool currentMute) == 0)
                {
                    Guid eventContext = Guid.Empty;
                    newMute = !currentMute;
                    epVol.SetMute(newMute, ref eventContext);
                    epVol.GetMasterVolumeLevelScalar(out float vol);
                    DeviceVolumeChanged?.Invoke(this, (deviceId, vol, newMute));
                }
            });
            return newMute;
        }

        public bool ToggleDefaultMicMute()
        {
            if (NeedsMta) return RunOnMta(ToggleDefaultMicMute);
            var mic = GetDefaultDevice(EDataFlow.eCapture, ERole.eCommunications)
                   ?? GetDefaultDevice(EDataFlow.eCapture, ERole.eConsole)
                   ?? GetDefaultDevice(EDataFlow.eCapture, ERole.eMultimedia);

            if (mic != null)
            {
                return ToggleMasterMute(mic.Id);
            }
            return false;
        }

        public void SetDeviceAlias(string deviceId, string? alias)
        {
            var settings = _settingsManager.CurrentSettings;
            if (!settings.Devices.DeviceMetadata.TryGetValue(deviceId, out var meta))
            {
                meta = new DeviceMetadata();
                settings.Devices.DeviceMetadata[deviceId] = meta;
            }

            meta.CustomAlias = alias ?? "";
            _settingsManager.SaveSettings(settings);
            DevicesChanged?.Invoke(this, EventArgs.Empty);
        }

        public void SetDeviceHidden(string deviceId, bool isHidden)
        {
            var settings = _settingsManager.CurrentSettings;
            if (isHidden)
            {
                if (!settings.Devices.HiddenDeviceIds.Contains(deviceId))
                {
                    settings.Devices.HiddenDeviceIds.Add(deviceId);
                }
            }
            else
            {
                settings.Devices.HiddenDeviceIds.Remove(deviceId);
            }

            _settingsManager.SaveSettings(settings);
            DevicesChanged?.Invoke(this, EventArgs.Empty);
        }

        private void ExecuteOnEndpointVolume(string deviceId, Action<IAudioEndpointVolume> action)
        {
            // Fast path: the endpoint volume object we already hold for change notifications (no Activate per call;
            // slider drags write many times per second).
            if (_volumeCallbacks.TryGetValue(deviceId, out var wrapper) && wrapper.EndpointVolume is { } cachedEp)
            {
                try
                {
                    action(cachedEp);
                    return;
                }
                catch (COMException ex) when (AudioHResults.IsDeviceInvalidated(ex))
                {
                    if (_volumeCallbacks.TryRemove(deviceId, out var stale)) stale.Dispose();
                    DevicesChanged?.Invoke(this, EventArgs.Empty);
                    return;
                }
                catch (InvalidComObjectException)
                {
                    _volumeCallbacks.TryRemove(deviceId, out _); // fall through to a fresh Activate
                }
            }

            int hr = _enumerator.GetDevice(deviceId, out var device);
            if (!AudioHResults.IsSuccess(hr) || device == null)
            {
                DevicesChanged?.Invoke(this, EventArgs.Empty);
                return;
            }

            try
            {
                Guid iid = typeof(IAudioEndpointVolume).GUID;
                hr = device.Activate(ref iid, ClsCtx.CLSCTX_ALL, IntPtr.Zero, out object epVolObj);
                if (!AudioHResults.IsSuccess(hr) || epVolObj == null)
                {
                    // Transient (endpoint busy): do NOT raise DevicesChanged — that rebuilt the whole flyout mid-drag.
                    DiagnosticLogger.Instance.LogWarning($"[AudioDeviceService] Activate(IAudioEndpointVolume) failed 0x{hr:X8} for {deviceId}");
                    return;
                }

                try
                {
                    var epVol = (IAudioEndpointVolume)epVolObj;
                    action(epVol);
                }
                finally
                {
                    Marshal.ReleaseComObject(epVolObj);
                }
            }
            catch (COMException ex) when (AudioHResults.IsDeviceInvalidated(ex))
            {
                // EC-6: Hot-unplug recovery
                DevicesChanged?.Invoke(this, EventArgs.Empty);
            }
            finally
            {
                Marshal.ReleaseComObject(device);
            }
        }

        private string ExtractDeviceFriendlyName(IMMDevice device, string fallbackId)
        {
            string friendlyName = fallbackId;
            try
            {
                if (device.OpenPropertyStore(StorageAccessMode.STGM_READ, out var store) == 0 && store != null)
                {
                    try
                    {
                        PROPERTYKEY key = PropertyKeys.PKEY_Device_FriendlyName;
                        if (store.GetValue(ref key, out var pv) == 0)
                        {
                            try
                            {
                                string? name = pv.GetString();
                                if (!string.IsNullOrWhiteSpace(name))
                                {
                                    friendlyName = name;
                                }
                                else
                                {
                                    PROPERTYKEY fallbackKey = PropertyKeys.PKEY_DeviceInterface_FriendlyName;
                                    if (store.GetValue(ref fallbackKey, out var pvFallback) == 0)
                                    {
                                        try
                                        {
                                            string? fbName = pvFallback.GetString();
                                            if (!string.IsNullOrWhiteSpace(fbName))
                                            {
                                                friendlyName = fbName;
                                            }
                                        }
                                        finally
                                        {
                                            Ole32.PropVariantClear(ref pvFallback);
                                        }
                                    }
                                }
                            }
                            finally
                            {
                                Ole32.PropVariantClear(ref pv);
                            }
                        }
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(store);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[AudioDeviceService] Failed to extract device friendly name: {ex.Message}");
            }

            _deviceNameCache[fallbackId] = friendlyName;
            return friendlyName;
        }

        private string GetFriendlyName(string deviceId)
        {
            if (_deviceNameCache.TryGetValue(deviceId, out var cached))
                return cached;

            try
            {
                if (_enumerator.GetDevice(deviceId, out var dev) == 0 && dev != null)
                {
                    try
                    {
                        return ExtractDeviceFriendlyName(dev, deviceId);
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(dev);
                    }
                }
            }
            catch (System.Exception swallowedEx4) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx4); }

            return deviceId;
        }

        /// <summary>
        /// Reads the endpoint level. If the read fails (transient COM error while the endpoint is busy) the last known
        /// value is used — never a made-up 100%, which used to snap the flyout slider (and the real volume) to max.
        /// </summary>
        private void GetDeviceVolumeAndMute(string deviceId, IMMDevice device, out float volume, out bool isMuted)
        {
            var last = _lastKnownVolume.TryGetValue(deviceId, out var known) ? known : (Volume: 0f, IsMuted: false);
            volume = last.Volume;
            isMuted = last.IsMuted;
            bool readVolume = false;
            int hrActivate = 0, hrGet = 0;
            string? error = null;

            // 1. Preferred: the endpoint volume object already held for change notifications (same one writes use).
            if (_volumeCallbacks.TryGetValue(deviceId, out var wrapper) && wrapper.EndpointVolume is { } cachedEp)
            {
                try
                {
                    hrGet = cachedEp.GetMasterVolumeLevelScalar(out float cachedVol);
                    if (hrGet == 0)
                    {
                        volume = cachedVol;
                        readVolume = true;
                        if (cachedEp.GetMute(out bool cachedMuted) == 0) isMuted = cachedMuted;
                    }
                }
                catch (Exception ex)
                {
                    error = "cached: " + ex.GetType().Name + " " + ex.Message;
                }
            }

            // 2. Fallback: activate a fresh IAudioEndpointVolume on this device.
            if (!readVolume)
            {
                try
                {
                    Guid iid = typeof(IAudioEndpointVolume).GUID;
                    hrActivate = device.Activate(ref iid, ClsCtx.CLSCTX_ALL, IntPtr.Zero, out object epVolObj);
                    if (hrActivate == 0 && epVolObj != null)
                    {
                        try
                        {
                            var epVol = (IAudioEndpointVolume)epVolObj;
                            hrGet = epVol.GetMasterVolumeLevelScalar(out float vol);
                            if (hrGet == 0)
                            {
                                volume = vol;
                                readVolume = true;
                            }
                            if (epVol.GetMute(out bool muted) == 0)
                            {
                                isMuted = muted;
                            }
                        }
                        finally
                        {
                            Marshal.ReleaseComObject(epVolObj);
                        }
                    }
                }
                catch (System.Exception swallowedEx11)
                {
                    error = (error == null ? "" : error + "; ") + swallowedEx11.GetType().Name + " " + swallowedEx11.Message;
                }
            }

            if (readVolume) _lastKnownVolume[deviceId] = (volume, isMuted);
            else DiagnosticLogger.Instance.LogWarning(
                $"[AudioDeviceService] Volume read failed for {deviceId} (Activate hr=0x{hrActivate:X8}, Get hr=0x{hrGet:X8}, thread={Environment.CurrentManagedThreadId}, apt={Thread.CurrentThread.GetApartmentState()}{(error != null ? ", " + error : "")}); using last known {volume:P0}");
        }

        #region IMMNotificationClient

        public int OnDeviceStateChanged(string pwstrDeviceId, DeviceState dwNewState)
        {
            if (dwNewState != DeviceState.Active)
            {
                // Fix COM-03: Clean up and unregister volume callback on device unplug
                if (_volumeCallbacks.TryRemove(pwstrDeviceId, out var wrapper))
                {
                    wrapper?.Dispose();
                }
                _deviceNameCache.TryRemove(pwstrDeviceId, out _);
                _endpointMeters.TryRemove(pwstrDeviceId, out _);
            }
            _cachedDevices.Clear();
            DevicesChanged?.Invoke(this, EventArgs.Empty);
            return AudioHResults.S_OK;
        }

        public int OnDeviceAdded(string pwstrDeviceId)
        {
            EnsureVolumeCallbackRegistered(pwstrDeviceId);
            GetFriendlyName(pwstrDeviceId);
            _cachedDevices.Clear();
            DevicesChanged?.Invoke(this, EventArgs.Empty);
            return AudioHResults.S_OK;
        }

        public int OnDeviceRemoved(string pwstrDeviceId)
        {
            if (_volumeCallbacks.TryRemove(pwstrDeviceId, out var wrapper))
            {
                wrapper?.Dispose();
            }
            _deviceNameCache.TryRemove(pwstrDeviceId, out _);
            _cachedDevices.Clear();
            DevicesChanged?.Invoke(this, EventArgs.Empty);
            return AudioHResults.S_OK;
        }

        public int OnDefaultDeviceChanged(EDataFlow flow, ERole role, string pwstrDefaultDeviceId)
        {
            string? expectedId;
            lock (_deviceTrackerLock)
            {
                expectedId = flow == EDataFlow.eRender ? _lastUserPlaybackDeviceId : _lastUserCaptureDeviceId;
            }

            // Fix F-07: Bluetooth HFP capture mitigation
            if (flow == EDataFlow.eCapture)
            {
                // User override respect: if the default change was intentionally initiated by the user, do not mitigate
                if (!string.IsNullOrEmpty(expectedId) &&
                    string.Equals(pwstrDefaultDeviceId, expectedId, StringComparison.OrdinalIgnoreCase))
                {
                    lock (_deviceTrackerLock)
                    {
                        _lastUserCaptureDeviceId = pwstrDefaultDeviceId;
                        if (!_hijackGuard.IsBluetoothDevice(pwstrDefaultDeviceId, GetFriendlyName(pwstrDefaultDeviceId)))
                        {
                            _lastUserNonBluetoothCaptureDeviceId = pwstrDefaultDeviceId;
                        }
                    }
                    DefaultDeviceChanged?.Invoke(this, (pwstrDefaultDeviceId, role));
                    DevicesChanged?.Invoke(this, EventArgs.Empty);
                    return AudioHResults.S_OK;
                }

                string devName = GetFriendlyName(pwstrDefaultDeviceId);
                if (_hijackGuard.IsBluetoothDevice(pwstrDefaultDeviceId, devName))
                {
                    var settings = _settingsManager.CurrentSettings;
                    if (settings.General.EnableBluetoothHfpMitigation)
                    {
                        var activeCaptures = GetActiveDevices(EDataFlow.eCapture);
                        string? preferredId = _hijackGuard.ResolvePreferredCaptureDevice(
                            settings.General.PreferredCaptureDeviceId,
                            _lastUserNonBluetoothCaptureDeviceId,
                            activeCaptures);

                        if (!string.IsNullOrEmpty(preferredId) &&
                            !string.Equals(preferredId, pwstrDefaultDeviceId, StringComparison.OrdinalIgnoreCase))
                        {
                            Task.Run(() =>
                            {
                                try
                                {
                                    _hijackGuard.MitigateBluetoothHfp(
                                        flow,
                                        pwstrDefaultDeviceId,
                                        devName,
                                        preferredId,
                                        (id, r) => SetDefaultDevice(id, r));
                                }
                                catch (Exception ex)
                                {
                                    System.Diagnostics.Debug.WriteLine($"[AudioDeviceService] BT HFP mitigation error: {ex.Message}");
                                }
                            });
                            return AudioHResults.S_OK;
                        }
                    }
                }
                else
                {
                    lock (_deviceTrackerLock)
                    {
                        _lastUserNonBluetoothCaptureDeviceId = pwstrDefaultDeviceId;
                    }
                }
            }

            // Fix F-08 & COM-02: Device Hijack Guard (DualSense, Xbox, HDMI/DP, blocked list, legacy metadata)
            // Revert action is offloaded to MTA thread pool to eliminate blocking Windows audio RPC callback
            bool handled = _hijackGuard.HandleDefaultDeviceChanged(
                flow,
                role,
                pwstrDefaultDeviceId,
                expectedId,
                (id, r) => Task.Run(() => SetDefaultDevice(id, r)));

            if (handled)
            {
                return AudioHResults.S_OK;
            }

            lock (_deviceTrackerLock)
            {
                if (flow == EDataFlow.eRender)
                {
                    _lastUserPlaybackDeviceId = pwstrDefaultDeviceId;
                }
                else if (flow == EDataFlow.eCapture)
                {
                    _lastUserCaptureDeviceId = pwstrDefaultDeviceId;
                    if (!_hijackGuard.IsBluetoothDevice(pwstrDefaultDeviceId, GetFriendlyName(pwstrDefaultDeviceId)))
                    {
                        _lastUserNonBluetoothCaptureDeviceId = pwstrDefaultDeviceId;
                    }
                }
            }

            DefaultDeviceChanged?.Invoke(this, (pwstrDefaultDeviceId, role));
            DevicesChanged?.Invoke(this, EventArgs.Empty);
            return AudioHResults.S_OK;
        }

        public int OnPropertyValueChanged(string pwstrDeviceId, PROPERTYKEY key)
        {
            return AudioHResults.S_OK;
        }

        #endregion

        /// <summary>
        /// After sleep, a Remote Desktop switch or an audio service restart the old subscriptions may be dead and the cached
        /// list stale: drop them all, subscribe again and read the devices afresh. Never trusts the previous state.
        /// </summary>
        public void Rescan()
        {
            if (_disposed) return;
            if (NeedsMta) { Task.Run(Rescan).GetAwaiter().GetResult(); return; }
            try
            {
                foreach (var wrapper in _volumeCallbacks.Values) wrapper.Dispose();
                _volumeCallbacks.Clear();
                _endpointMeters.Clear();
                _deviceNameCache.Clear();
                _cachedDevices.Clear();

                try { _enumerator.UnregisterEndpointNotificationCallback(this); }
                catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }
                _enumerator.RegisterEndpointNotificationCallback(this);

                InitializeDefaultDeviceTrackers();
                GetActiveDevices(EDataFlow.eRender);     // re-registers a volume callback for each active device
                GetActiveDevices(EDataFlow.eCapture);
                DiagnosticLogger.Instance.LogInfo("[AudioDeviceService] Rescan done");
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogError("[AudioDeviceService] Rescan failed", ex);
            }
            DevicesChanged?.Invoke(this, EventArgs.Empty);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            if (_hijackGuard is IDisposable disposable)
            {
                disposable.Dispose();
            }

            try
            {
                _enumerator.UnregisterEndpointNotificationCallback(this);
            }
            catch (System.Exception swallowedEx5) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx5); }

            foreach (var wrapper in _volumeCallbacks.Values)
            {
                wrapper.Dispose();
            }
            _volumeCallbacks.Clear();

            Marshal.ReleaseComObject(_enumerator);
        }

        private sealed class VolumeCallbackWrapper : IAudioEndpointVolumeCallback, IDisposable
        {
            private readonly string _deviceId;
            private readonly IAudioEndpointVolume _epVol;
            public IAudioEndpointVolume? EndpointVolume => _disposed ? null : _epVol;
            private readonly AudioDeviceService _service;
            private bool _disposed;

            public VolumeCallbackWrapper(string deviceId, IAudioEndpointVolume epVol, AudioDeviceService service)
            {
                _deviceId = deviceId;
                _epVol = epVol;
                _service = service;
                _epVol.RegisterControlChangeNotify(this);
            }

            public int OnNotify(IntPtr pNotify)
            {
                try
                {
                    var notification = AudioVolumeNotificationParser.Parse(pNotify);
                    _service.DeviceVolumeChanged?.Invoke(_service, (_deviceId, notification.MasterVolume, notification.IsMuted));
                }
                catch (System.Exception swallowedEx12)
                {
                    QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx12);
                    // Ignore parse errors on corrupt notification payloads
                }
                return AudioHResults.S_OK;
            }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                try
                {
                    _epVol.UnregisterControlChangeNotify(this);
                }
                catch (System.Exception swallowedEx6) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx6); }
                try
                {
                    Marshal.ReleaseComObject(_epVol);
                }
                catch (System.Exception swallowedEx7) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx7); }
            }
        }
    }
}
