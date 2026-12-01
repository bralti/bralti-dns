[CmdletBinding()]
param(
    [Parameter(Mandatory = $false)]
    [ValidateRange(1, 3600)]
    [int]$Seconds = 60,

    [Parameter(Mandatory = $false)]
    [ValidateSet("auto", "service-only", "tray-and-service", "permanent-off")]
    [string]$Scenario = "auto",

    [Parameter(Mandatory = $false)]
    [string]$JsonOut = ""
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$TargetNames = @("BraltiDnsService", "BraltiDNS", "goodbyedpi")
$LogicalCpuCount = [Math]::Max(1, [Environment]::ProcessorCount)

function Get-Percentile {
    param(
        [double[]]$Values,
        [double]$Percentile
    )

    if (-not $Values -or $Values.Count -eq 0) {
        return 0.0
    }

    $sorted = $Values | Sort-Object
    if ($sorted.Count -eq 1) {
        return [double]$sorted[0]
    }

    $rank = ($Percentile / 100.0) * ($sorted.Count - 1)
    $lowerIndex = [int][Math]::Floor($rank)
    $upperIndex = [int][Math]::Ceiling($rank)
    $fraction = $rank - $lowerIndex

    if ($lowerIndex -eq $upperIndex) {
        return [double]$sorted[$lowerIndex]
    }

    return [double]$sorted[$lowerIndex] + ($fraction * ([double]$sorted[$upperIndex] - [double]$sorted[$lowerIndex]))
}

function Get-SummaryStats {
    param(
        [double[]]$Values
    )

    if (-not $Values -or $Values.Count -eq 0) {
        return [PSCustomObject]@{
            Median = 0.0
            P95 = 0.0
            Max = 0.0
        }
    }

    $maxVal = ($Values | Measure-Object -Maximum).Maximum
    return [PSCustomObject]@{
        Median = [Math]::Round((Get-Percentile -Values $Values -Percentile 50.0), 2)
        P95 = [Math]::Round((Get-Percentile -Values $Values -Percentile 95.0), 2)
        Max = [Math]::Round([double]$maxVal, 2)
    }
}

function Get-TargetProcessesSnapshot {
    $procs = Get-Process -Name $TargetNames -ErrorAction SilentlyContinue
    $map = @{}
    foreach ($p in $procs) {
        $map[$p.Id] = $p
    }
    return $map
}

function Get-PerfMetricsForPids {
    param(
        [int[]]$Pids
    )

    $result = @{}
    if (-not $Pids -or $Pids.Count -eq 0) {
        return $result
    }

    $filterParts = @()
    foreach ($procId in $Pids) {
        $filterParts += "IDProcess = $procId"
    }
    $filter = $filterParts -join " OR "

    $perfProcs = Get-CimInstance -ClassName Win32_PerfFormattedData_PerfProc_Process -Filter $filter -ErrorAction SilentlyContinue
    foreach ($row in $perfProcs) {
        $procId = [int]$row.IDProcess
        $result[$procId] = [PSCustomObject]@{
            PrivateWsBytes = [double]$row.WorkingSetPrivate
            TotalWsBytes = [double]$row.WorkingSet
            GpuPct = 0.0
        }
    }

    $gpuFilterParts = @()
    foreach ($procId in $Pids) {
        $gpuFilterParts += "Name LIKE 'pid_${procId}_%'"
    }
    $gpuFilter = $gpuFilterParts -join " OR "

    $gpuRows = Get-CimInstance -ClassName Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine -Filter $gpuFilter -ErrorAction SilentlyContinue
    foreach ($g in $gpuRows) {
        if ($g.Name -match '^pid_(\d+)_') {
            $gpuPid = [int]$Matches[1]
            if ($result.ContainsKey($gpuPid)) {
                $util = 0.0
                if ($null -ne $g.UtilizationPercentage) {
                    $util = [double]$g.UtilizationPercentage
                }
                if ($util -gt $result[$gpuPid].GpuPct) {
                    $result[$gpuPid].GpuPct = $util
                }
            }
        }
    }

    return $result
}

$prevTimes = @{}
$prevSampleTimestamp = [DateTime]::UtcNow
$initialProcs = Get-TargetProcessesSnapshot
foreach ($entry in $initialProcs.GetEnumerator()) {
    try {
        $prevTimes[$entry.Key] = $entry.Value.TotalProcessorTime.TotalMilliseconds
    } catch {
        $prevTimes[$entry.Key] = 0.0
    }
}

$perProcessSamples = @{}
foreach ($name in $TargetNames) {
    $perProcessSamples[$name] = [PSCustomObject]@{
        PrivateWsMB = New-Object System.Collections.Generic.List[double]
        TotalWsMB = New-Object System.Collections.Generic.List[double]
        CpuPct = New-Object System.Collections.Generic.List[double]
        GpuPct = New-Object System.Collections.Generic.List[double]
        SeenRunning = $false
    }
}

$combinedPrivateWs = New-Object System.Collections.Generic.List[double]
$combinedTotalWs = New-Object System.Collections.Generic.List[double]
$combinedCpuPct = New-Object System.Collections.Generic.List[double]
$uiGpuMaxSamples = New-Object System.Collections.Generic.List[double]

Write-Host ("Sampling BraltiDNS processes for {0}s at 1 Hz..." -f $Seconds)

for ($sec = 1; $sec -le $Seconds; $sec++) {
    Start-Sleep -Milliseconds 1000
    $nowUtc = [DateTime]::UtcNow
    $elapsedMs = [Math]::Max(1.0, ($nowUtc - $prevSampleTimestamp).TotalMilliseconds)
    $prevSampleTimestamp = $nowUtc

    $snapshot = Get-TargetProcessesSnapshot
    $activePids = @()
    foreach ($procId in $snapshot.Keys) {
        $activePids += [int]$procId
    }

    $perfMap = Get-PerfMetricsForPids -Pids $activePids

    $sampleBuckets = @{}
    foreach ($name in $TargetNames) {
        $sampleBuckets[$name] = [PSCustomObject]@{
            PrivateWsMB = 0.0
            TotalWsMB = 0.0
            CpuPct = 0.0
            GpuPct = 0.0
            Active = $false
        }
    }

    $nextPrevTimes = @{}
    foreach ($entry in $snapshot.GetEnumerator()) {
        $procId = [int]$entry.Key
        $proc = $entry.Value
        $procName = $proc.ProcessName

        $matchedName = $null
        foreach ($target in $TargetNames) {
            if ([string]::Equals($procName, $target, [StringComparison]::OrdinalIgnoreCase)) {
                $matchedName = $target
                break
            }
        }
        if (-not $matchedName) {
            continue
        }

        $cpuMs = 0.0
        $cpuDeltaPct = 0.0
        try {
            $cpuMs = $proc.TotalProcessorTime.TotalMilliseconds
            if ($prevTimes.ContainsKey($procId)) {
                $deltaMs = [Math]::Max(0.0, $cpuMs - $prevTimes[$procId])
                $cpuDeltaPct = ($deltaMs / ($elapsedMs * $LogicalCpuCount)) * 100.0
            }
        } catch {
            $cpuDeltaPct = 0.0
        }
        $nextPrevTimes[$procId] = $cpuMs

        $privMB = 0.0
        $totMB = 0.0
        $gpuPct = 0.0
        if ($perfMap.ContainsKey($procId)) {
            $perf = $perfMap[$procId]
            $privMB = $perf.PrivateWsBytes / 1MB
            $totMB = $perf.TotalWsBytes / 1MB
            $gpuPct = $perf.GpuPct
        } else {
            try {
                $totMB = $proc.WorkingSet64 / 1MB
                $privMB = $proc.PrivateMemorySize64 / 1MB
            } catch {
            }
        }

        $bucket = $sampleBuckets[$matchedName]
        $bucket.Active = $true
        $bucket.PrivateWsMB += $privMB
        $bucket.TotalWsMB += $totMB
        $bucket.CpuPct += $cpuDeltaPct
        if ($gpuPct -gt $bucket.GpuPct) {
            $bucket.GpuPct = $gpuPct
        }
    }

    $prevTimes = $nextPrevTimes

    $sumPriv = 0.0
    $sumTot = 0.0
    $sumCpu = 0.0

    foreach ($name in $TargetNames) {
        $b = $sampleBuckets[$name]
        $store = $perProcessSamples[$name]
        if ($b.Active) {
            $store.SeenRunning = $true
        }
        $store.PrivateWsMB.Add($b.PrivateWsMB)
        $store.TotalWsMB.Add($b.TotalWsMB)
        $store.CpuPct.Add($b.CpuPct)
        $store.GpuPct.Add($b.GpuPct)

        $sumPriv += $b.PrivateWsMB
        $sumTot += $b.TotalWsMB
        $sumCpu += $b.CpuPct
    }

    $combinedPrivateWs.Add($sumPriv)
    $combinedTotalWs.Add($sumTot)
    $combinedCpuPct.Add($sumCpu)
    $uiGpuMaxSamples.Add($sampleBuckets["BraltiDNS"].GpuPct)
}

$serviceObj = Get-Service -Name "BraltiDnsService" -ErrorAction SilentlyContinue
$serviceState = if ($serviceObj) { $serviceObj.Status.ToString() } else { "NotInstalled" }

$resolvedScenario = $Scenario
if ($resolvedScenario -eq "auto") {
    $svcSeen = $perProcessSamples["BraltiDnsService"].SeenRunning
    $uiSeen = $perProcessSamples["BraltiDNS"].SeenRunning
    if ($svcSeen -and $uiSeen) {
        $resolvedScenario = "tray-and-service"
    } elseif ($svcSeen) {
        $resolvedScenario = "service-only"
    } else {
        $resolvedScenario = "permanent-off"
    }
}

$combinedPrivStats = Get-SummaryStats -Values $combinedPrivateWs.ToArray()
$combinedTotStats = Get-SummaryStats -Values $combinedTotalWs.ToArray()
$combinedCpuStats = Get-SummaryStats -Values $combinedCpuPct.ToArray()
$uiGpuStats = Get-SummaryStats -Values $uiGpuMaxSamples.ToArray()

$passed = $true
$failureReasons = New-Object System.Collections.Generic.List[string]

switch ($resolvedScenario) {
    "service-only" {
        if (-not $perProcessSamples["BraltiDnsService"].SeenRunning) {
            $passed = $false
            $failureReasons.Add("BraltiDnsService was not running during service-only sampling")
        }
        if ($combinedPrivStats.P95 -gt 25.0) {
            $passed = $false
            $failureReasons.Add(("Combined PrivateWS p95 {0} MB exceeds 25.0 MB budget" -f $combinedPrivStats.P95))
        }
        if ($combinedCpuStats.P95 -gt 0.5) {
            $passed = $false
            $failureReasons.Add(("Combined CPU p95 {0}% exceeds 0.5% budget" -f $combinedCpuStats.P95))
        }
    }
    "tray-and-service" {
        if (-not $perProcessSamples["BraltiDnsService"].SeenRunning) {
            $passed = $false
            $failureReasons.Add("BraltiDnsService was not running during tray-and-service sampling")
        }
        if (-not $perProcessSamples["BraltiDNS"].SeenRunning) {
            $passed = $false
            $failureReasons.Add("BraltiDNS UI/tray was not running during tray-and-service sampling")
        }
        if ($combinedPrivStats.P95 -gt 60.0) {
            $passed = $false
            $failureReasons.Add(("Combined PrivateWS p95 {0} MB exceeds 60.0 MB budget" -f $combinedPrivStats.P95))
        }
        if ($combinedCpuStats.P95 -gt 1.0) {
            $passed = $false
            $failureReasons.Add(("Combined CPU p95 {0}% exceeds 1.0% budget" -f $combinedCpuStats.P95))
        }
        if ($uiGpuStats.Max -gt 0.0) {
            $passed = $false
            $failureReasons.Add(("BraltiDNS UI GPU max {0}% exceeds 0.0% budget (FF-1)" -f $uiGpuStats.Max))
        }
    }
    "permanent-off" {
        if ($serviceState -eq "Running") {
            $passed = $false
            $failureReasons.Add("BraltiDnsService is Running in permanent-off scenario (expected Stopped/0 MB)")
        }
        if ($perProcessSamples["goodbyedpi"].SeenRunning) {
            $passed = $false
            $failureReasons.Add("goodbyedpi process is active in permanent-off scenario")
        }
    }
}

$perProcessReport = @()
foreach ($name in $TargetNames) {
    $store = $perProcessSamples[$name]
    $privS = Get-SummaryStats -Values $store.PrivateWsMB.ToArray()
    $totS = Get-SummaryStats -Values $store.TotalWsMB.ToArray()
    $cpuS = Get-SummaryStats -Values $store.CpuPct.ToArray()
    $gpuS = Get-SummaryStats -Values $store.GpuPct.ToArray()

    $perProcessReport += [PSCustomObject]@{
        Process = $name
        Running = $store.SeenRunning
        PrivateWS_Median_MB = $privS.Median
        PrivateWS_P95_MB = $privS.P95
        PrivateWS_Max_MB = $privS.Max
        TotalWS_P95_MB = $totS.P95
        CPU_Median_Pct = $cpuS.Median
        CPU_P95_Pct = $cpuS.P95
        CPU_Max_Pct = $cpuS.Max
        GPU_Max_Pct = $gpuS.Max
    }
}

Write-Host ""
Write-Host ("=== BraltiDNS Footprint Report (FF-2) ===")
Write-Host ("Scenario         : {0} (requested: {1})" -f $resolvedScenario, $Scenario)
Write-Host ("Duration         : {0} s" -f $Seconds)
Write-Host ("Service Status   : {0}" -f $serviceState)
Write-Host ""

Write-Host (($perProcessReport | Format-Table -AutoSize | Out-String -Width 220).TrimEnd())

Write-Host ("Combined PrivateWS (MB) -> Median: {0} | P95: {1} | Max: {2}" -f $combinedPrivStats.Median, $combinedPrivStats.P95, $combinedPrivStats.Max)
Write-Host ("Combined TotalWS   (MB) -> Median: {0} | P95: {1} | Max: {2}" -f $combinedTotStats.Median, $combinedTotStats.P95, $combinedTotStats.Max)
Write-Host ("Combined CPU       (%)  -> Median: {0} | P95: {1} | Max: {2}" -f $combinedCpuStats.Median, $combinedCpuStats.P95, $combinedCpuStats.Max)
Write-Host ("BraltiDNS UI GPU   (%)  -> Max: {0}" -f $uiGpuStats.Max)
Write-Host ""

$verdict = if ($passed) { "PASS" } else { "FAIL" }
Write-Host ("FF-2 Verdict: {0}" -f $verdict)
if (-not $passed) {
    foreach ($reason in $failureReasons) {
        Write-Host (" - {0}" -f $reason)
    }
}

if (-not [string]::IsNullOrWhiteSpace($JsonOut)) {
    $payload = [PSCustomObject]@{
        Scenario = $resolvedScenario
        Seconds = $Seconds
        ServiceState = $serviceState
        Verdict = $verdict
        FailureReasons = $failureReasons
        CombinedPrivateWsMB = $combinedPrivStats
        CombinedTotalWsMB = $combinedTotStats
        CombinedCpuPct = $combinedCpuStats
        UiGpuMaxPct = $uiGpuStats.Max
        Processes = $perProcessReport
    }
    $payload | ConvertTo-Json -Depth 5 | Set-Content -Path $JsonOut -Encoding UTF8
}

if ($passed) {
    exit 0
} else {
    exit 1
}
