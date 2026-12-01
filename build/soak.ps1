<#
.SYNOPSIS
  Soak test: runs the app for hours and records CPU, memory, handles and threads, to catch leaks.

.DESCRIPTION
  Starts artifacts\layout\QuickAudioSwitcher.exe with isolated test settings (your real settings
  are never touched), samples the process every -IntervalSeconds, writes a CSV and prints a verdict:
  a steady climb in handles or private memory over the run is a leak.

  Run it overnight:   .\build\soak.ps1 -DurationMinutes 480
  Quick check:        .\build\soak.ps1 -DurationMinutes 10 -IntervalSeconds 15

.NOTES
  The first 3 minutes are skipped in the trend (start-up allocations and JIT settle in that time).
#>
[CmdletBinding()]
param(
    [int]$DurationMinutes = 480,
    [int]$IntervalSeconds = 60,
    [int]$SettleMinutes = 3,
    [double]$MaxHandleGrowthPerHour = 5,
    [double]$MaxPrivateGrowthMBPerHour = 5,
    [string]$BinaryPath,
    [string]$OutputDirectory,
    [switch]$KeepAwake,
    [switch]$EnableLocalApi,
    [switch]$SimulateTraffic
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exe = if ($BinaryPath) { (Resolve-Path -LiteralPath $BinaryPath).Path } else {
    Join-Path $root "artifacts\layout\QuickAudioSwitcher.exe"
}
if (-not (Test-Path $exe)) { throw "Build the package first: build\package.ps1 ($exe is missing)" }

if (-not $OutputDirectory) { $OutputDirectory = Join-Path $root "artifacts" }
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$csv = Join-Path $OutputDirectory ("soak_{0:yyyyMMdd_HHmmss}.csv" -f (Get-Date))

if (Get-Process QuickAudioSwitcher -ErrorAction SilentlyContinue) {
    throw "Close the active Quick Audio Switcher instance before starting the soak."
}
$config = [IO.Path]::ChangeExtension($csv, ".config")
New-Item -ItemType Directory -Force -Path $config | Out-Null
$settingsMap = [ordered]@{
    General = [ordered]@{
        HasCompletedOnboarding = $true
        StartWithWindows = $false
        StartMinimized = $true
        AutoCheckUpdates = $false
    }
}
if ($EnableLocalApi) {
    $settingsMap["IsLocalApiEnabled"] = $true
    $settingsMap["LocalApiPort"] = 49152
    $settingsMap["LocalApiToken"] = "soak_test_token_1234567890abcdef"
}
$settingsMap | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $config "settings.json")
$previousConfig = $env:QAS_TEST_CONFIG_DIRECTORY
$previousLog = $env:QAS_TEST_LOG_PATH
$previousLicense = $env:QAS_DEV_LICENSE
$env:QAS_TEST_CONFIG_DIRECTORY = $config
$env:QAS_TEST_LOG_PATH = [IO.Path]::ChangeExtension($csv, ".log")
$env:QAS_DEV_LICENSE = 'pro'
try {
    $p = Start-Process $exe -ArgumentList "--minimized" -PassThru -WindowStyle Hidden
} finally {
    $env:QAS_TEST_CONFIG_DIRECTORY = $previousConfig
    $env:QAS_TEST_LOG_PATH = $previousLog
    $env:QAS_DEV_LICENSE = $previousLicense
}
"pid $($p.Id) started; sampling every ${IntervalSeconds}s for ${DurationMinutes} min -> $csv"

$trafficJob = $null
if ($SimulateTraffic -and $EnableLocalApi) {
    $trafficJob = Start-Job -ScriptBlock {
        param($port, $token)
        Start-Sleep -Seconds 5
        $headers = @{ "Authorization" = "Bearer $token" }
        $urlStatus = "http://127.0.0.1:$port/api/v1/status"
        $urlSessions = "http://127.0.0.1:$port/api/v1/sessions"
        while ($true) {
            try {
                Invoke-RestMethod -Uri $urlStatus -Headers $headers -TimeoutSec 3 -ErrorAction SilentlyContinue | Out-Null
                Invoke-RestMethod -Uri $urlSessions -Headers $headers -TimeoutSec 3 -ErrorAction SilentlyContinue | Out-Null
            } catch { }
            Start-Sleep -Seconds 5
        }
    } -ArgumentList 49152, "soak_test_token_1234567890abcdef"
}

