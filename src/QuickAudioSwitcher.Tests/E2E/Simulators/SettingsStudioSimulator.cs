using System;
using System.Collections.Generic;
using System.Linq;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Tests.E2E.Simulators
{
    public enum SettingsTab
    {
        General = 0,
        Hotkeys = 1,
        Devices = 2,
        ProfilesAndRules = 3,
        Integrations = 4
    }

    public enum WindowBackdropType
    {
        None = 0,
        Mica = 2,           // DWMSBT_MAINWINDOW
        Acrylic = 3,        // DWMSBT_TRANSIENTWINDOW
        MicaAlt = 4         // DWMSBT_TABBEDWINDOW
    }

    public class SimulatedKeyRecorder
    {
        public bool IsRecording { get; private set; }
        public List<string> CurrentModifiers { get; } = [];
        public string? CurrentKey { get; private set; }
        public string? ConflictWarning { get; private set; }

        public void StartRecording()
        {
            IsRecording = true;
            CurrentModifiers.Clear();
            CurrentKey = null;
            ConflictWarning = null;
        }

        public void PressModifier(string modifier)
        {
            if (!IsRecording) return;
            if (!CurrentModifiers.Contains(modifier, StringComparer.OrdinalIgnoreCase))
            {
                CurrentModifiers.Add(modifier);
            }
        }

        public void PressKey(string key, IEnumerable<HotkeyBinding> existingBindings)
        {
            if (!IsRecording) return;

            if (string.Equals(key, "Escape", StringComparison.OrdinalIgnoreCase))
            {
                CancelRecording();
                return;
            }

            CurrentKey = key;
            IsRecording = false;

            // Check conflicts
            var candidate = new HotkeyBinding(CurrentModifiers.ToList(), CurrentKey, true);
            foreach (var b in existingBindings)
            {
                if (b.Enabled && string.Equals(b.Key, candidate.Key, StringComparison.OrdinalIgnoreCase))
                {
                    bool modifiersMatch = b.Modifiers.Count == candidate.Modifiers.Count &&
                                          !b.Modifiers.Except(candidate.Modifiers, StringComparer.OrdinalIgnoreCase).Any();
                    if (modifiersMatch)
                    {
                        ConflictWarning = $"Hotkey '{string.Join("+", candidate.Modifiers)}+{candidate.Key}' conflicts with an existing assignment.";
                        break;
                    }
                }
            }
        }

        public void Clear()
        {
            CurrentModifiers.Clear();
            CurrentKey = null;
            ConflictWarning = null;
            IsRecording = false;
        }

        public void CancelRecording()
        {
            CurrentModifiers.Clear();
            CurrentKey = null;
            ConflictWarning = null;
            IsRecording = false;
        }

        public HotkeyBinding? ToBinding(bool enabled = true)
        {
            if (string.IsNullOrEmpty(CurrentKey)) return null;
            return new HotkeyBinding(CurrentModifiers.ToList(), CurrentKey, enabled);
        }
    }

    public class SimulatedDeviceHijackGuard
    {
        public static readonly string[] ControllerHardwareSignatures =
        [
            "054C", // Sony DualSense / PS5 Controller
            "045E", // Microsoft Xbox Controller
            "DualSense",
            "Wireless Controller",
            "Xbox Controller"
        ];

        public bool IsControllerAudioEndpoint(string deviceId, string deviceName)
        {
            return ControllerHardwareSignatures.Any(sig => 
                deviceId.Contains(sig, StringComparison.OrdinalIgnoreCase) || 
                deviceName.Contains(sig, StringComparison.OrdinalIgnoreCase));
        }

        public bool ShouldSuppressDefaultSwitch(string deviceId, string deviceName, DevicesSettings devicesSettings)
        {
            if (devicesSettings.DeviceMetadata.TryGetValue(deviceId, out var meta) && meta.PreventAutoHijack)
            {
                return true;
            }
            return IsControllerAudioEndpoint(deviceId, deviceName);
        }
    }

    public class SimulatedSettingsStudio
    {
        public int WindowWidth { get; set; } = 900;
        public int WindowHeight { get; set; } = 640;
        public WindowBackdropType ActiveBackdrop { get; private set; }
        public bool UseRoundedCorners { get; set; } = true;

        public SettingsTab CurrentTab { get; private set; } = SettingsTab.General;
        public AppSettings Settings { get; }
        public SimulatedKeyRecorder KeyRecorder { get; } = new();
        public SimulatedDeviceHijackGuard HijackGuard { get; } = new();

        public SimulatedSettingsStudio(AppSettings? settings = null, int osBuildNumber = 22631)
        {
            Settings = settings ?? new AppSettings();
            if (osBuildNumber >= 22000)
            {
                ActiveBackdrop = WindowBackdropType.Mica; // DWMSBT_MAINWINDOW
            }
            else
            {
                ActiveBackdrop = WindowBackdropType.Acrylic; // Fallback
            }
        }

        public void SwitchTab(SettingsTab tab)
        {
            CurrentTab = tab;
        }

        public void SetDeviceAlias(string deviceId, string alias, string icon = "Speaker", bool preventHijack = false)
        {
            if (!Settings.Devices.DeviceMetadata.TryGetValue(deviceId, out var meta))
            {
                meta = new DeviceMetadata();
                Settings.Devices.DeviceMetadata[deviceId] = meta;
            }
            meta.CustomAlias = alias;
            meta.CustomIcon = icon;
            meta.PreventAutoHijack = preventHijack;
        }

        public string GetEffectiveDeviceName(string deviceId, string hardwareName)
        {
            if (Settings.Devices.DeviceMetadata.TryGetValue(deviceId, out var meta) && !string.IsNullOrWhiteSpace(meta.CustomAlias))
            {
                return meta.CustomAlias;
            }
            return hardwareName;
        }

        public void SetDeviceHidden(string deviceId, bool hidden)
        {
            if (hidden)
            {
                if (!Settings.Devices.HiddenDeviceIds.Contains(deviceId))
                {
                    Settings.Devices.HiddenDeviceIds.Add(deviceId);
                }
            }
            else
            {
                Settings.Devices.HiddenDeviceIds.Remove(deviceId);
            }
        }

        public bool IsDeviceVisible(string deviceId)
        {
            return !Settings.Devices.HiddenDeviceIds.Contains(deviceId);
        }

        public bool ValidateProfileDialog(string name, string renderId, string captureId, out string? errorMessage)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                errorMessage = "Profile Name cannot be empty.";
                return false;
            }
            if (string.IsNullOrWhiteSpace(renderId))
            {
                errorMessage = "Playback device must be selected.";
                return false;
            }
            errorMessage = null;
            return true;
        }

        public bool ValidateRuleDialog(string name, string applyProfileId, List<string> processNames, bool triggerMic, out string? errorMessage)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                errorMessage = "Rule Name cannot be empty.";
                return false;
            }
            if (string.IsNullOrWhiteSpace(applyProfileId))
            {
                errorMessage = "An Audio Profile must be selected to apply.";
                return false;
            }
            if (!triggerMic && (processNames == null || processNames.Count == 0 || processNames.All(string.IsNullOrWhiteSpace)))
            {
                errorMessage = "At least one target Process Name or Microphone Trigger must be specified.";
                return false;
            }
            errorMessage = null;
            return true;
        }
    }
}
