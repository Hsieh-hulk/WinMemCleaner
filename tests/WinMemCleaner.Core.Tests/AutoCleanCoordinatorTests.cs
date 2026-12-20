using WinMemCleaner.Core.Models;
using WinMemCleaner.Core.Services;

namespace WinMemCleaner.Core.Tests;

public class AutoCleanCoordinatorTests
{
    private readonly FakeTimeProvider _clock = new();
    private readonly FakeNativeMemoryApi _api = new();

    private (AutoCleanCoordinator Coordinator, MemoryMonitorService Monitor, List<CleanTrigger> Triggers) Create(
        AppSettings settings)
    {
        var monitor = new MemoryMonitorService(_api);
        var coordinator = new AutoCleanCoordinator(monitor, new MemoryCleaner(_api), settings, _clock);
        var triggers = new List<CleanTrigger>();
        coordinator.CleanCompleted += (t, _) => triggers.Add(t);
        return (coordinator, monitor, triggers);
    }

    private static AppSettings ThresholdSettings(int cooldown = 60) => AppSettings.Default with
    {
        CleanActions = CleanActions.Standby,
        AutoClean = new AutoCleanSettings
        {
            ThresholdEnabled = true,
            ThresholdPercent = 80,
            ThresholdSeconds = 5,
            CooldownSeconds = cooldown,
        },
    };

    // FakeNativeMemoryApi falls back to 8_000 / 16_000 available when the queue is empty (50% used);
    // this enqueues one 90% snapshot for the next poll.
    private void PollHigh(MemoryMonitorService monitor)
    {
        _api.EnqueueSnapshot(1_600);
        monitor.PollOnce();
    }

    [Fact]
    public void SustainedHighUsage_TriggersExactlyOneClean()
    {
        var (coordinator, monitor, triggers) = Create(ThresholdSettings());
        using var _1 = monitor;
        using var _2 = coordinator;

        PollHigh(monitor);
        _clock.AdvanceSeconds(5);
        PollHigh(monitor);

        Assert.Equal(new[] { CleanTrigger.Threshold }, triggers);
    }

    [Fact]
    public void Trigger_RunsConfiguredActionsOnly()
    {
        var (coordinator, monitor, _) = Create(ThresholdSettings());
        using var _1 = monitor;
        using var _2 = coordinator;

        PollHigh(monitor);
        _clock.AdvanceSeconds(5);
        PollHigh(monitor);

        Assert.Equal(new[] { "Standby" }, _api.Calls);
    }

    [Fact]
    public void Cooldown_PreventsImmediateSecondClean()
    {
        var (coordinator, monitor, triggers) = Create(ThresholdSettings(cooldown: 60));
        using var _1 = monitor;
        using var _2 = coordinator;

        PollHigh(monitor);
        _clock.AdvanceSeconds(5);
        PollHigh(monitor);
        for (var i = 0; i < 10; i++)
        {
            _clock.AdvanceSeconds(5);
            PollHigh(monitor);
        }

        Assert.Single(triggers);
    }

    [Fact]
    public void FailingStep_StillCompletesAndStartsCooldown()
    {
        _api.ThrowOnStandby = true;
        var (coordinator, monitor, triggers) = Create(ThresholdSettings());
        using var _1 = monitor;
        using var _2 = coordinator;
        CleanResult? result = null;
        coordinator.CleanCompleted += (_, r) => result = r;

        PollHigh(monitor);
        _clock.AdvanceSeconds(5);
        PollHigh(monitor);
        _clock.AdvanceSeconds(10);
        PollHigh(monitor);

        Assert.Single(triggers);
        Assert.False(result!.AllSucceeded);
    }

    [Fact]
    public void CleanNow_RunsManualIgnoringCooldown_AndStartsCooldown()
    {
        var (coordinator, monitor, triggers) = Create(ThresholdSettings(cooldown: 60));
        using var _1 = monitor;
        using var _2 = coordinator;

        coordinator.CleanNow();
        coordinator.CleanNow();
        PollHigh(monitor);
        _clock.AdvanceSeconds(10);
        PollHigh(monitor);

        Assert.Equal(new[] { CleanTrigger.Manual, CleanTrigger.Manual }, triggers);
    }

