<#
.SYNOPSIS
    Removes the WinMemCleaner logon scheduled task (run before deleting a portable install).
.DESCRIPTION
    The task has highest privileges, so deleting it needs an elevated PowerShell.
    With -RemoveData the settings and log folder (%AppData%\WinMemCleaner) is moved to the Recycle Bin.
    Run with: powershell -ExecutionPolicy Bypass -File scripts\Remove-Startup.ps1
#>
[CmdletBinding()]
param([switch]$RemoveData)

$ErrorActionPreference = 'Stop'
$taskName = 'WinMemCleaner'

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run this script from an elevated (administrator) PowerShell.'
}

if (Get-Process -Name 'WinMemCleaner' -ErrorAction SilentlyContinue) {
    Write-Warning 'WinMemCleaner is still running. Exit it from the tray menu so it does not re-create the task.'
}

schtasks.exe /Query /TN $taskName *> $null
if ($LASTEXITCODE -eq 0) {
    schtasks.exe /Delete /TN $taskName /F
    if ($LASTEXITCODE -ne 0) {
        throw "schtasks /Delete failed (exit code $LASTEXITCODE)"
    }

    Write-Host "Removed scheduled task '$taskName'." -ForegroundColor Green
}
else {
    Write-Host "Scheduled task '$taskName' does not exist; nothing to remove."
}

if ($RemoveData) {
    $dir = Join-Path ([Environment]::GetFolderPath('ApplicationData')) 'WinMemCleaner'
    if (Test-Path -LiteralPath $dir) {
        Add-Type -AssemblyName Microsoft.VisualBasic
        [Microsoft.VisualBasic.FileIO.FileSystem]::DeleteDirectory(
            $dir,
            [Microsoft.VisualBasic.FileIO.UIOption]::OnlyErrorDialogs,
            [Microsoft.VisualBasic.FileIO.RecycleOption]::SendToRecycleBin)
        Write-Host "Moved $dir to the Recycle Bin." -ForegroundColor Green
    }
    else {
        Write-Host "$dir does not exist."
    }
}
