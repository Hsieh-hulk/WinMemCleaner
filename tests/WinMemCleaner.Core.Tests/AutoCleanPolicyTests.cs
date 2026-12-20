using WinMemCleaner.Core.Models;
using WinMemCleaner.Core.Services;

namespace WinMemCleaner.Core.Tests;

public class AutoCleanPolicyTests
{
    private static readonly MemorySnapshot High = Snapshot(85);
    private static readonly MemorySnapshot Low = Snapshot(50);

    private readonly FakeTimeProvider _clock = new();

    private static MemorySnapshot Snapshot(double usedPercent) =>
        new(10_000, (long)(10_000 * (100 - usedPercent) / 100), 0, 0, 0, null);

    private AutoCleanPolicy Create(AutoCleanSettings settings) => new(settings, _clock);

    private static AutoCleanSettings Threshold(int percent = 80, int seconds = 5, int cooldown = 60) => new()
    {
        ThresholdEnabled = true,
        ThresholdPercent = percent,
        ThresholdSeconds = seconds,
        CooldownSeconds = cooldown,
    };

    private static AutoCleanSettings Schedule(int minutes = 30, int cooldown = 60) => new()
    {
        ScheduleEnabled = true,
        ScheduleMinutes = minutes,
        CooldownSeconds = cooldown,
    };

    [Fact]
    public void Threshold_BelowLimit_NeverTriggers()
    {
        var policy = Create(Threshold());
        for (var i = 0; i < 20; i++)
        {
            Assert.Null(policy.Evaluate(Low));
            _clock.AdvanceSeconds(1);
        }
    }

    [Fact]
    public void Threshold_AboveLimitButNotLongEnough_DoesNotTrigger()
    {
        var policy = Create(Threshold(seconds: 5));
        Assert.Null(policy.Evaluate(High));
        _clock.AdvanceSeconds(4.9);
        Assert.Null(policy.Evaluate(High));
    }

    [Fact]
    public void Threshold_SustainedForConfiguredSeconds_Triggers()
    {
        var policy = Create(Threshold(seconds: 5));
        Assert.Null(policy.Evaluate(High));
        _clock.AdvanceSeconds(5);
        Assert.Equal(CleanTrigger.Threshold, policy.Evaluate(High));
    }

    [Fact]
    public void Threshold_ExactlyAtLimit_Counts()
    {
        var policy = Create(Threshold(percent: 80, seconds: 1));
        policy.Evaluate(Snapshot(80));
        _clock.AdvanceSeconds(1);
        Assert.Equal(CleanTrigger.Threshold, policy.Evaluate(Snapshot(80)));
    }

    [Fact]
    public void Threshold_DipBelowLimit_RestartsTimer()
    {
        var policy = Create(Threshold(seconds: 5));
        policy.Evaluate(High);
        _clock.AdvanceSeconds(4);
        policy.Evaluate(Low);
        _clock.AdvanceSeconds(1);
        policy.Evaluate(High);
        _clock.AdvanceSeconds(4);
        Assert.Null(policy.Evaluate(High));
        _clock.AdvanceSeconds(1);
        Assert.Equal(CleanTrigger.Threshold, policy.Evaluate(High));
    }

    [Fact]
    public void Threshold_Disabled_NeverTriggers()
    {
        var policy = Create(Threshold() with { ThresholdEnabled = false });
        policy.Evaluate(High);
        _clock.AdvanceSeconds(600);
        Assert.Null(policy.Evaluate(High));
    }

    [Fact]
    public void Schedule_FiresOnlyAfterInterval()
    {
        var policy = Create(Schedule(minutes: 30));
        _clock.Advance(TimeSpan.FromMinutes(29.9));
        Assert.Null(policy.Evaluate(Low));
        _clock.AdvanceSeconds(6);
        Assert.Equal(CleanTrigger.Scheduled, policy.Evaluate(Low));
    }

    [Fact]
    public void Schedule_RestartsAfterClean()
    {
        var policy = Create(Schedule(minutes: 30, cooldown: 0));
        _clock.Advance(TimeSpan.FromMinutes(30));
        Assert.Equal(CleanTrigger.Scheduled, policy.Evaluate(Low));
        policy.NotifyCleaned();
        Assert.Null(policy.Evaluate(Low));
        _clock.Advance(TimeSpan.FromMinutes(29));
        Assert.Null(policy.Evaluate(Low));
        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(CleanTrigger.Scheduled, policy.Evaluate(Low));
    }

    [Fact]
    public void Schedule_Disabled_NeverTriggers()
    {
        var policy = Create(Schedule() with { ScheduleEnabled = false });
        _clock.Advance(TimeSpan.FromHours(5));
        Assert.Null(policy.Evaluate(Low));
    }

    [Fact]
    public void Cooldown_BlocksThresholdAfterClean()
    {
        var policy = Create(Threshold(seconds: 1, cooldown: 60));
        policy.NotifyCleaned();
        policy.Evaluate(High);
        _clock.AdvanceSeconds(30);
        Assert.Null(policy.Evaluate(High));
        _clock.AdvanceSeconds(29.9);
        Assert.Null(policy.Evaluate(High));
    }

    [Fact]
    public void Cooldown_ThresholdFiresAfterCooldownIfStillHigh()
    {
        var policy = Create(Threshold(seconds: 1, cooldown: 60));
        policy.NotifyCleaned();
        policy.Evaluate(High);
        _clock.AdvanceSeconds(60);
        Assert.Equal(CleanTrigger.Threshold, policy.Evaluate(High));
    }

    [Fact]
    public void Cooldown_BlocksScheduledTrigger()
    {
        var settings = Schedule(minutes: 1, cooldown: 120);
        var policy = Create(settings);
        policy.NotifyCleaned();
        _clock.AdvanceSeconds(60);
        Assert.Null(policy.Evaluate(Low));
        _clock.AdvanceSeconds(60);
        Assert.Equal(CleanTrigger.Scheduled, policy.Evaluate(Low));
    }

    [Fact]
    public void ManualClean_StartsCooldownForAutomaticTriggers()
    {
        var policy = Create(Threshold(seconds: 1, cooldown: 60));
        policy.Evaluate(High);
        _clock.AdvanceSeconds(1);
        policy.NotifyCleaned();
        policy.Evaluate(High);
        _clock.AdvanceSeconds(10);
        Assert.Null(policy.Evaluate(High));
    }

    [Fact]
    public void Cooldown_ZeroMeansNoBlocking()
    {
        var policy = Create(Threshold(seconds: 1, cooldown: 0));
        policy.NotifyCleaned();
        policy.Evaluate(High);
        _clock.AdvanceSeconds(1);
        Assert.Equal(CleanTrigger.Threshold, policy.Evaluate(High));
    }

    [Fact]
    public void Reset_ClearsThresholdProgress()
    {
        var policy = Create(Threshold(seconds: 5));
        policy.Evaluate(High);
        _clock.AdvanceSeconds(4);
        policy.Reset();
        _clock.AdvanceSeconds(4);
        Assert.Null(policy.Evaluate(High));
    }

    [Fact]
    public void UpdateSettings_AppliesNewThreshold()
    {
        var policy = Create(Threshold(percent: 95));
        policy.Evaluate(High);
        _clock.AdvanceSeconds(10);
        Assert.Null(policy.Evaluate(High));
        policy.UpdateSettings(Threshold(percent: 80, seconds: 1));
        policy.Evaluate(High);
        _clock.AdvanceSeconds(1);
        Assert.Equal(CleanTrigger.Threshold, policy.Evaluate(High));
    }
}
