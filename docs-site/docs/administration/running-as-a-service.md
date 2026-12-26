---
title: Running as a service
description: "Run the ContextIndex web host as a Windows service, a systemd service or a launchd daemon: what the host does under a service manager, the data directory of a service, the systemd unit with its hardening and GPU access, updates and the CLI next to a service."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

The web host runs natively as a **Windows service**, as a **systemd service** and as a **launchd daemon** (macOS). The host detects
Windows services and systemd; started from a console, in Docker, by launchd or by tests, it keeps its console behaviour, which is also
what launchd needs (below).

| Platform | Register it with | Sample in the release archive |
|---|---|---|
| Windows | [`contextindex service install`](../cli/service.md) in an elevated terminal | – |
| Linux (systemd) | [`contextindex service install`](../cli/service.md) as root, or the sample unit by hand | `contrib/systemd/contextindex.service` |
| macOS (launchd) | [`contextindex service install`](../cli/service.md) as root (`sudo`), or the sample by hand | `contrib/launchd/local.contextindex.plist` |
| Docker | the container is the service: [Docker](../installation/docker.md) | – |

## Under a service manager {#under-a-service-manager}

- **Windows service** (service name `ContextIndex`): the host reports start and stop to the Service Control Manager. Its content root
  is the folder of `ContextIndex.Web.exe` (its `appsettings.json` and static files), not the service's working directory
  `C:\Windows\System32`. Warnings and errors also go to the Event Log (*Windows Logs → Application*, source `ContextIndex`, registered by
  `service install`), including the one-time setup token of a new installation ([below](#the-setup-token-of-a-new-service)).
- **systemd** (`Type=notify`): the host reports readiness once it serves requests, so `systemctl start` and `systemctl enable --now`
  wait for it, and `STOPPING` when it shuts down. Its log goes to the journal with the right priorities
  (`journalctl -u contextindex -p warning` shows warnings and errors only).
- **launchd**: the host keeps its console lifetime. launchd stops it with `SIGTERM` (graceful, within `ExitTimeOut`, 45 seconds), its
  output goes to the log file of the property list, and the restart requested by the first-run setup happens inside the process.
- **Stopping** (`sc.exe stop`, `systemctl stop`, `launchctl bootout`, a system shutdown) is graceful: running indexing runs end as *Interrupted* and queued
  runs stay queued for the next start, within the host's 30-second shutdown timeout (`TimeoutStopSec=45` in the unit leaves room for
  it). When Windows shuts down it may end a service sooner; runs that were still running are marked *Interrupted* at the next start.
- **A restart requested by the first-run setup** (after you choose the database) ends the process with exit code `75`, and the service
  manager starts it again: on Windows through the recovery actions with *failure actions on non-crash failures*
  (`sc.exe failureflag ContextIndex 1`), under systemd through `Restart=on-failure`. `service install` and the sample unit set both. A
  service set up without them stays stopped after that step: start it again.

## The setup token of a new service {#the-setup-token-of-a-new-service}

A new installation asks for a one-time **setup token** on its setup page, also in a browser on the same machine
([First-run setup](../getting-started/first-run-setup#the-setup-token)). A service has no console you can look at, so read the token
from its log:

| Service manager | Where the token is |
|---|---|
| Windows service | Event Viewer → *Windows Logs → Application*, source `ContextIndex` (a warning: `ContextIndex has no users yet. First-run setup token: …`) |
| systemd | `journalctl -u contextindex` |
| launchd | `sudo tail -f /Library/Logs/ContextIndex/contextindex.log` (the file the property list names in `StandardOutPath`) |
| Docker | `docker logs <container>` or `docker compose logs contextindex` |

The token is valid 30 minutes. For a new one, select <span class="ci-ui" data-key="SetupTokenRequest">Request a new token</span> on the setup page (it appears in
the log), or issue one on the server **as the service account**, with the service's data directory, so it reaches the right
installation:

```bash
sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex   # Linux
sudo -u _contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data "/Library/Application Support/ContextIndex"   # macOS
docker compose exec contextindex contextindex setup-token --new                                                  # Docker
```

On Windows, run `contextindex setup-token --new` with `ContextIndex__DataDirectory` set to the service's data directory, as an
account that may read it. Or create the administrator without the browser: `contextindex setup-admin <user>` (it prints the
administrator's recovery codes once). Details: [Password recovery → The setup token](./password-recovery#the-setup-token).

## Data directory of a service {#data-directory-of-a-service}

Without configuration the [data directory](./data-directory.md) is a folder of the **account** the process runs as:
`%LOCALAPPDATA%\ContextIndex` (Windows), `~/.local/share/contextindex` (Linux) or `~/Library/Application Support/ContextIndex` (macOS).
A service runs as another account (Windows: *LocalService*; Linux: the system user `contextindex`; macOS: the system user
`_contextindex`), so its default would be a different
folder (`C:\Windows\ServiceProfiles\LocalService\AppData\Local\ContextIndex`, the system user's home) with a **new, empty
installation**: not the projects, users and settings you created interactively. Therefore:

- `service install`, the systemd sample and the launchd sample always set the data directory explicitly (`ContextIndex__DataDirectory`):
  `%ProgramData%\ContextIndex` on Windows, `/var/lib/contextindex` on Linux, `/Library/Application Support/ContextIndex` on macOS
  (`--data <dir>` chooses another one).
- `service install` says whether that directory already contains an installation and, when it does not while your account's default
  data directory does, that the service will **not** use your installation.
- A service that runs without a configured data directory logs a warning at every start (Event Log or journal). It names the directory
  it uses and says whether a new, empty installation was created there.

### Existing installation {#existing-installation}

To keep serving the installation you created interactively, either run the service under your own account with your data directory,
or move the installation into the service's data directory.

**Your own account:**

- **Windows:** `contextindex service install --data "$env:LOCALAPPDATA\ContextIndex" --no-start` (PowerShell, elevated), then set your
  account on the *Log On* tab of the service in `services.msc` (this also grants the *Log on as a service* right) and start it. Do not
  start it before: the key ring of that folder can be read only by your account.
- **Linux:** `sudo contextindex service install --user <you> --data /home/<you>/.local/share/contextindex --web …`. The unit keeps that
  folder writable despite `ProtectHome=read-only`.
- **macOS:** `sudo contextindex service install --user <you> --data "/Users/<you>/Library/Application Support/ContextIndex" --web …`;
  the daemon then runs as you, also without a login. Or use a launch agent, which runs as you while you are logged in
  ([below](#launch-agent)).

**Moving it:** stop the interactive host and copy the whole data directory into the service's one. Linux:

```bash
sudo cp -a ~/.local/share/contextindex/. /var/lib/contextindex/ && sudo chown -R contextindex: /var/lib/contextindex
```

macOS:

```bash
sudo cp -a ~/Library/Application\ Support/ContextIndex/. "/Library/Application Support/ContextIndex/" && sudo chown -R _contextindex:_contextindex "/Library/Application Support/ContextIndex"
```

On Windows the key ring (`keys\`) is encrypted with DPAPI for the account that created it, so after copying it to another account users
sign in again and saved database connector passwords must be entered again. With a Data Protection certificate
(`ContextIndex__DataProtection__CertificatePath`) the key ring moves with the folder on every platform.

### The CLI next to a service {#the-cli-next-to-a-service}

CLI commands for a service installation need its data directory: `contextindex --data <service data directory> …`. On Linux and macOS
run them as the service user, so that new files belong to it:

```bash
sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex info                                # Linux
sudo -u _contextindex /opt/contextindex/current/cli/contextindex --data "/Library/Application Support/ContextIndex" info      # macOS
```

On Windows the key ring belongs to the service account; use the web interface for anything that involves stored secrets. See
[CLI reference](../cli/index.md#the-data-directory).

## Windows service {#windows-service}

In an **elevated** terminal (*Run as administrator*; without it the command stops and says so), with the release archive extracted to a
machine-wide folder (the service account cannot read folders inside user profiles):

```powershell
& "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\cli\contextindex.exe" service install
contextindex service status       # state, start type, account, executable, data directory, Event Log source (exit code 0 = running)
contextindex service uninstall    # stops it (gracefully) and removes it; the data directory is kept
```

`service install` uses `web\ContextIndex.Web.exe` next to the `cli\` folder (`--web <path>` for another one) and:

1. creates the data directory (`--data`, default `C:\ProgramData\ContextIndex`) with access for SYSTEM, Administrators and the
   service account only (an existing directory keeps its permissions and the service account is added);
2. registers the service with `sc.exe create`: start *Automatic (Delayed Start)*, account `NT AUTHORITY\LocalService` (`--account
   NetworkService` or `LocalSystem`; a user account afterwards in `services.msc`, *Log On* tab), and recovery actions: restart after
   5 s, 30 s and then every 60 s (`sc.exe failure ContextIndex reset= 86400 actions= restart/5000/restart/30000/restart/60000`,
   `sc.exe failureflag ContextIndex 1`);
3. sets the service environment `ContextIndex__DataDirectory=<data directory>` (the registry value `Environment` of the service);
4. registers the Event Log source `ContextIndex` and starts the service.

More settings go into the same `Environment` value (one `NAME=value` per line, for example `ASPNETCORE_URLS=http://127.0.0.1:5200`) or
into `web\appsettings.json`.

- **Network shares.** *LocalService* reads the network anonymously; source folders on a network share need `--account NetworkService`
  (the computer account) or a user account.
- **Local source folders** that are not readable by all users need read access for the service account:
  `icacls C:\repos /grant "NT AUTHORITY\LocalService:(OI)(CI)RX"`.
- **Update:** extract the new version into its own folder, then

  ```powershell
  sc.exe stop ContextIndex
  sc.exe config ContextIndex binPath= "\"C:\Program Files\ContextIndex\contextindex-1.2.4-win-x64\web\ContextIndex.Web.exe\""
  sc.exe start ContextIndex
  ```

## Linux (systemd) {#linux-systemd}

Extract each release into its own folder and let `/opt/contextindex/current` point to the version in use, then, as root:

```bash
sudo ln -sfn /opt/contextindex/contextindex-1.2.3-linux-x64 /opt/contextindex/current
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status                 # or: systemctl status contextindex
journalctl -u contextindex -f               # the log, with the one-time setup token of a new installation
sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex   # a new setup token
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

`service install` creates the system user `contextindex` when it is missing (`--user` for another one; `useradd --system`, no login
shell), adds it to the `render` group (GPU access, see below; `video` on systems without `render`), creates the data directory
(`--data`, default `/var/lib/contextindex`, mode `0700`), writes `/etc/systemd/system/contextindex.service` from the sample unit with
this installation's paths and runs `systemctl daemon-reload` and `systemctl enable --now contextindex.service`. Without root it writes
the unit into the current folder and prints these commands for `sudo`. Pass `--web` with the `current` link as above: without it the
unit points to the versioned folder the CLI runs from.

**Update:** extract the new version, switch the link, `sudo systemctl restart contextindex`.

### The unit {#the-unit}

`contrib/systemd/contextindex.service` can also be installed by hand; its comments list the commands. Its main settings:

| Setting | Why |
|---|---|
| `Type=notify` | The host reports readiness and shutdown. |
| `User=contextindex`, `Group=contextindex` | A dedicated system user without a login shell. |
| `WorkingDirectory=/opt/contextindex/current/web`, `ExecStart=/opt/contextindex/current/web/ContextIndex.Web` | The web host of the version in use. |
| `Environment=ContextIndex__DataDirectory=/var/lib/contextindex` | Always explicit (see [above](#data-directory-of-a-service)). |
| `StateDirectory=contextindex`, `StateDirectoryMode=0700` | systemd creates the data directory for the service user. |
| `CacheDirectory=contextindex`, `Environment=XDG_CACHE_HOME=/var/cache/contextindex` | Caches of native libraries, for example the Vulkan shader cache of the AI chat. |
| `Restart=on-failure`, `RestartSec=5` | Restarts after a crash and after the restart requested by the first-run setup. |
| `TimeoutStopSec=45` | Room for the graceful 30-second shutdown. |

**Hardening:** `NoNewPrivileges`, `ProtectSystem=strict` with `ReadWritePaths=` the data directory, `ProtectHome=read-only`,
`PrivateTmp`, `UMask=0077`, no capabilities (`CapabilityBoundingSet=`), `ProtectKernelTunables`, `ProtectKernelModules`,
`ProtectKernelLogs`, `ProtectControlGroups`, `ProtectHostname`, `RestrictNamespaces`, `RestrictRealtime`, `RestrictSUIDSGID`,
`LockPersonality` and `RestrictAddressFamilies=AF_UNIX AF_INET AF_INET6 AF_NETLINK`. `systemd-analyze security contextindex` rates it
3.8, *OK*.

Further settings go into `Environment=` lines; secrets such as a PostgreSQL connection string belong into an `EnvironmentFile=` that
only root can read (the unit has a commented `EnvironmentFile=-/etc/contextindex/contextindex.env`). After a change:
`sudo systemctl daemon-reload && sudo systemctl restart contextindex`.

- **Source folders** must be readable by the service user: `/srv/...` with suitable permissions, or grant it access
  (`setfacl -R -m u:contextindex:rX /srv/repos`). Home directories stay read-only to it and are often private (mode `0750`).
- **Port and mode:** `Environment=ASPNETCORE_URLS=http://127.0.0.1:5200`, `Environment=ContextIndex__DeploymentMode=Central`, … (see
  [Deployment modes](./deployment-modes.mdx)).
- **PostgreSQL on the same machine:** add `After=postgresql.service` to the `[Unit]` section.

### GPU access {#gpu-access}

The AI chat runs local models on a GPU through Vulkan ([The GPU is not used](../troubleshooting/gpu-not-used.mdx)). The unit
deliberately does **not** use `PrivateDevices=`, `ProtectClock=` (older systemd versions implement it with a device allow-list) or
`DevicePolicy=`, which would hide `/dev/dri` and `/dev/nvidia*`, and not `MemoryDenyWriteExecute=` (the .NET JIT compiler needs it off).

- The service user needs the group that owns the render nodes: usually `render`, on older systems `video` (`ls -l /dev/dri`;
  `sudo usermod -aG render contextindex`, or `SupplementaryGroups=render` in the unit if the group exists). `service install` does this.
- NVIDIA's proprietary driver uses `/dev/nvidia*`, which is normally accessible to every user.
- If you restrict devices anyway (`DevicePolicy=closed`), allow the GPU explicitly:

  ```ini
  DeviceAllow=char-drm rw
  DeviceAllow=/dev/nvidiactl rw
  DeviceAllow=/dev/nvidia0 rw
  DeviceAllow=/dev/nvidia-uvm rw
  ```

## macOS (launchd) {#macos-launchd}

Extract each release into its own folder and let `/opt/contextindex/current` point to the version in use, then:

```bash
sudo ln -sfn /opt/contextindex/contextindex-1.2.3-osx-arm64 /opt/contextindex/current
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status                                   # or: launchctl print system/local.contextindex
sudo tail -f /Library/Logs/ContextIndex/contextindex.log      # the log, with the one-time setup token of a new installation
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

`service install` needs root (without it, it stops and says so). It creates the hidden system user `_contextindex` with `dscl` when it is
missing (`--user` for another one; a group of the same name, no login shell, no password), creates the data directory (`--data`,
default `/Library/Application Support/ContextIndex`, mode `0700`) and the log file `/Library/Logs/ContextIndex/contextindex.log`
(readable by the service user only, in a folder that belongs to root), writes `/Library/LaunchDaemons/local.contextindex.plist` from the
sample with this installation's paths and runs `launchctl enable` and `launchctl bootstrap system …`. The daemon starts with the computer,
without a login. Pass `--web` with the `current` link as above: without it the property list points to the versioned folder the CLI
runs from.

**Update:** extract the new version, switch the link, `sudo launchctl kickstart -k system/local.contextindex`.

### The property list {#the-property-list}

`contrib/launchd/local.contextindex.plist` can also be installed by hand; its comments list the commands (the user must exist). Its main
keys:

| Key | Why |
|---|---|
| `Label` `local.contextindex` | The name of the daemon for `launchctl` (`--name` changes it to `local.<name>`). |
| `ProgramArguments`, `WorkingDirectory` | The web host of the version in use (`/opt/contextindex/current/web`). |
| `UserName`, `GroupName` `_contextindex` | A hidden system user without a login shell. |
| `EnvironmentVariables`: `ContextIndex__DataDirectory` | Always explicit (see [above](#data-directory-of-a-service)). |
| `EnvironmentVariables`: `PATH` | launchd's own `PATH` has no Homebrew folders; this one finds Git installed with Homebrew. |
| `Umask` `63` (`0077`) | New files are readable by the service user only. |
| `RunAtLoad`, `KeepAlive` with `SuccessfulExit` `false` | Starts with the computer and restarts after a crash or a non-zero exit (also exit code `75` after an in-app update), not after a regular stop. |
| `ExitTimeOut` `45` | Room for the graceful 30-second shutdown. |
| `StandardOutPath`, `StandardErrorPath` | The log file. |

Further settings go into `EnvironmentVariables` (for example `ASPNETCORE_URLS`). After a change:
`sudo launchctl bootout system/local.contextindex`, then `sudo launchctl bootstrap system /Library/LaunchDaemons/local.contextindex.plist`.

- **Source folders** must be readable by the service user (for example `sudo chmod -R +a "_contextindex allow read,list,search,readattr,file_inherit,directory_inherit" /path/to/repos`).
  macOS also protects Desktop, Documents, Downloads, iCloud Drive and external volumes: a daemon cannot read them without *Full Disk
  Access* for `ContextIndex.Web` (*System Settings → Privacy & Security*). Keep repositories that the daemon indexes elsewhere, for
  example under `/Users/Shared` or `/opt`.
- **GPU:** the AI chat uses Metal on Apple Silicon; no group membership is needed.

### Launch agent {#launch-agent}

To run ContextIndex as **your** user while you are logged in (your data directory, your repositories, no separate user), write a launch
agent instead: [Start at login (launchd)](../installation/macos.md#4-start-at-login-launchd). `contextindex service` manages only the
daemon.

## Instead of a service: the tray icon (Windows) {#tray-icon}

A Windows service cannot show an icon: it runs in a session without a desktop. On a computer someone works on, [`contextindex tray`](../cli/reference.mdx#tray) is the alternative: the web host runs as a normal process of the signed-in user, starts at sign-in and is stopped and started from its icon in the notification area ([how to set it up](../installation/windows.md#5-start-automatically-at-sign-in)). It runs only while you are signed in, and it uses your own data directory. For a server without a desktop session, install the service.

## Related pages {#related-pages}

- [contextindex service](../cli/service.md): the command, its options, output and exit codes.
- [The data directory](./data-directory.md) and [Deployment modes](./deployment-modes.mdx).
- [Windows](../installation/windows.md), [Linux](../installation/linux.md) and [macOS](../installation/macos.md) installation.
- [Upgrading](../installation/upgrading.md).
