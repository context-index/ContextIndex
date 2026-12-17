# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-CISAL-1.1
# Starts ContextIndex with PostgreSQL in Docker (Windows; Linux, macOS: start-contextindex.sh):
#   powershell -ExecutionPolicy Bypass -File .\start-contextindex.ps1
# The first run writes .env with random database passwords; later runs never change it. It then runs compose.release.yaml with
# compose.release.postgres.yaml, waits until ContextIndex answers and opens it in the browser. Windows PowerShell 5.1 and PowerShell 7.
#   CONTEXTINDEX_VERSION     version for a new .env (default: the VERSION file of the release's docker archive)
#   CONTEXTINDEX_NO_BROWSER  any value: do not open the browser

# Not 'Stop': Windows PowerShell turns redirected standard error of a program into a terminating error. Exit codes are checked.
$ErrorActionPreference = 'Continue'
Set-Location -LiteralPath $PSScriptRoot

$files = '-f', 'compose.release.yaml', '-f', 'compose.release.postgres.yaml'
$composeText = 'docker compose -f compose.release.yaml -f compose.release.postgres.yaml'
$folder = (Get-Location).ProviderPath

function Stop-WithError([string]$Message, [string[]]$NextSteps) {
    Write-Host ''
    Write-Host "ERROR: $Message" -ForegroundColor Red
    foreach ($line in $NextSteps) { Write-Host "  $line" }
    exit 1
}

function Get-EnvValue([string]$Name) {
    if (-not (Test-Path -LiteralPath .env)) { return '' }
    $line = Get-Content -LiteralPath .env | Where-Object { $_ -match "^\s*$Name=" } | Select-Object -Last 1
    return ([string]$line -replace "^\s*$Name=", '' -replace '["'']', '').Trim()
}

function Get-RandomPassword {
    $bytes = New-Object byte[] 24
    $generator = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $generator.GetBytes($bytes)
    $generator.Dispose()
    return -join ($bytes | ForEach-Object { $_.ToString('x2') })
}

# Readable and writable by the current user only.
function Protect-File([string]$Path) {
    if ($IsLinux -or $IsMacOS) { chmod 600 $Path }
    else {
        $sid = [System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value
        icacls $Path /inheritance:r /grant:r "*${sid}:(F)" | Out-Null
    }
    if ($LASTEXITCODE -ne 0) { Stop-WithError "Could not restrict the access to $Path." 'Use a folder on a local NTFS drive.' }
}

if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
    Stop-WithError 'Docker is not installed.' @('Install Docker Desktop: https://docs.docker.com/get-docker/', 'Then run this file again.')
}
docker compose version 2>&1 | Out-Null
if ($LASTEXITCODE -ne 0) {
    Stop-WithError "Docker Compose (the 'docker compose' command) is missing." @('Update Docker Desktop: https://docs.docker.com/compose/install/', 'Then run this file again.')
}
docker info 2>&1 | Out-Null
if ($LASTEXITCODE -ne 0) {
    Stop-WithError 'Docker is not running.' 'Start Docker Desktop, wait until it says it is running and run this file again.'
}

$downloadVersion = ''
if (Test-Path -LiteralPath VERSION) { $downloadVersion = ([string](Get-Content -LiteralPath VERSION -TotalCount 1)).Trim() }

