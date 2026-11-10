using System;
using System.Collections.Generic;
using System.Linq;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services
{
    public enum RadialAction { None, Headphones, Speakers, MicMute, AppVolumeDown }

    /// <summary>
    /// Pro: Radial Wheel. Hold the shortcut, a wheel appears at the pointer; point at a slice and release to choose.
    /// 12 o'clock headphones, 3 speakers, 6 mute microphone, 9 turn down the app in front. This class is the pure part:
    /// which slice a pointer offset means, and which device a slice should switch to.
    /// </summary>
    public static class RadialWheel
    {
        /// <summary>Clockwise from 12 o'clock.</summary>
        public static readonly RadialAction[] Layout =
            [RadialAction.Headphones, RadialAction.Speakers, RadialAction.MicMute, RadialAction.AppVolumeDown];

        /// <summary>Volume step for "turn down the app in front", in percentage points.</summary>
        public const float AppVolumeStepPercent = -10f;

        /// <summary>The slice for a pointer offset from the centre (screen coordinates: y grows downward).</summary>
        public static RadialAction ActionAt(double dx, double dy, double deadZone)
        {
            if (Math.Sqrt(dx * dx + dy * dy) < deadZone) return RadialAction.None;
            double degrees = Math.Atan2(dx, -dy) * 180.0 / Math.PI;      // 0 = up, clockwise
            if (degrees < 0) degrees += 360.0;
            int index = (int)((degrees + 45.0) / 90.0) % Layout.Length;
            return Layout[index];
        }

        /// <summary>
        /// The device a headphones/speakers slice switches to: the first active output of that kind, or null when the
        /// current default already is one (nothing to do) or none exists.
        /// </summary>
        public static AudioDeviceInfo? PickOutput(IEnumerable<AudioDeviceInfo> outputs, bool wantPersonal, string? currentDefaultId)
        {
            var matching = outputs.Where(d => d.DataFlow == EDataFlow.eRender && DeviceKinds.IsPersonalAudio(d) == wantPersonal).ToList();
            if (matching.Any(d => string.Equals(d.Id, currentDefaultId, StringComparison.OrdinalIgnoreCase))) return null;
            return matching.FirstOrDefault();
        }
    }
}
