using WinMemCleaner.Core.Models;

namespace WinMemCleaner.Core.Native;

/// <summary>Pure conversion of the raw SYSTEM_MEMORY_LIST_INFORMATION page counts (no P/Invoke, unit-testable).</summary>
public static class MemoryListInfoParser
{
    /// <summary>Number of SIZE_T fields in SYSTEM_MEMORY_LIST_INFORMATION.</summary>
    public const int FieldCount = 22;

    private const int ZeroIndex = 0;
    private const int FreeIndex = 1;
    private const int ModifiedIndex = 2;
    private const int StandbyFirstIndex = 5;

    public static long StandbyPages(ReadOnlySpan<ulong> fields)
    {
        EnsureLength(fields);
        long total = 0;
        for (var i = 0; i < MemoryListInfo.PriorityCount; i++)
        {
            total += (long)fields[StandbyFirstIndex + i];
        }

        return total;
    }

    public static MemoryListInfo Parse(ReadOnlySpan<ulong> fields, long pageSize)
    {
        EnsureLength(fields);
        var byPriority = new long[MemoryListInfo.PriorityCount];
        for (var i = 0; i < byPriority.Length; i++)
        {
            byPriority[i] = (long)fields[StandbyFirstIndex + i] * pageSize;
        }

        return new MemoryListInfo(
            (long)fields[FreeIndex] * pageSize,
            (long)fields[ZeroIndex] * pageSize,
            (long)fields[ModifiedIndex] * pageSize,
            byPriority);
    }

    private static void EnsureLength(ReadOnlySpan<ulong> fields)
    {
        if (fields.Length < FieldCount)
        {
            throw new ArgumentException($"Expected {FieldCount} fields.", nameof(fields));
        }
    }
}
