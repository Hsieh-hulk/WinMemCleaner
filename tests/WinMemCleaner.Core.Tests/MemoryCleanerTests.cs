using WinMemCleaner.Core.Models;
using WinMemCleaner.Core.Services;

namespace WinMemCleaner.Core.Tests;

public class MemoryCleanerTests
{
    [Fact]
    public void OnlySelectedActions_AreCalled()
    {
        var api = new FakeNativeMemoryApi();

        new MemoryCleaner(api).Clean(new CleanOptions(CleanActions.Standby | CleanActions.ModifiedPage));

        Assert.Equal(new[] { "ModifiedPage", "Standby" }, api.Calls);
    }

    [Fact]
    public void AllActions_RunInFixedOrder()
    {
        var api = new FakeNativeMemoryApi();

        new MemoryCleaner(api).Clean(new CleanOptions(CleanActions.All));

        Assert.Equal(
            new[] { "ModifiedPage", "CombinedPage", "SystemFileCache", "LowPriorityStandby", "Standby" },
            api.Calls);
    }

    [Fact]
    public void FailedStep_DoesNotAbortOthers()
    {
        var api = new FakeNativeMemoryApi();
        api.FailingCalls.Add("ModifiedPage");

        var result = new MemoryCleaner(api).Clean(new CleanOptions(CleanActions.ModifiedPage | CleanActions.Standby));

        Assert.Equal(new[] { "ModifiedPage", "Standby" }, api.Calls);
        Assert.False(result.Steps[0].Result.Success);
        Assert.True(result.Steps[1].Result.Success);
        Assert.False(result.AllSucceeded);
    }

    [Fact]
    public void ThrowingStep_IsReportedAndOthersStillRun()
    {
        var api = new FakeNativeMemoryApi { ThrowOnStandby = true };

        var result = new MemoryCleaner(api).Clean(new CleanOptions(CleanActions.Standby | CleanActions.LowPriorityStandby));

        Assert.Equal(2, result.Steps.Count);
        Assert.Contains("LowPriorityStandby", api.Calls);
        Assert.False(result.Steps[1].Result.Success);
        Assert.Equal("boom", result.Steps[1].Result.Message);
    }

    [Fact]
    public void FreedBytes_IsAfterMinusBefore()
    {
        var api = new FakeNativeMemoryApi();
        api.EnqueueSnapshot(4_000);
        api.EnqueueSnapshot(6_500);

        var result = new MemoryCleaner(api).Clean(new CleanOptions(CleanActions.Standby));

        Assert.Equal(2_500, result.FreedBytes);
    }

    [Fact]
    public void WorkingSets_SkipExcludedProcesses()
    {
        var api = new FakeNativeMemoryApi();
        api.Processes.AddRange(new[]
        {
            new ProcessInfo(4, "System"),
            new ProcessInfo(100, "dwm"),
            new ProcessInfo(200, "Explorer"),
            new ProcessInfo(300, "game"),
            new ProcessInfo(400, "notepad"),
        });

        var result = new MemoryCleaner(api).Clean(
            new CleanOptions(CleanActions.ProcessWorkingSets, new[] { "Game.exe" }));

        Assert.Equal(new[] { "EmptyWorkingSet:400" }, api.Calls);
        var step = Assert.Single(result.Steps);
        Assert.Equal(1, step.Processed);
        Assert.Equal(4, step.Excluded!.Count);
    }

    [Fact]
    public void WorkingSets_SingleFailure_IsCountedNotFatal()
    {
        var api = new FakeNativeMemoryApi();
        api.Processes.AddRange(new[] { new ProcessInfo(1, "a"), new ProcessInfo(2, "b") });
        api.FailingPids.Add(1);

        var step = Assert.Single(new MemoryCleaner(api).Clean(new CleanOptions(CleanActions.ProcessWorkingSets)).Steps);

        Assert.True(step.Result.Success);
        Assert.Equal(1, step.Processed);
        Assert.Equal(1, step.Failed);
    }

    [Fact]
    public void WorkingSets_AllFail_StepFails()
    {
        var api = new FakeNativeMemoryApi();
        api.Processes.Add(new ProcessInfo(1, "a"));
        api.FailingPids.Add(1);

        var step = Assert.Single(new MemoryCleaner(api).Clean(new CleanOptions(CleanActions.ProcessWorkingSets)).Steps);

        Assert.False(step.Result.Success);
    }

    [Fact]
    public void WorkingSets_NoProcesses_Succeeds()
    {
        var api = new FakeNativeMemoryApi();

        var step = Assert.Single(new MemoryCleaner(api).Clean(new CleanOptions(CleanActions.ProcessWorkingSets)).Steps);

        Assert.True(step.Result.Success);
        Assert.Empty(api.Calls);
    }

    [Fact]
    public void GetWorkingSetTargets_DoesNotTouchProcesses()
    {
        var api = new FakeNativeMemoryApi();
        api.Processes.AddRange(new[] { new ProcessInfo(4, "System"), new ProcessInfo(9, "app") });

        var (targets, excluded) = new MemoryCleaner(api).GetWorkingSetTargets(null);

        Assert.Equal(9, Assert.Single(targets).Pid);
        Assert.Equal(4, Assert.Single(excluded).Pid);
        Assert.Empty(api.Calls);
    }
}
