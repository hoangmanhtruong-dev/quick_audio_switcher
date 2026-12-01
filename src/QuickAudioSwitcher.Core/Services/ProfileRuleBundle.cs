using System.IO;
using System.Text.Json;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services;

public sealed record ProfileRuleBundle(List<AudioProfile> Profiles, List<AutoSwitchRule> Rules, int Version = 1)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, MaxDepth = 32 };

    public string Export() => JsonSerializer.Serialize(this, JsonOptions);

    public static ProfileRuleBundle Import(string json)
    {
        var bundle = JsonSerializer.Deserialize<ProfileRuleBundle>(json, JsonOptions);
        if (bundle is not { Version: 1, Profiles: not null, Rules: not null } ||
            bundle.Profiles.Count > 500 || bundle.Rules.Count > 1000)
            throw new InvalidDataException("Unsupported profiles and rules file.");

        var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var profile in bundle.Profiles)
        {
            if (profile == null || string.IsNullOrWhiteSpace(profile.Id) || string.IsNullOrWhiteSpace(profile.Name) ||
                profile.AppVolumeOverrides == null || profile.AppMuteOverrides == null || profile.AppRoutingOverrides == null ||
                !ids.TryAdd(profile.Id, Guid.NewGuid().ToString("N")))
                throw new InvalidDataException("Invalid or duplicate profile.");

            profile.Id = ids[profile.Id];
            profile.IsDefault = false;
            profile.Hotkey = null;
        }

        foreach (var rule in bundle.Rules)
        {
            if (rule == null || string.IsNullOrWhiteSpace(rule.Name) || rule.Actions == null ||
                rule.Triggers?.ProcessNames == null || rule.RevertOnExit == null)
                throw new InvalidDataException("Invalid rule.");

            rule.Id = Guid.NewGuid().ToString("N");
            rule.Enabled = false;
            rule.Actions.ApplyProfileId = MapReference(ids, rule.Actions.ApplyProfileId);
            if (!string.Equals(rule.RevertOnExit.FallbackProfileId, "previous", StringComparison.OrdinalIgnoreCase))
                rule.RevertOnExit.FallbackProfileId = MapReference(ids, rule.RevertOnExit.FallbackProfileId);
        }

        return bundle;
    }

    private static string MapReference(Dictionary<string, string> ids, string? reference)
    {
        if (string.IsNullOrWhiteSpace(reference)) return "";
        if (ids.TryGetValue(reference, out var mapped)) return mapped;
        throw new InvalidDataException("The rule refers to a missing profile.");
    }
}