$rows = New-Object System.Collections.Generic.List[object]
$start = Get-Date
$lastCpu = 0.0
$lastSample = $start
try {
    if ($KeepAwake) {
        Add-Type -TypeDefinition 'using System.Runtime.InteropServices; public static class QasSoakPower { [DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint flags); }'
        if ([QasSoakPower]::SetThreadExecutionState(2147483649) -eq 0) { throw "Could not request idle sleep prevention." }
    }
    while (((Get-Date) - $start).TotalMinutes -lt $DurationMinutes) {
        Start-Sleep $IntervalSeconds
        $sampleTime = Get-Date
        if ($p.HasExited) {
            $exitTime = $p.ExitTime
            $exitCode = '0x{0:X8}' -f $p.ExitCode
            $eventPath = [IO.Path]::ChangeExtension($csv, '.exit-events.txt')
            foreach ($logName in 'System', 'Application') {
                Get-WinEvent -FilterHashtable @{LogName=$logName; StartTime=$exitTime.AddMinutes(-2); EndTime=$sampleTime} -ErrorAction SilentlyContinue |
                    Where-Object { $_.Id -in 1, 42, 107, 187, 1000, 1001, 1002, 1026, 1074, 6005, 6006 } |
                    Format-List TimeCreated, Id, ProviderName, Message | Out-File -LiteralPath $eventPath -Append
            }
            throw "App PID $($p.Id) exited at $($exitTime.ToString('o')) with code $exitCode. Events: $eventPath"
        }
        $p.Refresh()
        $cpu = $p.CPU
        $row = [pscustomobject]@{
            Minute     = [math]::Round(($sampleTime - $start).TotalMinutes, 1)
            CpuPercent = [math]::Round(($cpu - $lastCpu) / ($sampleTime - $lastSample).TotalSeconds * 100, 2)
            WorkingMB  = [math]::Round($p.WorkingSet64 / 1MB, 1)
            PrivateMB  = [math]::Round($p.PrivateMemorySize64 / 1MB, 1)
            Handles    = $p.HandleCount
            Threads    = $p.Threads.Count
        }
        $lastCpu = $cpu
        $lastSample = $sampleTime
        $rows.Add($row)
        $row | Export-Csv $csv -NoTypeInformation -Append
    }
}
finally {
    if ($trafficJob) { Stop-Job $trafficJob -ErrorAction SilentlyContinue; Remove-Job $trafficJob -Force -ErrorAction SilentlyContinue }
    if ($KeepAwake -and ('QasSoakPower' -as [type])) { [void][QasSoakPower]::SetThreadExecutionState(2147483648) }
    if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force }
}

# Least-squares slope (units per hour) of a column over the settled part of the run.
function Get-Slope($data, $column) {
    $pts = $data | Where-Object { $_.Minute -ge $SettleMinutes }
    if ($pts.Count -lt 3) { return $null }
    $n = $pts.Count
    $sx = ($pts | Measure-Object Minute -Sum).Sum
    $sy = ($pts | Measure-Object $column -Sum).Sum
    $sxx = ($pts | ForEach-Object { $_.Minute * $_.Minute } | Measure-Object -Sum).Sum
    $sxy = ($pts | ForEach-Object { $_.Minute * $_.$column } | Measure-Object -Sum).Sum
    $den = $n * $sxx - $sx * $sx
    if ($den -eq 0) { return 0 }
    return (($n * $sxy - $sx * $sy) / $den) * 60
}

$settled = $rows | Where-Object { $_.Minute -ge $SettleMinutes }
if ($settled.Count -lt 3) { "Too few samples to judge (run longer than $SettleMinutes minutes)."; return }
$handleSlope  = Get-Slope $rows 'Handles'
$privateSlope = Get-Slope $rows 'PrivateMB'
$cpuAvg = ($settled | Measure-Object CpuPercent -Average).Average

""
"samples: $($rows.Count)   settled: $($settled.Count)"
"CPU (avg, settled)   : {0:N2}% of one core" -f $cpuAvg
"Working set          : {0} -> {1} MB   (max {2})" -f $settled[0].WorkingMB, $settled[-1].WorkingMB, ($settled | Measure-Object WorkingMB -Maximum).Maximum
"Private memory       : {0} -> {1} MB   trend {2:+0.0;-0.0} MB/hour" -f $settled[0].PrivateMB, $settled[-1].PrivateMB, $privateSlope
"Handles              : {0} -> {1}      trend {2:+0.0;-0.0} /hour" -f $settled[0].Handles, $settled[-1].Handles, $handleSlope
"Threads              : {0} -> {1}" -f $settled[0].Threads, $settled[-1].Threads

# A trend extrapolated from a few minutes is noise (allocations still settling), so no verdict on short runs.
$span = $settled[-1].Minute - $settled[0].Minute
$minSpan = [math]::Min(25, [int]($DurationMinutes - $SettleMinutes - 1))
if ($span -lt $minSpan) {
    "VERDICT: run too short to judge ($([int]$span) settled minutes; need at least $minSpan, ideally 480). CSV: $csv"
    return
}

$leak = ($handleSlope -gt $MaxHandleGrowthPerHour) -or ($privateSlope -gt $MaxPrivateGrowthMBPerHour)
if ($leak) { "VERDICT: possible leak (limits: $MaxHandleGrowthPerHour handles/h, $MaxPrivateGrowthMBPerHour MB/h). See $csv"; exit 2 }
else { "VERDICT: no leak trend within the limits. CSV: $csv" }
