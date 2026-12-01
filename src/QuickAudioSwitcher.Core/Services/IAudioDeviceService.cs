using System;
using System.Collections.Generic;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services
{
    public interface IAudioDeviceService : IDisposable
    {
        event EventHandler? DevicesChanged;
        event EventHandler<(string DeviceId, float Volume, bool IsMuted)>? DeviceVolumeChanged;
        event EventHandler<(string DeviceId, ERole Role)>? DefaultDeviceChanged;

        IReadOnlyList<AudioDeviceInfo> GetActiveDevices(EDataFlow dataFlow);
        AudioDeviceInfo? GetDefaultDevice(EDataFlow dataFlow, ERole role = ERole.eMultimedia);
        void SetDefaultDevice(string deviceId, ERole role = ERole.eMultimedia);
        void SetMasterVolume(string deviceId, float volumeLinear);
        void SetMasterMute(string deviceId, bool isMuted);
        bool ToggleMasterMute(string deviceId);
        bool ToggleDefaultMicMute();
        void SetDeviceAlias(string deviceId, string? alias);
        void SetDeviceHidden(string deviceId, bool isHidden);

        /// <summary>Live endpoint peak level 0..1 (0 when unknown). Default keeps older implementations compiling.</summary>
        float GetDevicePeak(string deviceId) => 0f;

        /// <summary>Stereo L/R balance in [-1..+1] (-1 = Full Left, 0 = Center, +1 = Full Right).</summary>
        float GetStereoBalance(string deviceId) => 0f;

        /// <summary>Sets stereo L/R balance in [-1..+1] (-1 = Full Left, 0 = Center, +1 = Full Right), preserving master volume.</summary>
        void SetStereoBalance(string deviceId, float balance) { }

        /// <summary>When the app itself last asked Windows to change a default device (UTC); MinValue = never.</summary>
        DateTime LastDefaultSetByAppUtc => DateTime.MinValue;

        /// <summary>Forgets everything cached about the devices and subscribes again (after sleep, a remote session or an audio service restart).</summary>
        void Rescan() { }
    }
}
