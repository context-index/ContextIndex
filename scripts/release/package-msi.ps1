#!/usr/bin/env pwsh
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
<#
.SYNOPSIS
  Builds the Windows Installer package contextindex-<version>-<rid>.msi from the self-contained win-x64 or win-arm64 release archive
  (scripts/release/build-artifact.sh; -Rid, default win-x64). Sources: packaging/msi/ContextIndex.wxs. PowerShell 7, Windows. WiX 3.14
  builds arm64 packages (-arch arm64) on any Windows machine.

.DESCRIPTION
  The archive's contents are installed unchanged into C:\Program Files\ContextIndex, plus the marker file install-source ("msi") next
  to VERSION; the cli folder goes on the system PATH; "contextindex service install" registers and starts the Windows service after
  the files are installed, "contextindex service uninstall" removes it before they are removed. The data directory
  (%ProgramData%\ContextIndex) is never touched.

  Toolset: WiX Toolset 3.14.1 (Microsoft Reciprocal License). Without -WixDir the binaries are downloaded once from the WiX release on
  GitHub and checked against a pinned SHA-256. WiX 4 and later are not used: their binary releases come with the Open Source
  Maintenance Fee EULA (a fee for revenue-generating users from US$10,000 annual revenue).

  Version mapping (MSI ProductVersion is MAJOR.MINOR.BUILD with MAJOR, MINOR <= 255 and BUILD <= 65535; Windows Installer compares
  only these three fields and knows no pre-releases):
    BUILD = PATCH * 1000 + STAGE * 100 + N    STAGE: alpha 1, beta 2, rc 3, stable 9 (N = 0)
    0.9.0-alpha.3 -> 0.9.103   0.9.0-beta.1 -> 0.9.201   0.9.0-rc.2 -> 0.9.302   0.9.0 -> 0.9.900   0.9.1-beta.1 -> 0.9.1201
  So every pre-release sorts below its stable version and above the previous stable one. Limits: PATCH <= 64, N <= 99, pre-release
  labels alpha, beta or rc with an optional number (beta = beta.0). The SemVer version itself is shown in the package description and
  in "Apps > Installed apps" (comments).

.EXAMPLE
  pwsh scripts/release/package-msi.ps1 -Version 0.9.0-beta.1 -Archive dist/contextindex-0.9.0-beta.1-win-x64.zip -OutputDir dist
.EXAMPLE
  pwsh scripts/release/package-msi.ps1 -Version 0.9.0-beta.1 -Rid win-arm64 -Archive dist/contextindex-0.9.0-beta.1-win-arm64.zip -OutputDir dist
.EXAMPLE
  pwsh scripts/release/package-msi.ps1 -Version 0.9.0-beta.1 -MapVersionOnly    # prints 0.9.201
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Version,
    [string]$Archive,
    # The platform of the archive and the package: win-x64 (Platform x64) or win-arm64 (Platform arm64).
    [ValidateSet('win-x64', 'win-arm64')][string]$Rid = 'win-x64',
    [string]$OutputDir = 'dist',
    # A folder with candle.exe, light.exe and heat.exe (WiX 3.14); default: downloaded into the user's cache.
    [string]$WixDir,
    # Only for installer tests: package an archive whose VERSION file differs from -Version (an upgrade test without a second build).
    [switch]$SkipVersionCheck,
    [switch]$MapVersionOnly,
    # Only download (or find) WiX and print its folder (scripts/release/package-agent-msi.ps1 uses the same pinned toolset).
    [switch]$WixPathOnly
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$WixUrl = 'https://github.com/wixtoolset/wix3/releases/download/wix3141rtm/wix314-binaries.zip'
$WixSha256 = '6ac824e1642d6f7277d0ed7ea09411a508f6116ba6fae0aa5f2c7daa2ff43d31'

function ConvertTo-MsiVersion([string]$SemVer) {
    if ($SemVer -notmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(?:-(alpha|beta|rc)(?:\.(0|[1-9]\d*))?)?$') {
        throw "Version '$SemVer' has no MSI mapping: use X.Y.Z or X.Y.Z-alpha|beta|rc[.N] (see the header of $PSCommandPath)."
    }
    $major, $minor, $patch = [int]$Matches[1], [int]$Matches[2], [int]$Matches[3]
    $stage = if ($Matches[4]) { @{ alpha = 1; beta = 2; rc = 3 }[$Matches[4]] } else { 9 }
    $number = if ($Matches[5]) { [int]$Matches[5] } else { 0 }
    if ($major -gt 255 -or $minor -gt 255 -or $patch -gt 64 -or $number -gt 99) {
        throw "Version '$SemVer' is out of the MSI range (MAJOR, MINOR <= 255, PATCH <= 64, pre-release number <= 99)."
    }
    "$major.$minor.$($patch * 1000 + $stage * 100 + $number)"
}

