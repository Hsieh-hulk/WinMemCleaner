using System.Diagnostics;
using WinMemCleaner.Core.Models;
using WinMemCleaner.Core.Native;

namespace WinMemCleaner.Core.Services;

public sealed class MemoryCleaner
{
    // Fixed execution order: push pages towards Standby first, purge Standby last.
    private static readonly CleanActions[] ExecutionOrder =
    {
        CleanActions.ProcessWorkingSets,
        CleanActions.ModifiedPage,
        CleanActions.CombinedPage,
        CleanActions.SystemFileCache,
        CleanActions.LowPriorityStandby,
        CleanActions.Standby,
    };

    private readonly INativeMemoryApi _api;

    public MemoryCleaner(INativeMemoryApi api)
    {
        _api = api;
    }

    /// <summary>Splits running processes into trim targets and excluded ones without touching anything.</summary>
    public (IReadOnlyList<ProcessInfo> Targets, IReadOnlyList<ProcessInfo> Excluded) GetWorkingSetTargets(
        IEnumerable<string>? userExclusions)
    {
        var filter = new ProcessExclusionFilter(userExclusions);
        var targets = new List<ProcessInfo>();
        var excluded = new List<ProcessInfo>();
        foreach (var process in _api.EnumerateProcesses())
        {
            (filter.IsExcluded(process.Name) ? excluded : targets).Add(process);
        }

        return (targets, excluded);
    }

    public CleanResult Clean(CleanOptions options)
    {
        var stopwatch = Stopwatch.StartNew();
        var before = _api.GetMemorySnapshot();
        var steps = new List<CleanStepResult>();

        foreach (var action in ExecutionOrder)
        {
            if ((options.Actions & action) == 0)
            {
                continue;
            }

            steps.Add(RunStep(action, options));
        }

        var after = _api.GetMemorySnapshot();
        stopwatch.Stop();
        return new CleanResult(before, after, stopwatch.Elapsed, steps);
    }

    private CleanStepResult RunStep(CleanActions action, CleanOptions options)
    {
        try
        {
            return action switch
            {
                CleanActions.ProcessWorkingSets => TrimWorkingSets(options),
                CleanActions.ModifiedPage => new(action, _api.FlushModifiedPageList()),
                CleanActions.CombinedPage => new(action, _api.CombinePageLists()),
                CleanActions.SystemFileCache => new(action, _api.FlushSystemFileCache()),
                CleanActions.LowPriorityStandby => new(action, _api.PurgeLowPriorityStandbyList()),
                CleanActions.Standby => new(action, _api.PurgeStandbyList()),
                _ => new(action, NativeResult.Fail(-1, "Unknown action")),
            };
        }
        catch (Exception ex)
        {
            // A failing step must never abort the remaining steps.
            return new CleanStepResult(action, NativeResult.Fail(ex.HResult, ex.Message));
        }
    }

    private CleanStepResult TrimWorkingSets(CleanOptions options)
    {
        var (targets, excluded) = GetWorkingSetTargets(options.ExcludedNames);
        var processed = 0;
        var failed = 0;
        foreach (var process in targets)
        {
            if (_api.EmptyWorkingSet(process.Pid).Success)
            {
                processed++;
            }
            else
            {
                failed++;
            }
        }

        // Protected processes routinely deny access, so individual failures are not a step failure.
        var success = processed > 0 || targets.Count == 0;
        var result = success
            ? NativeResult.Ok()
            : NativeResult.Fail(-1, "No process could be trimmed");
        return new CleanStepResult(
            CleanActions.ProcessWorkingSets,
            result,
            processed,
            failed,
            excluded.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList());
    }
}
