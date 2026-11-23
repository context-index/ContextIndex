---
title: "Install on Linux"
description: "Install ContextIndex from the release archive on Linux x64 or ARM64: packages, download and verification, a systemd service with its own user, a reverse proxy, GPU drivers and the data directory."
---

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

## 1. Download and verify {#1-download-and-verify}

Download `contextindex-<version>-linux-x64.tar.gz` (or `linux-arm64`) and `SHA256SUMS` from the project's GitHub Releases page, then:

```bash
sha256sum -c SHA256SUMS --ignore-missing
# contextindex-<version>-linux-x64.tar.gz: OK
gh attestation verify contextindex-<version>-linux-x64.tar.gz --repo <owner>/<repository>   # optional: build provenance
```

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

ContextIndex has no special systemd integration; it runs as an ordinary process (`Type=exec`). This layout keeps the program, the
data and the configuration apart:

| Path | Content |
|---|---|
| `/opt/contextindex/<version>/` | The program, one folder per version |
| `/opt/contextindex/current` | A symbolic link to the version in use |
| `/var/lib/contextindex/` | The data directory, owned by the service user |
| `/etc/contextindex/contextindex.env` | The configuration (environment variables), readable only by root and the service user |

```bash
# a system user without a login shell
sudo useradd --system --home-dir /var/lib/contextindex --shell /usr/sbin/nologin contextindex
sudo install -d -o contextindex -g contextindex -m 0700 /var/lib/contextindex

# the program
sudo mkdir -p /opt/contextindex
sudo tar -xzf contextindex-<version>-linux-x64.tar.gz -C /opt/contextindex
sudo mv /opt/contextindex/contextindex-<version>-linux-x64 /opt/contextindex/<version>
sudo ln -sfn /opt/contextindex/<version> /opt/contextindex/current

# the configuration
sudo install -d -m 0750 -g contextindex /etc/contextindex
sudo tee /etc/contextindex/contextindex.env > /dev/null <<'EOF'
ContextIndex__DataDirectory=/var/lib/contextindex
EOF
sudo chmod 0640 /etc/contextindex/contextindex.env && sudo chgrp contextindex /etc/contextindex/contextindex.env
```

```ini title="/etc/systemd/system/contextindex.service"
[Unit]
Description=ContextIndex
After=network-online.target
Wants=network-online.target

[Service]
Type=exec
User=contextindex
Group=contextindex
EnvironmentFile=/etc/contextindex/contextindex.env
WorkingDirectory=/opt/contextindex/current/web
ExecStart=/opt/contextindex/current/web/ContextIndex.Web
Restart=on-failure
TimeoutStopSec=30
NoNewPrivileges=true
PrivateTmp=true
# GPU acceleration of the local AI chat (optional): access to the GPU device nodes
# SupplementaryGroups=render video

[Install]
WantedBy=multi-user.target
```

```bash
sudo systemctl daemon-reload
sudo systemctl enable --now contextindex
sudo journalctl -u contextindex -f
```

The service listens on `127.0.0.1:5184`. The setup token for the first-run setup is in the journal
(`sudo journalctl -u contextindex | grep 'one-time token'`); on the server itself, through an SSH tunnel
(`ssh -L 5184:127.0.0.1:5184 server`) and `http://127.0.0.1:5184` in your browser, no token is needed in Local mode. Alternatively
create the administrator without a browser:

```bash
sudo -u contextindex env ContextIndex__DataDirectory=/var/lib/contextindex \
  CONTEXTINDEX_ADMIN_PASSWORD='<password>' /opt/contextindex/current/cli/contextindex setup-admin admin
```

:::warning[Run the CLI as the service user]

The CLI must use the same data directory, the same database and the same key ring as the service. It reads **only environment
variables** (and `--data`), not `appsettings.json`. Run it as the service user with the variables of `contextindex.env`, for example
`sudo -u contextindex env $(sudo cat /etc/contextindex/contextindex.env | xargs) /opt/contextindex/current/cli/contextindex info`.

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

For a team, ContextIndex runs in **Central mode** behind a reverse proxy that terminates HTTPS. Add to `contextindex.env`:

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
no commit, no uncommitted-change flags), and a folder with the Git mode <span class="ci-ui">Branch / tag / commit</span> fails. Either
let the service user own (or clone) the repositories, or, **for trusted repositories only**, set
`CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true` in `contextindex.env` (Git's ownership check is then disabled for ContextIndex).

## GPU acceleration {#gpu-acceleration}

On **Linux x64**, the local AI chat can use NVIDIA, AMD and Intel GPUs through Vulkan:

```bash
sudo apt install libvulkan1 mesa-vulkan-drivers vulkan-tools   # AMD and Intel (Mesa)
# NVIDIA: install the proprietary driver of your distribution (it includes its Vulkan driver), plus libvulkan1
vulkaninfo --summary                                            # lists the devices Vulkan sees
```

A GPU of Vulkan 1.2 or later is needed; software renderers such as llvmpipe are not used. A system service needs access to the GPU
device nodes: add the service user to the `render` and `video` groups (`SupplementaryGroups=render video` in the unit). On ARM64 the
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
| Watch mode does not react to changes in large repositories | The inotify limits of the kernel are reached; the log shows `Cannot watch folder … of …`. | Raise `fs.inotify.max_user_watches` and `fs.inotify.max_user_instances` (`sysctl`), or use the *Interval* mode. |
| Everybody must sign in again after a restore or a move | The key ring is missing or was replaced. | Restore `keys/` together with the databases (and the certificate, if you use one). |

More: [Troubleshooting](../troubleshooting/).

## Related pages {#related-pages}

- [Docker and Docker Compose](./docker)
- [Upgrading](./upgrading), [Backup and restore](./backup-and-restore), [Uninstall](./uninstall)
- [Deployment modes](../administration/deployment-modes)
