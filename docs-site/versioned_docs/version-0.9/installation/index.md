---
title: "Installation"
description: "Choose how to install ContextIndex: release archive per platform, Docker, SQLite or PostgreSQL; what is installed where."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex is installed with a native installer package (Windows, macOS, Debian, Ubuntu, Fedora, RHEL), by extracting an archive or by
starting a container. The archive needs no installer, no registry entry and no system-wide change: the program is a folder, and
everything it stores is in its **data directory**.

## Choose your installation {#choose-your-installation}

| Situation | Installation | Database | Mode |
|---|---|---|---|
| Your own Windows PC | [Windows](./installation/windows) | [SQLite](./installation/sqlite) | Local |
| Your own Linux workstation | [Linux](./installation/linux) | SQLite | Local |
| A Mac with Apple Silicon | [macOS](./installation/macos) | SQLite | Local |
| A quick test, or containers are your standard | [Docker](./installation/docker) | SQLite | Local |
| A server for a team | [Linux](./installation/linux) with a systemd service, or [Docker](./installation/docker) with the PostgreSQL overlay | [PostgreSQL with pgvector](./installation/postgresql) | [Central](./administration/deployment-modes) |

All installations have the same features. The GPU acceleration of the local AI chat is available only in the release archives for
Windows x64 and Linux x64 (see [System requirements](./getting-started/system-requirements#gpu-optional)); on Windows ARM64 it runs on
the CPU. Intel Macs get only the [client agent](./installation/client-agent), not the server
([Windows ARM64 and Intel Macs](./getting-started/system-requirements#windows-arm64-and-intel-macs)).

## What is installed where {#what-is-installed-where}

| Part | Where | Replaced by an upgrade |
|---|---|---|
| The program: `web/` (web host) and `cli/` (command-line tool and local MCP server) | The folder you extract the archive into, or the container image | yes: a new folder per version |
| The data: databases, key ring, models, Git mirrors, plugins, backups | The [data directory](./administration/data-directory) | no: it stays and is upgraded in place |
| PostgreSQL databases (only with PostgreSQL) | Your PostgreSQL server | no: upgraded with `contextindex migrate --confirm-backup` |

The default data directory:

| Platform | Data directory |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex`, otherwise `~/.local/share/contextindex` |
| Docker | `/data` in the container (the volume `contextindex-data`) |

The default depends on the **user account** that runs ContextIndex. To use another folder, set the environment variable
`ContextIndex__DataDirectory` (or `CONTEXTINDEX_DATA`) for the web host **and** for the CLI and the MCP server, or pass `--data <folder>`
to the CLI.

## Installer packages {#installer-packages}

For **one machine that runs ContextIndex all the time**, the installer package is the simplest way: it installs the program, puts the
`contextindex` command on the `PATH` and registers and starts the service (`contextindex service install`). Each release has these
packages next to the archives:

| File | For | Installs into |
|---|---|---|
| `contextindex-<version>-win-x64.msi`, `contextindex-<version>-win-arm64.msi` | Windows x64, Windows ARM64 | `C:\Program Files\ContextIndex` |
| `contextindex-<version>-osx-arm64.pkg` | macOS on Apple Silicon | `/usr/local/contextindex` |
| `contextindex-<version>-linux-x64.deb`, `contextindex-<version>-linux-arm64.deb` | Debian and Ubuntu | `/opt/contextindex` |
| `contextindex-<version>-linux-x64.rpm`, `contextindex-<version>-linux-arm64.rpm` | Fedora, RHEL and compatible | `/opt/contextindex` |

All packages are listed in `SHA256SUMS.txt` ([Verify a download](./installation/verify-download)). The commands and what each package
does are on the platform pages: [Windows](./installation/windows#installer-package), [macOS](./installation/macos#installer-package),
[Linux](./installation/linux#installer-package). The service has its **own data directory**, not the one of your user account, and
removing a package never deletes it. For personal use under your own account, where ContextIndex keeps your data directory (and, on
Windows, the GPU), the archive remains the better choice. Package installations are upgraded with the package manager or a newer
installer ([Upgrading](./installation/upgrading#installer-packages)); the in-app updater does not replace them.

## The release archive {#the-release-archive}

Each release has these files:

| File | Content |
|---|---|
| `contextindex-<version>-win-x64.zip` | Windows x64 |
| `contextindex-<version>-win-arm64.zip` | Windows ARM64 |
| `contextindex-<version>-linux-x64.tar.gz` | Linux x64 (glibc) |
| `contextindex-<version>-linux-arm64.tar.gz` | Linux ARM64 |
| `contextindex-<version>-osx-arm64.tar.gz` | macOS on Apple Silicon |
| `contextindex-<version>-docker.zip` | The [start files](./installation/docker#start-file) and Compose files for Docker with PostgreSQL |
| `SHA256SUMS.txt` | The SHA-256 checksum of every file of the release |
| `SHA256SUMS.txt.sigstore.json` | The keyless Sigstore signature of `SHA256SUMS.txt` |
| `*.spdx.json` | Software bills of materials (SPDX 2.3) |
| `ContextIndex.Cli.<version>.nupkg`, `ContextIndex.Cli.<rid>.<version>.nupkg` | The CLI as a .NET tool: a pointer package plus one package per platform (`win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-arm64`). Optional, for machines with the .NET 11 SDK; see [CLI reference](../cli/index.md#net-tool) |

An archive contains one folder:

```text
contextindex-<version>-<platform>/
├── web/                    the web host: ContextIndex.Web(.exe), appsettings.json, the native libraries
├── cli/                    the CLI and local MCP server: contextindex(.exe)
├── LICENSE.md
├── THIRD-PARTY-NOTICES.md
├── README.md
├── CHANGELOG.md
└── VERSION
```

The archives are **self-contained** (they include the .NET 11 runtime; nothing else has to be installed) and **not single-file**: the
native libraries and plugins are loaded from the folder, so keep the folder together.

### Verify the download {#verify-the-download}

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
```

`SHA256SUMS.txt` is signed keyless with Sigstore by the release pipeline, and every file has a build provenance attestation.
[Verify a download](./installation/verify-download) has the commands for Windows, macOS and Linux, the signature check with cosign, the
.NET tool and the Docker image:

```bash
gh attestation verify contextindex-<version>-linux-x64.tar.gz --repo context-index/ContextIndex
```

:::note[Code signing]

The macOS binaries are ad-hoc signed, not notarized: macOS blocks them until you remove the quarantine attribute (see
[macOS](./installation/macos#gatekeeper-and-quarantine)). The Windows binaries are not Authenticode-signed: Windows SmartScreen may warn when you
start them for the first time (see [Windows](./installation/windows#smartscreen)). Both warnings are explained on
[Verify a download](./installation/verify-download#windows-smartscreen).

:::

## The steps of every installation {#the-steps-of-every-installation}

1. Install the program (extract the archive, or pull the image).
2. Start the web host and open `http://127.0.0.1:5184`.
3. Complete the [first-run setup](./getting-started/first-run-setup): choose the database and create the administrator.
4. Optional: download the embedding model (AI → Models & Embeddings) for semantic search.
5. Add projects, index them, connect your coding agents ([Quick start](./getting-started/quick-start)).
6. For permanent use: run ContextIndex [as a service](./administration/running-as-a-service) (`contextindex service install` on
   Windows and Linux) or at sign-in, and plan [backups](./installation/backup-and-restore).

## Pages of this section {#pages-of-this-section}

- [Windows](./installation/windows), [Linux](./installation/linux), [macOS](./installation/macos): the release archive, starting, running in the background, the firewall,
  GPU drivers.
- [Docker and Docker Compose](./installation/docker): the image, the Compose files, the `.env` variables, the PostgreSQL overlay.
- [Verify a download](./installation/verify-download): checksums, the keyless signature, build provenance, SmartScreen and Gatekeeper.
- [SQLite](./installation/sqlite) and [PostgreSQL with pgvector](./installation/postgresql): the databases.
- [Upgrading](./installation/upgrading), [Backup and restore](./installation/backup-and-restore), [Uninstall](./installation/uninstall).
