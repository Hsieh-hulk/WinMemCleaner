namespace WinMemCleaner.Core.Models;

/// <summary>Result of a single native call. Code is an NTSTATUS or Win32 error (0 = OK).</summary>
public readonly record struct NativeResult(bool Success, int Code, string? Message = null)
{
    public static NativeResult Ok() => new(true, 0);

    public static NativeResult Fail(int code, string? message = null) => new(false, code, message);
}

public readonly record struct PrivilegeResult(string Name, bool Success, int Win32Error);

public readonly record struct ProcessInfo(int Pid, string Name);

public readonly record struct MemorySnapshot(
    long TotalPhysical,
    long AvailablePhysical,
    long TotalPageFile,
    long AvailablePageFile,
    long SystemCacheBytes,
    long? StandbyBytes)
{
    public long UsedPhysical => TotalPhysical - AvailablePhysical;

    public double UsedPercent => TotalPhysical <= 0 ? 0 : UsedPhysical * 100.0 / TotalPhysical;
}

[Flags]
public enum CleanActions
{
    None = 0,
    LowPriorityStandby = 1,
    Standby = 2,
    ModifiedPage = 4,
    SystemFileCache = 8,
    CombinedPage = 16,
    ProcessWorkingSets = 32,
    All = LowPriorityStandby | Standby | ModifiedPage | SystemFileCache | CombinedPage | ProcessWorkingSets,
}

public sealed record CleanOptions(CleanActions Actions, IReadOnlyCollection<string> ExcludedNames)
{
    public CleanOptions(CleanActions actions) : this(actions, Array.Empty<string>())
    {
    }
}

/// <param name="Processed">Working Sets only: processes successfully trimmed.</param>
/// <param name="Failed">Working Sets only: processes that could not be trimmed.</param>
/// <param name="Excluded">Working Sets only: processes skipped by the exclusion list.</param>
public sealed record CleanStepResult(
    CleanActions Action,
    NativeResult Result,
    int Processed = 0,
    int Failed = 0,
    IReadOnlyList<string>? Excluded = null);

public sealed record CleanResult(
    MemorySnapshot Before,
    MemorySnapshot After,
    TimeSpan Elapsed,
    IReadOnlyList<CleanStepResult> Steps)
{
    public long FreedBytes => After.AvailablePhysical - Before.AvailablePhysical;

    /// <summary>
    /// How much the Standby list shrank. Windows counts Standby as available, so purging it barely changes
    /// <see cref="FreedBytes"/>. Null when either snapshot could not read Standby.
    /// </summary>
    public long? StandbyClearedBytes => Before.StandbyBytes is { } before && After.StandbyBytes is { } after
        ? before - after
        : null;

    public bool AllSucceeded => Steps.All(s => s.Result.Success);
}

/// <summary>Physical memory list sizes from NtQuerySystemInformation(SystemMemoryListInformation).</summary>
public sealed record MemoryListInfo(
    long FreeBytes,
    long ZeroBytes,
    long ModifiedBytes,
    IReadOnlyList<long> StandbyBytesByPriority)
{
    public const int PriorityCount = 8;

    public long StandbyBytes => StandbyBytesByPriority.Sum();
}

public enum CleanTrigger
{
    Manual,
    Threshold,
    Scheduled,
}
