# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
param([string]$Root = "$env:LOCALAPPDATA\ContextIndex-grafana")
$ErrorActionPreference = 'Stop'
$releases = 'https://github.com'
$packages = @(
    @('collector-0.116.1', "$releases/open-telemetry/opentelemetry-collector-releases/releases/download/v0.116.1/otelcol-contrib_0.116.1_windows_amd64.tar.gz", '08125775f07e39200ecbedb3a0d01d61f6c329707dc34b22fd33dbf0e02dce27'),
    @('prometheus-3.1.0', "$releases/prometheus/prometheus/releases/download/v3.1.0/prometheus-3.1.0.windows-amd64.zip", 'fc9bd1397d8793c2c16fc3032065c41cd79082bdcfb3ba44ebe1adb3859eb63c'),
    @('loki-3.3.2', "$releases/grafana/loki/releases/download/v3.3.2/loki-windows-amd64.exe.zip", '4b96147b8a129971761ee02120212574b756bc3c23e218bc6ae7646ea6621a8e'),
    @('tempo-2.6.1', "$releases/grafana/tempo/releases/download/v2.6.1/tempo_2.6.1_windows_amd64.tar.gz", '17fc15fd8a08a629a50f19ac31bca8c2afdbd527efcf4b68132847a056ef0de0'),
    @('grafana-11.4.0', 'https://dl.grafana.com/oss/release/grafana-11.4.0.windows-amd64.zip', '4b9e7454dc2b65ca6c5cf938a7b0df1d50606e840a205c0d82fa37e09b0eb86e')
)
foreach ($package in $packages) {
    $folder = New-Item -ItemType Directory -Force "$Root/packages/$($package[0])"
    $archive = Join-Path $folder.FullName ([IO.Path]::GetFileName($package[1]))
    if (!(Test-Path -LiteralPath $archive)) {
        Invoke-WebRequest -UseBasicParsing -Uri $package[1] -OutFile "$archive.part"
        if ((Get-FileHash -LiteralPath "$archive.part").Hash -ne $package[2]) { throw "SHA-256 mismatch for $archive.part" }
        Move-Item -LiteralPath "$archive.part" -Destination $archive
    }
    if ((Get-FileHash -LiteralPath $archive).Hash -ne $package[2]) { throw "SHA-256 mismatch for $archive" }
    & "$env:SystemRoot/System32/tar.exe" -xf $archive -C $folder.FullName
    if ($LASTEXITCODE) { throw "Extraction failed for $archive" }
}