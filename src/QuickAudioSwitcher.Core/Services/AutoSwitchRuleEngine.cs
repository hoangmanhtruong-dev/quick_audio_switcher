using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services;

public class AutoSwitchRuleEngine : IAutoSwitchRuleEngine
{
    private readonly IProfileManager _profileManager;
    private readonly SettingsManager? _settingsManager;
    private readonly IAudioDuckingCoordinator _duckingCoordinator;
    private readonly ICooldownFilter _cooldownFilter;
    private readonly IForegroundWatcher? _foregroundWatcher;
    private readonly IMicrophoneWatcher? _microphoneWatcher;
    private readonly IAudioSessionService? _audioSessionService;
    private readonly ILicenseService? _licenseService;
    private readonly bool _ownsWatchers;

    private readonly List<AutoSwitchRule> _rules = [];
    private readonly HashSet<string> _runningProcesses = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, int> _appCurrentVolumes = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, int> _appBaselineVolumes = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();
    private Timer? _processWatcherTimer;
    private int _lastEvaluatedMinute = -1;

    /// <summary>Clock used by time-of-day rules (replaceable in tests).</summary>
    public Func<DateTime> Clock { get; set; } = () => DateTime.Now;

    private volatile bool _isEngineSwitching;
    private bool _isMicActive;
    private string? _foregroundProcess;
    private bool _disposed;

    public bool IsRunning { get; private set; }
    public AutoSwitchRule? ActiveRule { get; private set; }
    public string? PreviousProfileId { get; private set; }
    public CooldownState? PendingCooldown => _cooldownFilter.ActiveCooldown;
    public bool IsMicActive => _isMicActive;
    public string? ForegroundProcess => _foregroundProcess;
    public IReadOnlyCollection<string> RunningProcesses
    {
        get
        {
            lock (_lock)
            {
                return _runningProcesses.ToList();
            }
        }
    }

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

    public event EventHandler<AutoSwitchRule?>? ActiveRuleChanged;
    public event EventHandler<string>? CooldownStarted;
    public event EventHandler<string>? CooldownCompleted;
    public event EventHandler<string>? CooldownCancelled;

    public AutoSwitchRuleEngine(
        IProfileManager profileManager,
        SettingsManager? settingsManager = null,
        IAudioDuckingCoordinator? duckingCoordinator = null,
        ICooldownFilter? cooldownFilter = null,
        IForegroundWatcher? foregroundWatcher = null,
        IMicrophoneWatcher? microphoneWatcher = null,
        IAudioSessionService? audioSessionService = null,
        IEnumerable<AutoSwitchRule>? initialRules = null,
        ILicenseService? licenseService = null)
    {
        _profileManager = profileManager ?? throw new ArgumentNullException(nameof(profileManager));
        _settingsManager = settingsManager;
        _audioSessionService = audioSessionService;
        _licenseService = licenseService;

        if (_licenseService != null)
        {
            _licenseService.LicenseChanged += (_, _) =>
            {
                if (IsRunning) EvaluateRules();
            };
        }

        _duckingCoordinator = duckingCoordinator ??
            (_audioSessionService != null ? new AudioDuckingCoordinator(_audioSessionService) : new NullAudioDuckingCoordinator());

        _cooldownFilter = cooldownFilter ?? new CooldownFilter();
        _foregroundWatcher = foregroundWatcher;
        _microphoneWatcher = microphoneWatcher;
        _ownsWatchers = (foregroundWatcher == null && microphoneWatcher == null);

        if (initialRules != null)
        {
            _rules.AddRange(initialRules);
        }
        else if (_settingsManager != null)
        {
            try
            {
                var settings = _settingsManager.CurrentSettings;
                if (settings?.AutoSwitchRules != null)
                {
                    _rules.AddRange(settings.AutoSwitchRules);
                }
            }
            catch (System.Exception swallowedEx2)
            {
                QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx2);
                // Shield settings loading errors
            }
        }

