using WinMemCleaner.Core.Models;

namespace WinMemCleaner.Core.Services;

/// <summary>
/// Decides when an automatic clean is due. No threads and no I/O: time comes only from the injected
/// <see cref="TimeProvider"/>, so every rule is unit-testable. Not thread-safe; call from one thread.
/// </summary>
public sealed class AutoCleanPolicy
{
    private readonly TimeProvider _time;
    private AutoCleanSettings _settings;
    private DateTimeOffset? _aboveThresholdSince;
    private DateTimeOffset? _lastCleaned;
    private DateTimeOffset _nextScheduled;

    public AutoCleanPolicy(AutoCleanSettings settings, TimeProvider? time = null)
    {
        _time = time ?? TimeProvider.System;
        _settings = settings.Sanitize();
        _nextScheduled = _time.GetUtcNow() + ScheduleInterval;
    }

    private TimeSpan ScheduleInterval => TimeSpan.FromMinutes(_settings.ScheduleMinutes);

    public void UpdateSettings(AutoCleanSettings settings)
    {
        _settings = settings.Sanitize();
        ResetTimers();
    }

    /// <summary>Clears threshold and schedule timers (e.g. after resume from sleep). Cooldown is kept.</summary>
    public void Reset() => ResetTimers();

    /// <summary>Returns the trigger that is due now, or null. Does not record a clean; call <see cref="NotifyCleaned"/>.</summary>
    public CleanTrigger? Evaluate(in MemorySnapshot snapshot)
    {
        var now = _time.GetUtcNow();

        if (!_settings.Enabled)
        {
            ResetTimers();
            return null;
        }

        if (_settings.ThresholdEnabled && snapshot.UsedPercent >= _settings.ThresholdPercent)
        {
            _aboveThresholdSince ??= now;
        }
        else
        {
            _aboveThresholdSince = null;
        }

        if (_lastCleaned is { } last && now - last < TimeSpan.FromSeconds(_settings.CooldownSeconds))
        {
            return null;
        }

        if (_aboveThresholdSince is { } since && now - since >= TimeSpan.FromSeconds(_settings.ThresholdSeconds))
        {
            return CleanTrigger.Threshold;
        }

        if (_settings.ScheduleEnabled && now >= _nextScheduled)
        {
            return CleanTrigger.Scheduled;
        }

        return null;
    }

    /// <summary>Call after any clean (manual or automatic): starts the cooldown and restarts both timers.</summary>
    public void NotifyCleaned()
    {
        _lastCleaned = _time.GetUtcNow();
        ResetTimers();
    }

    private void ResetTimers()
    {
        _aboveThresholdSince = null;
        _nextScheduled = _time.GetUtcNow() + ScheduleInterval;
    }
}
