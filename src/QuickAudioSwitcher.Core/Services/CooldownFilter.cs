using System;
using System.Linq;
using System.Threading;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services;

public sealed class CooldownFilter : ICooldownFilter
{
    private readonly object _lock = new();
    private readonly Timer _timer;
    private CooldownState? _activeCooldown;
    private AutoSwitchRule? _activeRule;
    private bool _disposed;

    public event EventHandler<CooldownExpiredEventArgs>? CooldownExpired;

    public bool IsInCooldown
    {
        get
        {
            lock (_lock)
            {
                return _activeCooldown != null && !_activeCooldown.IsCancelled && !_activeCooldown.IsExpired;
            }
        }
    }

    public CooldownState? ActiveCooldown
    {
        get
        {
            lock (_lock)
            {
                return _activeCooldown;
            }
        }
    }

    public CooldownFilter()
    {
        _timer = new Timer(OnTimerTick, null, Timeout.Infinite, Timeout.Infinite);
    }

    public void StartCooldown(AutoSwitchRule rule, string fallbackProfileId)
    {
        if (rule == null) throw new ArgumentNullException(nameof(rule));

        lock (_lock)
        {
            if (_disposed) return;

            // Disarm prior timer
            _timer.Change(Timeout.Infinite, Timeout.Infinite);

            double seconds = rule.RevertOnExit.CooldownSeconds > 0
                ? rule.RevertOnExit.CooldownSeconds
                : 5.0; // BVA Rule: Negative or 0 falls back to 5.0s (Fix F-09)

            string procName = rule.Triggers.ProcessNames.FirstOrDefault() ?? string.Empty;
            _activeRule = rule;

            _activeCooldown = new CooldownState
            {
                RuleId = rule.Id,
                ProcessName = procName,
                ProcessNames = rule.Triggers.ProcessNames.ToList(),
                FallbackProfileId = fallbackProfileId,
                InitialSeconds = seconds,
                RemainingSeconds = seconds,
                ArmedAtUtc = DateTime.UtcNow,
                IsCancelled = false
            };

            int delayMs = (int)Math.Round(seconds * 1000);
            _timer.Change(delayMs, Timeout.Infinite);
        }
    }

    public bool TryCancel(string processName)
    {
        lock (_lock)
        {
            if (_activeCooldown == null || _activeCooldown.IsCancelled)
                return false;

            if (string.IsNullOrEmpty(processName) ||
                string.Equals(_activeCooldown.ProcessName, processName, StringComparison.OrdinalIgnoreCase) ||
                (_activeRule != null && _activeRule.Triggers.ProcessNames.Contains(processName, StringComparer.OrdinalIgnoreCase)) ||
                _activeCooldown.ProcessNames.Contains(processName, StringComparer.OrdinalIgnoreCase))
            {
                CancelInternal();
                return true;
            }

            return false;
        }
    }

    public void Cancel()
    {
        lock (_lock)
        {
            CancelInternal();
        }
    }

    private void CancelInternal()
    {
        if (_disposed) return;
        _timer.Change(Timeout.Infinite, Timeout.Infinite);
        if (_activeCooldown != null)
        {
            _activeCooldown.IsCancelled = true;
            _activeCooldown = null;
        }
        _activeRule = null;
    }

    public void Advance(double seconds)
    {
        CooldownExpiredEventArgs? expiredArgs = null;
        lock (_lock)
        {
            if (_activeCooldown == null || _activeCooldown.IsCancelled)
                return;

            _activeCooldown.RemainingSeconds -= seconds;
            if (_activeCooldown.RemainingSeconds <= 0)
            {
                _timer.Change(Timeout.Infinite, Timeout.Infinite);
                var state = _activeCooldown;
                _activeCooldown = null;
                _activeRule = null;
                expiredArgs = new CooldownExpiredEventArgs(state.RuleId, state.FallbackProfileId, state.ProcessName);
            }
        }

        if (expiredArgs != null)
        {
            CooldownExpired?.Invoke(this, expiredArgs);
        }
    }

    private void OnTimerTick(object? state)
    {
        CooldownExpiredEventArgs? expiredArgs = null;
        lock (_lock)
        {
            if (_activeCooldown == null || _activeCooldown.IsCancelled)
                return;

            _timer.Change(Timeout.Infinite, Timeout.Infinite);
            var expiredState = _activeCooldown;
            _activeCooldown = null;
            _activeRule = null;
            expiredArgs = new CooldownExpiredEventArgs(expiredState.RuleId, expiredState.FallbackProfileId, expiredState.ProcessName);
        }

        if (expiredArgs != null)
        {
            CooldownExpired?.Invoke(this, expiredArgs);
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            CancelInternal();
            _timer.Dispose();
        }
    }
}
