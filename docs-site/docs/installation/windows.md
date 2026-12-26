---
title: "Install on Windows"
description: "Install ContextIndex from the release archive on Windows x64: download, verify, start, put the CLI on the PATH, start at sign-in, run as a service, firewall, configuration and GPU drivers."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

This page installs the release archive on **Windows 10 or 11 (x64 or ARM64)** for your own use. For a team server, read it together with
[Deployment modes](../administration/deployment-modes).

## Requirements {#requirements}

- Windows x64, or Windows on ARM (ARM64). On Windows on ARM, take the `win-arm64` files instead of `win-x64` (archive and MSI); every
  step is the same. The local AI chat runs on the CPU there ([Windows ARM64 and Intel Macs](../getting-started/system-requirements#windows-arm64-and-intel-macs)).
- No .NET installation: the archive contains the runtime.
- Optional: [Git for Windows](https://git-scm.com/download/win) on the `PATH`, for Git-aware indexing (branches, commits, uncommitted
  changes, Git refs, remote mirrors).
- Optional: a current GPU driver for GPU acceleration of the local AI chat (see [GPU drivers](#gpu-drivers)).

## Installer package (recommended for a service) {#installer-package}

The **MSI** installs ContextIndex for the whole computer and runs it as a Windows service. It is the right choice for one PC that serves
ContextIndex all the time. Steps 1 to 5 below describe the archive, which stays the choice for use under your own account.

1. Download `contextindex-0.9.0-beta.4-win-x64.msi` and `SHA256SUMS.txt` from the project's GitHub Releases page and compare the
   checksum with its line in `SHA256SUMS.txt` ([Verify a download](./verify-download)):

   ```powershell
   (Get-FileHash .\contextindex-0.9.0-beta.4-win-x64.msi -Algorithm SHA256).Hash.ToLower()
   ```

2. Install it in an **elevated** PowerShell (or double-click the file and approve the administrator prompt):

   ```powershell
   msiexec /i contextindex-0.9.0-beta.4-win-x64.msi
   ```

   The package is not Authenticode-signed, so SmartScreen may warn when you open it ([SmartScreen](#smartscreen)).
3. Open a **new** terminal (the `PATH` has changed) and check the service:

   ```powershell
   contextindex service status
   ```

4. Open **http://127.0.0.1:5184** and complete the [first-run setup](../getting-started/first-run-setup). It asks for a one-time setup
   token, which the service writes to the Event Log (below).

| What | Where |
|---|---|
| The program | `C:\Program Files\ContextIndex` (the contents of the archive) |
| The CLI | The `cli` folder is added to the system `PATH`: `contextindex` works in every new terminal |
| The service | `ContextIndex`, start *Automatic (Delayed Start)*, account *LocalService*; it is started at the end of the installation |
| The data directory | `C:\ProgramData\ContextIndex`, not your `%LOCALAPPDATA%\ContextIndex` |
| The log and the setup token | Event Viewer → *Windows Logs → Application*, source `ContextIndex` (the token is a warning: `ContextIndex has no users yet. First-run setup token: …`) |

The service behaves as described in [Run as a Windows service](#run-as-a-windows-service): its own data directory, source folders
that its account must be able to read, and the AI chat on the CPU. The installer refuses to run when a `ContextIndex` service that
it did not install already exists (for example one registered from an archive): remove that one first with `contextindex service uninstall`
in an elevated terminal. The data directory is kept.

**Upgrade:** run the MSI of the new version; it removes the old version with its service, installs the new files and starts the
service again. The installer refuses an older version. [Upgrading](./upgrading#installer-packages) has the steps, and the in-app
updater only shows the command ([Updates](../administration/updates)).

**Remove:** *Settings → Apps → Installed apps → ContextIndex → Uninstall*, or in an elevated terminal:

```powershell
msiexec /x contextindex-0.9.0-beta.4-win-x64.msi
```

This removes the program, the service and the `PATH` entry. The data directory `C:\ProgramData\ContextIndex` is kept; delete it
yourself if you no longer need it ([Uninstall](./uninstall)).

**After an interactive installation** a window shows the setup token and the address of the setup page, each with a copy button. If the service has not written the token after 20 seconds, the window says where to look. A silent installation (`/qn`, `/passive`) shows no window.

**A tray icon instead of a service** (for a computer you work on): pass `CONTEXTINDEX_MODE=tray`. No service is registered; the installer runs [`contextindex tray install`](#5-start-automatically-at-sign-in) for the installing user, with that user's data directory. Upgrades keep the choice. Uninstalling removes the sign-in task of the uninstalling user only; other users run `contextindex tray uninstall` first.

```powershell
msiexec /i contextindex-0.9.0-beta.4-win-x64.msi CONTEXTINDEX_MODE=tray
```

## 1. Download and verify {#1-download-and-verify}

Download `contextindex-<version>-win-x64.zip` and `SHA256SUMS.txt` from the project's GitHub Releases page. Compare the checksum in
PowerShell:

```powershell
$expected = (Select-String -Path .\SHA256SUMS.txt -Pattern 'win-x64.zip').Line.Split(' ')[0]
$actual   = (Get-FileHash .\contextindex-<version>-win-x64.zip -Algorithm SHA256).Hash.ToLower()
$expected -eq $actual   # True
```

Recommended: check the signature of `SHA256SUMS.txt` with cosign, and optionally the build provenance with the GitHub CLI
(`gh attestation verify .\contextindex-<version>-win-x64.zip --repo context-index/ContextIndex`); both commands are on
[Verify a download](./verify-download#signature).

## 2. Extract {#2-extract}

Extract the archive into a folder of its own, for example under `%LOCALAPPDATA%\Programs`:

```powershell
$target = "$env:LOCALAPPDATA\Programs\ContextIndex"
New-Item -ItemType Directory -Force $target | Out-Null
Expand-Archive .\contextindex-<version>-win-x64.zip -DestinationPath $target
# result: %LOCALAPPDATA%\Programs\ContextIndex\contextindex-<version>-win-x64\web and \cli
```

Keep one folder per version: an [upgrade](./upgrading) extracts the new version next to the old one and never over the running files.
No administrator rights are needed when you install into your own profile.

## 3. Start {#3-start}

Start the web host:

```powershell
& "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\web\ContextIndex.Web.exe"
```

or double-click `web\ContextIndex.Web.exe` in Explorer. A console window shows the log:

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: C:\Users\<you>\AppData\Local\ContextIndex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

Open **http://127.0.0.1:5184** and complete the [first-run setup](../getting-started/first-run-setup). Closing the console window (or
<kbd>Ctrl</kbd>+<kbd>C</kbd>) stops ContextIndex; running indexing runs are marked <span class="ci-ui" data-key="ChatStatusInterrupted">Interrupted</span> and the next
start continues incrementally.

### SmartScreen {#smartscreen}

The Windows binaries are not Authenticode-signed. When you start `ContextIndex.Web.exe` from a downloaded archive for the first time,
Microsoft Defender SmartScreen may show *Windows protected your PC*. Check the download with `SHA256SUMS.txt` first, then choose
*More info* → *Run anyway*. Alternatively remove the download mark from the archive before extracting it:
`Unblock-File .\contextindex-<version>-win-x64.zip`. Smart App Control and the other details:
[Verify a download](./verify-download#windows-smartscreen).

## 4. Put the CLI on the PATH {#4-put-the-cli-on-the-path}

The command-line tool is `cli\contextindex.exe`. Add the folder to your user `PATH` so that `contextindex` works in every terminal and
coding agents can start `contextindex mcp`:

```powershell
$cli = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\cli"
[Environment]::SetEnvironmentVariable('Path', [Environment]::GetEnvironmentVariable('Path', 'User') + ";$cli", 'User')
# open a new terminal, then:
contextindex info
```

`contextindex info` prints the version, the data directory, the database and the installed models as JSON. After an upgrade, change
the `PATH` entry to the new folder (or use the absolute path in your MCP configuration). The settings dialog instead of PowerShell, and
what to do when `contextindex` is *not recognized*: [Installing the CLI](../cli/install.md#windows).

## 5. Start automatically at sign-in {#5-start-automatically-at-sign-in}

`contextindex tray install` starts ContextIndex at every sign-in, with an icon in the notification area. It needs no administrator rights ([the CLI on the PATH](#4-put-the-cli-on-the-path)):

```powershell
contextindex tray install --start
```

The web host runs under your account without a console window: the data directory, the key ring and the GPU are the same as when you start it by hand. The menu of the icon shows the state and health of the server and offers:

- **Stop the server** / **Start the server**
- **Open the dashboard**
- **Show the setup token** (a new installation; the window also opens by itself once)
- **Hide this icon**: the server keeps running; `contextindex tray` shows the icon again

`contextindex tray status` shows whether it runs and starts at sign-in, `contextindex tray uninstall` stops the server and removes the sign-in task. After you extract a new version, run `tray uninstall` with the old one and `tray install` with the new one.

## Run as a Windows service {#run-as-a-windows-service}

The web host runs natively as a Windows service: it reports its state to the Service Control Manager, uses the folder of
`ContextIndex.Web.exe` as its content root and writes warnings and errors to the Event Log as well. Extract the archive to a
machine-wide folder (for example `C:\Program Files\ContextIndex`), then, in an **elevated** PowerShell:

```powershell
& "C:\Program Files\ContextIndex\contextindex-<version>-win-x64\cli\contextindex.exe" service install
contextindex service status
```

[`contextindex service install`](../cli/service.md) registers the service `ContextIndex` (start *Automatic (Delayed Start)*, account
*LocalService*, restart after failures), gives it the data directory `C:\ProgramData\ContextIndex`, registers the Event Log source and
starts it. Details, the options and updates: [Running as a service](../administration/running-as-a-service.md#windows-service).

| Point | Why |
|---|---|
| The service has its **own data directory** | The default data directory belongs to the account that runs the process. The service uses `C:\ProgramData\ContextIndex`, not your `%LOCALAPPDATA%\ContextIndex`: its first start is a new installation with its own first-run setup. To serve your existing installation, see [Existing installation](../administration/running-as-a-service.md#existing-installation). |
| Keep the same account for good | On Windows the key ring is protected with DPAPI for the account that runs ContextIndex. Another account cannot decrypt it: users have to sign in again, and the saved database passwords and the PostgreSQL connection of the management database cannot be read. |
| Run the CLI with the service's data directory | `contextindex --data C:\ProgramData\ContextIndex …`. Commands that need stored secrets need the service account's key ring; use the web interface for them. |
| Source folders must be readable by the service account | *LocalService* cannot read your user profile and reads network shares anonymously. Grant read access (`icacls C:\repos /grant "NT AUTHORITY\LocalService:(OI)(CI)RX"`) or use `--account NetworkService`. |
| Expect the AI chat on the CPU | Services run without a desktop session; the GPU driver's Vulkan loader often cannot be used there (*The Vulkan driver could not be initialized*). |
| Logs | Warnings and errors (including the one-time setup token) in the Event Viewer: *Windows Logs → Application*, source `ContextIndex`. |

For a personal installation, the [scheduled task](#5-start-automatically-at-sign-in) is simpler and keeps your data directory and the
GPU.

## Firewall and network {#firewall-and-network}

In Local mode, ContextIndex listens only on `127.0.0.1:5184`. Nothing is reachable from other computers, and Windows does not ask for a
firewall rule.

**Another port.** Start it with `--urls`:

```powershell
.\ContextIndex.Web.exe --urls http://127.0.0.1:5185
```

or set the environment variable `ASPNETCORE_URLS`. If the port is taken, the start fails with an *address already in use* error from
the web server; choose another port.

**Access from other computers.** This turns a personal installation into a server. Prefer a real team setup (Central mode behind a
reverse proxy with HTTPS, see [Deployment modes](../administration/deployment-modes)). If you still want to try it on a trusted
network:

1. Listen on all interfaces: `--urls http://0.0.0.0:5184`.
2. Allow the host name the others use: in Local mode only `localhost`, `127.0.0.1` and `[::1]` are accepted, every other host name gets
   *400 Bad Request*. Set `AllowedHosts`, for example `$env:AllowedHosts = 'localhost;127.0.0.1;mypc.lan'`.
3. Allow the port in the firewall (as administrator):
   `New-NetFirewallRule -DisplayName 'ContextIndex' -Direction Inbound -Protocol TCP -LocalPort 5184 -Action Allow -Profile Private`.
4. The first-run setup needs the setup token from the console or the log (from any computer); a sign-in from another computer counts
   towards the lockout (5 wrong passwords lock the account for 15 minutes).

## Configuration {#configuration}

Settings that are not in the web interface are configuration keys (see the
[configuration reference](../administration/configuration-reference)). On Windows, set them as **user environment variables**, with
`__` as the separator:

```powershell
[Environment]::SetEnvironmentVariable('ContextIndex__DataDirectory', 'C:\ContextIndex\data', 'User')
```

Environment variables survive upgrades and are read by the web host **and** the CLI. `web\appsettings.json` also works for the web
host, but it is replaced with every new version, and the CLI does not read it.

## GPU drivers {#gpu-drivers}

The local AI chat uses a GPU through **Vulkan**, which every current GPU driver installs (`C:\Windows\System32\vulkan-1.dll`). Install
the current driver of your GPU vendor (NVIDIA, AMD or Intel); no CUDA or other SDK is needed. The page **AI → Local AI models** shows
whether the GPU is used and why not. Remote Desktop sessions and accounts without access to the GPU fall back to the CPU. See
[The GPU is not used](../troubleshooting/gpu-not-used).

The release archive also embeds on a GPU through **DirectML**, on any DirectX 12 GPU, with the DirectML of Windows (Windows 11). On
Windows 10 the DirectML of the system is too old: **AI → Models & Embeddings → Hardware** offers Microsoft's DirectML redistributable (about
193 MB downloaded once from nuget.org or your mirror, about 18 MB kept in the data directory; outgoing HTTPS to `api.nuget.org`, or set
`ContextIndex__Embeddings__DirectMlFeed` to `off`). See [DirectML on Windows 10](../user-guide/models-and-embeddings#directml-on-windows-10).
Every GPU failure falls back to the CPU.

## Files and folders {#files-and-folders}

| Path | Content |
|---|---|
| `%LOCALAPPDATA%\Programs\ContextIndex\contextindex-<version>-win-x64\` | The program (where you extracted it) |
| `%LOCALAPPDATA%\ContextIndex\` | The [data directory](../administration/data-directory): databases, key ring, models, backups |

ContextIndex writes no registry entries and nothing to `Program Files`. See [Uninstall](./uninstall).

## Troubleshooting {#troubleshooting}

| Symptom | Cause | Solution |
|---|---|---|
| The console window closes immediately | A startup error; the message disappears with the window. | Start it from a PowerShell window to read the error. |
| *address already in use* | Another program (or a second ContextIndex) uses port 5184. | Stop the other process or use `--urls` with another port. |
| The browser shows *400 Bad Request* | The page was opened under a host name other than `localhost` or `127.0.0.1` in Local mode. | Use `http://127.0.0.1:5184` or set `AllowedHosts`. |
| `contextindex` is not recognized | The `cli` folder is not on the `PATH`, or the terminal was opened before the change. | Add it (step 4) and open a new terminal. |
| After moving to another account, everybody must sign in again and saved PostgreSQL passwords fail | The key ring is bound to the Windows account (DPAPI). | Keep the account, or enter the passwords again. See [Backup and restore](./backup-and-restore#restore-on-another-machine). |

More: [Troubleshooting](../troubleshooting/).

## Related pages {#related-pages}

- [Quick start](../getting-started/quick-start)
- [Upgrading](./upgrading), [Backup and restore](./backup-and-restore), [Uninstall](./uninstall)
- [The data directory](../administration/data-directory)
