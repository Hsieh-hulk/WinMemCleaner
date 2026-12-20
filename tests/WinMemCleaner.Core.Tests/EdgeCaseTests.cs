using WinMemCleaner.Core.Models;
using WinMemCleaner.Core.Native;
using WinMemCleaner.Core.Presentation;
using WinMemCleaner.Core.Services;

namespace WinMemCleaner.Core.Tests;

/// <summary>M4 edge cases: overlapping cleans, extremely low memory, locked settings file.</summary>
public sealed class EdgeCaseTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wmc-edge-" + Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _clock = new();

    public EdgeCaseTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static AppSettings Settings() => AppSettings.Default with
    {
        CleanActions = CleanActions.Standby,
        AutoClean = new AutoCleanSettings
        {
            ThresholdEnabled = true,
            ThresholdPercent = 80,
            ThresholdSeconds = 5,
            CooldownSeconds = 60,
        },
    };

    [Fact]
    public async Task ThresholdTrigger_WhileManualCleanRuns_IsSkippedNotQueued()
    {
        using var api = new BlockingApi(blockStandby: true);
        using var monitor = new MemoryMonitorService(api);
        using var coordinator = new AutoCleanCoordinator(monitor, new MemoryCleaner(api), Settings(), _clock);
        var triggers = new List<CleanTrigger>();
        coordinator.CleanCompleted += (t, _) => triggers.Add(t);

        var manual = Task.Run(() => coordinator.CleanNow());
        Assert.True(api.StandbyEntered.Wait(TimeSpan.FromSeconds(5)));
        Assert.True(coordinator.IsCleaning);

        monitor.PollOnce();
        _clock.AdvanceSeconds(5);
        monitor.PollOnce();
        api.ReleaseStandby.Set();
        await manual.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(new[] { CleanTrigger.Manual }, triggers);
        Assert.Equal(1, api.StandbyCalls);
        Assert.False(coordinator.IsCleaning);
    }

    [Fact]
    public async Task RapidConcurrentManualCleans_RunOneAtATime()
    {
        using var api = new BlockingApi(blockStandby: false) { StandbyDelayMs = 20 };
        using var monitor = new MemoryMonitorService(api);
        using var coordinator = new AutoCleanCoordinator(monitor, new MemoryCleaner(api), Settings(), _clock);
        var completed = 0;
        coordinator.CleanCompleted += (_, _) => Interlocked.Increment(ref completed);

        var tasks = Enumerable.Range(0, 6).Select(_ => Task.Run(() => coordinator.CleanNow())).ToArray();
        await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(6, api.StandbyCalls);
        Assert.Equal(6, completed);
        Assert.Equal(1, api.MaxConcurrentStandby);
    }

    [Fact]
    public void ExtremelyLowMemory_TriggersOnceThenCoolsDown()
    {
        var fake = new FakeNativeMemoryApi();
        using var monitor = new MemoryMonitorService(fake);
        using var coordinator = new AutoCleanCoordinator(monitor, new MemoryCleaner(fake), Settings(), _clock);
        var triggers = new List<CleanTrigger>();
        coordinator.CleanCompleted += (t, _) => triggers.Add(t);

        for (var i = 0; i < 12; i++)
        {
            fake.EnqueueSnapshot(0);
            monitor.PollOnce();
            _clock.AdvanceSeconds(5);
        }

        Assert.Equal(new[] { CleanTrigger.Threshold }, triggers);
    }

    [Theory]
    [InlineData(100.0, "99", UsageLevel.High)]
    [InlineData(99.5, "99", UsageLevel.High)]
    [InlineData(-5.0, "0", UsageLevel.Normal)]
    [InlineData(double.PositiveInfinity, "99", UsageLevel.High)]
    [InlineData(double.NegativeInfinity, "0", UsageLevel.Normal)]
    public void TrayDisplay_SurvivesOutOfRangeUsage(double percent, string iconText, UsageLevel level)
    {
        Assert.Equal(iconText, TrayTextFormatter.IconText(percent));
        Assert.Equal(level, UsageLevelClassifier.Classify(percent));
    }

    [Fact]
    public void Tooltip_ZeroAvailableMemory_DoesNotThrowAndFitsLimit()
    {
        var snapshot = new MemorySnapshot(16_000_000_000, 0, 0, 0, 0, null);

        var text = TrayTextFormatter.Tooltip(snapshot, new LastCleanSummary(DateTimeOffset.Now, -1));

        Assert.True(text.Length <= TrayTextFormatter.MaxTooltipLength);
    }

    [Fact]
    public void Load_FileLockedByAnotherProcess_FallsBackToDefaultsWithoutThrowing()
    {
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{ \"PollIntervalMs\": 2000 }");
        var service = new SettingsService(path);

        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var settings = service.Load();

            Assert.Equal(AppSettings.Default, settings);
            Assert.NotNull(service.LastLoadError);
        }
    }

    [Fact]
    public void Save_FileLockedByAnotherProcess_ReturnsFalseAndKeepsOriginal()
    {
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "original");
        var service = new SettingsService(path);

        bool saved;
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            saved = service.Save();
        }

        Assert.False(saved);
        Assert.NotNull(service.LastSaveError);
        Assert.Equal("original", File.ReadAllText(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    /// <summary>Fake API whose Standby purge can block or sleep, to observe overlap between cleans.</summary>
    private sealed class BlockingApi : INativeMemoryApi, IDisposable
    {
        private readonly bool _blockStandby;
        private int _standbyCalls;
        private int _concurrent;
        private int _maxConcurrent;

        public BlockingApi(bool blockStandby) => _blockStandby = blockStandby;

        public ManualResetEventSlim StandbyEntered { get; } = new();

        public ManualResetEventSlim ReleaseStandby { get; } = new();

        public int StandbyDelayMs { get; init; }

        public int StandbyCalls => Volatile.Read(ref _standbyCalls);

        public int MaxConcurrentStandby => Volatile.Read(ref _maxConcurrent);

        public void Dispose()
        {
            StandbyEntered.Dispose();
            ReleaseStandby.Dispose();
        }

        public bool IsElevated() => true;

        public IReadOnlyList<PrivilegeResult> EnablePrivileges() => Array.Empty<PrivilegeResult>();

        // 90% used so a threshold trigger is always eligible.
        public MemorySnapshot GetMemorySnapshot() => new(16_000, 1_600, 0, 0, 0, null);

        public MemoryListInfo? GetMemoryListInfo() => null;

        public NativeResult PurgeLowPriorityStandbyList() => NativeResult.Ok();

        public NativeResult PurgeStandbyList()
        {
            Interlocked.Increment(ref _standbyCalls);
            var now = Interlocked.Increment(ref _concurrent);
            int seen;
            while (now > (seen = Volatile.Read(ref _maxConcurrent)))
            {
                Interlocked.CompareExchange(ref _maxConcurrent, now, seen);
            }

            try
            {
                StandbyEntered.Set();
                if (_blockStandby)
                {
                    ReleaseStandby.Wait(TimeSpan.FromSeconds(10));
                }

                if (StandbyDelayMs > 0)
                {
                    Thread.Sleep(StandbyDelayMs);
                }

                return NativeResult.Ok();
            }
            finally
            {
                Interlocked.Decrement(ref _concurrent);
            }
        }

        public NativeResult FlushModifiedPageList() => NativeResult.Ok();

        public NativeResult FlushSystemFileCache() => NativeResult.Ok();

        public NativeResult CombinePageLists() => NativeResult.Ok();

        public IReadOnlyList<ProcessInfo> EnumerateProcesses() => Array.Empty<ProcessInfo>();

        public NativeResult EmptyWorkingSet(int pid) => NativeResult.Ok();
    }
}