if (-not (Test-Path -LiteralPath .env)) {
    $version = if ($env:CONTEXTINDEX_VERSION) { $env:CONTEXTINDEX_VERSION } else { $downloadVersion }
    if (-not $version) {
        Stop-WithError 'There is no VERSION file next to this script.' 'Use contextindex-<version>-docker.zip of a release, or set $env:CONTEXTINDEX_VERSION first.'
    }
    $project = if ($env:COMPOSE_PROJECT_NAME) { $env:COMPOSE_PROJECT_NAME } else { 'contextindex' }
    # New passwords would not open existing data: stop before anything is written.
    foreach ($volume in (docker volume ls -q)) {
        if ($volume -eq "${project}_contextindex-postgres" -or $volume -eq "${project}_contextindex-data") {
            Stop-WithError "ContextIndex data of an earlier start exists (volume $volume), but there is no .env here. Nothing was changed." "Copy the .env file of the folder you started it from into $folder and run this file again."
        }
    }
    $image = if ($env:CONTEXTINDEX_IMAGE) { $env:CONTEXTINDEX_IMAGE } else { 'ghcr.io/context-index/contextindex' }
    $content = @(
        '# Written by start-contextindex. Keep this file: it holds the database passwords of your data.'
        "COMPOSE_PROJECT_NAME=$project"
        "CONTEXTINDEX_IMAGE=$image"
        "CONTEXTINDEX_VERSION=$version"
        "CONTEXTINDEX_DB_PASSWORD=$(Get-RandomPassword)"
        "CONTEXTINDEX_DB_SUPERUSER_PASSWORD=$(Get-RandomPassword)"
        "CONTEXTINDEX_DB_RUNTIME_PASSWORD=$(Get-RandomPassword)"
        '# New projects get their own PostgreSQL database (set at the first start; change it under Administration -> Database connections).'
        'CONTEXTINDEX_PROJECTS_ON_POSTGRES=true'
    ) -join "`n"
    # Restrict the empty file first, then write the passwords into it.
    $newFile = Join-Path $folder '.env.new'
    [System.IO.File]::WriteAllText($newFile, '')
    Protect-File $newFile
    [System.IO.File]::WriteAllText($newFile, "$content`n")
    Move-Item -LiteralPath $newFile -Destination (Join-Path $folder '.env') -ErrorAction Stop
    Write-Host 'Created .env with new database passwords (readable by you only).'
}
else {
    Protect-File (Join-Path $folder '.env')
    if (-not (Get-EnvValue 'CONTEXTINDEX_DB_PASSWORD') -or -not (Get-EnvValue 'CONTEXTINDEX_DB_SUPERUSER_PASSWORD')) {
        Stop-WithError "$folder\.env has no database passwords, so this start file did not write it. Nothing was changed." @(
            'Add CONTEXTINDEX_DB_PASSWORD and CONTEXTINDEX_DB_SUPERUSER_PASSWORD (two different random values), or use another folder.',
            'An installation with SQLite keeps running with: docker compose -f compose.release.yaml up -d')
    }
    Write-Host 'Using the existing .env (passwords and data are kept).'
    $current = Get-EnvValue 'CONTEXTINDEX_VERSION'
    if ($downloadVersion -and $downloadVersion -ne $current) {
        Write-Host "Note: .env runs version $current, this download is $downloadVersion. To upgrade, back up first:"
        Write-Host '  https://docs.contextindex.ch/docs/installation/upgrading#docker'
    }
}

$port = if ($env:CONTEXTINDEX_PORT) { $env:CONTEXTINDEX_PORT } else { Get-EnvValue 'CONTEXTINDEX_PORT' }
if (-not $port) { $port = '5184' }
$url = "http://127.0.0.1:$port"

function Stop-PortTaken {
    Stop-WithError "Port $port is already in use by another program (for example a ContextIndex installed without Docker)." "Stop that program, or set CONTEXTINDEX_PORT=<another port> in $folder\.env, then run this file again."
}

# Before ContextIndex itself runs, nothing may listen on the port.
if (-not (docker compose @files ps -q contextindex 2>$null)) {
    $client = New-Object System.Net.Sockets.TcpClient
    try { $client.Connect('127.0.0.1', [int]$port) } catch { Write-Verbose 'the port is free' }
    $listening = $client.Connected
    $client.Close()
    if ($listening) { Stop-PortTaken }
}

$imageName = if ($env:CONTEXTINDEX_IMAGE) { $env:CONTEXTINDEX_IMAGE } else { Get-EnvValue 'CONTEXTINDEX_IMAGE' }
$imageTag = if ($env:CONTEXTINDEX_VERSION) { $env:CONTEXTINDEX_VERSION } else { Get-EnvValue 'CONTEXTINDEX_VERSION' }
docker image inspect "${imageName}:$imageTag" 2>&1 | Out-Null
if ($LASTEXITCODE -ne 0) {
    Write-Host "Downloading ${imageName}:$imageTag and PostgreSQL (first start only) ..."
    docker compose @files pull
    if ($LASTEXITCODE -ne 0) { Stop-WithError 'The download failed.' 'Check the internet connection and the version in .env, then run this file again.' }
}

Write-Host 'Starting, then waiting until ContextIndex answers (up to 5 minutes) ...'
$output = docker compose @files up -d --wait --wait-timeout 300 2>&1 | ForEach-Object { "$_" }
if ($LASTEXITCODE -ne 0) {
    $output | ForEach-Object { Write-Host $_ }
    $text = $output -join "`n"
    if ($text -match 'port is already allocated|address already in use|ports are not available') { Stop-PortTaken }
    if ($text -match 'unknown flag') { Stop-WithError 'Docker Compose is too old.' 'Update Docker Desktop and run this file again.' }
    Stop-WithError 'ContextIndex did not start.' @("Show why (in $folder): $composeText logs", "Stop (keeps your data): $composeText down")
}

Write-Host ''
Write-Host "ContextIndex is running: $url" -ForegroundColor Green
Write-Host ''
Write-Host "First start: the setup page asks for a one-time setup token (valid 30 minutes). Run these commands in $folder."
Write-Host "  Show the token:       $composeText logs contextindex"
Write-Host "  Request a new token:  $composeText exec contextindex contextindex setup-token --new"
Write-Host "  Stop (keeps data):    $composeText down"
Write-Host '  Start again:          powershell -ExecutionPolicy Bypass -File .\start-contextindex.ps1'
Write-Host 'Keep the .env file in this folder: it holds the database passwords.'

if (-not $env:CONTEXTINDEX_NO_BROWSER) {
    try { Start-Process $url -ErrorAction Stop } catch { Write-Host "Open $url in your browser." }
}
exit 0
