using System;
using QuickAudioSwitcher.Core.Interop;

namespace QuickAudioSwitcher.Core.Services
{
    /// <summary>
    /// The one place that switches the default playback / recording device, so every entry point (flyout, hotkeys,
    /// tray, command palette, auto-switch, pin) treats the Windows "roles" the same way.
    ///
    /// Windows has separate defaults for media/console and for communications (Discord, Teams, Zoom calls use the
    /// communications one). Windows' own "Set default" button moves all of them; switching only the media device left
    /// calls on the old device, which is the surprise this fixes. A communications device the user deliberately set to
    /// something different is left alone.
    /// </summary>
    public static class DeviceSwitch
    {
        /// <summary>Makes <paramref name="deviceId"/> the default playback device (and, when linked, the call device too).</summary>
        public static void SetOutput(IAudioDeviceService devices, string deviceId, bool linkCommunications = true)
        {
            bool communicationsFollowed = !linkCommunications || IsCommunicationsLinked(devices, EDataFlow.eRender);

            devices.SetDefaultDevice(deviceId, ERole.eMultimedia);   // the service sets console + multimedia
            devices.SetDefaultDevice(deviceId, ERole.eConsole);
            if (linkCommunications && communicationsFollowed)
            {
                devices.SetDefaultDevice(deviceId, ERole.eCommunications);
            }
        }

        /// <summary>Makes <paramref name="deviceId"/> the default microphone for apps and for calls.</summary>
        public static void SetInput(IAudioDeviceService devices, string deviceId)
        {
            devices.SetDefaultDevice(deviceId, ERole.eCommunications);
            devices.SetDefaultDevice(deviceId, ERole.eConsole);
        }

        /// <summary>True when the communications default is the same device as the media default (nobody split them).</summary>
        public static bool IsCommunicationsLinked(IAudioDeviceService devices, EDataFlow flow)
        {
            var media = devices.GetDefaultDevice(flow, ERole.eMultimedia);
            var comms = devices.GetDefaultDevice(flow, ERole.eCommunications);
            if (media == null || comms == null) return true;
            return string.Equals(media.Id, comms.Id, StringComparison.OrdinalIgnoreCase);
        }
    }
}
