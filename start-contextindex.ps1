# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-CISAL-1.1
# Starts ContextIndex with PostgreSQL in Docker (Windows; Linux, macOS: start-contextindex.sh):
#   powershell -ExecutionPolicy Bypass -File .\start-contextindex.ps1
# The first run writes .env with random database passwords; later runs never change it. It asks which folder holds your projects (a
# Windows folder dialog; Cancel skips) and mounts it READ-ONLY; later runs offer to add another one (host-folders.txt lists them, the
# generated compose.host-folders.yaml mounts them). With an NVIDIA card that works in Docker it uses the GPU image (compose.release.gpu.yaml,
# the same data volumes), else the CPU. It then runs compose.release.yaml with compose.release.postgres.yaml, waits until ContextIndex
# answers and opens it in the browser. Windows PowerShell 5.1 and PowerShell 7.
#   CONTEXTINDEX_VERSION     version for a new .env (default: the VERSION file of the release's docker archive)
#   CONTEXTINDEX_NO_BROWSER  any value: do not open the browser
#   CONTEXTINDEX_ADD_FOLDER  a folder to add without asking (scripts); a run without a console never asks
#   CONTEXTINDEX_GPU         off: never use the GPU

# Not 'Stop': Windows PowerShell turns redirected standard error of a program into a terminating error. Exit codes are checked.
$ErrorActionPreference = 'Continue'
Set-Location -LiteralPath $PSScriptRoot

$composeFiles = @('compose.release.yaml', 'compose.release.postgres.yaml')
$folder = (Get-Location).ProviderPath
$foldersList = Join-Path $folder 'host-folders.txt'
$foldersCompose = 'compose.host-folders.yaml'
$newInstall = $false
$sep = [IO.Path]::DirectorySeparatorChar
# A person at the console: never in -NonInteractive runs, scheduled tasks or with redirected input.
$interactive = [Environment]::UserInteractive -and -not [Console]::IsInputRedirected -and
    -not ([Environment]::GetCommandLineArgs() | Where-Object { $_ -like '-NonI*' })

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
    $newInstall = $true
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

# ------------------------------------------------------------------------------------------------------------------ your folders
# Each folder is mounted READ-ONLY under /sources/<name>; ContextIndex shows its Windows path and translates a pasted Windows path.

function Read-YesNo([string]$Question) {
    $answer = Read-Host "$Question [y/N]"
    return $answer -match '^\s*(y|yes|j|ja)\s*$'
}

# The Windows folder dialog (it needs a single-threaded apartment: a new one when this session has none).
function Select-HostFolder([string]$Description) {
    $script = {
        param($Description)
        Add-Type -AssemblyName System.Windows.Forms
        [System.Windows.Forms.Application]::EnableVisualStyles()
        # An invisible topmost owner, so the dialog opens in front of the console window.
        $owner = New-Object System.Windows.Forms.Form -Property @{ TopMost = $true; ShowInTaskbar = $false; Opacity = 0 }
        $owner.Show()
        $owner.Activate()
        $dialog = New-Object System.Windows.Forms.FolderBrowserDialog
        $dialog.Description = $Description
        $dialog.ShowNewFolderButton = $false
        try {
            if ($dialog.ShowDialog($owner) -eq [System.Windows.Forms.DialogResult]::OK) { return $dialog.SelectedPath }
            return $null
        }
        finally { $dialog.Dispose(); $owner.Dispose() }
    }
    try {
        if ([Threading.Thread]::CurrentThread.GetApartmentState() -eq 'STA') { return & $script $Description }
        $runspace = [RunspaceFactory]::CreateRunspace()
        $runspace.ApartmentState = 'STA'
        $runspace.Open()
        $shell = [PowerShell]::Create()
        $shell.Runspace = $runspace
        $result = $shell.AddScript($script).AddArgument($Description).Invoke() | Select-Object -Last 1
        $shell.Dispose(); $runspace.Dispose()
        return $result
    }
    catch {
        # No dialog (Windows Server Core, a remote session): ask in the console.
        $typed = Read-Host 'Folder path (empty: skip)'
        if ($typed) { return $typed.Trim('"', ' ') }
        return $null
    }
}

