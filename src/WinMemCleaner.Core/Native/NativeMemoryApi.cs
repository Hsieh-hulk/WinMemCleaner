using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using WinMemCleaner.Core.Models;

// Resolve every P/Invoke in this assembly from System32 only, never from the app folder or PATH.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace WinMemCleaner.Core.Native;

/// <summary>The only place in the solution that calls Win32/NT APIs.</summary>
[SupportedOSPlatform("windows")]
public sealed class NativeMemoryApi : INativeMemoryApi
{
    private const string SeProfileSingleProcessPrivilege = "SeProfileSingleProcessPrivilege";
    private const string SeIncreaseQuotaPrivilege = "SeIncreaseQuotaPrivilege";

    private const int SystemMemoryListInformation = 80;
    private const int SystemCombinePhysicalMemoryInformation = 130;

    private const int MemoryFlushModifiedList = 3;
    private const int MemoryPurgeStandbyList = 4;
    private const int MemoryPurgeLowPriorityStandbyList = 5;

    private const uint TokenAdjustPrivileges = 0x0020;
    private const uint TokenQuery = 0x0008;
    private const uint SePrivilegeEnabled = 0x00000002;
    private const int ErrorNotAllAssigned = 1300;

    private const uint ProcessSetQuota = 0x0100;
    private const uint ProcessQueryInformation = 0x0400;

    public bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    public IReadOnlyList<PrivilegeResult> EnablePrivileges() => new[]
    {
        EnablePrivilege(SeProfileSingleProcessPrivilege),
        EnablePrivilege(SeIncreaseQuotaPrivilege),
    };