$productVersion = ConvertTo-MsiVersion $Version
if ($MapVersionOnly) { return $productVersion }
if (-not $IsWindows) { throw 'The MSI is built on Windows (WiX 3 runs on the .NET Framework).' }
if (-not $Archive -and -not $WixPathOnly) { throw "-Archive <contextindex-<version>-$Rid.zip> is required." }
$platform = $Rid.Split('-')[1]

function Get-Wix {
    if ($WixDir) { return (Resolve-Path $WixDir).Path }
    $cache = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'ContextIndex-build/wix-3.14.1'
    if (Test-Path (Join-Path $cache 'light.exe')) { return $cache }
    $zip = Join-Path ([IO.Path]::GetTempPath()) "wix314-binaries-$PID.zip"
    Write-Host "downloading WiX Toolset 3.14.1: $WixUrl"
    Invoke-WebRequest -Uri $WixUrl -OutFile $zip
    $hash = (Get-FileHash -Algorithm SHA256 $zip).Hash.ToLowerInvariant()
    if ($hash -ne $WixSha256) { Remove-Item $zip; throw "WiX download has SHA-256 $hash, expected $WixSha256." }
    Expand-Archive -Path $zip -DestinationPath $cache -Force
    Remove-Item $zip
    $cache
}

if ($WixPathOnly) { return Get-Wix }

function Invoke-Tool([string]$Exe, [string[]]$Arguments) {
    Write-Host "+ $(Split-Path -Leaf $Exe) $($Arguments -join ' ')"
    & $Exe @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$(Split-Path -Leaf $Exe) failed (exit code $LASTEXITCODE)." }
}

$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$Archive = (Resolve-Path $Archive).Path
New-Item -ItemType Directory -Force $OutputDir | Out-Null
$OutputDir = (Resolve-Path $OutputDir).Path
$msi = Join-Path $OutputDir "contextindex-$Version-$Rid.msi"
$wix = Get-Wix
$work = Join-Path ([IO.Path]::GetTempPath()) "contextindex-msi-$PID"
if (Test-Path $work) { Remove-Item -Recurse -Force $work }
New-Item -ItemType Directory $work | Out-Null
try {
    # The archive holds one folder, contextindex-<version>-<rid>/, whose contents become C:\Program Files\ContextIndex.
    Expand-Archive -Path $Archive -DestinationPath (Join-Path $work 'archive')
    $top = @(Get-ChildItem -Directory (Join-Path $work 'archive'))
    if ($top.Count -ne 1) { throw "$Archive should contain exactly one top-level folder, found $($top.Count)." }
    if ($top[0].Name -notlike "*-$Rid") { throw "$Archive is not a $Rid release archive (folder $($top[0].Name))." }
    $stage = $top[0].FullName
    foreach ($required in 'web/ContextIndex.Web.exe', 'cli/contextindex.exe', 'VERSION') {
        if (-not (Test-Path (Join-Path $stage $required))) { throw "$Archive misses $required (not a $Rid release archive?)." }
    }
    if (Test-Path (Join-Path $stage 'install-source')) { throw "$Archive already contains install-source." }
    $archiveVersion = (Get-Content -Raw (Join-Path $stage 'VERSION')).Trim()
    if ($archiveVersion -ne $Version) {
        if (-not $SkipVersionCheck) { throw "The archive is version $archiveVersion, not $Version." }
        Write-Warning "packaging archive version $archiveVersion as $Version (-SkipVersionCheck)"
    }
    # The marker is authored in the .wxs, not added to the archive folder (the archive contents stay unchanged). LF like VERSION.
    $marker = Join-Path $work 'install-source'
    [IO.File]::WriteAllText($marker, "msi`n")

    $files = Join-Path $work 'ArchiveFiles.wxs'
    Invoke-Tool (Join-Path $wix 'heat.exe') @('dir', $stage, '-nologo', '-cg', 'ArchiveFiles', '-dr', 'INSTALLFOLDER', '-srd', '-sreg',
        '-ag', '-var', 'var.SourceDir', '-out', $files)
    Invoke-Tool (Join-Path $wix 'candle.exe') @('-nologo', '-arch', $platform, '-out', "$work\", "-dSourceDir=$stage", "-dPlatform=$platform", "-dRid=$Rid",
        "-dProductVersion=$productVersion", "-dDisplayVersion=$Version", "-dInstallSourceFile=$marker",
        (Join-Path $root 'packaging/msi/ContextIndex.wxs'), $files)
    Invoke-Tool (Join-Path $wix 'light.exe') @('-nologo', '-spdb', '-out', $msi, (Join-Path $work 'ContextIndex.wixobj'),
        (Join-Path $work 'ArchiveFiles.wixobj'))
}
finally {
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
}
Write-Host "msi=$msi (ProductVersion $productVersion)"
