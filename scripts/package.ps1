# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
# Creates a clean source ZIP of the committed tree (no build output, databases, models or local files).
# Usage: pwsh ./scripts/package.ps1 [-Output ContextIndex.zip]
param([string]$Output = "ContextIndex-$(Get-Date -Format yyyyMMdd).zip")
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
if (git status --porcelain) { Write-Warning 'The working tree has uncommitted changes; only committed files are packaged.' }

# Refuse to package secrets or runtime data that were committed by mistake.
$forbidden = git ls-files | Where-Object {
    $_ -match '(^|/)\.data/' -or $_ -match '(^|/)keys/key-[0-9a-f-]+\.xml$' -or $_ -match '\.(db|db-wal|db-shm|sqlite|onnx|pfx|p12|key)$' -or
    $_ -match '(^|/)database\.json$' -or $_ -match '(^|/)\.env$' -or $_ -match '(^|/)appsettings\.[^/]*local[^/]*\.json$'
}
if ($forbidden) { throw "Refusing to package committed secrets/runtime data:`n$($forbidden -join "`n")" }

git archive --format=zip --prefix=ContextIndex/ -o $Output HEAD
Write-Host "Created $Output ($([math]::Round((Get-Item $Output).Length / 1MB, 2)) MB)"
