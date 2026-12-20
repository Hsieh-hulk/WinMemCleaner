using WinMemCleaner.Core.Models;
using WinMemCleaner.Core.Native;
using WinMemCleaner.Core.Services;

namespace WinMemCleaner.Core.Tests;

public sealed class GeneralSettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wmc-tests-" + Guid.NewGuid().ToString("N"));

    public GeneralSettingsTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Defaults_AreAsPlanned()
    {
        var general = AppSettings.Default.General;

        Assert.False(general.StartWithWindows);
        Assert.True(general.MinimizeToTray);
        Assert.True(general.HotkeyEnabled);
        Assert.Equal("Ctrl+Alt+M", general.Hotkey);
        Assert.True(AppSettings.Default.AutoClean.Enabled);
    }

    [Fact]
    public void Sanitize_InvalidHotkey_FallsBackToDefault()
    {
        var settings = AppSettings.Default with { General = new GeneralSettings { Hotkey = "nonsense" } };

        Assert.Equal("Ctrl+Alt+M", settings.Sanitize().General.Hotkey);
    }

    [Fact]
    public void Sanitize_NormalizesHotkeyText()
    {
        var settings = AppSettings.Default with { General = new GeneralSettings { Hotkey = "shift + ctrl + f5" } };

        Assert.Equal("Ctrl+Shift+F5", settings.Sanitize().General.Hotkey);
    }

    [Fact]
    public void SaveAndLoad_RoundTripsNewFields()
    {
        var path = Path.Combine(_dir, "settings.json");
        var service = new SettingsService(path);
        service.Update(AppSettings.Default with
        {
            General = new GeneralSettings
            {
                StartWithWindows = true,
                MinimizeToTray = false,
                HotkeyEnabled = false,
                Hotkey = "Ctrl+Shift+K",
            },
            AutoClean = new AutoCleanSettings { Enabled = false },
        });
        Assert.True(service.Save());

        var loaded = new SettingsService(path).Load();

        Assert.Equal(service.Current.General, loaded.General);
        Assert.Equal(service.Current.AutoClean, loaded.AutoClean);
        Assert.False(loaded.AutoClean.Enabled);
        Assert.True(loaded.General.StartWithWindows);
    }

    [Fact]
    public void Load_OldFileWithoutNewFields_UsesDefaults()
    {
        var path = Path.Combine(_dir, "old.json");
        File.WriteAllText(path, "{ \"Version\": 1, \"PollIntervalMs\": 1200, \"AutoClean\": { \"ThresholdEnabled\": true } }");

        var loaded = new SettingsService(path).Load();

        Assert.Equal(1200, loaded.PollIntervalMs);
        Assert.True(loaded.AutoClean.ThresholdEnabled);
        Assert.True(loaded.AutoClean.Enabled);
        Assert.Equal(new GeneralSettings(), loaded.General);
    }
}

public class AutoCleanMasterSwitchTests
{
    private readonly FakeTimeProvider _clock = new();

    private static MemorySnapshot High => new(10_000, 1_000, 0, 0, 0, null);

    [Fact]
    public void Disabled_NeverTriggers()
    {
        var policy = new AutoCleanPolicy(
            new AutoCleanSettings { Enabled = false, ThresholdEnabled = true, ScheduleEnabled = true, ScheduleMinutes = 1 },
            _clock);

        for (var i = 0; i < 200; i++)
        {
            Assert.Null(policy.Evaluate(High));
            _clock.AdvanceSeconds(1);
        }
    }

    [Fact]
    public void ReEnabled_DoesNotFireStaleTimers()
    {
        var disabled = new AutoCleanSettings { Enabled = false, ThresholdEnabled = true, ThresholdSeconds = 5, ScheduleEnabled = true, ScheduleMinutes = 1 };
        var policy = new AutoCleanPolicy(disabled, _clock);
        _clock.AdvanceSeconds(600);
        Assert.Null(policy.Evaluate(High));

        policy.UpdateSettings(disabled with { Enabled = true });

        Assert.Null(policy.Evaluate(High)); // threshold must be sustained again, schedule restarted
        _clock.AdvanceSeconds(5);
        Assert.Equal(CleanTrigger.Threshold, policy.Evaluate(High));
    }
}

