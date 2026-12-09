---
title: "contextindex service"
description: "Register the web host as a Windows service, a systemd service or a launchd daemon, remove it and show its state: options, what each step does, the output, the data directory notes and the exit codes."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex service` registers the **web host** of a release archive as an operating-system service, removes it again and shows its
state. It works with **Windows services**, **systemd** (Linux) and **launchd** (macOS).

```text
contextindex service install [--web <path>] [--data <dir>] [--name <name>] [--account LocalService|NetworkService|LocalSystem]
                             [--user <user>] [--no-start]
contextindex service uninstall [--name <name>]
contextindex service status [--name <name>]
```

Unlike the other commands, `service` opens no database and needs no data directory of its own. It runs the operating system's tools
(`sc.exe`, the registry, `useradd`, `systemctl`, `dscl`, `launchctl`). What the service does once it runs, and the data directory rules behind the
defaults, are on [Running as a service](../administration/running-as-a-service.md).

## Options {#options}

| Option | Effect | Default |
|---|---|---|
| `--web <path>` | The web host executable that the service starts. | `web/ContextIndex.Web[.exe]` next to the `cli/` folder of the release archive this CLI belongs to |
| `--data <dir>` | The service's data directory, set explicitly in the service's environment (`ContextIndex__DataDirectory`). | Windows `%ProgramData%\ContextIndex` (`C:\ProgramData\ContextIndex`); Linux `/var/lib/contextindex`; macOS `/Library/Application Support/ContextIndex` |
| `--name <name>` | The service name. The systemd unit is its lower-case name, the launchd label `local.` and its lower-case name. | `ContextIndex` (unit `contextindex.service`, label `local.contextindex`) |
| `--account <account>` | Windows: the service account, `LocalService`, `NetworkService` or `LocalSystem`. | `LocalService` |
| `--user <user>` | Linux and macOS: the dedicated system user (created when it is missing). | Linux `contextindex`; macOS `_contextindex` |
| `--no-start` | Register (and enable) the service without starting it, for example to change its account first. | the service is started |

`--data` is the global option of every command; for `service install` it names the **service's** data directory, not the one this CLI
call works on. Any other option is an error (see [Arguments and options](./index.md#arguments-and-options)). `contextindex service`
without `install`, `uninstall` or `status` prints the usage above and ends with exit code `2`.

## Windows {#windows}

Run it in an **elevated** terminal (*Run as administrator*). Without administrator rights `install` and `uninstall` stop with
<span class="ci-msg">error: Installing a Windows service requires administrator rights. Run this command in an elevated terminal (Run as
administrator).</span> (or <span class="ci-msg">Removing a Windows service …</span>). Extract the release archive to a machine-wide
folder such as `C:\Program Files\ContextIndex`: the service account usually cannot read folders inside a user profile, and the command
warns when the web host lies under `C:\Users\`.

```powershell
& "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\cli\contextindex.exe" service install
contextindex service status
contextindex service uninstall
```

### install {#windows-install}

1. **The data directory** (`--data`, default `C:\ProgramData\ContextIndex`) is created with access for SYSTEM, Administrators and the
   service account only. An existing directory keeps its permissions, and the service account is added. A data directory inside a user
   profile is left alone: the command says that the service must run as that user (`services.msc`, *Log On* tab) before it is started.
2. **The service** is registered with `sc.exe create`: start type *Automatic (Delayed Start)*, the account `NT AUTHORITY\LocalService`
   (or the one of `--account`), and **recovery actions**: restart after 5 seconds, 30 seconds and then every 60 seconds, the failure
   count reset after a day, also for an error exit code (`sc.exe failure … reset= 86400 actions= restart/5000/restart/30000/restart/60000`
   and `sc.exe failureflag … 1`).
3. **The environment** of the service gets `ContextIndex__DataDirectory=<data directory>` (the registry value `Environment` of the
   service).
4. **The Event Log source** `ContextIndex` (log *Application*) is registered, so warnings and errors appear in the Event Viewer.
5. **The service is started**, unless `--no-start` is given.

```text
Installed the Windows service 'ContextIndex': C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\web\ContextIndex.Web.exe
  account NT AUTHORITY\LocalService, start automatic (delayed), restarts after failures, data directory C:\ProgramData\ContextIndex
  logs: Event Viewer > Windows Logs > Application, source ContextIndex (warnings and errors)
