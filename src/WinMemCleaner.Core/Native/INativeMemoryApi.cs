using WinMemCleaner.Core.Models;

namespace WinMemCleaner.Core.Native;

/// <summary>All Win32/NT access goes through this interface so services can be tested with a fake.</summary>
public interface INativeMemoryApi
{
    bool IsElevated();

    IReadOnlyList<PrivilegeResult> EnablePrivileges();

    MemorySnapshot GetMemorySnapshot();

    /// <summary>Physical memory list sizes; null when the query is unavailable or fails.</summary>
    MemoryListInfo? GetMemoryListInfo();

    NativeResult PurgeLowPriorityStandbyList();

    NativeResult PurgeStandbyList();

    NativeResult FlushModifiedPageList();

    NativeResult FlushSystemFileCache();

    NativeResult CombinePageLists();

    IReadOnlyList<ProcessInfo> EnumerateProcesses();

    NativeResult EmptyWorkingSet(int pid);
}
