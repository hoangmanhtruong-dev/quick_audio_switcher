<#
.SYNOPSIS
  Soak test: runs the app for hours and records CPU, memory, handles and threads, to catch leaks.

.DESCRIPTION
  Starts artifacts\layout\QuickAudioSwitcher.exe with a throw-away LOCALAPPDATA (default settings; your real settings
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
    [double]$MaxPrivateGrowthMBPerHour = 5
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root "artifacts\layout\QuickAudioSwitcher.exe"
if (-not (Test-Path $exe)) { throw "Build the package first: build\package.ps1 ($exe is missing)" }

$tmp = Join-Path $env:TEMP ("qas_soak_" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force "$tmp\QuickAudioSwitcher\Config" | Out-Null
$csv = Join-Path $root ("artifacts\soak_{0:yyyyMMdd_HHmmss}.csv" -f (Get-Date))

Get-Process QuickAudioSwitcher -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep 1
$env:LOCALAPPDATA = $tmp
$env:QAS_DEV_LICENSE = 'pro'
$p = Start-Process $exe -ArgumentList "--minimized" -PassThru
"pid $($p.Id) started; sampling every ${IntervalSeconds}s for ${DurationMinutes} min -> $csv"

$rows = New-Object System.Collections.Generic.List[object]
$start = Get-Date
$lastCpu = 0.0
try {
    while (((Get-Date) - $start).TotalMinutes -lt $DurationMinutes) {
        Start-Sleep $IntervalSeconds
        if ($p.HasExited) { throw "The app exited after $([int]((Get-Date) - $start).TotalMinutes) minutes (crash?)" }
        $p.Refresh()
        $cpu = $p.CPU
        $row = [pscustomobject]@{
            Minute     = [math]::Round(((Get-Date) - $start).TotalMinutes, 1)
            CpuPercent = [math]::Round(($cpu - $lastCpu) / $IntervalSeconds * 100, 2)
            WorkingMB  = [math]::Round($p.WorkingSet64 / 1MB, 1)
            PrivateMB  = [math]::Round($p.PrivateMemorySize64 / 1MB, 1)
            Handles    = $p.HandleCount
            Threads    = $p.Threads.Count
        }
        $lastCpu = $cpu
        $rows.Add($row)
        $row | Export-Csv $csv -NoTypeInformation -Append
    }
}
finally {
    if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force }
    Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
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
if ($span -lt 30) {
    "VERDICT: run too short to judge ($([int]$span) settled minutes; need at least 30, ideally 480). CSV: $csv"
    return
}

$leak = ($handleSlope -gt $MaxHandleGrowthPerHour) -or ($privateSlope -gt $MaxPrivateGrowthMBPerHour)
if ($leak) { "VERDICT: possible leak (limits: $MaxHandleGrowthPerHour handles/h, $MaxPrivateGrowthMBPerHour MB/h). See $csv"; exit 2 }
else { "VERDICT: no leak trend within the limits. CSV: $csv" }
