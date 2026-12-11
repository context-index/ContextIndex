# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
param([switch]$Check)

Push-Location (Join-Path $PSScriptRoot '..')
try {
    $arguments = @('tools/release/licence_headers.py')
    if ($Check) { $arguments += '--check' }
    $python = if ($env:OS -eq 'Windows_NT') { 'python' } else { 'python3' }
    & $python @arguments
    exit $LASTEXITCODE
} finally {
    Pop-Location
}
