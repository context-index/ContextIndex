# Creates a clean source ZIP of the committed tree (no build output, databases, models or local files).
# Usage: pwsh ./scripts/package.ps1 [-Output ContextIndex.zip]
param([string]$Output = "ContextIndex-$(Get-Date -Format yyyyMMdd).zip")
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
if (git status --porcelain) { Write-Warning 'The working tree has uncommitted changes; only committed files are packaged.' }
git archive --format=zip --prefix=ContextIndex/ -o $Output HEAD
Write-Host "Created $Output ($([math]::Round((Get-Item $Output).Length / 1MB, 2)) MB)"
