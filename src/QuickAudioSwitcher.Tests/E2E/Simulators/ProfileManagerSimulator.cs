using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Tests.E2E.Simulators
{
    public class SimulatedTrayMenuItem
    {
        public string ProfileId { get; set; } = string.Empty;
        public string Header { get; set; } = string.Empty;
        public bool IsChecked { get; set; }
        public bool IsEnabled { get; set; } = true;
    }

    public class SimulatedProfileManager : IProfileManager
    {
        private readonly List<AudioProfile> _profiles = [];
        private readonly object _lock = new();

        public IReadOnlyList<AudioProfile> Profiles
        {
            get
            {
                lock (_lock)
                {
                    return _profiles.ToList();
                }
            }
        }

        public AudioProfile? ActiveProfile { get; private set; }
        public event EventHandler<AudioProfile?>? ActiveProfileChanged;

        // Diagnostics for activation pipeline
        public TimeSpan LastActivationDuration { get; private set; }
        public string? AppliedRenderDevice { get; private set; }
        public string? AppliedCaptureDevice { get; private set; }
        public int AppliedOutputVolume { get; private set; }
        public int AppliedMicVolume { get; private set; }
        public bool AppliedMicUnmute { get; private set; }

        public SimulatedProfileManager(IEnumerable<AudioProfile>? initialProfiles = null)
        {
            if (initialProfiles != null)
            {
                _profiles.AddRange(initialProfiles);
                if (_profiles.Count > 0)
                {
                    ActiveProfile = _profiles[0];
                }
            }
        }

        public void AddProfile(AudioProfile profile)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            if (string.IsNullOrWhiteSpace(profile.Id)) throw new ArgumentException("Profile Id cannot be empty", nameof(profile));

            lock (_lock)
            {
                if (_profiles.Any(p => p.Id == profile.Id))
                {
                    throw new InvalidOperationException($"Profile with Id '{profile.Id}' already exists.");
                }
                _profiles.Add(profile);
                if (ActiveProfile == null)
                {
                    ActiveProfile = profile;
                    ActiveProfileChanged?.Invoke(this, profile);
                }
            }
        }

        public void UpdateProfile(AudioProfile profile)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            lock (_lock)
            {
                int index = _profiles.FindIndex(p => p.Id == profile.Id);
                if (index < 0)
                {
                    throw new KeyNotFoundException($"Profile with Id '{profile.Id}' not found.");
                }
                _profiles[index] = profile;
                if (ActiveProfile?.Id == profile.Id)
                {
                    ActiveProfile = profile;
                    ActiveProfileChanged?.Invoke(this, profile);
                }
            }
        }

        public void DeleteProfile(string profileId)
        {
            lock (_lock)
            {
                int index = _profiles.FindIndex(p => p.Id == profileId);
                if (index >= 0)
                {
                    bool wasActive = ActiveProfile?.Id == profileId;
                    _profiles.RemoveAt(index);
                    if (wasActive)
                    {
                        ActiveProfile = _profiles.FirstOrDefault();
                        ActiveProfileChanged?.Invoke(this, ActiveProfile);
                    }
                }
            }
        }

        public AudioProfile? GetProfile(string profileId)
        {
            lock (_lock)
            {
                return _profiles.FirstOrDefault(p => p.Id == profileId);
            }
        }

        public bool ActivateProfile(string profileId)
        {
            var sw = Stopwatch.StartNew();
            AudioProfile? target;
            lock (_lock)
            {
                target = _profiles.FirstOrDefault(p => p.Id == profileId);
            }

            if (target == null) return false;

            // Simulate Pipeline actions:
            // 1. Set playback default endpoint
            AppliedRenderDevice = target.RenderDeviceId;
            // 2. Set capture default endpoint
            AppliedCaptureDevice = target.CaptureDeviceId;
            // 3. Set master output volume
            AppliedOutputVolume = target.DefaultOutputVolume;
            // 4. Set mic volume
            AppliedMicVolume = target.DefaultMicVolume;
            // 5. Force unmute
            AppliedMicUnmute = target.ForceMicUnmute;

            ActiveProfile = target;
            sw.Stop();
            LastActivationDuration = sw.Elapsed;

            ActiveProfileChanged?.Invoke(this, target);
            return true;
        }

        public bool ActivateNextProfile()
        {
            lock (_lock)
            {
                if (_profiles.Count == 0) return false;
                if (ActiveProfile == null) return ActivateProfile(_profiles[0].Id);

                int currentIndex = _profiles.FindIndex(p => p.Id == ActiveProfile.Id);
                int nextIndex = (currentIndex + 1) % _profiles.Count;
                return ActivateProfile(_profiles[nextIndex].Id);
            }
        }

        public List<SimulatedTrayMenuItem> GenerateTrayMenuItems()
        {
            lock (_lock)
            {
                if (_profiles.Count == 0)
                {
                    return
                    [
                        new SimulatedTrayMenuItem
                        {
                            ProfileId = string.Empty,
                            Header = "(No Profiles Configured)",
                            IsChecked = false,
                            IsEnabled = false
                        }
                    ];
                }

                return _profiles.Select(p => new SimulatedTrayMenuItem
                {
                    ProfileId = p.Id,
                    Header = p.Name,
                    IsChecked = ActiveProfile?.Id == p.Id,
                    IsEnabled = true
                }).ToList();
            }
        }
    }
}
