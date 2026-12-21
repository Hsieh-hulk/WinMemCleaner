<#
.SYNOPSIS
    Builds a portable release zip of the tray app under artifacts\.
.DESCRIPTION
    Runs verify.ps1 first (unless -SkipVerify), then `dotnet publish` (win-x64, single file, not trimmed),
    zips the result and writes SHA256SUMS.txt. It never starts the published exe.
    Code signing is optional and only happens when -SignThumbprint is given (signtool + a certificate you own).
    Run with: powershell -ExecutionPolicy Bypass -File scripts\publish.ps1
.PARAMETER Version
    Defaults to <Version> in WinMemCleaner.App.csproj.
.PARAMETER SelfContained
    Bundle the .NET runtime (much larger; only needed for machines without the .NET 10 Desktop Runtime).
.PARAMETER SkipInstaller
    Skip building the Inno Setup installer (installer\WinMemCleaner.iss); only the portable zip is produced.
.PARAMETER SignThumbprint
    SHA1 thumbprint of a code-signing certificate in the current user's or machine's store. Requires -TimestampUrl.
.PARAMETER TimestampUrl
    RFC 3161 timestamp server URL used when signing.
#>
[CmdletBinding()]
param(
    [string]$Version,
    [switch]$SelfContained,
    [switch]$SkipVerify,
    [switch]$SkipInstaller,
    [string]$SignThumbprint,
    [string]$TimestampUrl
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src\WinMemCleaner.App\WinMemCleaner.App.csproj'

if ($SignThumbprint -and -not $TimestampUrl) {
    throw '-SignThumbprint requires -TimestampUrl (an RFC 3161 timestamp server).'
}

if (-not $Version) {
    $xml = [xml](Get-Content -LiteralPath $project -Raw)
    $Version = ($xml.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1)
    if (-not $Version) {
        throw "No <Version> found in $project; pass -Version."
    }
}

$xmlProj = [xml](Get-Content -LiteralPath $project -Raw)
$company = ($xmlProj.Project.PropertyGroup.Company | Where-Object { $_ } | Select-Object -First 1)
$copyright = ($xmlProj.Project.PropertyGroup.Copyright | Where-Object { $_ } | Select-Object -First 1)
if (-not $company -or $company -eq 'WinMemCleaner' -or -not $copyright -or $copyright -match '\bWinMemCleaner$') {
    throw "Company/Copyright in $project are still placeholders; set real values before publishing."
}

if (-not $SkipVerify) {
    & (Join-Path $PSScriptRoot 'verify.ps1')
    if ($LASTEXITCODE -ne 0) {
        throw 'verify.ps1 failed; nothing was published.'
    }
}

$suffix = if ($SelfContained) { 'win-x64-sc' } else { 'win-x64' }
$name = "WinMemCleaner-$Version-$suffix"
$artifacts = Join-Path $root 'artifacts'
$outDir = Join-Path $artifacts $name
$zip = Join-Path $artifacts "$name.zip"

if ((Test-Path -LiteralPath $outDir) -or (Test-Path -LiteralPath $zip)) {
    throw "$name already exists under artifacts\. Move it to the Recycle Bin or pass a different -Version."
}

$publishArgs = @(
    'publish', $project, '-c', 'Release', '-r', 'win-x64',
    '--self-contained', $(if ($SelfContained) { 'true' } else { 'false' }),
    '-p:PublishSingleFile=true',
    '-p:PublishTrimmed=false',
    '-p:DebugType=none',
    '-p:SatelliteResourceLanguages=en',
    '-o', $outDir
)
if ($SelfContained) {
    $publishArgs += '-p:IncludeNativeLibrariesForSelfExtract=true'
}

Write-Host "==> dotnet publish ($suffix)" -ForegroundColor Cyan
dotnet @publishArgs
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed (exit code $LASTEXITCODE)"
}

$exe = Join-Path $outDir 'WinMemCleaner.exe'
if (-not (Test-Path -LiteralPath $exe)) {
    throw "Expected $exe was not produced."
}

if ($SignThumbprint) {
    $signtool = Get-Command signtool.exe -ErrorAction SilentlyContinue
    if (-not $signtool) {
        throw 'signtool.exe not found in PATH (install the Windows SDK or use a Developer prompt).'
    }

    Write-Host '==> signtool sign' -ForegroundColor Cyan
    & $signtool.Source sign /sha1 $SignThumbprint /fd SHA256 /tr $TimestampUrl /td SHA256 $exe
    if ($LASTEXITCODE -ne 0) {
        throw "signtool failed (exit code $LASTEXITCODE)"
    }

    & $signtool.Source verify /pa $exe
    if ($LASTEXITCODE -ne 0) {
        throw "signtool verify /pa failed (exit code $LASTEXITCODE)"
    }
}

foreach ($doc in 'LICENSE', 'THIRD-PARTY-NOTICES.md') {
    Copy-Item -LiteralPath (Join-Path $root $doc) -Destination $outDir
}

Compress-Archive -Path (Join-Path $outDir '*') -DestinationPath $zip

$setup = $null
if (-not $SkipInstaller) {
    $iscc = @(
        (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source,
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    ) | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
    if (-not $iscc) {
        throw 'Inno Setup 6 (ISCC.exe) not found; install it or pass -SkipInstaller.'
    }

    Write-Host '==> Inno Setup' -ForegroundColor Cyan
    & $iscc "/DMyVersion=$Version" "/DSourceDir=$outDir" "/DOutputDir=$artifacts" (Join-Path $root 'installer\WinMemCleaner.iss')
    if ($LASTEXITCODE -ne 0) {
        throw "ISCC failed (exit code $LASTEXITCODE)"
    }

    $setup = Join-Path $artifacts "WinMemCleaner-Setup-$Version.exe"
    if (-not (Test-Path -LiteralPath $setup)) {
        throw "Expected $setup was not produced."
    }

    if ($SignThumbprint) {
        & $signtool.Source sign /sha1 $SignThumbprint /fd SHA256 /tr $TimestampUrl /td SHA256 $setup
        if ($LASTEXITCODE -ne 0) {
            throw "signtool failed on installer (exit code $LASTEXITCODE)"
        }
    }
}

$lines = foreach ($file in @($zip, $exe, $setup) | Where-Object { $_ }) {
    $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $(Split-Path -Leaf $file)"
}
Set-Content -LiteralPath (Join-Path $artifacts "$name.SHA256SUMS.txt") -Value $lines -Encoding ascii

Write-Host "Done: $zip" -ForegroundColor Green
$lines | ForEach-Object { Write-Host $_ }
