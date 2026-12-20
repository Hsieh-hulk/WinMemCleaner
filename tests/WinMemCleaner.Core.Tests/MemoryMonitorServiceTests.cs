using WinMemCleaner.Core.Models;
using WinMemCleaner.Core.Services;

namespace WinMemCleaner.Core.Tests;

public class MemoryMonitorServiceTests
{
    [Fact]
    public void PollOnce_RaisesEventAndStoresLatest()
    {
        var api = new FakeNativeMemoryApi();
        api.EnqueueSnapshot(4_000);
        using var monitor = new MemoryMonitorService(api);
        MemorySnapshot? received = null;
        monitor.SnapshotUpdated += s => received = s;

        monitor.PollOnce();

        Assert.Equal(4_000, received?.AvailablePhysical);
        Assert.Equal(received, monitor.LatestSnapshot);
    }

    [Fact]
    public void PollOnce_ApiThrows_ReportsFailureAndKeepsWorking()
    {
        var api = new FakeNativeMemoryApi { ThrowOnSnapshot = true };
        using var monitor = new MemoryMonitorService(api);
        var failures = 0;
        var updates = 0;
        monitor.PollFailed += _ => failures++;
        monitor.SnapshotUpdated += _ => updates++;

        monitor.PollOnce();
        api.ThrowOnSnapshot = false;
        monitor.PollOnce();

        Assert.Equal(1, failures);
        Assert.Equal(1, updates);
    }

    [Fact]
    public void PollOnce_ThrowingSubscriber_DoesNotEscape()
    {
        using var monitor = new MemoryMonitorService(new FakeNativeMemoryApi());
        monitor.SnapshotUpdated += _ => throw new InvalidOperationException("subscriber bug");

        var ex = Record.Exception(monitor.PollOnce);

        Assert.Null(ex);
    }

    [Fact]
    public void PollOnce_Reentrant_IsSkipped()
    {
        using var monitor = new MemoryMonitorService(new FakeNativeMemoryApi());
        var updates = 0;
        monitor.SnapshotUpdated += _ =>
        {
            updates++;
            monitor.PollOnce();
        };

        monitor.PollOnce();

        Assert.Equal(1, updates);
    }

    [Fact]
    public void Interval_IsClampedToOneToTwoSeconds()
    {
        using var monitor = new MemoryMonitorService(new FakeNativeMemoryApi(), TimeSpan.FromMilliseconds(10));
        Assert.Equal(TimeSpan.FromSeconds(1), monitor.Interval);

        monitor.SetInterval(TimeSpan.FromMinutes(5));
        Assert.Equal(TimeSpan.FromSeconds(2), monitor.Interval);
    }

    [Fact]
    public void StartThenStop_PollsThenGoesQuiet()
    {
        var api = new FakeNativeMemoryApi();
        using var monitor = new MemoryMonitorService(api);
        using var first = new ManualResetEventSlim();
        var updates = 0;
        monitor.SnapshotUpdated += _ =>
        {
            Interlocked.Increment(ref updates);
            first.Set();
        };

        monitor.Start();
        Assert.True(first.Wait(TimeSpan.FromSeconds(5)));
        monitor.Stop();
        var afterStop = Volatile.Read(ref updates);
        Thread.Sleep(TimeSpan.FromMilliseconds(1300));

        Assert.False(monitor.IsRunning);
        Assert.Equal(afterStop, Volatile.Read(ref updates));
    }

    [Fact]
    public void Dispose_ThenStartOrPoll_DoesNotThrow()
    {
        var monitor = new MemoryMonitorService(new FakeNativeMemoryApi());
        monitor.Dispose();

        Assert.Null(Record.Exception(monitor.Start));
        Assert.Null(Record.Exception(monitor.Reset));
        Assert.Null(Record.Exception(monitor.Stop));
        Assert.Null(Record.Exception(monitor.Dispose));
    }

    [Fact]
    public void PollOnce_SteadyState_DoesNotAllocate()
    {
        var api = new FakeNativeMemoryApi();
        using var monitor = new MemoryMonitorService(api);
        var updates = 0;
        monitor.SnapshotUpdated += _ => updates++;
        for (var i = 0; i < 100; i++)
        {
            monitor.PollOnce();
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1_000; i++)
        {
            monitor.PollOnce();
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(1_100, updates);
        // The fake API returns a struct; the monitor itself must add (almost) nothing per poll.
        Assert.True(allocated < 1_000, $"allocated {allocated} bytes over 1000 polls");
    }
}
