#!/usr/bin/env pwsh
# Copyright (c) 2026-2027 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026-2027 Husam Ebish
# SPDX-License-Identifier: LicenseRef-CISAL-1.1
<#
.SYNOPSIS
  Builds the Windows Installer package of the client agent, contextindex-agent-<version>-<rid>.msi, from the agent's win-x64 or
  win-arm64 release archive (scripts/release/build-agent-artifact.sh; -Rid, default win-x64). Sources:
  packaging/msi-agent/ContextIndexAgent.wxs. PowerShell 7, Windows. WiX 3.14 builds arm64 packages (-arch arm64) on any Windows machine.

.DESCRIPTION
  A separate package from the server's (scripts/release/package-msi.ps1): per user by default, per machine with ALLUSERS=1; public
  properties SERVER_URL, ENROLL_CODE (hidden), DEVICE_NAME and AUTOSTART; a contextindex-agent.json next to the package is imported
  (docs-site: installation/client-agent-rollout). The archive's files are installed unchanged.

  Toolset and version mapping are the server package's: WiX Toolset 3.14.1 (downloaded once and checked against a pinned SHA-256 by
  package-msi.ps1 unless -WixDir is given) and the SemVer -> MSI ProductVersion mapping of package-msi.ps1 (-MapVersionOnly).
  The package is not signed (owner decision 2026-12-10); enterprise rollouts through Intune or Group Policy show no SmartScreen prompt.

.EXAMPLE
  pwsh scripts/release/package-agent-msi.ps1 -Version 0.9.0-beta.1 -Archive dist/contextindex-agent-0.9.0-beta.1-win-x64.zip -OutputDir dist
.EXAMPLE
  pwsh scripts/release/package-agent-msi.ps1 -Version 0.9.0-beta.1 -Rid win-arm64 -Archive dist/contextindex-agent-0.9.0-beta.1-win-arm64.zip -OutputDir dist
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$Archive,
    # The platform of the archive and the package: win-x64 (Platform x64) or win-arm64 (Platform arm64).
    [ValidateSet('win-x64', 'win-arm64')][string]$Rid = 'win-x64',
    [string]$OutputDir = 'dist',
    # A folder with candle.exe and light.exe (WiX 3.14); default: the cache of package-msi.ps1 (downloaded there when missing).
    [string]$WixDir,
    # Only for installer tests: package an archive whose VERSION file differs from -Version (an upgrade test without a second build).
    [switch]$SkipVersionCheck
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if (-not $IsWindows) { throw 'The MSI is built on Windows (WiX 3 runs on the .NET Framework).' }
$serverScript = Join-Path $PSScriptRoot 'package-msi.ps1'
# The same mapping as the server package (one implementation): X.Y.Z[-alpha|beta|rc.N] -> MAJOR.MINOR.BUILD.
$productVersion = & $serverScript -Version $Version -MapVersionOnly

function Get-Wix {
    if ($WixDir) { return (Resolve-Path $WixDir).Path }
    # The pinned WiX binaries of the server package, downloaded and verified there once.
    & $serverScript -Version $Version -WixPathOnly
}

function Invoke-Tool([string]$Exe, [string[]]$Arguments) {
    Write-Host "+ $(Split-Path -Leaf $Exe) $($Arguments -join ' ')"
    & $Exe @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$(Split-Path -Leaf $Exe) failed (exit code $LASTEXITCODE)." }
}

$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$Archive = (Resolve-Path $Archive).Path
New-Item -ItemType Directory -Force $OutputDir | Out-Null
$OutputDir = (Resolve-Path $OutputDir).Path
$platform = $Rid.Split('-')[1]
$msi = Join-Path $OutputDir "contextindex-agent-$Version-$Rid.msi"
$wix = Get-Wix
$work = Join-Path ([IO.Path]::GetTempPath()) "contextindex-agent-msi-$PID"
if (Test-Path $work) { Remove-Item -Recurse -Force $work }
New-Item -ItemType Directory $work | Out-Null
try {
    # The archive holds one folder, contextindex-agent-<version>-<rid>/, with exactly the files the package installs.
    Expand-Archive -Path $Archive -DestinationPath (Join-Path $work 'archive')
    $top = @(Get-ChildItem -Directory (Join-Path $work 'archive'))
    if ($top.Count -ne 1) { throw "$Archive should contain exactly one top-level folder, found $($top.Count)." }
    $stage = $top[0].FullName
    $expected = 'contextindex-agent.exe', 'README.md', 'LICENSE.md', 'THIRD-PARTY-NOTICES.md', 'VERSION'
    $actual = @(Get-ChildItem -Force $stage | ForEach-Object Name)
    $missing = @($expected | Where-Object { $_ -notin $actual })
    $extra = @($actual | Where-Object { $_ -notin $expected })
    if ($missing.Count -gt 0) { throw "$Archive misses $($missing -join ', ') (not a $Rid agent archive?)." }
    if ($extra.Count -gt 0) { throw "$Archive has files the package does not install: $($extra -join ', ')." }
    $archiveVersion = (Get-Content -Raw (Join-Path $stage 'VERSION')).Trim()
    if ($archiveVersion -ne $Version) {
        if (-not $SkipVersionCheck) { throw "The archive is version $archiveVersion, not $Version." }
        Write-Warning "packaging archive version $archiveVersion as $Version (-SkipVersionCheck)"
    }
    Invoke-Tool (Join-Path $wix 'candle.exe') @('-nologo', '-arch', $platform, '-out', "$work\", "-dSourceDir=$stage",
        "-dPlatform=$platform", "-dRid=$Rid", "-dProductVersion=$productVersion", "-dDisplayVersion=$Version", (Join-Path $root 'packaging/msi-agent/ContextIndexAgent.wxs'))
    # ICE91 (files of a per-user installation in a folder that is not per user) is a warning of every dual-purpose package: Windows
    # Installer redirects Program Files to %LOCALAPPDATA%\Programs for per-user installations. -ext WixUIExtension: the stock
    # WixUI_Minimal dialogs (ContextIndexAgent.wxs), the only extension this package uses.
    Invoke-Tool (Join-Path $wix 'light.exe') @('-nologo', '-spdb', '-sice:ICE91', '-ext', (Join-Path $wix 'WixUIExtension.dll'),
        '-out', $msi, (Join-Path $work 'ContextIndexAgent.wixobj'))
}
finally {
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
}
Write-Host "msi=$msi (ProductVersion $productVersion)"
