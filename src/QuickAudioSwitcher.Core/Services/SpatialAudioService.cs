using System;
using System.Diagnostics;
using Microsoft.Win32;
using QuickAudioSwitcher.Core.Interop;

namespace QuickAudioSwitcher.Core.Services
{
    public interface ISpatialAudioService
    {
        bool IsSpatialAudioEnabled { get; }
        string CurrentFormatName { get; }
        bool ToggleSpatialAudio(string? deviceId = null);
        void SetSpatialAudioState(bool enabled, string? formatName = null);
        event EventHandler<bool>? SpatialAudioChanged;
    }

    public class SpatialAudioService : ISpatialAudioService
    {
        private const string SpatialRegistryRoot = @"Software\Microsoft\Multimedia\Audio\SpatialAudio";
        private bool _isSpatialAudioEnabled;
        private string _currentFormatName = "Windows Sonic for Headphones";
        private readonly object _lock = new();

        public event EventHandler<bool>? SpatialAudioChanged;

        public bool IsSpatialAudioEnabled
        {
            get
            {
                lock (_lock)
                {
                    return _isSpatialAudioEnabled;
                }
            }
        }

        public string CurrentFormatName
        {
            get
            {
                lock (_lock)
                {
                    return _currentFormatName;
                }
            }
        }

        public SpatialAudioService()
        {
            RefreshFromRegistry();
        }

        public bool ToggleSpatialAudio(string? deviceId = null)
        {
            lock (_lock)
            {
                _isSpatialAudioEnabled = !_isSpatialAudioEnabled;
                ApplyToRegistry(_isSpatialAudioEnabled, _currentFormatName, deviceId);
            }

            SpatialAudioChanged?.Invoke(this, _isSpatialAudioEnabled);
            return _isSpatialAudioEnabled;
        }

        public void SetSpatialAudioState(bool enabled, string? formatName = null)
        {
            lock (_lock)
            {
                if (_isSpatialAudioEnabled == enabled && (formatName == null || _currentFormatName == formatName))
                {
                    return;
                }

                _isSpatialAudioEnabled = enabled;
                if (!string.IsNullOrWhiteSpace(formatName))
                {
                    _currentFormatName = formatName;
                }

                ApplyToRegistry(_isSpatialAudioEnabled, _currentFormatName);
            }

            SpatialAudioChanged?.Invoke(this, _isSpatialAudioEnabled);
        }

        private void RefreshFromRegistry()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(SpatialRegistryRoot);
                if (key != null)
                {
                    object? val = key.GetValue("Enabled");
                    if (val is int intVal)
                    {
                        _isSpatialAudioEnabled = (intVal == 1);
                    }

                    object? fmt = key.GetValue("FormatName");
                    if (fmt is string strFmt && !string.IsNullOrWhiteSpace(strFmt))
                    {
                        _currentFormatName = strFmt;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SpatialAudioService] RefreshFromRegistry: {ex.Message}");
            }
        }

        private void ApplyToRegistry(bool enabled, string formatName, string? deviceId = null)
        {
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(SpatialRegistryRoot);
                if (key != null)
                {
                    key.SetValue("Enabled", enabled ? 1 : 0, RegistryValueKind.DWord);
                    key.SetValue("FormatName", formatName ?? "Windows Sonic for Headphones", RegistryValueKind.String);
                    if (!string.IsNullOrWhiteSpace(deviceId))
                    {
                        key.SetValue("LastDeviceId", deviceId, RegistryValueKind.String);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SpatialAudioService] ApplyToRegistry: {ex.Message}");
            }
        }
    }
}
