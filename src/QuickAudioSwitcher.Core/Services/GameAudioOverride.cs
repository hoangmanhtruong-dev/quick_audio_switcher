using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services;

internal sealed class GameAudioOverride(
    IAudioDeviceService devices, IAudioSessionService sessions, AudioProfile profile, IAudioRoutingService? routing)
{
    private readonly DefaultDeviceOverride _deviceOverride = new(devices);
    private readonly Dictionary<string, (int ProcessId, float Before, float After)> _volumes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _targets = (profile.AppVolumeOverrides ?? [])
        .GroupBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(group => group.Key, group => group.Last().Value, StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, (string? Before, string After)> _routes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (int Pid, float Before, float After)> _chatVolumes = new(StringComparer.OrdinalIgnoreCase);

    public void ToggleChatPriority(IReadOnlyCollection<string> gameNames)
    {
        if (_chatVolumes.Count > 0)
        {
            RestoreChatPriority();
            return;
        }

        foreach (var session in sessions.GetActiveSessions())
        {
            if (!gameNames.Any(name => string.Equals(System.IO.Path.GetFileNameWithoutExtension(name),
                System.IO.Path.GetFileNameWithoutExtension(session.ProcessName), StringComparison.OrdinalIgnoreCase))) continue;
            float reduced = session.Volume * 0.35f;
            _chatVolumes[session.GroupKey] = (session.PrimaryProcessId, session.Volume, reduced);
            sessions.SetSessionVolume(session.GroupKey, reduced, isTransient: true);
        }
    }

    private void RestoreChatPriority()
    {
        foreach (var session in sessions.GetActiveSessions())
        {
            if (_chatVolumes.TryGetValue(session.GroupKey, out var saved) &&
                saved.Pid == session.PrimaryProcessId && SameVolume(saved.After, session.Volume))
                sessions.SetSessionVolume(session.GroupKey, saved.Before, isTransient: true);
        }
        _chatVolumes.Clear();
    }

    public void ApplyDevices(bool linkCommunications)
    {
        _deviceOverride.Apply(EDataFlow.eRender, DefaultDeviceOverride.Resolve(devices, EDataFlow.eRender, profile.RenderDeviceId, profile.FallbackRenderDeviceId),
            linkCommunications && DeviceSwitch.IsCommunicationsLinked(devices, EDataFlow.eRender));
        _deviceOverride.Apply(EDataFlow.eCapture,
            DefaultDeviceOverride.Resolve(devices, EDataFlow.eCapture, profile.CaptureDeviceId, profile.FallbackCaptureDeviceId), true);

        if (routing?.IsRoutingSupported != true || profile.AppRoutingOverrides == null) return;
        var outputs = devices.GetActiveDevices(EDataFlow.eRender);
        foreach (var (app, deviceId) in profile.AppRoutingOverrides)
        {
            if (string.IsNullOrWhiteSpace(app) || !outputs.Any(device =>
                string.Equals(device.Id, deviceId, StringComparison.OrdinalIgnoreCase))) continue;
            string? before = routing.GetProcessRoute(app);
            if (string.Equals(before, deviceId, StringComparison.OrdinalIgnoreCase)) continue;
            _routes[app] = (before, deviceId);
            routing.RouteProcess(app, deviceId, persist: false);
        }
    }

    public void ApplyNewSessions()
    {
        foreach (var session in sessions.GetActiveSessions())
        {
            if (!_targets.TryGetValue(session.GroupKey, out int percent) &&
                !_targets.TryGetValue(session.ProcessName, out percent)) continue;
            if (_volumes.TryGetValue(session.GroupKey, out var entry) && entry.ProcessId == session.PrimaryProcessId) continue;

            float target = AudioMath.PercentToAmplitude(Math.Clamp(percent, 0, 100));
            _volumes[session.GroupKey] = (session.PrimaryProcessId, session.Volume, target);
            if (!SameVolume(session.Volume, target))
                sessions.SetSessionVolume(session.GroupKey, target, isTransient: true);
        }
    }

    public void Restore(bool restoreDevices = true)
    {
        RestoreChatPriority();
        foreach (var session in sessions.GetActiveSessions())
        {
            if (_volumes.TryGetValue(session.GroupKey, out var saved) &&
                saved.ProcessId == session.PrimaryProcessId && SameVolume(session.Volume, saved.After) &&
                !SameVolume(saved.Before, saved.After))
                sessions.SetSessionVolume(session.GroupKey, saved.Before, isTransient: true);
        }

        if (routing != null && _routes.Count > 0)
        {
            var outputs = devices.GetActiveDevices(EDataFlow.eRender);
            foreach (var (app, saved) in _routes)
            {
                if (!string.Equals(routing.GetProcessRoute(app), saved.After, StringComparison.OrdinalIgnoreCase)) continue;
                if (saved.Before != null && outputs.Any(device =>
                    string.Equals(device.Id, saved.Before, StringComparison.OrdinalIgnoreCase)))
                    routing.RouteProcess(app, saved.Before, persist: false);
                else routing.UnrouteProcess(app, persist: false);
            }
            _routes.Clear();
        }

        if (restoreDevices) _deviceOverride.Restore();
        _volumes.Clear();
    }

    private static bool SameVolume(float left, float right) => Math.Abs(left - right) < 0.001f;
}
