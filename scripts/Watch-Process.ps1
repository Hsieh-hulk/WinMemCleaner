<#
.SYNOPSIS
    Read-only soak-test sampler: logs the app's own memory, handles, GDI/USER objects and CPU to a CSV.
.DESCRIPTION
    Observes an already running WinMemCleaner process. It never starts the app and never calls any
    memory-cleaning API. Run it from an elevated PowerShell so every counter can be read from the elevated app.
    Stop with Ctrl+C or -DurationHours. Run with:
    powershell -ExecutionPolicy Bypass -File scripts\Watch-Process.ps1 -DurationHours 9
#>
[CmdletBinding()]
param(
    [string]$ProcessName = 'WinMemCleaner',
    [int]$IntervalSeconds = 30,
    [double]$DurationHours = 0,
    [string]$OutFile = (Join-Path ([IO.Path]::GetTempPath()) ("WinMemCleaner-soak-{0:yyyyMMdd-HHmmss}.csv" -f (Get-Date)))
)

$ErrorActionPreference = 'Stop'

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class SoakNative
{
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool CloseHandle(IntPtr handle);
    [DllImport("user32.dll")]
    public static extern uint GetGuiResources(IntPtr process, uint flags);

    // Returns -1 when the process cannot be opened. flags: 0 = GDI objects, 1 = USER objects.
    public static int GuiObjects(int pid, uint flags)
    {
        IntPtr h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (h == IntPtr.Zero) return -1;
        try { return (int)GetGuiResources(h, flags); }
        finally { CloseHandle(h); }
    }
}
'@

$proc = Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $proc) {
    throw "Process '$ProcessName' is not running. Start the app yourself, then run this script."
}

$procId = $proc.Id
$cores = [Environment]::ProcessorCount
$deadline = if ($DurationHours -gt 0) { (Get-Date).AddHours($DurationHours) } else { [DateTime]::MaxValue }
$prevCpu = $null
$prevTime = $null
$warnedGui = $false

"Time,PrivateMB,WorkingSetMB,Handles,Threads,GdiObjects,UserObjects,CpuPercent" | Set-Content -LiteralPath $OutFile -Encoding ascii
Write-Host "Sampling PID $procId every $IntervalSeconds s -> $OutFile (Ctrl+C to stop)"

while ((Get-Date) -lt $deadline) {
    $p = Get-Process -Id $procId -ErrorAction SilentlyContinue
    if (-not $p) {
        Write-Warning "Process $procId exited; stopping."
        break
    }

    $now = Get-Date
    $cpuPercent = ''
    try {
        $cpu = $p.TotalProcessorTime
        if ($null -ne $prevCpu) {
            $wall = ($now - $prevTime).TotalSeconds
            if ($wall -gt 0) {
                $cpuPercent = [math]::Round((($cpu - $prevCpu).TotalSeconds / ($wall * $cores)) * 100, 3)
            }
        }

        $prevCpu = $cpu
        $prevTime = $now
    }
    catch {
        # Access denied when not elevated: leave the CPU column empty.
    }

    $gdi = [SoakNative]::GuiObjects($procId, 0)
    $user = [SoakNative]::GuiObjects($procId, 1)
    if ($gdi -lt 0 -and -not $warnedGui) {
        Write-Warning 'Cannot read GDI/USER counters (run from an elevated PowerShell). Columns will be -1.'
        $warnedGui = $true
    }

    $row = '{0:yyyy-MM-dd HH:mm:ss},{1:N1},{2:N1},{3},{4},{5},{6},{7}' -f $now,
        ($p.PrivateMemorySize64 / 1MB), ($p.WorkingSet64 / 1MB), $p.HandleCount, $p.Threads.Count, $gdi, $user, $cpuPercent
    Add-Content -LiteralPath $OutFile -Value $row -Encoding ascii
    Start-Sleep -Seconds $IntervalSeconds
}

Write-Host "Done. Samples: $OutFile"
