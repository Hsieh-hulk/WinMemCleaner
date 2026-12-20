using WinMemCleaner.Core.Models;
using WinMemCleaner.Core.Native;

namespace WinMemCleaner.Core.Tests;

public sealed class FakeNativeMemoryApi : INativeMemoryApi
{
    private readonly Queue<MemorySnapshot> _snapshots = new();

    public List<string> Calls { get; } = new();

    public List<ProcessInfo> Processes { get; } = new();

    public HashSet<string> FailingCalls { get; } = new();

    public HashSet<int> FailingPids { get; } = new();

    public bool ThrowOnStandby { get; set; }

    public bool ThrowOnSnapshot { get; set; }

    public MemoryListInfo? ListInfo { get; set; }

    public void EnqueueSnapshot(long availablePhysical) =>
        _snapshots.Enqueue(new MemorySnapshot(16_000, availablePhysical, 0, 0, 0, null));

    public bool IsElevated() => true;

    public IReadOnlyList<PrivilegeResult> EnablePrivileges() => Array.Empty<PrivilegeResult>();

    public MemorySnapshot GetMemorySnapshot()
    {
        if (ThrowOnSnapshot)
        {
            throw new InvalidOperationException("snapshot failed");
        }

        return _snapshots.Count > 0 ? _snapshots.Dequeue() : new MemorySnapshot(16_000, 8_000, 0, 0, 0, null);
    }

    public MemoryListInfo? GetMemoryListInfo() => ListInfo;

    public NativeResult PurgeLowPriorityStandbyList() => Record("LowPriorityStandby");

    public NativeResult PurgeStandbyList()
    {
        if (ThrowOnStandby)
        {
            throw new InvalidOperationException("boom");
        }

        return Record("Standby");
    }

    public NativeResult FlushModifiedPageList() => Record("ModifiedPage");

    public NativeResult FlushSystemFileCache() => Record("SystemFileCache");

    public NativeResult CombinePageLists() => Record("CombinedPage");

    public IReadOnlyList<ProcessInfo> EnumerateProcesses() => Processes;

    public NativeResult EmptyWorkingSet(int pid)
    {
        Calls.Add($"EmptyWorkingSet:{pid}");
        return FailingPids.Contains(pid) ? NativeResult.Fail(5, "Access denied") : NativeResult.Ok();
    }

    private NativeResult Record(string name)
    {
        Calls.Add(name);
        return FailingCalls.Contains(name) ? NativeResult.Fail(-1, "fail") : NativeResult.Ok();
    }
}
