---
title: "Docker and Docker Compose"
description: "Run ContextIndex in a container: the image, the Compose files for SQLite and PostgreSQL with pgvector, every .env variable, the dedicated PostgreSQL role, ports, volumes, sources, models, backups and problems."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

## The full stack with one start file {#the-full-stack}

One start file runs everything, with no file to edit:

| Part | What you get |
|---|---|
| ContextIndex | The published image of the release, hardened (read-only root file system, no capabilities), on **http://127.0.0.1:5184** only. |
| PostgreSQL with pgvector | A container of its own, with random passwords in `.env`; every new project gets its own database. |
| Your folders | At the first start a folder dialog (Windows) or a question (Linux, macOS): *Which folder holds your projects?* The folder is mounted **read-only**; run the start file again to add another one. |
| GPU | With an NVIDIA card that works in Docker, the image `<version>-gpu-nvidia` with the same data; otherwise the CPU. |

Run `start-contextindex.ps1` (Windows) or `start-contextindex.sh` (Linux, macOS) from the release's `contextindex-<version>-docker.zip`:
see [The easiest way](#start-file).

The container image runs the web host (interface, API, remote MCP, background indexing) and contains the CLI. The repository has five
Compose files:

| File | Use |
|---|---|
| `compose.release.yaml` | A **published** image with an explicit version, SQLite, hardened (read-only root file system, no capabilities). For daily use. |
| `compose.release.postgres.yaml` | Overlay for `compose.release.yaml`: PostgreSQL with pgvector, with a dedicated application role. |
| `compose.release.gpu.yaml` | Overlay for `compose.release.yaml`: the NVIDIA GPU image `<version>-gpu-nvidia` with the **same** data and model volumes. The start file adds it by itself. |
| `compose.yaml` | The image **built from source** (`docker/Dockerfile`), SQLite. For development and tests. |
| `compose.postgres.yaml` | Overlay for `compose.yaml`: PostgreSQL with pgvector. |

The PostgreSQL overlays mount the init script `docker/postgres/initdb/10-contextindex.sh` from the repository: keep the `docker/`
folder next to the Compose files.
The release's `contextindex-<version>-docker.zip` has these files in the right places, together with the
[start files](#start-file); a clone of the repository at the release tag works too.

## The easiest way: one start file (PostgreSQL) {#start-file}

You need Docker: Docker Desktop on Windows and macOS, or Docker Engine with the Compose plugin 2.17 or newer on Linux.
Download `contextindex-<version>-docker.zip` from the release, extract it and run the start file in the extracted folder.

Windows (PowerShell):

```powershell
powershell -ExecutionPolicy Bypass -File .\start-contextindex.ps1
```

Linux and macOS:

```bash
sh start-contextindex.sh
```

The start file:

1. writes `.env` with the version of the download and random database passwords, readable by your user only; it never prints them;
2. asks which folder holds your projects: on Windows a folder dialog opens (*Which folder holds your projects?*; Cancel skips), on Linux
   and macOS you type the path (empty skips). It mounts the folder **read-only** under `/sources/<name>`. It refuses a whole drive, folders
   of the operating system and a folder that contains the start folder (with `.env`), and asks before it shares your whole user folder;
3. uses the GPU when an NVIDIA card works in Docker (a short test container decides): the image `<version>-gpu-nvidia` with
   `compose.release.gpu.yaml` and the same data volumes; otherwise, or when that start fails, the CPU. `CONTEXTINDEX_GPU=off` keeps the CPU;
4. downloads the images and starts ContextIndex with PostgreSQL (`compose.release.yaml` with `compose.release.postgres.yaml`);
5. waits until ContextIndex answers, opens **http://127.0.0.1:5184** and shows the commands for the
   [setup token](../getting-started/first-run-setup#the-setup-token) and to stop.

Run it again at any time: it keeps `.env` and your data. The passwords in `.env` open your database: without that file the
start file stops instead of creating new ones. If port 5184 is taken, set `CONTEXTINDEX_PORT` in `.env` and run it again.
To upgrade, copy `.env` into the folder of the new download and follow [Upgrading](./upgrading#docker).

PostgreSQL holds the management database of ContextIndex and, on an installation made with the start file, the databases of your
projects: every new project gets its own database, with no step to take. At the first start the bundled server is saved under
**Administration → Database connections** (the role `contextindex` creates the databases; `contextindex_runtime`, which cannot
create any, reads and writes them) and becomes the default for new projects. Change it there whenever you want: a later start does
not overwrite your choice, and existing projects stay where they are. A folder whose `.env` you wrote yourself is not changed; see
[Project databases on PostgreSQL](#project-databases-on-postgresql).

**Your folders.** Every later start asks whether to add another folder (Enter: no); with a new folder the ContextIndex container is
recreated, the data volumes stay. Without a console (a scheduled task, `-NonInteractive`) it asks nothing; `CONTEXTINDEX_ADD_FOLDER=<path>`
adds a folder from a script. The folders are listed in `host-folders.txt`, one per line (delete a line and run the start file again to
remove one); the start file writes `compose.host-folders.yaml` from it.

In ContextIndex, <span class="ci-ui" data-key="FolderBrowse">Browse</span> next to every folder field (adding a project, a project's sources) opens <span class="ci-ui" data-key="FolderBrowseTitle">Choose a folder</span>: the folders you shared, with
their paths on your computer (`C:\Users\me\source\shop`), folder names only. A path of your computer that you paste is translated to its
path in the container (`/sources/source/shop`). A folder you did not share reads <span class="ci-msg" data-key="SourcePathHostFolderNotShared">D:\docs is a folder of your computer that ContextIndex in Docker cannot see. Run the start file (start-contextindex) again and add this folder or a folder above it, or mount it in your Compose file; then choose it again.</span> Folders of Windows mounted into Docker report no
file changes, so projects in *Watch* mode check them every minute instead.

:::warning
`contextindex backup` does not include the projects stored in PostgreSQL: back them up with `pg_dump` ([Backup and restore](./backup-and-restore#docker)).
:::

:::info[Fewer processors or no graphics card in Docker on Windows]

ContextIndex in Docker sees the processors, memory and graphics card of Docker's Linux virtual machine, not those of the PC. If it shows
fewer processors than the PC has, or no graphics card, the limit is most likely Docker's:
- **Processors and memory** (Docker Desktop with WSL 2, the default): set them in `%UserProfile%\.wslconfig`, section `[wsl2]`, keys
  `processors=` and `memory=`, then run `wsl --shutdown` and start Docker Desktop again. Without that file WSL 2 gets every logical
  processor and half of the memory. With the Hyper-V backend: Docker Desktop, **Settings → Resources → Advanced**.
- **Graphics card:** the start file uses an NVIDIA card by itself when it works in Docker (a current NVIDIA driver, Docker Desktop with
  WSL 2). Docker Desktop passes only NVIDIA cards to containers; with an AMD or Intel graphics card the container stays on the CPU.
- **Or run ContextIndex directly on Windows**, where it sees every processor and the graphics card: the archive started at sign-in
  ([scheduled task](./windows#5-start-automatically-at-sign-in)) keeps the GPU for the AI chat; the MSI installs a Windows service, which
  often runs the AI chat on the CPU ([Run as a Windows service](./windows#run-as-a-windows-service)).

:::

## Quick start {#quick-start}

To try ContextIndex, one `docker run` is enough. Pull the image of the current release (`linux/amd64` and `linux/arm64`):

```bash
docker pull ghcr.io/context-index/contextindex:0.9.0-beta.4
```

Start it with a named volume for the data and one of your folders, read-only, under `/sources`:

```bash
docker run -d --name contextindex --restart unless-stopped \
  -p 127.0.0.1:5184:8080 \
  -v contextindex-data:/data \
  -v /home/me/src/shop:/sources/shop:ro \
  ghcr.io/context-index/contextindex:0.9.0-beta.4
```

In PowerShell, end the lines with a backtick (`` ` ``) instead of `\` and give the host folder as `C:\src\shop`.

Read the one-time setup token from the log, open **http://127.0.0.1:5184** and enter it in the first-run setup:

```bash
docker logs contextindex     # ContextIndex has no users yet. First-run setup token: XXXXX-XXXXX-XXXXX-XXXXX (valid until …)
```

The token is valid for 30 minutes; `docker exec contextindex contextindex setup-token --new` issues a new one (see
[The setup token](../getting-started/first-run-setup#the-setup-token)). In ContextIndex, register the folder by its container path
(`/sources/shop`). `docker ps` shows the container as `healthy` once it answers.

For daily use, take [`compose.release.yaml`](#sqlite-composereleaseyaml): it keeps the version in `.env`, stores the models in a
volume of their own and hardens the container (read-only root file system, no capabilities). Compose creates volumes of its own, so it
starts a new installation; remove the quick-start container first (`docker rm -f contextindex`), as both use port 5184.

## The image {#the-image}

| Property | Value |
|---|---|
| Name | `ghcr.io/context-index/contextindex`, tags `X.Y.Z` (and `X.Y` and `latest` for the newest stable release; the Compose files never use `latest`), `X.Y.Z-beta.N` for a prerelease, for example `0.9.0-beta.4` |
| Platforms | `linux/amd64`, `linux/arm64` |
| NVIDIA GPU | `X.Y.Z-gpu-nvidia` (`linux/amd64`): the same image for NVIDIA cards, signed and attested like the others; the [start file](#start-file) chooses it by itself |
| Base | `mcr.microsoft.com/dotnet/aspnet:11.0` (Ubuntu 26.04), pinned by digest |
| User | the non-root user `app` (UID 1654) |
| Port | `8080` in the container (`ASPNETCORE_URLS=http://+:8080`) |
| Data | the volume `/data` (`ContextIndex__DataDirectory=/data`) |
| Mode | `ContextIndex__DeploymentMode=Local` |
| Packages | `git`, `curl` (health check), `libgomp1` (local AI chat), `libvulkan1` and `mesa-vulkan-drivers` (Vulkan for GPUs) |
| Health check | `curl -fsS http://localhost:8080/api/v1/health` every 30 s (the Compose files check `/health`) |
| CLI | `contextindex` (`/usr/local/bin/contextindex`), with the same data directory |

The default container runs embeddings and local chat on the CPU. To use a physical GPU, select the `gpu-vulkan` profile for AMD or Intel, or `gpu-nvidia` with the NVIDIA Container Toolkit and a Vulkan ICD.

The NVIDIA Container Toolkit defaults to `compute,utility`. This lets `nvidia-smi` see the GPU while the NVIDIA Vulkan driver and its manifest (ICD) can be missing. Local chat and WebGPU embeddings need that driver. Add `--gpus all -e NVIDIA_DRIVER_CAPABILITIES=compute,utility,graphics` to `docker run` when creating the container. On Kaggle or a Kubernetes cluster that fixes these capabilities, use the NVIDIA acceleration pack (CUDA) when available.

With the [start file](#start-file) none of this is needed: it detects an NVIDIA card that works in Docker and adds
`compose.release.gpu.yaml` (image `<version>-gpu-nvidia`, all GPUs, the Vulkan driver). It keeps the data and model volumes of
`compose.release.yaml`, so switching between the CPU and the GPU keeps everything (`compose.gpu.yaml` builds from source and has volumes
of its own).

Verify a published image before you use it (optional):

```bash
gh attestation verify oci://ghcr.io/context-index/contextindex:<version> --repo context-index/ContextIndex
cosign verify ghcr.io/context-index/contextindex@sha256:<digest> \
  --certificate-identity-regexp '^https://github.com/context-index/ContextIndex/' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

## SQLite: `compose.release.yaml` {#sqlite-composereleaseyaml}

### 1. The `.env` file {#1-the-env-file}

Create `.env` next to the Compose files. Never commit it.

```bash title=".env"
CONTEXTINDEX_IMAGE=ghcr.io/context-index/contextindex
CONTEXTINDEX_VERSION=<version>
# CONTEXTINDEX_PORT=5184
```

### 2. Mount your sources {#2-mount-your-sources}

Edit the `volumes` of the `contextindex` service and mount every folder you want to index **read-only** under `/sources`:

```yaml
    volumes:
      - contextindex-data:/data
      - contextindex-models:/data/models
      - /home/me/src/shop:/sources/shop:ro
      - /home/me/docs:/sources/docs:ro
```

In ContextIndex you then register the **container paths** (`/sources/shop`), not the paths of the host.

### 3. Start {#3-start}

```bash
docker compose -f compose.release.yaml up -d
docker compose -f compose.release.yaml logs contextindex        # the one-time setup token
```

Open **http://127.0.0.1:5184**. Requests reach the container through Docker's port mapping, so they never count as local: the
first-run setup asks for the setup token, as every first-run setup does. Copy it from the framed banner or the log line
`ContextIndex has no users yet. First-run setup token: XXXXX-XXXXX-XXXXX-XXXXX (valid until …)`. It is valid for 30 minutes; a new
token: <span class="ci-ui" data-key="SetupTokenRequest">Request a new token</span> on the setup page, or
`docker compose -f compose.release.yaml exec contextindex contextindex setup-token --new` (the previous token stops working). See
[The setup token](../getting-started/first-run-setup#the-setup-token).

Or create the administrator in the container, without the browser:

```bash
docker compose -f compose.release.yaml exec contextindex contextindex setup-admin admin
```

### 4. Download the embedding model {#4-download-the-embedding-model}

In the interface (AI → Models & Embeddings), or:

```bash
docker compose -f compose.release.yaml exec contextindex contextindex models download
```

Models are stored in their own volume, `contextindex-models`, so they survive a reset of the data volume and upgrades.

### What the release file sets {#what-the-release-file-sets}

| Setting | Value | Why |
|---|---|---|
| `ports` | `127.0.0.1:${CONTEXTINDEX_PORT:-5184}:8080` | Published only on the host's loopback interface. |
| `volumes` | `contextindex-data:/data`, `contextindex-models:/data/models` | Data and models persist. |
| `read_only: true`, `tmpfs: /tmp` | | The root file system is read-only; writes go to `/data` and `/tmp`. |
| `security_opt: no-new-privileges:true`, `cap_drop: ALL` | | No privilege escalation, no Linux capabilities. |
| `restart: unless-stopped`, `stop_grace_period: 30s` | | Restarts after a crash or a reboot; 30 s to finish cleanly. |
| Health check | `/health`, 30 s interval, 60 s start period | |

:::danger[Ports: never publish on all interfaces by accident]

Inside the container the server listens on every interface of the container (required for port publishing). What the **host**
exposes is decided by the port mapping: `docker run -p 8080:8080 …` publishes ContextIndex on **every** interface of the host, and
Docker's own firewall rules bypass host firewalls such as `ufw`. Always bind to loopback (`-p 127.0.0.1:5184:8080`), as the Compose
files do, and put a reverse proxy with HTTPS in front for team use.

:::

## PostgreSQL: `compose.release.postgres.yaml` {#postgresql-composereleasepostgresyaml}

The overlay adds a `postgres` service (the official `pgvector/pgvector` image, version `0.8.7-pg17`, pinned by digest) and points
ContextIndex's management database at it.

### The `.env` file {#the-env-file}

```bash title=".env"
CONTEXTINDEX_IMAGE=ghcr.io/context-index/contextindex
CONTEXTINDEX_VERSION=<version>
CONTEXTINDEX_DB_PASSWORD=<random password of the application role>
CONTEXTINDEX_DB_SUPERUSER_PASSWORD=<a different random password of the superuser postgres>
```

Generate the passwords, for example with `openssl rand -hex 24`. Both are required: Compose refuses to start without them
(`Set CONTEXTINDEX_DB_PASSWORD in .env`, `Set CONTEXTINDEX_DB_SUPERUSER_PASSWORD in .env`).

| Variable | Default | Meaning |
|---|---|---|
| `CONTEXTINDEX_IMAGE` | – (required) | Image name, for example `ghcr.io/context-index/contextindex` |
| `CONTEXTINDEX_VERSION` | – (required) | An explicit release version, never `latest` |
| `CONTEXTINDEX_PORT` | `5184` | The port on the host's loopback interface |
| `CONTEXTINDEX_DB_PASSWORD` | – (required) | Password of the **application role** that ContextIndex connects with |
| `CONTEXTINDEX_DB_SUPERUSER_PASSWORD` | – (required) | Password of the superuser `postgres`, only for administration (`psql`, `pg_dump`); ContextIndex never uses it |
| `CONTEXTINDEX_DB_USER` | `contextindex` | Name of the application role |
| `CONTEXTINDEX_DB_RUNTIME_USER`, `CONTEXTINDEX_DB_RUNTIME_PASSWORD` | `contextindex_runtime`, no password (the [start file](#start-file) generates one) | An optional runtime role without CREATEDB, created when the password is set (see below) |
| `CONTEXTINDEX_PROJECTS_ON_POSTGRES` | `false` (the [start file](#start-file) writes `true`) | `true`: at the first start the bundled server becomes the default database of new projects |

### Start {#start}

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F up -d
docker compose $F logs contextindex          # the setup token
```

ContextIndex waits until PostgreSQL is healthy. The first-run setup shows the database step read-only:
<span class="ci-msg">The database is set by configuration (appsettings or environment variables): PostgreSQL + pgvector.</span>
(see [First-run setup](../getting-started/first-run-setup#when-the-database-is-set-by-configuration)).

### What the init script creates {#what-the-init-script-creates}

`docker/postgres/initdb/10-contextindex.sh` runs **once**, as the superuser, when PostgreSQL initializes an **empty** volume:

1. the application role `contextindex` (or `CONTEXTINDEX_DB_USER`): `LOGIN CREATEDB`, **no** superuser, no `CREATEROLE`, no
   replication, no `BYPASSRLS`, with `CONTEXTINDEX_DB_PASSWORD`;
2. pgvector in `template1`, so every project database created later has it;
3. the management database `contextindex`, owned by the application role, with pgvector;
4. with `CONTEXTINDEX_DB_RUNTIME_PASSWORD`: a runtime role (`contextindex_runtime` or `CONTEXTINDEX_DB_RUNTIME_USER`), `LOGIN` only.

The script refuses to run when the application role equals the superuser, when both passwords are the same, or when a name is not made
of `a-z`, `0-9` and `_` (at most 63 characters, not starting with a digit). Passwords can also be given as files
(`CONTEXTINDEX_DB_PASSWORD_FILE`, Docker secrets). Changing the variables later changes nothing: the script never runs again on an
existing volume.

:::info[Volumes created before the dedicated role]

Volumes created with earlier Compose files have no application role: there ContextIndex connects as the superuser `contextindex`.
They keep working. To move them to a separate application role, follow
[Upgrading → PostgreSQL in Docker: switch to a dedicated application role](./upgrading#postgresql-in-docker-switch-to-a-dedicated-application-role).

:::

### Project databases on PostgreSQL {#project-databases-on-postgresql}

On a new installation made with the [start file](#start-file) this is done already.

The overlay sets only the **management** database. New projects get SQLite databases in `/data` until you save the PostgreSQL server
under **Administration → Database connections**:

| Field | Value |
|---|---|
| <span class="ci-ui" data-key="HostOrIp">Host name or IP address</span> | `postgres` (the service name in the Compose network) |
| <span class="ci-ui" data-key="Port">Port</span> | `5432` |
| <span class="ci-ui" data-key="ProvisioningUser">Provisioning user</span> | `contextindex` (the application role) |
| <span class="ci-ui" data-key="Password">Password</span> | `CONTEXTINDEX_DB_PASSWORD` |
| <span class="ci-ui" data-key="RuntimeUser">Runtime user (recommended)</span> | `contextindex_runtime` if you created it, otherwise empty |
| <span class="ci-ui" data-key="TlsMode">SSL/TLS mode</span> | <span class="ci-ui" data-key="TlsDisable">Disable (unencrypted)</span>: the traffic stays inside the Compose network |
| <span class="ci-ui" data-key="MaintenanceDatabase">Maintenance database</span> | `postgres` |

Select <span class="ci-ui" data-key="ObsTestConnection">Test connection</span>: every check should read <span class="ci-ui" data-key="CheckVerified">Verified</span> (TLS reads
<span class="ci-ui" data-key="CheckUnknown">Unknown – not tested</span> with TLS disabled). Then choose PostgreSQL as the default for new projects on the same
page. See [PostgreSQL with pgvector](./postgresql) and [PostgreSQL connection checks fail](../troubleshooting/postgresql-connection).

The PostgreSQL port is not published on the host. Administer the server through the container:

```bash
docker compose $F exec postgres psql -U postgres -d contextindex
```

## From source: `compose.yaml` {#from-source-composeyaml}

```bash
docker compose up --build -d                                              # SQLite
docker compose -f compose.yaml -f compose.postgres.yaml up --build -d     # PostgreSQL (the same .env variables for the database)
docker compose logs contextindex                                          # the setup token
```

`compose.yaml` builds `docker/Dockerfile` into the image `contextindex:local` and publishes it on `127.0.0.1:5184`. It has no
hardening options and no separate models volume; use it for development and tests.

## Sources and Git {#sources-and-git}

- Mount sources **read-only** (`:ro`) and register the container paths (`/sources/...`).
- Git refuses repositories whose files belong to another user than the container's user (UID 1654), "dubious ownership". Then a
  working-tree folder is read as plain files (no branches, commits or uncommitted-change flags). Either run the container with the
  owner's UID (`user: "1000:1000"` in the service), or, **for trusted repositories only**, add
  `CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES: "true"` to the service's `environment`. The image does not set it.
- Watch mode needs file system events from the host. Folders of a Windows drive mounted into Docker Desktop do not deliver them, so the
  folders the [start file](#start-file) mounts on Windows are checked every minute in *Watch* mode instead. For folders you mount
  yourself on Windows, and on macOS when changes are not picked up, use the *Interval* mode.

## Configuration {#configuration}

Configuration keys are environment variables of the `contextindex` service, with `__` as separator:

```yaml
    environment:
      ContextIndex__DeploymentMode: Local
      ContextIndex__Chat__Allowed: "false"          # example: remove the AI chat
```

The CLI in the container (`docker compose exec contextindex contextindex …`) sees the same variables. For other host names than
`localhost` and `127.0.0.1` in Local mode, set `AllowedHosts`. A team server runs in Central mode behind a reverse proxy: see
[Deployment modes](../administration/deployment-modes).

### Plugin catalog {#plugin-catalog}

In the official image (`DOTNET_RUNNING_IN_CONTAINER=true`) the address of the signed plugin catalog comes only from the configuration: set `ContextIndex__Plugins__Catalog__Url` (https). Administrators cannot set or change the address there in the UI, the API or the CLI (`409`, problem code `plugin-catalog-locked`); switching the catalog on or off stays allowed unless `ContextIndex__Plugins__Catalog__Enabled` sets it too. Loopback http addresses for development are never accepted in the container. See [Plugins](../administration/plugins#plugin-catalog-by-configuration).

```yaml
    environment:
      ContextIndex__Plugins__Catalog__Url: https://plugins.example.org/index.json
      ContextIndex__Plugins__Catalog__Enabled: "true"
```

## Upgrades, backups and updates {#upgrades-backups-and-updates}

- **Upgrade:** set `CONTEXTINDEX_VERSION` to the new version, `pull`, `up -d`. SQLite is backed up and upgraded at the start;
  PostgreSQL needs a `pg_dump` and `contextindex migrate --confirm-backup` first. See [Upgrading](./upgrading#docker).
- **Backup:** `docker compose -f compose.release.yaml exec contextindex contextindex backup` writes a verified backup to
  `/data/backups`; copy it out with `docker compose -f compose.release.yaml cp contextindex:/data/backups ./backups`. See
  [Backup and restore](./backup-and-restore#docker).
- **Administration → Updates** shows new releases but cannot download them in a container (it detects the container); the update is
  always done by you with the commands above. ContextIndex has no access to the Docker socket.

## Troubleshooting {#troubleshooting}

| Symptom | Cause | Solution |
|---|---|---|
| `Set CONTEXTINDEX_IMAGE in .env (e.g. ghcr.io/<owner>/contextindex)` or `Set CONTEXTINDEX_VERSION in .env to an explicit release version` | The variable is missing in `.env`. | Add it; the file must be next to the Compose files (or use `--env-file`). |
| <span class="ci-msg" data-key="SetupTokenInvalid">The setup token is invalid.</span> | The token was replaced by a newer one, or mistyped. | Copy the newest token from the log, or issue one: `docker compose $F exec contextindex contextindex setup-token --new`. |
| <span class="ci-msg" data-key="SetupTokenExpired">The setup token has expired. Request a new one and enter it.</span> | The token is older than 30 minutes. | <span class="ci-ui" data-key="SetupTokenRequest">Request a new token</span> on the setup page and copy it from the log. |
| The setup's connection test fails with `localhost` or `127.0.0.1` as the host | Inside the container, `localhost` is the ContextIndex container itself, not PostgreSQL. | PostgreSQL in the same Compose project: enter its service name, `postgres`. PostgreSQL on the host machine: enter `host.docker.internal`; on Linux also add `extra_hosts: ["host.docker.internal:host-gateway"]` to the `contextindex` service (`docker run`: `--add-host=host.docker.internal:host-gateway`). ContextIndex installed directly on the machine (msi, pkg, deb, rpm, archive): `localhost` is right. See [First-run setup → Which host?](../getting-started/first-run-setup#which-host-docker-and-localhost). |
| `contextindex init: CONTEXTINDEX_DB_PASSWORD must differ from the superuser password` in the `postgres` log | The two passwords are equal. | Choose two different passwords, remove the volume (`docker volume rm <project>_contextindex-postgres`, only if it is new and empty) and start again. |
| ContextIndex waits for `postgres` forever | The init script failed, so the health check never passes. | `docker compose $F logs postgres`; fix the variables; a failed initialization leaves an incomplete volume, remove it. |
| Changing `CONTEXTINDEX_DB_PASSWORD` locks ContextIndex out | The role's password was set once at initialization. | Change it in PostgreSQL too: `ALTER ROLE contextindex PASSWORD '…'` (as `postgres`), then restart. |
| A mounted folder is not indexed | Not mounted, wrong container path, or no read permission for UID 1654. | Check the `volumes`, register `/sources/...`, check permissions. |
| <span class="ci-msg" data-key="SourcePathHostFolderNotShared">D:\docs is a folder of your computer that ContextIndex in Docker cannot see. Run the start file (start-contextindex) again and add this folder or a folder above it, or mount it in your Compose file; then choose it again.</span> | The folder of your computer is not mounted into the container. | Run the [start file](#start-file) again and add it (or a folder above it), or mount it in your Compose file. |
| `Not added: … holds this folder with the database passwords (.env)` or `… is a whole drive` | The start file refuses a drive, a folder of the operating system and a folder that contains the start folder. | Choose the folder that holds your projects. |
| Git information missing for a repository | Ownership check of Git. | See [Sources and Git](#sources-and-git). |
| *400 Bad Request* | Opened under another host name in Local mode. | Use `http://127.0.0.1:5184` or set `AllowedHosts`. |

More: [Troubleshooting](../troubleshooting/).

## Related pages {#related-pages}

- [First-run setup](../getting-started/first-run-setup)
- [PostgreSQL with pgvector](./postgresql)
- [Upgrading](./upgrading), [Backup and restore](./backup-and-restore), [Uninstall](./uninstall)
