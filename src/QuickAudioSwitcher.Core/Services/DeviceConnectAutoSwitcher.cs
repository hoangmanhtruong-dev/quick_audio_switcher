using System;
using System.Collections.Generic;
using System.Linq;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services
{
    /// <summary>
    /// Pro: when a new playback device appears (Bluetooth headphones connect, a USB headset is plugged in) make it
    /// the default output; when that device goes away again, return to the device that was in use before —
    /// instead of whatever Windows happens to pick.
    ///
    /// Never switches to hidden devices, devices on the hijack-guard block list, or game controllers.
    /// If the user picks another device by hand while connected, we stop managing the switch.
    /// </summary>
    public sealed class DeviceConnectAutoSwitcher : IDisposable
    {
        private static readonly string[] ControllerKeywords =
            ["controller", "dualsense", "dualshock", "xbox", "gamepad", "wireless controller"];

        private readonly IAudioDeviceService _devices;
        private readonly SettingsManager _settingsManager;
        private readonly ILicenseService? _license;
        private readonly Action<Action> _dispatch;
        private readonly object _lock = new();

        private HashSet<string> _known = new(StringComparer.OrdinalIgnoreCase);
        private string? _lastKnownDefaultId;
        private string? _switchedToId;
        private string? _returnToId;
        private bool _started;

        /// <summary>Raised after an automatic switch: Connected=true when switching to a new device, false when returning.</summary>
        public event EventHandler<(AudioDeviceInfo Device, bool Connected)>? Switched;

        public DeviceConnectAutoSwitcher(IAudioDeviceService devices, SettingsManager settingsManager,
            ILicenseService? license = null, Action<Action>? dispatch = null)
        {
            _devices = devices ?? throw new ArgumentNullException(nameof(devices));
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
            _license = license;
            _dispatch = dispatch ?? (a => a());
        }

        public bool IsEnabled =>
            _settingsManager.CurrentSettings.Devices.AutoSwitchOnConnect && (_license == null || _license.IsPro);

        public void Start()
        {
            lock (_lock)
            {
                if (_started) return;
                _started = true;
                _known = ActiveIds();
                _lastKnownDefaultId = _devices.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia)?.Id;
            }
            _devices.DevicesChanged += OnDevicesChanged;
            _devices.DefaultDeviceChanged += OnDefaultDeviceChanged;
        }

        private HashSet<string> ActiveIds() =>
            new(_devices.GetActiveDevices(EDataFlow.eRender).Select(d => d.Id), StringComparer.OrdinalIgnoreCase);

        private void OnDevicesChanged(object? sender, EventArgs e) => _dispatch(Evaluate);

        private void OnDefaultDeviceChanged(object? sender, (string DeviceId, ERole Role) e)
        {
            if (e.Role != ERole.eMultimedia) return;
            _dispatch(() =>
            {
                lock (_lock)
                {
                    // A default change to a device we already knew about is the user's (or a profile's) choice.
                    // Changes to brand-new devices are handled in Evaluate, so the "return to" target is not lost.
                    if (!_known.Contains(e.DeviceId)) return;
                    _lastKnownDefaultId = e.DeviceId;

                    bool switchedStillPresent = _switchedToId != null && ActiveIds().Contains(_switchedToId);
                    if (switchedStillPresent && !string.Equals(e.DeviceId, _switchedToId, StringComparison.OrdinalIgnoreCase))
                    {
                        _switchedToId = null; // user took over; don't revert later
                        _returnToId = null;
                    }
                }
            });
        }

        /// <summary>Re-reads devices and applies the connect/disconnect rules. Public for tests.</summary>
        public void Evaluate()
        {
            AudioDeviceInfo? switchTo = null;
            AudioDeviceInfo? returnTo = null;

            lock (_lock)
            {
                var active = _devices.GetActiveDevices(EDataFlow.eRender).ToList();
                var ids = new HashSet<string>(active.Select(d => d.Id), StringComparer.OrdinalIgnoreCase);
                var added = ids.Where(id => !_known.Contains(id)).ToList();
                var removed = _known.Where(id => !ids.Contains(id)).ToList();
                _known = ids;

                if (!IsEnabled)
                {
                    _lastKnownDefaultId = _devices.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia)?.Id;
                    return;
                }

                // 1. The device we switched to went away: go back to what was used before.
                if (_switchedToId != null && removed.Contains(_switchedToId, StringComparer.OrdinalIgnoreCase))
                {
                    returnTo = active.FirstOrDefault(d => string.Equals(d.Id, _returnToId, StringComparison.OrdinalIgnoreCase));
                    _switchedToId = null;
                    _returnToId = null;
                }

                // 2. A new eligible device appeared: switch to it.
                var candidate = active.FirstOrDefault(d => added.Contains(d.Id, StringComparer.OrdinalIgnoreCase) && IsEligible(d));
                if (candidate != null)
                {
                    // Windows may already have made it the default; the previous default is the last one we saw.
                    _returnToId = returnTo?.Id ?? _lastKnownDefaultId;
                    if (string.Equals(_returnToId, candidate.Id, StringComparison.OrdinalIgnoreCase)) _returnToId = null;
                    _switchedToId = candidate.Id;
                    switchTo = candidate;
                    returnTo = null;
                }
            }

            var target = switchTo ?? returnTo;
            if (target != null)
            {
                var current = _devices.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia);
                if (!string.Equals(current?.Id, target.Id, StringComparison.OrdinalIgnoreCase))
                {
                    _devices.SetDefaultDevice(target.Id, ERole.eMultimedia);
                    _devices.SetDefaultDevice(target.Id, ERole.eConsole);
                }
                Switched?.Invoke(this, (target, switchTo != null));
            }

            lock (_lock)
            {
                _lastKnownDefaultId = _devices.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia)?.Id;
            }
        }

        private bool IsEligible(AudioDeviceInfo device)
        {
            if (device.IsHidden) return false;
            var devices = _settingsManager.CurrentSettings.Devices;
            if (devices.HiddenDeviceIds.Contains(device.Id, StringComparer.OrdinalIgnoreCase)) return false;
            if (devices.BlockedAutoHijackDeviceIds.Contains(device.Id, StringComparer.OrdinalIgnoreCase)) return false;
            string name = (device.Name + " " + device.DisplayName).ToLowerInvariant();
            return !ControllerKeywords.Any(name.Contains);
        }

        public void Dispose()
        {
            _devices.DevicesChanged -= OnDevicesChanged;
            _devices.DefaultDeviceChanged -= OnDefaultDeviceChanged;
        }
    }
}
