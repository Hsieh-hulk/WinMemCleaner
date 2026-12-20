using WinMemCleaner.Core.Models;

namespace WinMemCleaner.Core.Services;

/// <summary>
/// Glue between the monitor, the trigger policy and the cleaner. Cleans run synchronously on the thread that
/// delivers the snapshot (the monitor's timer thread), so cleans never overlap and snapshots pause meanwhile.
/// </summary>
public sealed class AutoCleanCoordinator : IDisposable
{
    private readonly MemoryMonitorService _monitor;
    private readonly MemoryCleaner _cleaner;
    private readonly AutoCleanPolicy _policy;
    private readonly object _gate = new();
    private AppSettings _settings;

    public AutoCleanCoordinator(
        MemoryMonitorService monitor,
        MemoryCleaner cleaner,
        AppSettings settings,
        TimeProvider? time = null)
    {
        _monitor = monitor;
        _cleaner = cleaner;
        _settings = settings;
        _policy = new AutoCleanPolicy(settings.AutoClean, time);
        _monitor.SnapshotUpdated += OnSnapshot;
    }

    public event Action<CleanTrigger, CleanResult>? CleanCompleted;

    public void UpdateSettings(AppSettings settings)
    {
        lock (_gate)
        {
            _settings = settings;
            _policy.UpdateSettings(settings.AutoClean);
        }
    }

    /// <summary>Clears trigger timers, e.g. after resume from sleep.</summary>
    public void Reset()
    {
        lock (_gate)
        {
            _policy.Reset();
        }
    }

    /// <summary>Manual clean: ignores cooldown but starts a new one.</summary>
    public CleanResult CleanNow() => RunClean(CleanTrigger.Manual);

    public void Dispose() => _monitor.SnapshotUpdated -= OnSnapshot;

    private void OnSnapshot(MemorySnapshot snapshot)
    {
        CleanTrigger? due;
        lock (_gate)
        {
            due = _policy.Evaluate(snapshot);
        }

        if (due is { } trigger)
        {
            RunClean(trigger);
        }
    }

    private CleanResult RunClean(CleanTrigger trigger)
    {
        AppSettings settings;
        lock (_gate)
        {
            settings = _settings;
        }

        var result = _cleaner.Clean(new CleanOptions(settings.CleanActions, settings.UserExclusions));
        lock (_gate)
        {
            // Cooldown starts even if some steps failed, otherwise a failing step would retry every second.
            _policy.NotifyCleaned();
        }

        try
        {
            CleanCompleted?.Invoke(trigger, result);
        }
        catch (Exception)
        {
            // A faulty subscriber must not break the monitor thread.
        }

        return result;
    }
}
