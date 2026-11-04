using System;
using System.Collections.Generic;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services
{
    public interface IDeviceHijackGuard
    {
        bool IsBlockedEndpoint(string deviceId, string deviceName);

        bool HandleDefaultDeviceChanged(
            EDataFlow flow,
            ERole role,
            string newDeviceId,
            string? expectedDeviceId,
            Action<string, ERole> revertAction);

        bool MitigateBluetoothHfp(
            EDataFlow flow,
            string deviceId,
            string deviceName,
            string? preferredCaptureId,
            Action<string, ERole> setCaptureAction);

        bool IsBluetoothDevice(
            string? deviceId,
            string? deviceName,
            string? instanceId = null,
            string? enumeratorName = null);

        string? ResolvePreferredCaptureDevice(
            string? configuredPreferredId,
            string? lastNonBluetoothCaptureId,
            IEnumerable<AudioDeviceInfo> activeCaptureDevices);

        void UpdateSettings(AppSettings settings);

        long LastRevertLatencyMs { get; }

        event EventHandler<HijackRevertedEventArgs>? HijackReverted;
        event EventHandler<BluetoothHfpMitigatedEventArgs>? BluetoothHfpMitigated;
    }

    public record HijackRevertedEventArgs(
        EDataFlow DataFlow,
        ERole Role,
        string HijackingDeviceId,
        string RestoredDeviceId,
        long LatencyMs);

    public record BluetoothHfpMitigatedEventArgs(
        string BluetoothDeviceId,
        string PinnedCaptureDeviceId);
}
