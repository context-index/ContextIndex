# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
# Restores, builds and runs the automated test suites.
# Usage: pwsh ./scripts/verify.ps1   (Windows PowerShell 5.1: powershell -ExecutionPolicy Bypass -File scripts\verify.ps1)
# Optional: $env:CONTEXTINDEX_TEST_POSTGRES = "Host=...;Database=...;Username=...;Password=..." to include PostgreSQL tests.
# Optional: $env:CONTEXTINDEX_TEST_MODEL_DIR = folder with model.onnx + tokenizer.json of multilingual-e5-small (offline model download test).
# Optional: $env:CONTEXTINDEX_SKIP_E2E = "1" to skip the Playwright browser tests.
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
dotnet --info | Select-Object -First 3
dotnet tool restore
dotnet restore ContextIndex.sln
dotnet build ContextIndex.sln -c Release --no-restore
foreach ($project in 'tests/ContextIndex.UnitTests', 'tests/ContextIndex.IntegrationTests', 'tests/ContextIndex.Web.Tests') {
    if (Test-Path $project) {
        dotnet test --project $project -c Release --no-build
        if ($LASTEXITCODE -ne 0) { throw "Tests failed: $project" }
    }
}

# End-to-end browser tests (Playwright, headless Chromium).
$e2e = 'tests/ContextIndex.E2ETests'
if ($env:CONTEXTINDEX_SKIP_E2E -eq '1') {
    Write-Host 'Skipping end-to-end browser tests (CONTEXTINDEX_SKIP_E2E=1).'
} elseif (Test-Path $e2e) {
    $playwright = Join-Path $e2e 'bin/Release/net11.0/playwright.ps1'
    $browsers = if ($env:PLAYWRIGHT_BROWSERS_PATH) { $env:PLAYWRIGHT_BROWSERS_PATH }
                elseif ($IsLinux) { Join-Path $HOME '.cache/ms-playwright' }
                elseif ($IsMacOS) { Join-Path $HOME 'Library/Caches/ms-playwright' }
                else { Join-Path $env:LOCALAPPDATA 'ms-playwright' }
    if (-not (Get-ChildItem -Path $browsers -Filter 'chromium*' -Directory -ErrorAction SilentlyContinue)) {
        Write-Warning "Playwright browsers are not installed ($browsers). Install them once with: pwsh $playwright install chromium"
        throw 'End-to-end tests need Chromium for Playwright (or set CONTEXTINDEX_SKIP_E2E=1).'
    }
    dotnet test --project $e2e -c Release --no-build
    if ($LASTEXITCODE -ne 0) { throw "Tests failed: $e2e (screenshots and traces: $e2e/bin/Release/net11.0/playwright-artifacts)" }
}
Write-Host 'All automated checks passed.'
