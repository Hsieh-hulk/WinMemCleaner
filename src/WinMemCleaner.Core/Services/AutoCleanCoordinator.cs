using WinMemCleaner.Core.Models;

namespace WinMemCleaner.Core.Services;

/// <summary>
/// Glue between the monitor, the trigger policy and the cleaner. Automatic cleans run synchronously on the thread
/// that delivers the snapshot (the monitor's timer thread) and snapshots pause meanwhile. Manual cleans may be
/// started from any thread; a lock serializes all cleans so they never overlap.
/// </summary>
public sealed class AutoCleanCoordinator : IDisposable
{
    private readonly MemoryMonitorService _monitor;
    private readonly MemoryCleaner _cleaner;
    private readonly AutoCleanPolicy _policy;
    private readonly object _gate = new();
    private readonly object _cleanGate = new();
    private volatile bool _isCleaning;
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

    /// <summary>True while any clean (manual or automatic) is running.</summary>
    public bool IsCleaning => _isCleaning;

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

    /// <summary>Manual clean: ignores cooldown but starts a new one. Waits if another clean is running.</summary>
    public CleanResult CleanNow()
    {
        lock (_cleanGate)
        {
            return RunClean(CleanTrigger.Manual);
        }
    }

    public void Dispose() => _monitor.SnapshotUpdated -= OnSnapshot;

    private void OnSnapshot(MemorySnapshot snapshot)
    {
        CleanTrigger? due;
        lock (_gate)
        {
            due = _policy.Evaluate(snapshot);
        }

        if (due is not { } trigger)
        {
            return;
        }

        // A manual clean already running makes this trigger stale (it restarts timers and cooldown): skip it.
        if (!Monitor.TryEnter(_cleanGate))
        {
            return;
        }

        try
        {
            RunClean(trigger);
        }
        finally
        {
            Monitor.Exit(_cleanGate);
        }
    }

    private CleanResult RunClean(CleanTrigger trigger)
    {
        AppSettings settings;
        lock (_gate)
        {
            settings = _settings;
        }

        _isCleaning = true;
        CleanResult result;
        try
        {
            result = _cleaner.Clean(new CleanOptions(settings.CleanActions, settings.UserExclusions));
        }
        finally
        {
            _isCleaning = false;
        }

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
