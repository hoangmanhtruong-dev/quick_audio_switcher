using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Tests.E2E.Simulators
{
    public class SimulatedCooldownState
    {
        public string ProcessName { get; set; } = string.Empty;
        public string RuleId { get; set; } = string.Empty;
        public string FallbackProfileId { get; set; } = string.Empty;
        public double RemainingSeconds { get; set; }
        public bool IsCancelled { get; set; }
        public bool IsExpired => RemainingSeconds <= 0 && !IsCancelled;
    }

    public class SimulatedAutoSwitchRuleEngine : IAutoSwitchRuleEngine
    {
        private readonly SimulatedProfileManager _profileManager;
        private readonly List<AutoSwitchRule> _rules = [];
        private readonly ConcurrentDictionary<string, int> _appCurrentVolumes = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, int> _appBaselineVolumes = new(StringComparer.OrdinalIgnoreCase);
        private readonly object _lock = new();

        public bool IsRunning { get; private set; }
        public AutoSwitchRule? ActiveRule { get; private set; }
        public string? PreviousProfileId { get; private set; }
        public SimulatedCooldownState? PendingCooldown { get; private set; }

        public bool IsMicActive { get; private set; }
        public string? ForegroundProcess { get; private set; }
        public HashSet<string> RunningProcesses { get; } = new(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyList<AutoSwitchRule> Rules
        {
            get
            {
                lock (_lock)
                {
                    return _rules.ToList();
                }
            }
        }

        public SimulatedAutoSwitchRuleEngine(SimulatedProfileManager profileManager, IEnumerable<AutoSwitchRule>? rules = null)
        {
            _profileManager = profileManager;
            if (rules != null)
            {
                _rules.AddRange(rules);
            }
        }

        public void AddRule(AutoSwitchRule rule)
        {
            lock (_lock)
            {
                _rules.Add(rule);
            }
        }

        public void RemoveRule(string ruleId)
        {
            lock (_lock)
            {
                _rules.RemoveAll(r => r.Id == ruleId);
            }
        }

        public void SetAppVolume(string processName, int volumePercent)
        {
            _appCurrentVolumes[processName] = Math.Clamp(volumePercent, 0, 100);
        }

        public int GetAppVolume(string processName)
        {
            return _appCurrentVolumes.TryGetValue(processName, out var vol) ? vol : 100;
        }

        public void Start()
        {
            IsRunning = true;
            EvaluateRules();
        }

        public void Stop()
        {
            IsRunning = false;
            RestoreAllDuckedApps();
            if (PendingCooldown != null)
            {
                PendingCooldown.IsCancelled = true;
                PendingCooldown = null;
            }
        }

        public void SimulateProcessLaunch(string processName)
        {
            lock (_lock)
            {
                RunningProcesses.Add(processName);
                CancelPendingCooldown(processName);
            }
            if (IsRunning) EvaluateRules();
        }

        public void SimulateWindowFocus(string processName)
        {
            lock (_lock)
            {
                ForegroundProcess = string.IsNullOrWhiteSpace(processName) ? null : processName;
                if (!string.IsNullOrWhiteSpace(processName))
                {
                    RunningProcesses.Add(processName);
                    CancelPendingCooldown(processName);
                }
            }
            if (IsRunning) EvaluateRules();
        }

        public void SimulateProcessExit(string processName)
        {
            lock (_lock)
            {
                RunningProcesses.Remove(processName);
                if (string.Equals(ForegroundProcess, processName, StringComparison.OrdinalIgnoreCase))
                {
                    ForegroundProcess = null;
                }

                if (ActiveRule != null && ActiveRule.Triggers.ProcessNames.Contains(processName, StringComparer.OrdinalIgnoreCase))
                {
                    // Trigger Cooldown Filter (Fix F-09)
                    if (ActiveRule.RevertOnExit.Enabled)
                    {
                        string fallback = ActiveRule.RevertOnExit.FallbackProfileId;
                        if (string.Equals(fallback, "previous", StringComparison.OrdinalIgnoreCase))
                        {
                            fallback = PreviousProfileId ?? _profileManager.Profiles.FirstOrDefault()?.Id ?? string.Empty;
                        }

                        PendingCooldown = new SimulatedCooldownState
                        {
                            ProcessName = processName,
                            RuleId = ActiveRule.Id,
                            FallbackProfileId = fallback,
                            RemainingSeconds = ActiveRule.RevertOnExit.CooldownSeconds > 0 ? ActiveRule.RevertOnExit.CooldownSeconds : 5.0,
                            IsCancelled = false
                        };
                    }
                    else
                    {
                        RevertActiveRule();
                    }
                }
            }

            if (IsRunning) EvaluateRules();
        }

        public void SimulateMicActive(bool active)
        {
            lock (_lock)
            {
                IsMicActive = active;
            }
            if (IsRunning) EvaluateRules();
        }

        public void CancelPendingCooldown(string processName)
        {
            lock (_lock)
            {
                if (PendingCooldown != null && string.Equals(PendingCooldown.ProcessName, processName, StringComparison.OrdinalIgnoreCase))
                {
                    PendingCooldown.IsCancelled = true;
                    PendingCooldown = null;
                }
            }
        }

        public void AdvanceCooldownTimer(double seconds)
        {
            if (PendingCooldown != null && !PendingCooldown.IsCancelled)
            {
                PendingCooldown.RemainingSeconds -= seconds;
                if (PendingCooldown.IsExpired)
                {
                    string fallback = PendingCooldown.FallbackProfileId;
                    PendingCooldown = null;
                    RevertActiveRule(fallback);
                }
            }
        }

        public void EvaluateRules()
        {
            if (!IsRunning) return;

            lock (_lock)
            {
                // Find matching enabled rules
                var matchingRules = _rules
                    .Where(r => r.Enabled && IsRuleMatched(r))
                    .OrderBy(r => r.Priority) // Ascending order: 1 is top priority
                    .ToList();

                var bestRule = matchingRules.FirstOrDefault();

                if (bestRule != null)
                {
                    if (ActiveRule?.Id != bestRule.Id)
                    {
                        ApplyRule(bestRule);
                    }
                }
                else if (ActiveRule != null && PendingCooldown == null)
                {
                    // No rules match and no cooldown pending
                    RevertActiveRule();
                }
            }
        }

        private bool IsRuleMatched(AutoSwitchRule rule)
        {
            if (rule.Triggers.TriggerOnMicActive && IsMicActive)
            {
                return true;
            }

            foreach (var proc in rule.Triggers.ProcessNames)
            {
                if (RunningProcesses.Contains(proc)) return true;
                if (!string.IsNullOrEmpty(ForegroundProcess) && string.Equals(ForegroundProcess, proc, StringComparison.OrdinalIgnoreCase)) return true;
            }

            return false;
        }

        private void ApplyRule(AutoSwitchRule rule)
        {
            if (PendingCooldown != null)
            {
                PendingCooldown.IsCancelled = true;
                PendingCooldown = null;
            }

            if (ActiveRule == null)
            {
                PreviousProfileId = _profileManager.ActiveProfile?.Id;
            }

            ActiveRule = rule;

            // Activate Target Profile
            if (!string.IsNullOrEmpty(rule.Actions.ApplyProfileId))
            {
                _profileManager.ActivateProfile(rule.Actions.ApplyProfileId);
            }

            // Apply Ducking (FT-02)
            foreach (var ducking in rule.Actions.DuckOtherApps)
            {
                int current = GetAppVolume(ducking.ProcessName);
                if (!_appBaselineVolumes.ContainsKey(ducking.ProcessName))
                {
                    _appBaselineVolumes[ducking.ProcessName] = current;
                }
                _appCurrentVolumes[ducking.ProcessName] = ducking.TargetVolumePercent;
            }
        }

        private void RevertActiveRule(string? explicitFallbackProfile = null)
        {
            RestoreAllDuckedApps();

            string? target = explicitFallbackProfile ?? PreviousProfileId;
            if (!string.IsNullOrEmpty(target))
            {
                _profileManager.ActivateProfile(target);
            }

            ActiveRule = null;
        }

        private void RestoreAllDuckedApps()
        {
            foreach (var kvp in _appBaselineVolumes)
            {
                _appCurrentVolumes[kvp.Key] = kvp.Value;
            }
            _appBaselineVolumes.Clear();
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
