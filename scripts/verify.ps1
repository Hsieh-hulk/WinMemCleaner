<#
.SYNOPSIS
    Release build, unit tests and format check. Stops at the first failing step and exits non-zero.
.DESCRIPTION
    Does not start the app or the CLI and never calls any memory-cleaning API (tests use fake implementations).
    Run with: powershell -ExecutionPolicy Bypass -File scripts\verify.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root

function Invoke-Step {
    param([string]$Name, [scriptblock]$Command)
    Write-Host "==> $Name" -ForegroundColor Cyan
    & $Command
    if ($LASTEXITCODE -ne 0) {
        throw "Step failed: $Name (exit code $LASTEXITCODE)"
    }
}

try {
    Invoke-Step 'Build (Release)' { dotnet build WinMemCleaner.sln -c Release --no-incremental }
    Invoke-Step 'Test (Release)' { dotnet test WinMemCleaner.sln -c Release --no-build }
    Invoke-Step 'Format check' { dotnet format WinMemCleaner.sln --verify-no-changes }
    Write-Host 'All checks passed.' -ForegroundColor Green
}
catch {
    Write-Host $_.Exception.Message -ForegroundColor Red
    exit 1
}
finally {
    Pop-Location
}
