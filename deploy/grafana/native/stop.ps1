# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
param([string]$Root = "$env:LOCALAPPDATA\ContextIndex-grafana")
$ErrorActionPreference = 'Stop'
if (!(Test-Path -LiteralPath $Root)) { return }
$lock = [IO.File]::Open("$Root/stack.lock", 'OpenOrCreate', 'ReadWrite', 'None')
try {
    if (!(Test-Path "$Root/processes.json")) { return }
    $records = (Get-Content "$Root/processes.json" -Raw | ConvertFrom-Json) -as [array]
    [array]::Reverse($records)
    $packageDir = [IO.Path]::GetFullPath("$Root/packages") + '\'
    foreach ($record in $records) {
        $process = Get-Process -Id $record.id -ErrorAction SilentlyContinue
        if (!$process -or $process.StartTime.ToUniversalTime().Ticks.ToString() -ne $record.ticks) { continue }
        if (!$process.Path.StartsWith($packageDir, [StringComparison]::OrdinalIgnoreCase) -or $process.Path -ne $record.path) {
            throw "Unexpected executable for recorded process $($record.id)"
        }
        $process.Kill()
        $process.WaitForExit()
    }
    Remove-Item -LiteralPath "$Root/processes.json"
} finally { $lock.Dispose() }