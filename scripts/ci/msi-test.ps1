# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
# Helpers of .github/workflows/installer-msi.yml (dot-source them): run msiexec silently with a log, check an installed MSI.
$ErrorActionPreference = 'Stop'
$InstallRoot = Join-Path $env:ProgramFiles 'ContextIndex'

function Invoke-Msi([string]$Mode, [string]$Package, [string]$LogName, [int]$ExpectedExitCode = 0) {
    New-Item -ItemType Directory -Force msi-logs | Out-Null
    $log = Join-Path (Resolve-Path msi-logs) "$LogName.log"
    $process = Start-Process msiexec.exe -ArgumentList $Mode, "`"$((Resolve-Path $Package).Path)`"", '/qn', '/norestart', '/l*v', "`"$log`"" -Wait -PassThru
    if ($process.ExitCode -ne $ExpectedExitCode) {
        Select-String -Path $log -Pattern 'Return value 3|Error \d{4}|CustomAction .* returned' | Select-Object -First 20 | ForEach-Object Line
        throw "msiexec $Mode $Package ended with exit code $($process.ExitCode), expected $ExpectedExitCode (log: $log)"
    }
    Write-Host "msiexec $Mode ${Package}: exit code $($process.ExitCode) as expected"
    $log
}

function Get-ArpEntries {
    Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue |
        Where-Object { $_.PSObject.Properties['DisplayName'] -and $_.DisplayName -eq 'ContextIndex' }
}

function Assert-Installed([string]$ExpectedCliVersion) {
    # Layout: the archive contents plus the marker next to VERSION.
    foreach ($file in 'web\ContextIndex.Web.exe', 'cli\contextindex.exe', 'VERSION', 'LICENSE.md') {
        if (-not (Test-Path (Join-Path $InstallRoot $file))) { throw "$InstallRoot\$file is missing" }
    }
    $marker = (Get-Content -Raw (Join-Path $InstallRoot 'install-source')).Trim()
    if ($marker -ne 'msi') { throw "install-source contains '$marker', expected 'msi'" }

    # The service: registered by "contextindex service install" for the installed web host, running.
    $service = Get-Service ContextIndex
    $service.WaitForStatus('Running', [TimeSpan]::FromSeconds(60))
    $image = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Services\ContextIndex').ImagePath
    if ($image -notlike "*$InstallRoot\web\ContextIndex.Web.exe*") { throw "the service runs $image" }
    & (Join-Path $InstallRoot 'cli\contextindex.exe') service status
    if ($LASTEXITCODE -ne 0) { throw "contextindex service status: exit code $LASTEXITCODE" }

    # The web host answers on its default address.
    $deadline = (Get-Date).AddMinutes(3)
    while ($true) {
        try {
            $response = Invoke-WebRequest -Uri 'http://127.0.0.1:5184/health' -UseBasicParsing -TimeoutSec 10
            if ($response.StatusCode -eq 200) { Write-Host "health: $($response.Content)"; break }
        }
        catch { if ((Get-Date) -gt $deadline) { throw "http://127.0.0.1:5184/health did not answer: $_" } }
        Start-Sleep -Seconds 3
    }

    # A new shell (its PATH as a new logon gets it: machine + user) finds the CLI of this installation.
    $saved = $env:Path
    try {
        $env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('Path', 'User')
        $output = @(pwsh -NoProfile -Command '(Get-Command contextindex).Source; contextindex --version')
    }
    finally { $env:Path = $saved }
    if ($output[0] -ne (Join-Path $InstallRoot 'cli\contextindex.exe')) { throw "contextindex on PATH is $($output[0])" }
    if ($output[-1] -ne $ExpectedCliVersion) { throw "contextindex --version printed $($output[-1]), expected $ExpectedCliVersion" }
    Write-Host "contextindex on PATH: $($output[0]) $($output[-1])"
}
