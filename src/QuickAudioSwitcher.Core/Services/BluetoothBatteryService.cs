using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Enumeration;

namespace QuickAudioSwitcher.Core.Services
{
    public interface IBluetoothBatteryService : IDisposable
    {
        int? GetCachedBatteryLevel(string deviceName);
        Task<int?> RefreshBatteryLevelAsync(string deviceName);
        Task RefreshAllAsync();
        void StartMonitoring(TimeSpan interval);
        void StopMonitoring();
        event EventHandler<(string DeviceName, int BatteryLevel)>? BatteryLevelChanged;
    }

    public class BluetoothBatteryService : IBluetoothBatteryService
    {
        private const string PropertyBatteryLevel = "System.Devices.BatteryLevel";
        private const string PropertyItemNameDisplay = "System.ItemNameDisplay";
        private static readonly string[] RequestedProperties = [PropertyBatteryLevel, PropertyItemNameDisplay];

        private readonly ConcurrentDictionary<string, int> _batteryCache = new(StringComparer.OrdinalIgnoreCase);
        private Timer? _pollingTimer;
        private bool _isDisposed;
        private readonly object _lock = new();

        public event EventHandler<(string DeviceName, int BatteryLevel)>? BatteryLevelChanged;

        public int? GetCachedBatteryLevel(string deviceName)
        {
            if (string.IsNullOrWhiteSpace(deviceName)) return null;

            // Direct match
            if (_batteryCache.TryGetValue(deviceName.Trim(), out int level))
            {
                return level;
            }

            // Substring or fuzzy matching (e.g. "WH-1000XM4" matches "Sony WH-1000XM4")
            string target = deviceName.Trim();
            foreach (var kvp in _batteryCache)
            {
                if (target.Contains(kvp.Key, StringComparison.OrdinalIgnoreCase) ||
                    kvp.Key.Contains(target, StringComparison.OrdinalIgnoreCase))
                {
                    return kvp.Value;
                }
            }

            return null;
        }

        public async Task<int?> RefreshBatteryLevelAsync(string deviceName)
        {
            await RefreshAllAsync().ConfigureAwait(false);
            return GetCachedBatteryLevel(deviceName);
        }

        public async Task RefreshAllAsync()
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                // Query devices that have battery information
                string aqsFilter = "System.Devices.BatteryLevel:>=0";
                var devices = await DeviceInformation.FindAllAsync(aqsFilter, RequestedProperties).AsTask(cts.Token).ConfigureAwait(false);

                if (devices != null)
                {
                    foreach (var device in devices)
                    {
                        if (device.Properties.TryGetValue(PropertyBatteryLevel, out object? rawLevel) && rawLevel != null)
                        {
                            int level = Convert.ToInt32(rawLevel);
                            level = Math.Clamp(level, 0, 100);

                            string name = device.Name;
                            if (string.IsNullOrWhiteSpace(name) && device.Properties.TryGetValue(PropertyItemNameDisplay, out object? rawName) && rawName is string sName)
                            {
                                name = sName;
                            }

                            if (!string.IsNullOrWhiteSpace(name))
                            {
                                string cleanName = name.Trim();
                                int oldLevel = _batteryCache.GetOrAdd(cleanName, -1);
                                _batteryCache[cleanName] = level;

                                if (oldLevel != level)
                                {
                                    BatteryLevelChanged?.Invoke(this, (cleanName, level));
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[BluetoothBatteryService] RefreshAllAsync error: {ex.Message}");
            }
        }

        public void StartMonitoring(TimeSpan interval)
        {
            lock (_lock)
            {
                if (_isDisposed) return;
                StopMonitoring();

                _pollingTimer = new Timer(async _ =>
                {
                    await RefreshAllAsync().ConfigureAwait(false);
                }, null, TimeSpan.Zero, interval);
            }
        }

        public void StopMonitoring()
        {
            lock (_lock)
            {
                _pollingTimer?.Dispose();
                _pollingTimer = null;
            }
        }

        public void SetCachedLevelForTesting(string deviceName, int level)
        {
            _batteryCache[deviceName.Trim()] = Math.Clamp(level, 0, 100);
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_isDisposed) return;
                _isDisposed = true;
                StopMonitoring();
                _batteryCache.Clear();
            }
        }
    }
}