    [Fact]
    public void UserExclusions_ArePassedToTheCleaner()
    {
        _api.Processes.Add(new ProcessInfo(1, "game.exe"));
        _api.Processes.Add(new ProcessInfo(2, "other.exe"));
        var settings = ThresholdSettings() with
        {
            CleanActions = CleanActions.ProcessWorkingSets,
            UserExclusions = new[] { "game" },
        };
        var (coordinator, monitor, _) = Create(settings);
        using var _1 = monitor;
        using var _2 = coordinator;

        coordinator.CleanNow();

        Assert.Equal(new[] { "EmptyWorkingSet:2" }, _api.Calls);
    }

    [Fact]
    public void ThrowingSubscriber_DoesNotBreakCoordinator()
    {
        var (coordinator, monitor, _) = Create(ThresholdSettings());
        using var _1 = monitor;
        using var _2 = coordinator;
        coordinator.CleanCompleted += (_, _) => throw new InvalidOperationException("subscriber bug");

        var ex = Record.Exception(() => coordinator.CleanNow());

        Assert.Null(ex);
    }

    private static AppSettings ScheduleSettings(int minutes, int cooldown = 0) => AppSettings.Default with
    {
        CleanActions = CleanActions.Standby,
        AutoClean = new AutoCleanSettings
        {
            ScheduleEnabled = true,
            ScheduleMinutes = minutes,
            CooldownSeconds = cooldown,
        },
    };

    // Polls once per simulated second, like the monitor's 1-2 s timer, with normal (50%) usage.
    private void RunSeconds(MemoryMonitorService monitor, int seconds)
    {
        for (var i = 0; i < seconds; i++)
        {
            _clock.AdvanceSeconds(1);
            monitor.PollOnce();
        }
    }

    [Fact]
    public void Schedule_ThirtyMinutesAtOneMinute_CleansOncePerMinuteWithoutPressure()
    {
        var (coordinator, monitor, triggers) = Create(ScheduleSettings(minutes: 1));
        using var _1 = monitor;
        using var _2 = coordinator;

        RunSeconds(monitor, 30 * 60);

        Assert.Equal(30, triggers.Count);
        Assert.All(triggers, t => Assert.Equal(CleanTrigger.Scheduled, t));
        Assert.Equal(30, _api.Calls.Count(c => c == "Standby"));
    }

    [Fact]
    public void Resume_AfterLongSleep_DoesNotCleanImmediatelyAndSchedulePicksUpAgain()
    {
        var (coordinator, monitor, triggers) = Create(ScheduleSettings(minutes: 10));
        using var _1 = monitor;
        using var _2 = coordinator;
        RunSeconds(monitor, 5 * 60);

        // Sleep for two hours: no polls happen, the wall clock jumps. Resume resets the timers.
        _clock.Advance(TimeSpan.FromHours(2));
        coordinator.Reset();
        monitor.Reset();
        RunSeconds(monitor, 9 * 60);

        Assert.Empty(triggers);

        RunSeconds(monitor, 61);

        Assert.Equal(new[] { CleanTrigger.Scheduled }, triggers);
    }

    [Fact]
    public void Resume_WithoutReset_WouldFireStaleScheduleImmediately()
    {
        var (coordinator, monitor, triggers) = Create(ScheduleSettings(minutes: 10));
        using var _1 = monitor;
        using var _2 = coordinator;
        RunSeconds(monitor, 5 * 60);

        _clock.Advance(TimeSpan.FromHours(2));
        monitor.PollOnce();

        // Documents why the PowerModeChanged handler must call Reset on resume.
        Assert.Equal(new[] { CleanTrigger.Scheduled }, triggers);
    }

    [Fact]
    public void Resume_ThresholdProgressBeforeSleep_IsDiscardedButStillTriggersAfterwards()
    {
        var (coordinator, monitor, triggers) = Create(ThresholdSettings());
        using var _1 = monitor;
        using var _2 = coordinator;
        PollHigh(monitor);
        _clock.AdvanceSeconds(4);
        PollHigh(monitor);

        _clock.Advance(TimeSpan.FromHours(1));
        coordinator.Reset();
        monitor.Reset();
        PollHigh(monitor);

        Assert.Empty(triggers);

        _clock.AdvanceSeconds(5);
        PollHigh(monitor);

        Assert.Equal(new[] { CleanTrigger.Threshold }, triggers);
    }

    [Fact]
    public void Dispose_StopsReactingToSnapshots()
    {
        var (coordinator, monitor, triggers) = Create(ThresholdSettings());
        using var _1 = monitor;
        coordinator.Dispose();

        PollHigh(monitor);
        _clock.AdvanceSeconds(5);
        PollHigh(monitor);

        Assert.Empty(triggers);
    }
}