Started. Open http://127.0.0.1:5184 (default address) to complete the first-run setup of a new installation.
```

A service with the same name already exists: <span class="ci-msg">error: A service named 'ContextIndex' already exists. Remove it first:
contextindex service uninstall</span>. A service that was registered but did not start prints
<span class="ci-msg">error: the service was installed but did not start: …</span> and the advice to check the *Application* log (sources
`ContextIndex` and `.NET Runtime`) and to start it with `sc.exe start ContextIndex`.

### uninstall {#windows-uninstall}

Stops the service (gracefully: running indexing runs end as *Interrupted*), deletes it with `sc.exe delete` and removes the Event Log
source when no other ContextIndex service uses it. The events already logged stay in the *Application* log, and **the data directory is
kept**: <span class="ci-msg">The data directory C:\ProgramData\ContextIndex was kept; delete it yourself if it is no longer needed.</span>

### status {#windows-status}

```text
Service 'ContextIndex': Running
  start:          automatic (delayed)
  account:        NT AUTHORITY\LocalService
  executable:     "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\web\ContextIndex.Web.exe"
  data directory: C:\ProgramData\ContextIndex
  Event Log:      source ContextIndex (Application)
```

`status` needs no elevation. A service registered without the variable shows `data directory: not configured (the service account's
default)`.

## Linux (systemd) {#linux}

As **root** the command installs and starts the service. Without root it writes the unit file into the current folder and prints the
commands to run with `sudo`:

```text
Wrote /home/ada/contextindex.service. Installing a systemd service needs root; run:
  sudo useradd --system --user-group --home-dir /var/lib/contextindex --no-create-home --shell /usr/sbin/nologin contextindex
  sudo usermod --append --groups render contextindex
  sudo install -d -m 0700 -o contextindex -g contextindex /var/lib/contextindex
  sudo install -m 0644 /home/ada/contextindex.service /etc/systemd/system/contextindex.service
  sudo systemctl daemon-reload
  sudo systemctl enable --now contextindex.service
Then: systemctl status contextindex.service; journalctl -u contextindex.service -f (the log shows the one-time setup token of a new installation).
```

Pass `--web` with a stable path, for example the `current` link of the [recommended layout](../administration/running-as-a-service.md#linux-systemd):
without it the unit points to the versioned folder the CLI runs from, and an update would need a new unit.

```bash
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

### install {#linux-install}

1. **The service user** `contextindex` (or `--user`) is created when it is missing: a system user with its own group, no login shell
   and the data directory as its home (`useradd --system`).
2. **GPU access:** the user is added to the group `render` (on systems without it: `video`), which owns the GPU render nodes that the
   AI chat's Vulkan backend uses.
3. **The data directory** (`--data`, default `/var/lib/contextindex`) is created with mode `0700` for the service user. Folders above
   a data directory inside an existing user's home are created for that user.
4. **The unit** `/etc/systemd/system/contextindex.service` is written from the sample unit of the release archive
   (`contrib/systemd/contextindex.service`), with this installation's web host, user, group and data directory. For a data directory
   other than `/var/lib/contextindex`, the unit's `ReadWritePaths=` names it, so it stays writable despite `ProtectHome=read-only`.
5. `systemctl daemon-reload` and `systemctl enable --now contextindex.service` (with `--no-start`: `enable` only). Each command is
   printed with a leading `+`.

```text
Installed and started contextindex.service as user 'contextindex' with the data directory /var/lib/contextindex.
Log: journalctl -u contextindex.service -f. Open http://127.0.0.1:5184 (default address) to complete the first-run setup of a new installation.
```

The command stops when systemd is not running (<span class="ci-msg">error: systemd is not running on this machine. Run the web host
directly or under your init system (docs/DEPLOYMENT.md).</span>), when the unit already exists (<span class="ci-msg">error:
/etc/systemd/system/contextindex.service already exists. Remove the service first: contextindex service uninstall</span>) and when a
`systemctl` step fails (it names the step and its exit code and suggests `systemctl status` and `journalctl -xeu`). It warns when the
web host lies under `/home` or `/root`, where the service user may not be able to read it.

### uninstall {#linux-uninstall}

As root: `systemctl disable --now contextindex.service`, `rm -f /etc/systemd/system/contextindex.service` and
`systemctl daemon-reload`. **The service user and the data
directory are kept** (remove them with `userdel` and `rm -r` when you no longer need them). Without root it prints the commands for
`sudo`.

### status {#linux-status}

```text
Service contextindex.service: active (running)
  enabled:        enabled
  unit file:      /etc/systemd/system/contextindex.service
  user:           contextindex
  main process:   48213 (last exit status 0, restarts 0)
  data directory: /var/lib/contextindex
  log:            journalctl -u contextindex.service
```

`status` needs no root.

## macOS (launchd) {#macos}

