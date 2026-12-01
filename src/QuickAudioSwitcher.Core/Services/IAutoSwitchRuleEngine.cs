using System;
using System.Collections.Generic;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services;

public interface IAutoSwitchRuleEngine : IDisposable
{
    bool IsRunning { get; }
    AutoSwitchRule? ActiveRule { get; }
    string? PreviousProfileId { get; }
    IReadOnlyList<AutoSwitchRule> Rules { get; }

    event EventHandler<AutoSwitchRule?>? ActiveRuleChanged;
    event EventHandler<string>? CooldownStarted;
    event EventHandler<string>? CooldownCompleted;
    event EventHandler<string>? CooldownCancelled;

    void Start();
    void Stop();
    void EvaluateRules();
    bool RulesPaused => false;
    void PauseRules(TimeSpan? duration) { }
    void ResumeRules() { }
    RuleDecision? PreviewRule() => null;
    RuleDecision? LastRun(string ruleId) => null;
    void ToggleGameChatPriority() { }
    void CancelPendingCooldown(string processName);
    void AddRule(AutoSwitchRule rule);
    void RemoveRule(string ruleId);

    // Simulation & Diagnostic Hooks
    void SimulateProcessLaunch(string processName);
    void SimulateWindowFocus(string processName);
    void SimulateProcessExit(string processName);
    void SimulateMicActive(bool active);
    void AdvanceCooldownTimer(double seconds);
    void SetAppVolume(string processName, int volumePercent);
    int GetAppVolume(string processName);
}