# Why a folder is not mounted (null: it may be). Asks before mounting the whole user folder.
function Test-HostFolder([string]$Path, [string[]]$Existing) {
    if ($Path -match '^(\\\\|//)') { return 'Network folders (\\server\share) cannot be mounted. Choose a folder on a local drive.' }
    if (-not (Test-Path -LiteralPath $Path -PathType Container)) { return "$Path is not a folder." }
    $full = (Get-Item -LiteralPath $Path).FullName.TrimEnd('\', '/')
    if ($full.Length -le 2) { return "$full$sep is a whole drive. Choose the folder that holds your projects, not the drive." }
    foreach ($item in $Existing) { if ($item -eq $full) { return "$full is shared already." } }
    $here = $folder.TrimEnd('\', '/') + $sep
    if ($here.StartsWith($full + $sep, [StringComparison]::OrdinalIgnoreCase)) {
        return "$full holds this folder with the database passwords (.env). Choose a folder that does not contain $folder."
    }
    foreach ($system in @($env:SystemRoot, $env:ProgramFiles, ${env:ProgramFiles(x86)}, $env:ProgramData)) {
        if ($system -and ($full -eq $system.TrimEnd('\') -or $full.StartsWith($system.TrimEnd('\') + $sep, [StringComparison]::OrdinalIgnoreCase))) {
            return "$full is a folder of Windows or of installed programs. Choose the folder that holds your projects."
        }
    }
    $userRoot = [Environment]::GetFolderPath('UserProfile').TrimEnd('\', '/')
    if ($full -eq $userRoot -or $full -eq (Split-Path $userRoot -Parent)) {
        Write-Host "$full is your whole user folder: ContextIndex could read everything in it (documents, browser profiles, keys)." -ForegroundColor Yellow
        if (-not $interactive -or -not (Read-YesNo 'Share it anyway? A folder inside it (for example source\repos) is safer.')) {
            return "$full was not shared. Choose a folder inside it."
        }
    }
    return $null
}

function Get-HostFolders {
    if (-not (Test-Path -LiteralPath $foldersList)) { return @() }
    return @(Get-Content -LiteralPath $foldersList -Encoding UTF8 | ForEach-Object { $_.Trim() } | Where-Object { $_ -and -not $_.StartsWith('#') })
}

# Single-quoted YAML scalar in which Compose replaces nothing ($ is doubled).
function ConvertTo-YamlText([string]$Value) { return "'" + $Value.Replace("'", "''").Replace('$', '$$') + "'" }

# Writes compose.host-folders.yaml from host-folders.txt (container paths /sources/<name of the folder>, unique).
function Write-HostFoldersCompose([string[]]$Paths) {
    $used = @{}
    $lines = @(
        '# Written by start-contextindex from host-folders.txt: your folders, mounted read-only. Edit host-folders.txt and run the start file again.'
        'services:'
        '  contextindex:'
        '    volumes:')
    $environment = @('    environment:')
    for ($i = 0; $i -lt $Paths.Count; $i++) {
        $base = ((Split-Path $Paths[$i] -Leaf).ToLowerInvariant() -replace '[^a-z0-9._-]+', '-').Trim('-', '.')
        if (-not $base) { $base = 'folder' }
        $name = $base
        for ($n = 2; $used.ContainsKey($name); $n++) { $name = "$base-$n" }
        $used[$name] = $true
        $target = "/sources/$name"
        $lines += @('      - type: bind', "        source: $(ConvertTo-YamlText $Paths[$i])", "        target: $target", '        read_only: true')
        $environment += @(
            "      ContextIndex__HostFolders__${i}__HostPath: $(ConvertTo-YamlText $Paths[$i])"
            "      ContextIndex__HostFolders__${i}__ContainerPath: $target"
            # Folders of Windows mounted into Docker report no file changes: projects in watch mode check them every minute instead.
            "      ContextIndex__HostFolders__${i}__PollForChanges: ""true""")
    }
    [System.IO.File]::WriteAllText((Join-Path $folder $foldersCompose), (($lines + $environment) -join "`n") + "`n")
}

$hostFolders = @(Get-HostFolders)
$candidate = $null
if ($env:CONTEXTINDEX_ADD_FOLDER) { $candidate = $env:CONTEXTINDEX_ADD_FOLDER }
elseif ($interactive -and $newInstall -and $hostFolders.Count -eq 0) {
    Write-Host ''
    Write-Host 'Which folder holds your projects? Choose it in the window that opens (Cancel skips; you can add it later).'
    $candidate = Select-HostFolder 'Which folder holds your projects? ContextIndex reads it and never changes it.'
}
elseif ($interactive) {
    Write-Host ''
    if ($hostFolders.Count -gt 0) { Write-Host "Folders ContextIndex reads: $($hostFolders -join ', ')" }
    if (Read-YesNo 'Add a folder for ContextIndex to read?') {
        $candidate = Select-HostFolder 'Which folder should ContextIndex read? It reads it and never changes it.'
    }
}
if ($candidate) {
    $problem = Test-HostFolder $candidate $hostFolders
    if ($problem) { Write-Host "Not added: $problem" -ForegroundColor Yellow }
    else {
        $full = (Get-Item -LiteralPath $candidate).FullName.TrimEnd('\', '/')
        if (-not (Test-Path -LiteralPath $foldersList)) {
            [System.IO.File]::WriteAllText($foldersList, "# Folders of this computer that ContextIndex reads (read-only), one per line. Written by start-contextindex.`n")
        }
        Add-Content -LiteralPath $foldersList -Value $full -Encoding UTF8
        $hostFolders += $full
        Write-Host "Added $full (read-only). In ContextIndex, choose it with Browse when you add a project."
    }
}
# A folder that was moved or deleted is left out (Docker would refuse to start with it).
$mounted = @($hostFolders | Where-Object {
    if (Test-Path -LiteralPath $_ -PathType Container) { return $true }
    Write-Host "Not mounted: $_ does not exist (remove it from host-folders.txt)." -ForegroundColor Yellow
    return $false })
if ($mounted.Count -gt 0) {
    Write-HostFoldersCompose $mounted
    $composeFiles += $foldersCompose
}
elseif (Test-Path -LiteralPath $foldersCompose) { Remove-Item -LiteralPath $foldersCompose }

$port = if ($env:CONTEXTINDEX_PORT) { $env:CONTEXTINDEX_PORT } else { Get-EnvValue 'CONTEXTINDEX_PORT' }
if (-not $port) { $port = '5184' }
$url = "http://127.0.0.1:$port"

function Get-ComposeArgs { return @($composeFiles | ForEach-Object { '-f', $_ }) }
function Get-ComposeText { return 'docker compose ' + (($composeFiles | ForEach-Object { "-f $_" }) -join ' ') }

function Stop-PortTaken {
    Stop-WithError "Port $port is already in use by another program (for example a ContextIndex installed without Docker)." "Stop that program, or set CONTEXTINDEX_PORT=<another port> in $folder\.env, then run this file again."
}

# Before ContextIndex itself runs, nothing may listen on the port.
$files = Get-ComposeArgs
if (-not (docker compose @files ps -q contextindex 2>$null)) {
    $client = New-Object System.Net.Sockets.TcpClient
    try { $client.Connect('127.0.0.1', [int]$port) } catch { Write-Verbose 'the port is free' }
    $listening = $client.Connected
    $client.Close()
    if ($listening) { Stop-PortTaken }
}

$imageName = if ($env:CONTEXTINDEX_IMAGE) { $env:CONTEXTINDEX_IMAGE } else { Get-EnvValue 'CONTEXTINDEX_IMAGE' }
$imageTag = if ($env:CONTEXTINDEX_VERSION) { $env:CONTEXTINDEX_VERSION } else { Get-EnvValue 'CONTEXTINDEX_VERSION' }

# ------------------------------------------------------------------------------------------------------------------ NVIDIA GPU
# The GPU image when an NVIDIA card works in Docker (a test container with the same hardening); on any failure the CPU. Both use the same
# data and model volumes, so switching keeps everything.
$gpu = $false
if ($env:CONTEXTINDEX_GPU -ne 'off' -and (Get-Command nvidia-smi -ErrorAction SilentlyContinue)) {
    nvidia-smi -L 2>&1 | Out-Null
    if ($LASTEXITCODE -eq 0) {
        $gpuImage = "${imageName}:$imageTag-gpu-nvidia"
        docker image inspect $gpuImage 2>&1 | Out-Null
        if ($LASTEXITCODE -ne 0) {
            Write-Host "NVIDIA card found: downloading $gpuImage ..."
            docker pull $gpuImage 2>&1 | Out-Null
        }
        if ($LASTEXITCODE -eq 0) {
            docker run --rm --gpus all --read-only --cap-drop ALL --security-opt no-new-privileges:true --entrypoint true $gpuImage 2>&1 | Out-Null
            $gpu = $LASTEXITCODE -eq 0
        }
        if ($gpu) { Write-Host 'Using the NVIDIA GPU.' }
        else { Write-Host 'The NVIDIA card does not work in Docker here (GPU support of Docker Desktop off, or an old driver): using the CPU.' }
    }
}
$cpuFiles = $composeFiles
if ($gpu) { $composeFiles += 'compose.release.gpu.yaml' }
$files = Get-ComposeArgs
$composeText = Get-ComposeText

docker image inspect "${imageName}:$imageTag" 2>&1 | Out-Null
if (-not $gpu -and $LASTEXITCODE -ne 0) {
    Write-Host "Downloading ${imageName}:$imageTag and PostgreSQL (first start only) ..."
    docker compose @files pull
    if ($LASTEXITCODE -ne 0) { Stop-WithError 'The download failed.' 'Check the internet connection and the version in .env, then run this file again.' }
}

Write-Host 'Starting, then waiting until ContextIndex answers (up to 5 minutes) ...'
$output = docker compose @files up -d --wait --wait-timeout 300 2>&1 | ForEach-Object { "$_" }
if ($LASTEXITCODE -ne 0 -and $gpu -and -not (($output -join "`n") -match 'port is already allocated|address already in use|ports are not available')) {
    Write-Host 'Starting with the GPU failed: starting on the CPU (the same data).' -ForegroundColor Yellow
    $composeFiles = $cpuFiles
    $files = Get-ComposeArgs
    $composeText = Get-ComposeText
    $output = docker compose @files up -d --wait --wait-timeout 300 2>&1 | ForEach-Object { "$_" }
}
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
Write-Host '  Add a folder:         run this file again'
Write-Host 'Keep the .env file in this folder: it holds the database passwords.'
Write-Host 'contextindex backup does not include projects stored in PostgreSQL: back them up with pg_dump (see the Docker page of the documentation).'

if (-not $env:CONTEXTINDEX_NO_BROWSER) {
    try { Start-Process $url -ErrorAction Stop } catch { Write-Host "Open $url in your browser." }
}
exit 0
