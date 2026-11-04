using System;
using System.Collections.Generic;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Tests.E2E.Simulators
{
    public interface IAudioPolicyConfigWrapper : IDisposable
    {
        bool IsSupported { get; }
        string CurrentIid { get; }
        int CurrentBuildNumber { get; }
        int SetPersistedDefaultAudioEndpoint(uint processId, string deviceId, ERole role = ERole.eMultimedia);
        int ClearPersistedDefaultAudioEndpoint(uint processId, ERole role = ERole.eMultimedia);
        string? GetPersistedDefaultAudioEndpoint(uint processId, ERole role = ERole.eMultimedia);
    }

    public interface IAudioRoutingService
    {
        bool IsRoutingSupported { get; }
        void RouteProcess(string processNameOrGroup, string deviceId);
        void RouteProcessId(uint processId, string deviceId);
        void UnrouteProcess(string processNameOrGroup);
        void UnrouteProcessId(uint processId);
        string? GetProcessRoute(string processNameOrGroup);
        string? GetProcessIdRoute(uint processId);
        void ClearAllRoutes();
    }

    public interface IProfileManager
    {
        IReadOnlyList<AudioProfile> Profiles { get; }
        AudioProfile? ActiveProfile { get; }
        event EventHandler<AudioProfile?>? ActiveProfileChanged;
        void AddProfile(AudioProfile profile);
        void UpdateProfile(AudioProfile profile);
        void DeleteProfile(string profileId);
        bool ActivateProfile(string profileId);
        bool ActivateNextProfile();
    }

    public interface IAutoSwitchRuleEngine : IDisposable
    {
        bool IsRunning { get; }
        void Start();
        void Stop();
        void EvaluateRules();
        void CancelPendingCooldown(string processName);
    }
}
