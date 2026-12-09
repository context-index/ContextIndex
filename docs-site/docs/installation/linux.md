---
title: "Install on Linux"
description: "Install ContextIndex from the release archive on Linux x64 or ARM64: packages, download and verification, a systemd service with its own user, a reverse proxy, GPU drivers and the data directory."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

This page installs the release archive on **Linux x64 or ARM64**: first for your own use, then as a **systemd service** for a server.
The commands use Debian and Ubuntu package names; other distributions have the same packages under similar names.

## Requirements {#requirements}

| Package | Needed for | Install |
|---|---|---|
| ICU | .NET (always) | Present on almost every distribution (`libicu*`) |
| `libgomp1` | The local AI chat (llama.cpp's OpenMP runtime) | `sudo apt install libgomp1` |
| `git` | Git-aware indexing (optional, recommended) | `sudo apt install git` |
| `libvulkan1` and a GPU driver | GPU acceleration of the local AI chat, **x64 only** (optional) | `sudo apt install libvulkan1 mesa-vulkan-drivers` (AMD, Intel) or the NVIDIA driver |

The archives are built for glibc-based distributions. Alpine and other musl-based distributions are not supported by the release
archives (use the [Docker image](./docker) there). ARM64 runs the local AI chat on the CPU only.

```bash
sudo apt update
sudo apt install libgomp1 git
```

## Installer package (recommended for a service) {#installer-package}

The **deb** (Debian, Ubuntu) and **rpm** (Fedora, RHEL and compatible) packages install ContextIndex as a systemd service in one step.
They are the right choice for one machine that serves ContextIndex all the time. Steps 1 to 3 below describe the archive.

| Package | Distributions | Architectures |
|---|---|---|
| `contextindex-0.9.0-beta.1-linux-x64.deb`, `contextindex-0.9.0-beta.1-linux-arm64.deb` | Debian 12 and Ubuntu (tested), and compatible | x86-64, ARM64 |
| `contextindex-0.9.0-beta.1-linux-x64.rpm`, `contextindex-0.9.0-beta.1-linux-arm64.rpm` | Fedora and AlmaLinux 9 (tested), RHEL 9 and compatible | x86-64, ARM64 |

The packages need systemd and declare their libraries as dependencies (the package manager installs them); the GPU libraries are only
recommended. **Limit:** on `linux-arm64`, the local AI chat needs glibc 2.38 (the llama.cpp libraries); on an older glibc, such as
Debian 12 or RHEL 9 and its rebuilds, only the local chat models fail to load and everything else works.

1. Download the package of your distribution and architecture and `SHA256SUMS.txt` from the project's GitHub Releases page and check
   the file ([Verify a download](./verify-download)):

   ```bash
   sha256sum -c SHA256SUMS.txt --ignore-missing
   ```

2. Install it with the package manager. Debian and Ubuntu:

   ```bash
   sudo apt install ./contextindex-0.9.0-beta.1-linux-x64.deb      # linux-arm64.deb on ARM64
   ```

   Fedora, RHEL and compatible:

   ```bash
   sudo dnf install ./contextindex-0.9.0-beta.1-linux-x64.rpm      # linux-arm64.rpm on ARM64
   ```

3. Check the service and read the one-time setup token of a new installation from the journal:

   ```bash
   contextindex service status
   sudo journalctl -u contextindex -f
   ```

4. Open **http://127.0.0.1:5184** and complete the [first-run setup](../getting-started/first-run-setup).

| What | Where |
|---|---|
| The program | `/opt/contextindex` (the contents of the archive) |
| The CLI | `/usr/bin/contextindex` |
| The service | `contextindex.service`, run by the system user `contextindex`, created and started by `contextindex service install`; it starts at boot |
| The data directory | `/var/lib/contextindex` (mode `0700`), not `~/.local/share/contextindex` |
| The log and the setup token | `journalctl -u contextindex` |

Without a running systemd (for example in a container image build) the package installs only the files and prints how to start the
web host or to run `sudo contextindex service install` later. The unit, its hardening and GPU access are the same as in
[Install as a server](#3-install-as-a-server-systemd-system-service) and on
[Running as a service](../administration/running-as-a-service.md#linux-systemd).

**Upgrade:** install the package of the new version with the same command; the files are replaced and the service restarts (a service
that you stopped or disabled stays so on Debian and Ubuntu). [Upgrading](./upgrading#installer-packages) has the steps.

**Remove:**

```bash
sudo apt remove contextindex      # Debian, Ubuntu
sudo dnf remove contextindex      # Fedora, RHEL and compatible
```

This stops and removes the service and the program. The system user `contextindex` and the data directory `/var/lib/contextindex` are
always kept, also with `apt purge`: delete them yourself if you no longer need them ([Uninstall](./uninstall)).

## 1. Download and verify {#1-download-and-verify}

Download `contextindex-<version>-linux-x64.tar.gz` (or `linux-arm64`) and `SHA256SUMS.txt` from the project's GitHub Releases page, then:

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
# contextindex-<version>-linux-x64.tar.gz: OK
gh attestation verify contextindex-<version>-linux-x64.tar.gz --repo context-index/ContextIndex   # optional: build provenance
```

Recommended: check the signature of `SHA256SUMS.txt` with cosign ([Verify a download](./verify-download#signature)).

## 2. Install for your own use {#2-install-for-your-own-use}

```bash
mkdir -p ~/.local/opt
tar -xzf contextindex-<version>-linux-x64.tar.gz -C ~/.local/opt
~/.local/opt/contextindex-<version>-linux-x64/web/ContextIndex.Web
```

The log shows the data directory and the address:

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: /home/<you>/.local/share/contextindex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

Open **http://127.0.0.1:5184** and complete the [first-run setup](../getting-started/first-run-setup). <kbd>Ctrl</kbd>+<kbd>C</kbd>
stops ContextIndex.

Put the CLI on your `PATH`, for coding agents and the terminal:

```bash
ln -sf ~/.local/opt/contextindex-<version>-linux-x64/cli/contextindex ~/.local/bin/contextindex
contextindex info
```

`~/.local/bin` not on the `PATH`, a link for every account, *command not found*: [Installing the CLI](../cli/install.md#linux).

### Start at sign-in (systemd user service) {#start-at-sign-in-systemd-user-service}

```ini title="~/.config/systemd/user/contextindex.service"
[Unit]
Description=ContextIndex (personal)

[Service]
ExecStart=%h/.local/opt/contextindex-<version>-linux-x64/web/ContextIndex.Web
WorkingDirectory=%h/.local/opt/contextindex-<version>-linux-x64/web
Restart=on-failure
TimeoutStopSec=30

[Install]
WantedBy=default.target
```

```bash
systemctl --user daemon-reload
systemctl --user enable --now contextindex
journalctl --user -u contextindex -f        # the log
```

The user service runs under your account with your data directory (`~/.local/share/contextindex`) and stops when you sign out, unless
lingering is enabled (`loginctl enable-linger $USER`).

## 3. Install as a server (systemd system service) {#3-install-as-a-server-systemd-system-service}

The web host integrates with systemd (`Type=notify`: it reports readiness and shutdown, and logs to the journal with priorities).
[`contextindex service install`](../cli/service.md) sets up the service from the hardened sample unit of the archive
(`contrib/systemd/contextindex.service`). This layout keeps the program, the data and the configuration apart:

| Path | Content |
|---|---|
| `/opt/contextindex/contextindex-<version>-linux-x64/` | The program, one folder per version |
| `/opt/contextindex/current` | A symbolic link to the version in use |
| `/var/lib/contextindex/` | The data directory, owned by the service user (mode `0700`) |
| `/etc/systemd/system/contextindex.service` | The unit |
| `/etc/contextindex/contextindex.env` | Optional: settings with secrets (environment variables), readable only by root |

```bash
# the program
sudo mkdir -p /opt/contextindex
sudo tar -xzf contextindex-<version>-linux-x64.tar.gz -C /opt/contextindex
sudo ln -sfn /opt/contextindex/contextindex-<version>-linux-x64 /opt/contextindex/current

# the service: user, GPU group, data directory, unit, enable and start
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status
sudo journalctl -u contextindex -f
```

`service install` creates the system user `contextindex` (no login shell), adds it to the `render` group for the GPU, creates
`/var/lib/contextindex`, writes the unit with these paths and runs `systemctl enable --now`. Without `sudo` it writes the unit into the
current folder and prints the commands to run. The unit sets the data directory explicitly
(`Environment=ContextIndex__DataDirectory=/var/lib/contextindex`), restarts the host after a failure and hardens it
(`ProtectSystem=strict`, `ProtectHome=read-only`, no capabilities, …) without hiding the GPU. Everything about the unit, its hardening,
GPU access and updates: [Running as a service](../administration/running-as-a-service.md#linux-systemd).

:::warning[The service has its own data directory]

The service uses `/var/lib/contextindex`, not the `~/.local/share/contextindex` of your account: its first start is a **new
installation** with its own first-run setup. To serve an installation you already created, see
[Existing installation](../administration/running-as-a-service.md#existing-installation).

:::

Further settings go into the unit as `Environment=` lines (`sudo systemctl edit contextindex`), secrets into an environment file
that only root can read:

```bash
sudo install -d -m 0700 /etc/contextindex
sudo install -m 0600 /dev/null /etc/contextindex/contextindex.env
sudoedit /etc/contextindex/contextindex.env      # NAME=value lines, for example the PostgreSQL connection string
sudo systemctl edit contextindex                 # add: [Service] EnvironmentFile=/etc/contextindex/contextindex.env
sudo systemctl restart contextindex
```

The service listens on `127.0.0.1:5184`; from another computer, use an SSH tunnel (`ssh -L 5184:127.0.0.1:5184 server`) and
`http://127.0.0.1:5184` in your browser. The setup token for the first-run setup is in the journal
(`sudo journalctl -u contextindex | grep 'setup token'`); a new one:
`sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex`. Alternatively
create the administrator without a browser:

```bash
sudo -u contextindex env CONTEXTINDEX_ADMIN_PASSWORD='<password>' \
  /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex setup-admin admin
```

:::warning[Run the CLI as the service user]

The CLI must use the same data directory, the same database and the same key ring as the service. It reads **only environment
variables** (and `--data`), not `appsettings.json` and not the unit. Run it as the service user with the service's data directory (and
the variables of `contextindex.env`, if you use one), for example
`sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex info`.

:::

### Protect the key ring {#protect-the-key-ring}

On Linux the key ring in `<data>/keys` (it encrypts the saved database passwords, the PostgreSQL connection of `database.json`, OAuth
keys and sign-in cookies) is stored **unencrypted** unless you give ContextIndex a certificate. ContextIndex sets the permissions of
the data directory and `keys/` to `0700`. On a server, add a PFX certificate:

```bash
ContextIndex__DataProtection__CertificatePath=/etc/contextindex/dataprotection.pfx
ContextIndex__DataProtection__CertificatePassword=<password>
```

Keep the certificate with your backups: without it, a restored key ring cannot be read.

### A team server: Central mode behind a reverse proxy {#a-team-server-central-mode-behind-a-reverse-proxy}

For a team, ContextIndex runs in **Central mode** behind a reverse proxy that terminates HTTPS. Add to `contextindex.env` (or as
`Environment=` lines of the unit):

```bash
ContextIndex__DeploymentMode=Central
ContextIndex__PublicBaseUrl=https://contextindex.example.org
ContextIndex__AllowedSourceRoots__0=/srv/sources
ContextIndex__TrustedProxies__0=127.0.0.1
ContextIndex__AllowInsecureHttp=true          # only because the proxy talks plain HTTP to ContextIndex on the same machine
AllowedHosts=contextindex.example.org
ASPNETCORE_URLS=http://127.0.0.1:5184
```

- **Central mode** indexes only folders under `AllowedSourceRoots` and refuses every local path until roots are configured. Put the
  repositories there, readable by the `contextindex` user.
- **The proxy** must pass WebSocket connections (the web interface keeps a live connection). An nginx example:

```nginx
server {
    listen 443 ssl;
    server_name contextindex.example.org;
    # ssl_certificate ... ; ssl_certificate_key ... ;

    location / {
        proxy_pass http://127.0.0.1:5184;
        proxy_http_version 1.1;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection "upgrade";
        proxy_read_timeout 300s;
    }
}
```

Then choose PostgreSQL ([PostgreSQL with pgvector](./postgresql)), configure single sign-on and project permissions. The details of
Central mode are in [Deployment modes](../administration/deployment-modes) and [Security hardening](../administration/security-hardening).

## Git repositories of other users {#git-repositories-of-other-users}

Git refuses to work in a repository owned by another operating system user (*dubious ownership*). When the service user indexes
repositories it does not own, Git-aware indexing does not work for them: a working-tree folder is then read as plain files (no branch,
no commit, no uncommitted-change flags), and a folder with the Git mode <span class="ci-ui" data-key="GitModeRef">Branch / tag / commit</span> fails. Either
let the service user own (or clone) the repositories, or, **for trusted repositories only**, set
`CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true` for the service (Git's ownership check is then disabled for ContextIndex).

## GPU acceleration {#gpu-acceleration}

The NVIDIA Container Toolkit defaults to `compute,utility`. This lets `nvidia-smi` see the GPU while the NVIDIA Vulkan driver and its manifest (ICD) can be missing. Local chat and WebGPU embeddings need that driver. Add `--gpus all -e NVIDIA_DRIVER_CAPABILITIES=compute,utility,graphics` to `docker run` when creating the container. On Kaggle or a Kubernetes cluster that fixes these capabilities, use the NVIDIA acceleration pack (CUDA) when available.

On **Linux x64**, the local AI chat can use NVIDIA, AMD and Intel GPUs through Vulkan:

```bash
sudo apt install libvulkan1 mesa-vulkan-drivers vulkan-tools   # AMD and Intel (Mesa)
# NVIDIA: install the proprietary driver of your distribution (it includes its Vulkan driver), plus libvulkan1
vulkaninfo --summary                                            # lists the devices Vulkan sees
```

A GPU of Vulkan 1.2 or later is needed; software renderers such as llvmpipe are not used. A system service needs access to the GPU
device nodes: the service user must be in the group that owns them, usually `render` (older systems: `video`); `service install` adds it.
The unit does not use the settings that would hide the GPU (`PrivateDevices=`, `ProtectClock=`, `DevicePolicy=`), see
[GPU access](../administration/running-as-a-service.md#gpu-access). On ARM64 the
chat runs on the CPU. See [The GPU is not used](../troubleshooting/gpu-not-used).

## Files and folders {#files-and-folders}

| Path | Content |
|---|---|
| Where you extracted the archive | The program |
| `~/.local/share/contextindex` (or `$XDG_DATA_HOME/contextindex`, or `ContextIndex__DataDirectory`) | The [data directory](../administration/data-directory) |
| The journal (`journalctl`) or your terminal | The log: ContextIndex writes it to the console only |

## Troubleshooting {#troubleshooting}

| Symptom | Cause | Solution |
|---|---|---|
| `Couldn't find a valid ICU package installed on the system.` | ICU is missing. | Install the ICU package of your distribution (`libicu*`). |
| The AI chat cannot load a model: *the native llama.cpp runtime could not be loaded on this platform* | `libgomp1` is missing. | `sudo apt install libgomp1`, restart ContextIndex. |
| *address already in use* | Port 5184 is taken. | Stop the other process or set `ASPNETCORE_URLS=http://127.0.0.1:<port>`. |
| The service user cannot read a source folder | File permissions. | Give the `contextindex` user read access (and execute on the folders), or add it to the owning group. |
| Watch mode does not react to changes in large repositories | The inotify limits of the kernel are reached. The project page shows a warning, administrators get the notification `indexing.watch_failed`, and the message names `fs.inotify.max_user_watches` and `fs.inotify.max_user_instances`. | Raise the two limits (`sysctl`, see [Watch mode stopped](../troubleshooting/indexing-problems#watch-failed)), or use the *Interval* mode. |
| The service starts with an empty installation | It uses its own data directory, `/var/lib/contextindex`, not the one of your account. | See [Existing installation](../administration/running-as-a-service.md#existing-installation). |
| Everybody must sign in again after a restore or a move | The key ring is missing or was replaced. | Restore `keys/` together with the databases (and the certificate, if you use one). |

More: [Troubleshooting](../troubleshooting/).

## Related pages {#related-pages}

- [Docker and Docker Compose](./docker)
- [Upgrading](./upgrading), [Backup and restore](./backup-and-restore), [Uninstall](./uninstall)
- [Deployment modes](../administration/deployment-modes)
