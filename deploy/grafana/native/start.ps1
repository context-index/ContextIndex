# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
param([string]$Root = "$env:LOCALAPPDATA\ContextIndex-grafana")
$ErrorActionPreference = 'Stop'
$deployment = Split-Path $PSScriptRoot
$Root = [IO.Path]::GetFullPath($Root)
$null = New-Item -Force -ItemType Directory $Root
$lock = [IO.File]::Open("$Root/stack.lock", 'OpenOrCreate', 'ReadWrite', 'None')
$started = @()
$records = @()
function Start-ServiceProcess($name, $relativeExe, $arguments, $ready) {
    $exe = (Resolve-Path "$Root/packages/$relativeExe").Path
    $process = Start-Process -FilePath $exe -ArgumentList $arguments -WorkingDirectory $Root -WindowStyle Hidden -PassThru -RedirectStandardOutput "$Root/logs/$name.out" -RedirectStandardError "$Root/logs/$name.err"
    $script:started += $process
    $script:records += [pscustomobject]@{ id = $process.Id; path = $exe; ticks = $process.StartTime.ToUniversalTime().Ticks.ToString() }
    ConvertTo-Json -InputObject $script:records | Set-Content -LiteralPath "$Root/processes.json"
    $deadline = [DateTime]::UtcNow.AddSeconds(120)
    while ([DateTime]::UtcNow -lt $deadline) {
        if ($process.HasExited) { throw "$name exited with $($process.ExitCode). See $Root/logs/$name.err" }
        try {
            $null = Invoke-WebRequest -UseBasicParsing -TimeoutSec 3 -Uri "http://127.0.0.1:$ready"
            return
        } catch { Start-Sleep -Milliseconds 500 }
    }
    throw "$name did not become ready. See $Root/logs/$name.err"
}
try {
    if (Test-Path "$Root/processes.json") { throw "Run stop.ps1 for $Root before starting again." }
    foreach ($port in 19090,19310,19311,19320,19321,19322,19317,14317,14318,19333,18888,19300) {
        $probe = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, $port)
        try { $probe.Start() } finally { $probe.Stop() }
    }
    foreach ($folder in 'logs','data/prometheus','data/loki','data/tempo','data/grafana','provisioning/datasources','provisioning/dashboards','dashboards') {
        $null = New-Item -Force -ItemType Directory "$Root/$folder"
    }
    $ds = Get-Content -LiteralPath "$deployment/grafana/provisioning/datasources/datasources.yaml" -Raw
    $ds.Replace('prometheus:9090','127.0.0.1:19090').Replace('loki:3100','127.0.0.1:19310').Replace('tempo:3200','127.0.0.1:19320') | Set-Content "$Root/provisioning/datasources/datasources.yaml" -Encoding UTF8
    $provider = Get-Content -LiteralPath "$deployment/grafana/provisioning/dashboards/dashboards.yaml" -Raw
    $dashboardDir = ($Root -replace '\\','/') + '/dashboards'
    $provider.Replace('/var/lib/grafana/dashboards', ("'" + $dashboardDir.Replace("'","''") + "'")) | Set-Content "$Root/provisioning/dashboards/dashboards.yaml" -Encoding UTF8
    Copy-Item -LiteralPath "$deployment/contextindex-dashboard.json" -Destination "$Root/dashboards/contextindex-dashboard.json" -Force

    Start-ServiceProcess 'prometheus' 'prometheus-3.1.0/prometheus-3.1.0.windows-amd64/prometheus.exe' @("--config.file=`"$deployment/prometheus.yaml`"", '--web.listen-address=127.0.0.1:19090', '--web.enable-otlp-receiver', '--storage.tsdb.path=data/prometheus', '--storage.tsdb.retention.time=30d') '19090/-/ready'
    Start-ServiceProcess 'loki' 'loki-3.3.2/loki-windows-amd64.exe' @("-config.file=`"$PSScriptRoot/loki.yaml`"") '19310/ready'
    $previousJaeger = $env:JAEGER_DISABLED
    try {
        $env:JAEGER_DISABLED = 'true'
        Start-ServiceProcess 'tempo' 'tempo-2.6.1/tempo.exe' @("-config.file=`"$PSScriptRoot/tempo.yaml`"") '19320/ready'
    } finally { $env:JAEGER_DISABLED = $previousJaeger }
    Start-ServiceProcess 'collector' 'collector-0.116.1/otelcol-contrib.exe' @("--config=`"$PSScriptRoot/collector.yaml`"") '19333/'
    $grafanaHome = "$Root/packages/grafana-11.4.0/grafana-v11.4.0"
    Start-ServiceProcess 'grafana' 'grafana-11.4.0/grafana-v11.4.0/bin/grafana.exe' @('server', "--homepath=`"$grafanaHome`"", "--config=`"$PSScriptRoot/grafana.ini`"", "cfg:default.paths.data=`"$Root/data/grafana`"", "cfg:default.paths.logs=`"$Root/logs`"", "cfg:default.paths.provisioning=`"$Root/provisioning`"") '19300/api/health'
    Write-Output 'http://127.0.0.1:19300/d/contextindex-overview'
} catch {
    [array]::Reverse($started)
    foreach ($process in $started) { if (!$process.HasExited) { $process.Kill(); $process.WaitForExit() } }
    if ($started.Count) { Remove-Item -LiteralPath "$Root/processes.json" -ErrorAction SilentlyContinue }
    throw
} finally { $lock.Dispose() }