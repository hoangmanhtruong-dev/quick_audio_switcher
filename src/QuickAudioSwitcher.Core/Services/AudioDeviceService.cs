using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Channels;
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
        private readonly Channel<Action> _writeChannel = Channel.CreateBounded<Action>(new BoundedChannelOptions(64) { FullMode = BoundedChannelFullMode.DropOldest });
        private readonly ConcurrentDictionary<string, float> _peakCache = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, float> _stereoBalanceCache = new(StringComparer.OrdinalIgnoreCase);
        private readonly CancellationTokenSource _globalCts = new();
        private Task? _bgWriteTask;
        private Task? _bgPeakTask;
        private long _lastRefreshQueuedTicks;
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

            // Volume-change callbacks must be registered from the MTA.
            Task.Run(InitializeDefaultDeviceTrackers).GetAwaiter().GetResult();

            // Pre-populate device cache so first STA reads are not empty
            try
            {
                _cachedDevices[EDataFlow.eRender] = EnumerateActiveDevicesWithWatchdog(EDataFlow.eRender, 1500) ?? Array.Empty<AudioDeviceInfo>();
                _cachedDevices[EDataFlow.eCapture] = EnumerateActiveDevicesWithWatchdog(EDataFlow.eCapture, 1500) ?? Array.Empty<AudioDeviceInfo>();
            }
            catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }

            _bgWriteTask = Task.Run(BackgroundWriteLoop);
            _bgPeakTask = Task.Run(BackgroundPeakLoop);
        }

        /// <summary>
        /// Live peak level (0..1) of an endpoint from its IAudioMeterInformation. Reads on STA return cached value
        /// instantly (O(1)) without blocking the UI thread on COM calls.
        /// </summary>
        public float GetDevicePeak(string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId)) return 0f;
            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
            {
                if (!_endpointMeters.ContainsKey(deviceId))
                {
                    _writeChannel.Writer.TryWrite(() => EnsureMeterRegistered(deviceId));
                }
                return _peakCache.TryGetValue(deviceId, out var peak) ? peak : 0f;
            }
            return GetDevicePeakDirect(deviceId);
        }

        private float GetDevicePeakDirect(string deviceId)
        {
            try
            {
                if (!_endpointMeters.TryGetValue(deviceId, out var meter))
                {
                    if (_enumerator.GetDevice(deviceId, out var device) != 0 || device == null) return 0f;
                    try
                    {
                        Guid iid = typeof(IAudioMeterInformation).GUID;
                        int hr = device.Activate(ref iid, ClsCtx.CLSCTX_ALL, IntPtr.Zero, out object meterObj);
                        if (!AudioHResults.IsSuccess(hr) || meterObj is not IAudioMeterInformation activated) return 0f;
                        meter = _endpointMeters.GetOrAdd(deviceId, activated);
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(device);
                    }
                }

                return meter.GetPeakValue(out float peak) == 0 ? Math.Clamp(peak, 0f, 1f) : 0f;
            }
            catch (Exception ex)
            {
                _endpointMeters.TryRemove(deviceId, out _);
                _peakCache.TryRemove(deviceId, out _);
                DiagnosticLogger.Instance.LogSwallowed(ex);
                return 0f;
            }
        }

        private void EnsureMeterRegistered(string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId) || _endpointMeters.ContainsKey(deviceId)) return;
            try
            {
                if (_enumerator.GetDevice(deviceId, out var device) != 0 || device == null) return;
                try
                {
                    Guid iid = typeof(IAudioMeterInformation).GUID;
                    int hr = device.Activate(ref iid, ClsCtx.CLSCTX_ALL, IntPtr.Zero, out object meterObj);
                    if (AudioHResults.IsSuccess(hr) && meterObj is IAudioMeterInformation activated)
                    {
                        _endpointMeters.GetOrAdd(deviceId, activated);
                    }
                }
                finally
                {
                    Marshal.ReleaseComObject(device);
                }
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogSwallowed(ex);
            }
        }

        private async Task BackgroundPeakLoop()
        {
            var ct = _globalCts.Token;
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(33, ct).ConfigureAwait(false); // ~30fps
                    foreach (var kvp in _endpointMeters)
                    {
                        try
                        {
                            if (kvp.Value.GetPeakValue(out float peak) == 0)
                                _peakCache[kvp.Key] = Math.Clamp(peak, 0f, 1f);
                        }
                        catch
                        {
                            _peakCache.TryRemove(kvp.Key, out _);
                            _endpointMeters.TryRemove(kvp.Key, out _);
                        }
                    }
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }
            }
        }

        private async Task BackgroundWriteLoop()
        {
            var ct = _globalCts.Token;
            try
            {
                while (await _writeChannel.Reader.WaitToReadAsync(ct).ConfigureAwait(false))
                {
                    while (_writeChannel.Reader.TryRead(out var work))
                    {
                        if (ct.IsCancellationRequested) return;
                        try
                        {
                            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                            cts.CancelAfter(3000); // 3s timeout per operation
                            await Task.Run(work, cts.Token).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                        {
                            DiagnosticLogger.Instance.LogWarning("[AudioDeviceService] Background write timed out (3s)");
                        }
                        catch (OperationCanceledException) { return; }
                        catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }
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
            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
            {
                QueueBackgroundRefresh();
                return _cachedDevices.TryGetValue(dataFlow, out var cached) ? cached : Array.Empty<AudioDeviceInfo>();
            }
            var devices = EnumerateActiveDevicesWithWatchdog(dataFlow, timeoutMs: 1500);
            if (devices != null && devices.Count > 0)
            {
                _cachedDevices[dataFlow] = devices;
            }
            return devices ?? (_cachedDevices.TryGetValue(dataFlow, out var fallback) ? fallback : Array.Empty<AudioDeviceInfo>());
        }

        private void QueueBackgroundRefresh()
        {
            long now = Environment.TickCount64;
            long last = Interlocked.Read(ref _lastRefreshQueuedTicks);
            if (now - last < 250) return; // debounce 250ms
            Interlocked.Exchange(ref _lastRefreshQueuedTicks, now);
            _writeChannel.Writer.TryWrite(() =>
            {
                try
                {
                    var renders = EnumerateActiveDevicesWithWatchdog(EDataFlow.eRender, 1500);
                    if (renders != null && renders.Count > 0) _cachedDevices[EDataFlow.eRender] = renders;
                    var captures = EnumerateActiveDevicesWithWatchdog(EDataFlow.eCapture, 1500);
                    if (captures != null && captures.Count > 0) _cachedDevices[EDataFlow.eCapture] = captures;
                    DevicesChanged?.Invoke(this, EventArgs.Empty);
                }
                catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }
            });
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
            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
            {
                var cachedList = GetActiveDevices(dataFlow);
                if (role == ERole.eCommunications)
                {
                    var comms = cachedList.FirstOrDefault(d => d.IsDefaultCommunications);
                    if (comms != null) return comms;
                }
                return cachedList.FirstOrDefault(d => d.IsDefaultConsole) ?? cachedList.FirstOrDefault();
            }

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
            Interlocked.Exchange(ref _lastDefaultSetTicks, DateTime.UtcNow.Ticks);
            if (string.IsNullOrWhiteSpace(deviceId))
                throw new ArgumentException("Device ID cannot be null or empty.", nameof(deviceId));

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

            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
            {
                _writeChannel.Writer.TryWrite(() => SetDefaultDeviceInternal(deviceId, role));
                return;
            }

            SetDefaultDeviceInternal(deviceId, role);
        }

        private void SetDefaultDeviceInternal(string deviceId, ERole role)
        {
            try
            {
                var client = new PolicyConfigClient();
                if (client is not IPolicyConfig policyConfig) return;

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
                        }
                    }
                    else
                    {
                        int hr = policyConfig.SetDefaultEndpoint(deviceId, role);
                        if (hr < 0)
                        {
                            Debug.WriteLine($"[AudioDeviceService] SetDefaultEndpoint ({role}) failed: 0x{hr:X8}");
                        }
                    }
                }
                finally
                {
                    Marshal.ReleaseComObject(policyConfig);
                }
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogSwallowed(ex);
            }
        }

        private bool IsRenderDevice(string deviceId)
        {
            try
            {
                var list = GetActiveDevices(EDataFlow.eRender);
                return list.Any(d => string.Equals(d.Id, deviceId, StringComparison.OrdinalIgnoreCase));
            }
            catch (Exception swallowedEx3) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx3); }
            return true;
        }

        public void SetMasterVolume(string deviceId, float volumeLinear)
        {
            if (string.IsNullOrEmpty(deviceId)) return;
            float clamped = Math.Clamp(volumeLinear, 0.0f, 1.0f);

            bool isMuted = false;
            if (_lastKnownVolume.TryGetValue(deviceId, out var last))
            {
                isMuted = last.IsMuted;
                if (clamped > 0.0001f && isMuted) isMuted = false;
            }
            _lastKnownVolume[deviceId] = (clamped, isMuted);
            DeviceVolumeChanged?.Invoke(this, (deviceId, clamped, isMuted));

            _writeChannel.Writer.TryWrite(() =>
            {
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
                    epVol.GetMute(out bool actualMuted);
                    _lastKnownVolume[deviceId] = (clamped, actualMuted);
                });
            });
        }

        public float GetStereoBalance(string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId)) return 0f;
            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
            {
                if (!_stereoBalanceCache.ContainsKey(deviceId))
                {
                    _writeChannel.Writer.TryWrite(() => ReadStereoBalanceDirect(deviceId));
                }
                return _stereoBalanceCache.TryGetValue(deviceId, out var cached) ? cached : 0f;
            }

            return ReadStereoBalanceDirect(deviceId);
        }

        private float ReadStereoBalanceDirect(string deviceId)
        {
            float balance = _stereoBalanceCache.TryGetValue(deviceId, out var cached) ? cached : 0f;
            try
            {
                ExecuteOnEndpointVolume(deviceId, (epVol) =>
                {
                    if (epVol.GetChannelCount(out uint channelCount) != 0 || channelCount < 2) return;
                    if (epVol.GetChannelVolumeLevelScalar(0, out float left) != 0) return;
                    if (epVol.GetChannelVolumeLevelScalar(1, out float right) != 0) return;

                    float maxChannel = Math.Max(left, right);
                    if (maxChannel > 0.0001f)
                    {
                        balance = Math.Clamp((right - left) / maxChannel, -1f, 1f);
                        _stereoBalanceCache[deviceId] = balance;
                    }
                });
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogSwallowed(ex);
            }
            return balance;
        }

        public void SetStereoBalance(string deviceId, float balance)
        {
            if (string.IsNullOrEmpty(deviceId)) return;
            float clamped = float.IsNaN(balance) ? 0f : Math.Clamp(balance, -1f, 1f);
            _stereoBalanceCache[deviceId] = clamped;

            _writeChannel.Writer.TryWrite(() =>
            {
                ExecuteOnEndpointVolume(deviceId, (epVol) =>
                {
                    if (epVol.GetChannelCount(out uint channelCount) != 0 || channelCount < 2) return;

                    float master = 1f;
                    if (epVol.GetMasterVolumeLevelScalar(out float actualMaster) == 0)
                    {
                        master = Math.Clamp(actualMaster, 0f, 1f);
                    }
                    else if (_lastKnownVolume.TryGetValue(deviceId, out var known))
                    {
                        master = Math.Clamp(known.Volume, 0f, 1f);
                    }

                    float leftScalar = Math.Clamp(master * (clamped <= 0f ? 1f : 1f - clamped), 0f, 1f);
                    float rightScalar = Math.Clamp(master * (clamped >= 0f ? 1f : 1f + clamped), 0f, 1f);

                    Guid eventContext = Guid.Empty;
                    epVol.SetChannelVolumeLevelScalar(0, leftScalar, ref eventContext);
                    epVol.SetChannelVolumeLevelScalar(1, rightScalar, ref eventContext);
                });
            });
        }

        public void SetMasterMute(string deviceId, bool isMuted)
        {
            if (string.IsNullOrEmpty(deviceId)) return;
            float vol = 0.5f;
            if (_lastKnownVolume.TryGetValue(deviceId, out var last))
            {
                vol = last.Volume;
            }
            _lastKnownVolume[deviceId] = (vol, isMuted);
            DeviceVolumeChanged?.Invoke(this, (deviceId, vol, isMuted));

            _writeChannel.Writer.TryWrite(() =>
            {
                ExecuteOnEndpointVolume(deviceId, (epVol) =>
                {
                    Guid eventContext = Guid.Empty;
                    epVol.SetMute(isMuted, ref eventContext);
                    epVol.GetMasterVolumeLevelScalar(out float actualVol);
                    _lastKnownVolume[deviceId] = (actualVol, isMuted);
                });
            });
        }

        public bool ToggleMasterMute(string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId)) return false;
            bool newMute = true;
            float vol = 0.5f;
            if (_lastKnownVolume.TryGetValue(deviceId, out var last))
            {
                newMute = !last.IsMuted;
                vol = last.Volume;
            }
            _lastKnownVolume[deviceId] = (vol, newMute);
            DeviceVolumeChanged?.Invoke(this, (deviceId, vol, newMute));

            _writeChannel.Writer.TryWrite(() =>
            {
                ExecuteOnEndpointVolume(deviceId, (epVol) =>
                {
                    Guid eventContext = Guid.Empty;
                    epVol.SetMute(newMute, ref eventContext);
                    epVol.GetMasterVolumeLevelScalar(out float actualVol);
                    _lastKnownVolume[deviceId] = (actualVol, newMute);
                });
            });
            return newMute;
        }

        public bool ToggleDefaultMicMute()
        {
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
                _peakCache.TryRemove(pwstrDeviceId, out _);
                _stereoBalanceCache.TryRemove(pwstrDeviceId, out _);
            }
            QueueBackgroundRefresh();
            return AudioHResults.S_OK;
        }

        public int OnDeviceAdded(string pwstrDeviceId)
        {
            EnsureVolumeCallbackRegistered(pwstrDeviceId);
            GetFriendlyName(pwstrDeviceId);
            QueueBackgroundRefresh();
            return AudioHResults.S_OK;
        }

        public int OnDeviceRemoved(string pwstrDeviceId)
        {
            if (_volumeCallbacks.TryRemove(pwstrDeviceId, out var wrapper))
            {
                wrapper?.Dispose();
            }
            _deviceNameCache.TryRemove(pwstrDeviceId, out _);
            _endpointMeters.TryRemove(pwstrDeviceId, out _);
            _peakCache.TryRemove(pwstrDeviceId, out _);
            _stereoBalanceCache.TryRemove(pwstrDeviceId, out _);
            QueueBackgroundRefresh();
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
                    QueueBackgroundRefresh();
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
            QueueBackgroundRefresh();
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
        /// Non-blocking on STA: enqueues work to background worker.
        /// </summary>
        public void Rescan()
        {
            if (_disposed) return;
            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
            {
                _writeChannel.Writer.TryWrite(RescanInternal);
                return;
            }
            RescanInternal();
        }

        private void RescanInternal()
        {
            if (_disposed) return;
            try
            {
                foreach (var wrapper in _volumeCallbacks.Values) wrapper.Dispose();
                _volumeCallbacks.Clear();
                _endpointMeters.Clear();
                _peakCache.Clear();
                _stereoBalanceCache.Clear();
                _deviceNameCache.Clear();

                try { _enumerator.UnregisterEndpointNotificationCallback(this); }
                catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }
                _enumerator.RegisterEndpointNotificationCallback(this);

                InitializeDefaultDeviceTrackers();
                var renders = EnumerateActiveDevicesWithWatchdog(EDataFlow.eRender, 1500);
                if (renders != null && renders.Count > 0) _cachedDevices[EDataFlow.eRender] = renders;
                var captures = EnumerateActiveDevicesWithWatchdog(EDataFlow.eCapture, 1500);
                if (captures != null && captures.Count > 0) _cachedDevices[EDataFlow.eCapture] = captures;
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

            try
            {
                _globalCts.Cancel();
                _globalCts.Dispose();
            }
            catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }

            _writeChannel.Writer.TryComplete();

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
            _endpointMeters.Clear();
            _peakCache.Clear();
            _stereoBalanceCache.Clear();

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