public class CleanSerializationTests
{
    private sealed class BlockingApi : INativeMemoryApi
    {
        private readonly FakeNativeMemoryApi _inner = new();
        private int _concurrent;

        public int MaxConcurrent { get; private set; }

        public ManualResetEventSlim Entered { get; } = new();

        public ManualResetEventSlim Release { get; } = new();

        public int StandbyCalls { get; private set; }

        public bool IsElevated() => true;

        public IReadOnlyList<PrivilegeResult> EnablePrivileges() => _inner.EnablePrivileges();

        // Always 95% used so the threshold policy is due after ThresholdSeconds.
        public MemorySnapshot GetMemorySnapshot() => new(10_000, 500, 0, 0, 0, null);

        public MemoryListInfo? GetMemoryListInfo() => null;

        public NativeResult PurgeLowPriorityStandbyList() => NativeResult.Ok();

        public NativeResult PurgeStandbyList()
        {
            StandbyCalls++;
            var now = Interlocked.Increment(ref _concurrent);
            MaxConcurrent = Math.Max(MaxConcurrent, now);
            Entered.Set();
            Release.Wait(TimeSpan.FromSeconds(5));
            Interlocked.Decrement(ref _concurrent);
            return NativeResult.Ok();
        }

        public NativeResult FlushModifiedPageList() => NativeResult.Ok();

        public NativeResult FlushSystemFileCache() => NativeResult.Ok();

        public NativeResult CombinePageLists() => NativeResult.Ok();

        public IReadOnlyList<ProcessInfo> EnumerateProcesses() => Array.Empty<ProcessInfo>();

        public NativeResult EmptyWorkingSet(int pid) => NativeResult.Ok();
    }

    [Fact]
    public async Task AutoTrigger_WhileManualCleanRunning_IsSkippedAndNeverOverlaps()
    {
        var clock = new FakeTimeProvider();
        var api = new BlockingApi();
        var settings = AppSettings.Default with
        {
            CleanActions = CleanActions.Standby,
            AutoClean = new AutoCleanSettings { ThresholdEnabled = true, ThresholdPercent = 80, ThresholdSeconds = 1, CooldownSeconds = 0 },
        };
        using var monitor = new MemoryMonitorService(api);
        using var coordinator = new AutoCleanCoordinator(monitor, new MemoryCleaner(api), settings, clock);
        var triggers = new List<CleanTrigger>();
        coordinator.CleanCompleted += (t, _) => triggers.Add(t);

        var manual = Task.Run(() => coordinator.CleanNow());
        Assert.True(api.Entered.Wait(TimeSpan.FromSeconds(5)));
        Assert.True(coordinator.IsCleaning);

        // Policy becomes due while the manual clean is still blocked: the auto clean must be skipped.
        monitor.PollOnce();
        clock.AdvanceSeconds(2);
        monitor.PollOnce();
        Assert.Equal(1, api.StandbyCalls);

        api.Release.Set();
        await manual;

        Assert.Equal(1, api.MaxConcurrent);
        Assert.Equal(new[] { CleanTrigger.Manual }, triggers);
        Assert.False(coordinator.IsCleaning);
    }

    [Fact]
    public async Task TwoManualCleans_AreSerialized()
    {
        var api = new BlockingApi();
        var settings = AppSettings.Default with { CleanActions = CleanActions.Standby };
        using var monitor = new MemoryMonitorService(api);
        using var coordinator = new AutoCleanCoordinator(monitor, new MemoryCleaner(api), settings);

        var first = Task.Run(() => coordinator.CleanNow());
        Assert.True(api.Entered.Wait(TimeSpan.FromSeconds(5)));
        var second = Task.Run(() => coordinator.CleanNow());
        Thread.Sleep(200);
        api.Release.Set();
        await Task.WhenAll(first, second);

        Assert.Equal(1, api.MaxConcurrent);
        Assert.Equal(2, api.StandbyCalls);
    }
}
