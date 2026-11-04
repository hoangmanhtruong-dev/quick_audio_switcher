using System;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services;

public sealed class CooldownState
{
    public string RuleId { get; init; } = string.Empty;
    public string ProcessName { get; init; } = string.Empty;
    public List<string> ProcessNames { get; init; } = [];
    public string FallbackProfileId { get; init; } = string.Empty;
    public double InitialSeconds { get; init; }
    public double RemainingSeconds { get; set; }
    public DateTime ArmedAtUtc { get; init; }
    public bool IsCancelled { get; set; }
    public bool IsExpired => RemainingSeconds <= 0 && !IsCancelled;
}

public sealed class CooldownExpiredEventArgs : EventArgs
{
    public string RuleId { get; }
    public string FallbackProfileId { get; }
    public string ProcessName { get; }

    public CooldownExpiredEventArgs(string ruleId, string fallbackProfileId, string processName)
    {
        RuleId = ruleId;
        FallbackProfileId = fallbackProfileId;
        ProcessName = processName;
    }
}

public interface ICooldownFilter : IDisposable
{
    bool IsInCooldown { get; }
    CooldownState? ActiveCooldown { get; }
    event EventHandler<CooldownExpiredEventArgs>? CooldownExpired;

    void StartCooldown(AutoSwitchRule rule, string fallbackProfileId);
    bool TryCancel(string processName);
    void Cancel();
    void Advance(double seconds); // Deterministic testing hook
}