The command needs **root**: run it with `sudo`. Without root `install` and `uninstall` stop with
<span class="ci-msg">error: Installing a launchd daemon needs root. Run: sudo contextindex service install (with the same options).</span>
(or <span class="ci-msg">Removing a launchd daemon needs root. …</span>) and write nothing. Extract the release archive under
`/opt/contextindex` and pass `--web` with the `current` link of the [recommended layout](../administration/running-as-a-service.md#macos-launchd):
the service user cannot read folders inside your home folder, and the command warns when the web host lies under `/Users`.

```bash
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

### install {#macos-install}

1. **The service user** `_contextindex` (or `--user`) is created with `dscl` when it is missing: a hidden system user with a group of
   the same name and the same id (the highest free id below 500), no login shell (`/usr/bin/false`), no password and the data directory
   as its home.
2. **The data directory** (`--data`, default `/Library/Application Support/ContextIndex`) is created with mode `0700` for the service
   user. Folders above a data directory inside an existing user's home are created for that user.
3. **The log file** `/Library/Logs/ContextIndex/contextindex.log` is created for the service user only (mode `0600`) in a folder that
   belongs to root. It receives the host's console output, including the one-time setup token of a new installation.
4. **The daemon** `/Library/LaunchDaemons/local.contextindex.plist` is written from the sample of the release archive
   (`contrib/launchd/local.contextindex.plist`), with this installation's web host, user, group, data directory and log file.
5. `launchctl enable system/local.contextindex` and `launchctl bootstrap system /Library/LaunchDaemons/local.contextindex.plist`, which
   starts it (with `--no-start`: `enable` only; the daemon then starts at the next boot). Each command is printed with a leading `+`.

```text
Installed and started the launchd daemon local.contextindex as user '_contextindex' with the data directory /Library/Application Support/ContextIndex.
Log: sudo tail -f /Library/Logs/ContextIndex/contextindex.log. Open http://127.0.0.1:5184 (default address) to complete the first-run setup of a new installation.
```

The command stops when the property list already exists (<span class="ci-msg">error: /Library/LaunchDaemons/local.contextindex.plist
already exists. Remove the service first: contextindex service uninstall</span>) and when a step fails (it names the step and its exit
code and suggests `launchctl print system/local.contextindex` and the log file).

### uninstall {#macos-uninstall}

`launchctl bootout system/local.contextindex` (it stops the daemon gracefully and waits for it) and
`rm -f /Library/LaunchDaemons/local.contextindex.plist`. **The service user, the data directory and the log are kept** (remove them with
`dscl . -delete /Users/_contextindex`, `dscl . -delete /Groups/_contextindex` and `rm -r` when you no longer need them).

### status {#macos-status}

```text
Service local.contextindex: running
  property list:  /Library/LaunchDaemons/local.contextindex.plist
  user:           _contextindex
  executable:     /opt/contextindex/current/web/ContextIndex.Web
  main process:   48213 (last exit code (never exited))
  data directory: /Library/Application Support/ContextIndex
  log:            /Library/Logs/ContextIndex/contextindex.log
```

`status` needs no root. A daemon that is installed but not loaded (after `--no-start`) shows `not loaded`.

## Which installation the service serves {#which-installation}

The service never uses the data directory of **your** user account. `install` says what the service will find in its data directory:

- <span class="ci-msg">The data directory … already contains a ContextIndex installation; the service serves it.</span> On Windows it
  adds that the key ring of that folder is encrypted with DPAPI for the account that created it: if that is not the service account,
  users sign in again and saved database connector passwords must be entered again.
- <span class="ci-msg">The service uses the data directory …. It contains no installation yet: the first start creates a new one with
  its own first-run setup.</span> When your own account has an installation in its default data directory, the next line says so:
  <span class="ci-msg">Your user account's installation in … is NOT used by the service.</span>

To serve the installation you created interactively, run the service under your own account with your data directory, or move the
installation: [Existing installation](../administration/running-as-a-service.md#existing-installation).

## Exit codes {#exit-codes}

| Code | `install`, `uninstall` | `status` |
|---|---|---|
| `0` | Done (also: nothing to remove) | The service is running (systemd: `active`; launchd: `running`) |
| `2` | An `error:` line says why: no administrator rights or no root (macOS), the service exists, the web host was not found, systemd is not running, a step failed | The state could not be read |
| `3` | – | Installed, but not running |
| `4` | – | Not installed |

The codes of `status` follow `systemctl status` and the LSB convention, so scripts can test them directly.

## Related pages {#related-pages}

- [Running as a service](../administration/running-as-a-service.md): the service manager integration, the data directory rules, the
  systemd unit and its hardening, GPU access and the launchd daemon.
- [The data directory](../administration/data-directory.md).
- [Windows](../installation/windows.md), [Linux](../installation/linux.md) and [macOS](../installation/macos.md) installation.
- [CLI reference](./index.md).