        // Listen for manual profile overrides from user
        _profileManager.ActiveProfileChanged += OnActiveProfileChanged;
        _cooldownFilter.CooldownExpired += OnCooldownFilterExpired;
    }

    public void AddRule(AutoSwitchRule rule)
    {
        if (rule == null) throw new ArgumentNullException(nameof(rule));

        lock (_lock)
        {
            _rules.Add(rule);
        }

        if (IsRunning)
        {
            EvaluateRules();
        }
    }

    public void RemoveRule(string ruleId)
    {
        if (string.IsNullOrWhiteSpace(ruleId)) return;

        lock (_lock)
        {
            _rules.RemoveAll(r => string.Equals(r.Id, ruleId, StringComparison.OrdinalIgnoreCase));
        }

        if (IsRunning)
        {
            EvaluateRules();
        }
    }

    public void Start()
    {
        lock (_lock)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(AutoSwitchRuleEngine));
            if (IsRunning) return;

            IsRunning = true;

            if (_foregroundWatcher != null)
            {
                _foregroundWatcher.ForegroundProcessChanged += OnForegroundWatcherProcessChanged;
                _foregroundWatcher.Start();
                if (!string.IsNullOrEmpty(_foregroundWatcher.CurrentForegroundProcess))
                {
                    _foregroundProcess = _foregroundWatcher.CurrentForegroundProcess;
                }
            }

            if (_microphoneWatcher != null)
            {
                _microphoneWatcher.MicActiveStateChanged += OnMicrophoneWatcherStateChanged;
                _microphoneWatcher.Start();
                _isMicActive = _microphoneWatcher.IsMicActive;
            }

            // Fix SVC-06: Background process termination watcher to prevent orphaned gaming profile locks
            _processWatcherTimer = new Timer(PruneTerminatedProcesses, null, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3));
        }

        EvaluateRules();
    }

    public void Stop()
    {
        lock (_lock)
        {
            if (!IsRunning) return;
            IsRunning = false;

            _processWatcherTimer?.Dispose();
            _processWatcherTimer = null;

            if (_foregroundWatcher != null)
            {
                _foregroundWatcher.ForegroundProcessChanged -= OnForegroundWatcherProcessChanged;
                _foregroundWatcher.Stop();
            }

            if (_microphoneWatcher != null)
            {
                _microphoneWatcher.MicActiveStateChanged -= OnMicrophoneWatcherStateChanged;
                _microphoneWatcher.Stop();
            }

            _cooldownFilter.Cancel();
            RestoreAllDuckedApps();
        }
    }

    public void EvaluateRules()
    {
        if (!IsRunning) return;
        if (_licenseService != null && !_licenseService.IsPro) return;

        lock (_lock)
        {
            if (!IsRunning) return;
            if (_licenseService != null && !_licenseService.IsPro) return;

            // Filter enabled rules and match against current state
            var matchingRules = _rules
                .Where(r => r.Enabled && IsRuleMatched(r))
                .OrderBy(r => r.Priority) // Ascending order: Priority 1 is highest priority
                .ToList();

            var bestRule = matchingRules.FirstOrDefault();

            if (bestRule != null)
            {
                if (ActiveRule?.Id != bestRule.Id)
                {
                    ApplyRule(bestRule);
                }
            }
            else if (ActiveRule != null && !_cooldownFilter.IsInCooldown)
            {
                // No rules match and no cooldown pending: revert active rule
                RevertActiveRule();
            }
        }
    }

    private bool IsRuleMatched(AutoSwitchRule rule)
    {
        // 0. Time-of-day trigger (ignores processes)
        if (rule.Triggers.UseTimeWindow)
        {
            return rule.Triggers.IsInTimeWindow(Clock());
        }

        // 1. Microphone active trigger
        if (rule.Triggers.TriggerOnMicActive && _isMicActive)
        {
            return true;
        }

        // 2. Process focus / launch triggers
        foreach (var proc in rule.Triggers.ProcessNames)
        {
            if (string.IsNullOrWhiteSpace(proc)) continue;

            if (_runningProcesses.Contains(proc))
                return true;

            if (!string.IsNullOrEmpty(_foregroundProcess) &&
                string.Equals(_foregroundProcess, proc, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private void ApplyRule(AutoSwitchRule rule)
    {
        if (_cooldownFilter.IsInCooldown)
        {
            _cooldownFilter.Cancel();
            CooldownCancelled?.Invoke(this, _cooldownFilter.ActiveCooldown?.ProcessName ?? string.Empty);
        }

        if (ActiveRule == null)
        {
            PreviousProfileId = _profileManager.ActiveProfile?.Id;
        }

        ActiveRule = rule;

        // Activate Target Profile
        if (!string.IsNullOrEmpty(rule.Actions.ApplyProfileId))
        {
            _isEngineSwitching = true;
            try
            {
                _profileManager.ActivateProfile(rule.Actions.ApplyProfileId);
            }
            finally
            {
                _isEngineSwitching = false;
            }
        }

        // Apply Ducking (FT-02)
        if (rule.Actions.DuckOtherApps != null && rule.Actions.DuckOtherApps.Count > 0)
        {
            _duckingCoordinator.ApplyDucking(rule.Actions.DuckOtherApps);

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

        if (rule.Actions.MuteSystemSounds) MuteSystemSounds();

        ActiveRuleChanged?.Invoke(this, ActiveRule);
    }

    private const string SystemSoundsKey = "#systemsounds";
    private bool _mutedSystemSounds;

    private void MuteSystemSounds()
    {
        try
        {
            _audioSessionService?.SetSessionMute(SystemSoundsKey, true);
            _mutedSystemSounds = true;
        }
        catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }
    }

    private void UnmuteSystemSounds()
    {
        if (!_mutedSystemSounds) return;
        _mutedSystemSounds = false;
        try { _audioSessionService?.SetSessionMute(SystemSoundsKey, false); }
        catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }
    }

    private void RevertActiveRule(string? explicitFallbackProfile = null)
    {
        RestoreAllDuckedApps();

        string? target = explicitFallbackProfile ?? PreviousProfileId;
        if (!string.IsNullOrEmpty(target))
        {
            _isEngineSwitching = true;
            try
            {
                _profileManager.ActivateProfile(target);
            }
            finally
            {
                _isEngineSwitching = false;
            }
        }

        ActiveRule = null;
        ActiveRuleChanged?.Invoke(this, null);
    }

    private void RestoreAllDuckedApps()
    {
        UnmuteSystemSounds();
        _duckingCoordinator.RestoreDucking();

        foreach (var kvp in _appBaselineVolumes)
        {
            _appCurrentVolumes[kvp.Key] = kvp.Value;
        }
        _appBaselineVolumes.Clear();
    }

    public void CancelPendingCooldown(string processName)
    {
        lock (_lock)
        {
            if (_cooldownFilter.TryCancel(processName))
            {
                CooldownCancelled?.Invoke(this, processName);
            }
        }
    }

    public void AdvanceCooldownTimer(double seconds)
    {
        _cooldownFilter.Advance(seconds);
    }

    public void SetAppVolume(string processName, int volumePercent)
    {
        string key = processName.Trim();
        int clamped = Math.Clamp(volumePercent, 0, 100);
        _appCurrentVolumes[key] = clamped;
        _duckingCoordinator.UpdateBaselineVolume(key, clamped);
    }

    public int GetAppVolume(string processName)
    {
        string key = processName.Trim();
        return _appCurrentVolumes.TryGetValue(key, out var vol) ? vol : 100;
    }

    public void SimulateProcessLaunch(string processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return;

        string proc = processName.Trim();
        lock (_lock)
        {
            _runningProcesses.Add(proc);
            CancelPendingCooldown(proc);
        }

        if (IsRunning) EvaluateRules();
    }

    public void SimulateWindowFocus(string processName)
    {
        lock (_lock)
        {
            _foregroundProcess = string.IsNullOrWhiteSpace(processName) ? null : processName.Trim();
            if (!string.IsNullOrWhiteSpace(_foregroundProcess))
            {
                _runningProcesses.Add(_foregroundProcess);
                CancelPendingCooldown(_foregroundProcess);
            }
        }

        if (IsRunning) EvaluateRules();
    }

    public void SimulateProcessExit(string processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return;

        string proc = processName.Trim();
        lock (_lock)
        {
            _runningProcesses.Remove(proc);
            if (string.Equals(_foregroundProcess, proc, StringComparison.OrdinalIgnoreCase))
            {
                _foregroundProcess = null;
            }

            if (ActiveRule != null && ActiveRule.Triggers.ProcessNames.Contains(proc, StringComparer.OrdinalIgnoreCase))
            {
                // Trigger Cooldown Filter (Fix F-09)
                if (ActiveRule.RevertOnExit.Enabled)
                {
                    string fallback = ActiveRule.RevertOnExit.FallbackProfileId;
                    if (string.Equals(fallback, "previous", StringComparison.OrdinalIgnoreCase))
                    {
                        fallback = PreviousProfileId ?? _profileManager.Profiles.FirstOrDefault()?.Id ?? string.Empty;
                    }

                    _cooldownFilter.StartCooldown(ActiveRule, fallback);
                    CooldownStarted?.Invoke(this, proc);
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
            _isMicActive = active;
        }

        if (IsRunning) EvaluateRules();
    }

    private void OnForegroundWatcherProcessChanged(object? sender, ForegroundProcessChangedEventArgs e)
    {
        SimulateWindowFocus(e.ProcessName);
    }

    private void OnMicrophoneWatcherStateChanged(object? sender, bool active)
    {
        SimulateMicActive(active);
    }

    private void OnCooldownFilterExpired(object? sender, CooldownExpiredEventArgs e)
    {
        CooldownCompleted?.Invoke(this, e.ProcessName);
        lock (_lock)
        {
            RevertActiveRule(e.FallbackProfileId);
        }
        if (IsRunning) EvaluateRules();
    }

    private void OnActiveProfileChanged(object? sender, AudioProfile? newProfile)
    {
        if (_isEngineSwitching) return;

        // User manually switched profile
        lock (_lock)
        {
            if (_cooldownFilter.IsInCooldown)
            {
                string proc = _cooldownFilter.ActiveCooldown?.ProcessName ?? string.Empty;
                _cooldownFilter.Cancel();
                CooldownCancelled?.Invoke(this, proc);
            }

            if (ActiveRule != null)
            {
                RestoreAllDuckedApps();
                ActiveRule = null;
                ActiveRuleChanged?.Invoke(this, null);
            }

            PreviousProfileId = newProfile?.Id;
        }
    }

    private void PruneTerminatedProcesses(object? state)
    {
        if (!IsRunning) return;

        // Time-of-day rules: re-evaluate once per minute (the timer ticks every 3 s).
        int minute = Clock().Minute;
        if (minute != _lastEvaluatedMinute)
        {
            _lastEvaluatedMinute = minute;
            bool hasTimeRules;
            lock (_lock) hasTimeRules = _rules.Any(r => r.Enabled && r.Triggers.UseTimeWindow);
            if (hasTimeRules) EvaluateRules();
        }

        List<string> candidates;
        lock (_lock)
        {
            if (_runningProcesses.Count == 0) return;
            candidates = _runningProcesses.ToList();
        }

        foreach (var proc in candidates)
        {
            if (!string.IsNullOrEmpty(_foregroundProcess) &&
                string.Equals(_foregroundProcess, proc, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                string nameWithoutExt = proc.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                    ? proc[..^4]
                    : proc;

                var procs = System.Diagnostics.Process.GetProcessesByName(nameWithoutExt);
                if (procs == null || procs.Length == 0)
                {
                    // Process terminated in OS; trigger exit and cooldown (Fix SVC-06)
                    SimulateProcessExit(proc);
                }
                else
                {
                    foreach (var p in procs) { p.Dispose(); }
                }
            }
            catch (System.Exception swallowedEx1) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx1); }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        Stop();
        _processWatcherTimer?.Dispose();

        _profileManager.ActiveProfileChanged -= OnActiveProfileChanged;
        _cooldownFilter.CooldownExpired -= OnCooldownFilterExpired;

        _cooldownFilter.Dispose();
        _duckingCoordinator.Dispose();

        if (_ownsWatchers)
        {
            _foregroundWatcher?.Dispose();
            _microphoneWatcher?.Dispose();
        }

        GC.SuppressFinalize(this);
    }

    private sealed class NullAudioDuckingCoordinator : IAudioDuckingCoordinator
    {
        private readonly Dictionary<string, int> _baseline = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _ducked = new(StringComparer.OrdinalIgnoreCase);

        public bool IsDuckingActive => _ducked.Count > 0;
        public IReadOnlyDictionary<string, int> BaselineVolumes => _baseline;
        public IReadOnlyDictionary<string, int> DuckedVolumes => _ducked;

        public void ApplyDucking(IEnumerable<AppDuckingSetting> duckingSettings, IReadOnlyList<string>? excludeProcesses = null)
        {
            foreach (var s in duckingSettings)
            {
                if (excludeProcesses != null && excludeProcesses.Contains(s.ProcessName, StringComparer.OrdinalIgnoreCase)) continue;
                if (!_baseline.ContainsKey(s.ProcessName)) _baseline[s.ProcessName] = 100;
                _ducked[s.ProcessName] = s.TargetVolumePercent;
            }
        }

        public void RestoreDucking()
        {
            _baseline.Clear();
            _ducked.Clear();
        }

        public void UpdateBaselineVolume(string processName, int newVolumePercent)
        {
            _baseline[processName] = newVolumePercent;
        }

        public void Dispose() { }
    }
}
