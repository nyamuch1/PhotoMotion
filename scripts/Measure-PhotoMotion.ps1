[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateRange(1, 2147483647)][int]$ProcessId,
    [ValidateRange(1, 10080)][int]$Minutes = 1440,
    [ValidateRange(1, 3600)][int]$IntervalSeconds = 60,
    [string]$OutputDirectory = (Join-Path $env:LOCALAPPDATA 'PhotoMotion Wallpaper\Measurements')
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$initial = Get-Process -Id $ProcessId
if ($initial.ProcessName -notin @('PhotoMotion', 'PhotoMotion.P0')) { throw 'Select the PID of PhotoMotion.' }
$processStart = $initial.StartTime.ToUniversalTime()
$initial.Dispose()

if (-not ('PhotoMotionPerformance.Native' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
namespace PhotoMotionPerformance {
    public static class Native {
        [DllImport("user32.dll")]
        public static extern uint GetGuiResources(IntPtr process, uint flags);
    }
}
'@
}

[void](New-Item -ItemType Directory -Path $OutputDirectory -Force)
$runId = [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss') + "-$ProcessId-" + [Guid]::NewGuid().ToString('N').Substring(0, 6)
$csv = Join-Path $OutputDirectory "$runId.csv"
$summary = Join-Path $OutputDirectory "$runId.json"
$clock = [Diagnostics.Stopwatch]::StartNew()
$count = 0
$logicalProcessors = [Environment]::ProcessorCount
$previousCpu = $null
$previousElapsedMs = 0.0
$first = $null
$last = $null
$peakPrivate = 0L
$peakGdi = 0
$maxGapSeconds = 0.0
$reason = 'interrupted'
$started = [DateTime]::UtcNow
$end = [TimeSpan]::FromMinutes($Minutes).TotalMilliseconds
$next = 0.0
Write-Host "Measuring PID $ProcessId for $Minutes minute(s). CSV: $csv"

try {
    while ($true) {
        $process = Get-Process -Id $ProcessId -ErrorAction SilentlyContinue
        if ($null -eq $process) {
            $reason = 'process_exited'
            break
        }

        try {
            if ($process.StartTime.ToUniversalTime() -ne $processStart) {
                $reason = 'pid_reused'
                break
            }
            $elapsedMs = $clock.Elapsed.TotalMilliseconds
            $cpuMs = $process.TotalProcessorTime.TotalMilliseconds
            $cpuPercent = $null
            if ($null -ne $previousCpu -and $elapsedMs -gt $previousElapsedMs) {
                $maxGapSeconds = [Math]::Max($maxGapSeconds, ($elapsedMs - $previousElapsedMs) / 1000)
                $cpuPercent = [Math]::Round(
                    100 * ($cpuMs - $previousCpu) / ($elapsedMs - $previousElapsedMs) / $logicalProcessors, 2)
            }
            $gdi = $null
            $user = $null
            try {
                $gdi = [PhotoMotionPerformance.Native]::GetGuiResources($process.Handle, 0)
                $user = [PhotoMotionPerformance.Native]::GetGuiResources($process.Handle, 1)
            } catch {
                # Some logon contexts cannot open GUI process counters.
            }
            $sample = [PSCustomObject]@{
                Utc = [DateTime]::UtcNow.ToString('o')
                ElapsedSeconds = [Math]::Round($elapsedMs / 1000, 3)
                CpuPercentOfMachine = $cpuPercent
                PrivateBytes = $process.PrivateMemorySize64
                WorkingSetBytes = $process.WorkingSet64
                Handles = $process.HandleCount
                Threads = $process.Threads.Count
                GdiHandles = $gdi
                UserHandles = $user
            }
        } catch {
            $process.Refresh()
            if ($process.HasExited) {
                $reason = 'process_exited'
                break
            }
            throw
        } finally {
            $process.Dispose()
        }

        $sample | Export-Csv -LiteralPath $csv -Append -NoTypeInformation -Encoding UTF8
        if ($null -eq $first) { $first = $sample }
        $last = $sample
        $count++
        $peakPrivate = [Math]::Max($peakPrivate, $sample.PrivateBytes)
        if ($null -ne $gdi) { $peakGdi = [Math]::Max([long]$peakGdi, [long]$gdi) }
        $previousCpu = $cpuMs
        $previousElapsedMs = $elapsedMs

        if ($elapsedMs -ge $end) {
            $reason = 'duration_completed'
            break
        }

        $next = [Math]::Min($end, [Math]::Max($next + $IntervalSeconds * 1000.0, $elapsedMs + 1))
        $sleepMs = [int][Math]::Max(1, [Math]::Ceiling($next - $clock.Elapsed.TotalMilliseconds))
        Start-Sleep -Milliseconds $sleepMs
    }
} finally {
    [ordered]@{
        outcome = $reason
        processId = $ProcessId
        processStartUtc = $processStart.ToString('o')
        startedUtc = $started.ToString('o')
        requestedMinutes = $Minutes
        elapsedSeconds = [Math]::Round($clock.Elapsed.TotalSeconds, 3)
        samples = $count
        maxSamplingGapSeconds = [Math]::Round($maxGapSeconds, 3)
        logicalProcessors = $logicalProcessors
        osVersion = [Environment]::OSVersion.VersionString
        peakPrivateBytes = $peakPrivate
        peakGdiHandles = $peakGdi
        firstSample = $first
        lastSample = $last
        csv = $csv
    } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $summary -Encoding UTF8
    Write-Host "Summary: $summary"
}

if ($reason -ne 'duration_completed') { throw "Measurement ended early: $reason." }