    public MemorySnapshot GetMemorySnapshot()
    {
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref status))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "GlobalMemoryStatusEx failed");
        }

        long cacheBytes = 0;
        var perf = new PerformanceInformation { Size = (uint)Marshal.SizeOf<PerformanceInformation>() };
        if (GetPerformanceInfo(out perf, perf.Size))
        {
            cacheBytes = (long)perf.SystemCache.ToUInt64() * (long)perf.PageSize.ToUInt64();
        }

        long? standbyBytes = null;
        if (TryReadMemoryListFields(out var fields))
        {
            standbyBytes = MemoryListInfoParser.StandbyPages(fields) * Environment.SystemPageSize;
        }

        return new MemorySnapshot(
            (long)status.TotalPhys,
            (long)status.AvailPhys,
            (long)status.TotalPageFile,
            (long)status.AvailPageFile,
            cacheBytes,
            standbyBytes);
    }

    public MemoryListInfo? GetMemoryListInfo() =>
        TryReadMemoryListFields(out var fields)
            ? MemoryListInfoParser.Parse(fields, Environment.SystemPageSize)
            : null;

    // Fields are SIZE_T (8 bytes on x64); a reused per-thread buffer keeps the polling path off the heap.
    private static bool TryReadMemoryListFields(out ReadOnlySpan<ulong> fields)
    {
        var buffer = ScratchFields ??= new ulong[MemoryListInfoParser.FieldCount];
        var status = NtQuerySystemInformation(
            SystemMemoryListInformation,
            ref buffer[0],
            buffer.Length * sizeof(ulong),
            out _);
        fields = buffer;
        return status >= 0;
    }

    [ThreadStatic]
    private static ulong[]? ScratchFields;

    public NativeResult PurgeLowPriorityStandbyList() => SetMemoryListCommand(MemoryPurgeLowPriorityStandbyList);

    public NativeResult PurgeStandbyList() => SetMemoryListCommand(MemoryPurgeStandbyList);

    public NativeResult FlushModifiedPageList() => SetMemoryListCommand(MemoryFlushModifiedList);

    public NativeResult FlushSystemFileCache()
    {
        // (-1, -1) flushes the system file cache working set.
        if (SetSystemFileCacheSize(UIntPtr.MaxValue, UIntPtr.MaxValue, 0))
        {
            return NativeResult.Ok();
        }

        var error = Marshal.GetLastWin32Error();
        return NativeResult.Fail(error, new Win32Exception(error).Message);
    }

    public NativeResult CombinePageLists()
    {
        var info = new MemoryCombineInformationEx();
        var status = NtSetSystemInformation(SystemCombinePhysicalMemoryInformation, ref info, Marshal.SizeOf<MemoryCombineInformationEx>());
        return FromNtStatus(status);
    }

    public IReadOnlyList<ProcessInfo> EnumerateProcesses()
    {
        var result = new List<ProcessInfo>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                if (process.Id != 0)
                {
                    result.Add(new ProcessInfo(process.Id, process.ProcessName));
                }
            }
        }

        return result;
    }

    public NativeResult EmptyWorkingSet(int pid)
    {
        var handle = OpenProcess(ProcessSetQuota | ProcessQueryInformation, false, pid);
        if (handle == IntPtr.Zero)
        {
            var openError = Marshal.GetLastWin32Error();
            return NativeResult.Fail(openError, new Win32Exception(openError).Message);
        }

        try
        {
            if (K32EmptyWorkingSet(handle))
            {
                return NativeResult.Ok();
            }

            var error = Marshal.GetLastWin32Error();
            return NativeResult.Fail(error, new Win32Exception(error).Message);
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    private static NativeResult SetMemoryListCommand(int command)
    {
        var status = NtSetSystemInformation(SystemMemoryListInformation, ref command, sizeof(int));
        return FromNtStatus(status);
    }

    private static NativeResult FromNtStatus(int status) =>
        status >= 0 ? NativeResult.Ok() : NativeResult.Fail(status, $"NTSTATUS 0x{status:X8}");

    private static PrivilegeResult EnablePrivilege(string name)
    {
        if (!OpenProcessToken(GetCurrentProcess(), TokenAdjustPrivileges | TokenQuery, out var token))
        {
            return new PrivilegeResult(name, false, Marshal.GetLastWin32Error());
        }

        try
        {
            if (!LookupPrivilegeValue(null, name, out var luid))
            {
                return new PrivilegeResult(name, false, Marshal.GetLastWin32Error());
            }

            var privileges = new TokenPrivileges { Count = 1, Luid = luid, Attributes = SePrivilegeEnabled };
            if (!AdjustTokenPrivileges(token, false, ref privileges, 0, IntPtr.Zero, IntPtr.Zero))
            {
                return new PrivilegeResult(name, false, Marshal.GetLastWin32Error());
            }

            // AdjustTokenPrivileges returns true even when nothing was assigned.
            var lastError = Marshal.GetLastWin32Error();
            return new PrivilegeResult(name, lastError != ErrorNotAllAssigned, lastError);
        }
        finally
        {
            CloseHandle(token);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PerformanceInformation
    {
        public uint Size;
        public UIntPtr CommitTotal;
        public UIntPtr CommitLimit;
        public UIntPtr CommitPeak;
        public UIntPtr PhysicalTotal;
        public UIntPtr PhysicalAvailable;
        public UIntPtr SystemCache;
        public UIntPtr KernelTotal;
        public UIntPtr KernelPaged;
        public UIntPtr KernelNonpaged;
        public UIntPtr PageSize;
        public uint HandleCount;
        public uint ProcessCount;
        public uint ThreadCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryCombineInformationEx
    {
        public IntPtr Handle;
        public UIntPtr PagesCombined;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Luid
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TokenPrivileges
    {
        public uint Count;
        public Luid Luid;
        public uint Attributes;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    [DllImport("kernel32.dll", EntryPoint = "K32GetPerformanceInfo", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPerformanceInfo(out PerformanceInformation info, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetSystemFileCacheSize(UIntPtr minimumFileCacheSize, UIntPtr maximumFileCacheSize, uint flags);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint desiredAccess, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, int processId);

    [DllImport("kernel32.dll", EntryPoint = "K32EmptyWorkingSet", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool K32EmptyWorkingSet(IntPtr process);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenProcessToken(IntPtr process, uint desiredAccess, out IntPtr token);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool LookupPrivilegeValue(string? systemName, string name, out Luid luid);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AdjustTokenPrivileges(
        IntPtr token,
        [MarshalAs(UnmanagedType.Bool)] bool disableAll,
        ref TokenPrivileges newState,
        uint bufferLength,
        IntPtr previousState,
        IntPtr returnLength);

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int informationClass, ref ulong information, int length, out int returnLength);

    [DllImport("ntdll.dll")]
    private static extern int NtSetSystemInformation(int informationClass, ref int information, int length);

    [DllImport("ntdll.dll", EntryPoint = "NtSetSystemInformation")]
    private static extern int NtSetSystemInformation(int informationClass, ref MemoryCombineInformationEx information, int length);
}
