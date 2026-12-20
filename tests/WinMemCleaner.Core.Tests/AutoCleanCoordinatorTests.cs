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
