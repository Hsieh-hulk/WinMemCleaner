using WinMemCleaner.Core.Models;
using WinMemCleaner.Core.Native;

namespace WinMemCleaner.Core.Services;

/// <summary>
/// Polls memory state on a single reused timer. <see cref="MemorySnapshot"/> is a struct, so the poll path
/// allocates nothing per tick. Events are raised on the timer thread.
/// </summary>
public sealed class MemoryMonitorService : IDisposable
{
    private readonly INativeMemoryApi _api;
    private readonly object _gate = new();
    private readonly Timer _timer;
    private TimeSpan _interval;
    private int _polling;
    private bool _running;
    private bool _disposed;

    public MemoryMonitorService(INativeMemoryApi api, TimeSpan? interval = null)
    {
        _api = api;
        _interval = ClampInterval(interval ?? TimeSpan.FromMilliseconds(1500));
        _timer = new Timer(_ => PollOnce(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public event Action<MemorySnapshot>? SnapshotUpdated;

    public event Action<Exception>? PollFailed;

    public MemorySnapshot? LatestSnapshot { get; private set; }

    public TimeSpan Interval => _interval;

    public bool IsRunning => _running;

    public void Start()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _running = true;
            _timer.Change(TimeSpan.Zero, _interval);
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            _running = false;
            if (!_disposed)
            {
                _timer.Change(Timeout.Infinite, Timeout.Infinite);
            }
        }
    }

    /// <summary>Restarts polling from now (e.g. after resume from sleep). No-op when stopped.</summary>
    public void Reset()
    {
        lock (_gate)
        {
            if (_running && !_disposed)
            {
                _timer.Change(TimeSpan.Zero, _interval);
            }
        }
    }

    public void SetInterval(TimeSpan interval)
    {
        lock (_gate)
        {
            _interval = ClampInterval(interval);
            if (_running && !_disposed)
            {
                _timer.Change(_interval, _interval);
            }
        }
    }

    /// <summary>One poll. Overlapping calls are skipped; failures are reported, never thrown.</summary>
    public void PollOnce()
    {
        if (Interlocked.CompareExchange(ref _polling, 1, 0) != 0)
        {
            return;
        }

        try
        {
            var snapshot = _api.GetMemorySnapshot();
            LatestSnapshot = snapshot;
            SnapshotUpdated?.Invoke(snapshot);
        }
        catch (Exception ex)
        {
            try
            {
                PollFailed?.Invoke(ex);
            }
            catch (Exception)
            {
                // A faulty subscriber must not kill the timer callback.
            }
        }
        finally
        {
            Volatile.Write(ref _polling, 0);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _running = false;
            _timer.Dispose();
        }
    }

    private static TimeSpan ClampInterval(TimeSpan interval) => TimeSpan.FromMilliseconds(
        Math.Clamp(interval.TotalMilliseconds, AppSettings.MinPollIntervalMs, AppSettings.MaxPollIntervalMs));
}
