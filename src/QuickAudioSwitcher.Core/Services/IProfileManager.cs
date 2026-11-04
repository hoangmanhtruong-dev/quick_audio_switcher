using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services
{
    public interface IProfileManager
    {
        IReadOnlyList<AudioProfile> Profiles { get; }
        AudioProfile? ActiveProfile { get; }
        TimeSpan LastActivationDuration { get; }
        event EventHandler<AudioProfile?>? ActiveProfileChanged;

        void AddProfile(AudioProfile profile);
        AudioProfile? GetProfile(string profileId);
        void UpdateProfile(AudioProfile profile);
        void DeleteProfile(string profileId);
        bool ActivateProfile(string profileId);
        bool ActivateNextProfile();
        Task<bool> ActivateProfileAsync(string profileId);
    }
}
