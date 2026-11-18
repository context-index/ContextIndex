# Restores, builds and runs the automated test suites.
# Usage: pwsh ./scripts/verify.ps1   (Windows PowerShell 5.1: powershell -ExecutionPolicy Bypass -File scripts\verify.ps1)
# Optional: $env:CONTEXTINDEX_TEST_POSTGRES = "Host=...;Database=...;Username=...;Password=..." to include PostgreSQL tests.
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
dotnet --info | Select-Object -First 3
dotnet tool restore
dotnet restore ContextIndex.sln
dotnet build ContextIndex.sln -c Release --no-restore
foreach ($project in 'tests/ContextIndex.UnitTests', 'tests/ContextIndex.IntegrationTests', 'tests/ContextIndex.Web.Tests') {
    if (Test-Path $project) {
        dotnet test $project -c Release --no-build
        if ($LASTEXITCODE -ne 0) { throw "Tests failed: $project" }
    }
}
Write-Host 'All automated checks passed.'
