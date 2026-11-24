# Deployment

## Local (default)

`dotnet run --project src/ContextIndex.Web` or F5 in Visual Studio. Listens on `http://127.0.0.1:5184` only. SQLite in the user's
application-data folder. Indexing runs in the background while the app is running.

**Platforms.** Built for Windows, Linux and macOS on x64 and arm64 (the ONNX runtime ships native libraries for these
platforms). Verified locally — full build and test suites — on **Windows x64** and **Linux x64 (Ubuntu 26.04)**; the CI matrix
additionally builds and tests on macOS arm64 and Linux arm64 runners. Please report problems on other platforms.

Publish a build from source (framework-dependent, needs the ASP.NET Core 11 runtime; the release archives are self-contained and
include it):

```bash
dotnet publish src/ContextIndex.Web -c Release -o out/web
dotnet publish src/ContextIndex.Cli -c Release -o out/cli
```

### First-run setup token

A new installation asks for the one-time **setup token** on its setup page (`/account/setup`), also in a browser on the same machine.
The token is never shown on a web page; it is valid 30 minutes (`ContextIndex:Setup:TokenLifetime`). Where to find it:

- **Console or terminal** that started ContextIndex (`dotnet run`, the release archive, `docker compose up` without `-d`): a framed
  banner with the token, its expiry and the setup address (coloured on a terminal).
- **Service log**: `journalctl -u contextindex` (systemd), Windows Event Viewer → *Windows Logs → Application*, source `ContextIndex`
  (Windows service), `docker logs <container>` or `docker compose logs contextindex` (Docker).
- **A new token**: *Request a new token* on the setup page (printed in the console and the log, at most once a minute), or on the
  server `contextindex setup-token --new` (prints it; run it as the service account, e.g.
  `sudo -u contextindex contextindex setup-token --new`, or `docker compose exec contextindex contextindex setup-token --new`).
  `contextindex setup-token` shows whether a token is valid. The previous token stops working.

Unattended installations can create the administrator without the browser: `contextindex setup-admin <user>` (password via prompt or
`CONTEXTINDEX_ADMIN_PASSWORD`; prints the administrator's recovery codes once).

After the administrator form the setup shows the administrator's 10 **recovery codes** (save them: download, copy or print) and then an
optional **e-mail (SMTP)** step with a test message; it can be skipped and set up later under Administration → Notifications.

### Release archives (direct installation)

Releases (see [RELEASING.md](RELEASING.md)) provide **self-contained** archives for `win-x64`, `linux-x64`, `linux-arm64` and
`osx-arm64` (no .NET installation needed): `web/` is the web host (`web/ContextIndex.Web[.exe]`), `cli/` the CLI and stdio MCP server
(`cli/contextindex[.exe]`). Verify the download (`SHA256SUMS.txt` and its signature; Windows, macOS and Linux commands, SmartScreen
and Gatekeeper: [VERIFY-DOWNLOAD.md](VERIFY-DOWNLOAD.md)), extract it into a
**new** folder per version (never over the running installation) and point your service at it ([Running as a
service](#running-as-a-service): Windows service, systemd, launchd). The data directory stays where it is
(`ContextIndex__DataDirectory` or the platform default), so switching versions is switching folders; see [UPGRADING.md](UPGRADING.md)
for the schema upgrade and rollback rules. *Administration → Updates* shows new releases (opt-in) and can download and verify the
archive for this platform; installing it remains a manual step.

**GPU embeddings by archive** ([CONFIGURATION.md](CONFIGURATION.md#gpu-acceleration)): `win-x64` contains the DirectML build of ONNX
Runtime and embeds on any DirectX 12 GPU with Windows' own DirectML (Windows 11). On Windows 10 the DirectML of the system is too old;
*Administration → Embedding models → Hardware* offers Microsoft's DirectML redistributable (downloaded from nuget.org or the mirror in
`ContextIndex__Embeddings__DirectMlFeed`, about 193 MB once; 18 MB stay in `<data>/native/directml`; outgoing HTTPS to `api.nuget.org`
needed, or set the feed to `off`). `osx-arm64` can use CoreML on Apple Silicon (not verified on real hardware yet). `linux-x64`,
`linux-arm64`, the container image and the CLI .NET tool embed on the CPU. Every GPU failure falls back to the CPU.

### CLI as a .NET tool

Where the .NET 11 SDK is installed (developer machines), the CLI and stdio MCP server can also be installed as a .NET tool, command
`contextindex`. It is the same program as `cli/` of the release archives, but framework-dependent: it runs on the .NET 11 and ASP.NET
Core 11 runtimes of the SDK, and `dotnet tool update` replaces it.

Each release carries five packages: `ContextIndex.Cli.<version>.nupkg` (the package you name when installing) and one package per
platform, `ContextIndex.Cli.<rid>.<version>.nupkg` for `win-x64`, `linux-x64`, `linux-arm64` and `osx-arm64`, with only that platform's
native libraries (ONNX Runtime, SQLite). `dotnet tool install` picks the right one, so download all five (or at least the first and
the one of your platform) into one folder, verify them (`sha256sum -c SHA256SUMS.txt --ignore-missing` and the signature of
`SHA256SUMS.txt`, [VERIFY-DOWNLOAD.md](VERIFY-DOWNLOAD.md#net-tool)), then:

```bash
# install (prereleases need the exact --version)
dotnet tool install -g ContextIndex.Cli --version 0.9.0-beta.1 --source ~/Downloads/contextindex-0.9.0-beta.1
# update to a newer release (its packages in their own folder)
dotnet tool update -g ContextIndex.Cli --version 0.9.0-beta.2 --source ~/Downloads/contextindex-0.9.0-beta.2
contextindex --version
contextindex mcp            # the stdio MCP server for coding agents (Integrations & MCP has copy-ready client presets)
dotnet tool uninstall -g ContextIndex.Cli
```

`--source <folder>` uses only the downloaded packages (offline, and nothing with the same name from another feed can be picked up);
`--add-source <folder>` works as well but also queries the configured feeds such as nuget.org. The packages are not published on
nuget.org (see [RELEASING.md](RELEASING.md#artifacts-and-verification)). `--tool-path <dir>` instead of `-g` installs into a folder of
your choice. The tool uses the same data directory as the web host and the archive CLI (`--data`, `ContextIndex__DataDirectory` or the
platform default); keep the tool and the web host on the same version: ordinary CLI commands and the stdio MCP server never upgrade
an existing database schema and refuse a newer one ([UPGRADING.md](UPGRADING.md)).

Other platforms (for example `win-arm64` or Alpine/musl) have no tool package; use the archives or build from source.

## Running as a service

The web host runs natively as a **Windows service** and as a **systemd service**. It detects the service manager that started it;
started from a console, in Docker, by launchd or by tests it behaves exactly as before. `contextindex service install|uninstall|status`
registers it (the CLI of the same release archive), and the archives ship the samples in `contrib/` (`contrib/systemd/contextindex.service`
in the Linux archives, `contrib/launchd/local.contextindex.plist` in the macOS archive).

Under a service manager:

- **Windows service** (service name `ContextIndex`): reports start and stop to the Service Control Manager; the content root is the
  folder of `ContextIndex.Web.exe` (its `appsettings.json` and static files), not the service's working directory `C:\Windows\System32`;
  warnings and errors are also written to the Event Log (*Windows Logs → Application*, source `ContextIndex`, registered by
  `service install`), including the one-time setup token of a new installation ([where to find it](#first-run-setup-token)).
- **systemd** (`Type=notify`): reports readiness once the host serves requests (`systemctl start` and `enable --now` wait for it) and
  `STOPPING` when it shuts down; logs go to the journal with their priority (`journalctl -u contextindex -p warning`).
- **Stopping** (`sc.exe stop`, `systemctl stop`, system shutdown) is graceful: running indexing runs end as *Interrupted* and queued
  runs stay queued for the next start, within the host's 30-second shutdown timeout (`TimeoutStopSec=45` in the unit leaves room for it).
  When Windows shuts down it may end a service sooner; runs that were still running are marked *Interrupted* at the next start.
- **A restart requested by the first-run setup** (after choosing the database) ends the process with exit code 75, and the service
  manager starts it again: on Windows through the recovery actions with *failure actions on non-crash failures* (`sc.exe failureflag
  ContextIndex 1`), under systemd through `Restart=on-failure`. Both are set by `service install` and the sample unit; a service set up
  without them stays stopped after that step - start it again.

### Data directory of a service

Without configuration the data directory is a folder of the **account** the process runs as: `%LOCALAPPDATA%\ContextIndex`
(Windows), `~/.local/share/contextindex` (Linux) or `~/Library/Application Support/ContextIndex` (macOS). A service runs as another
account (Windows: *LocalService*; Linux: the system user `contextindex`), so its default would be a different folder
(`C:\Windows\ServiceProfiles\LocalService\AppData\Local\ContextIndex`, the system user's home) with a **new, empty installation** - not
the projects, users and settings you created interactively. Therefore:

- `service install`, the systemd sample and the launchd sample always set the data directory explicitly (`ContextIndex__DataDirectory`):
  `%ProgramData%\ContextIndex` on Windows, `/var/lib/contextindex` on Linux (`--data <dir>` chooses another one).
- `service install` says whether that directory already contains an installation, and when it does not while your account's default
  data directory does, that the service will **not** use your installation.
- A service that runs without a configured data directory logs a warning at every start (Event Log or journal) naming the directory it
  uses and whether a new, empty installation was created there.

**Existing installation.** To keep serving the installation you created interactively, either run the service under your own account
with your data directory, or move the installation. Your own account: on Windows `contextindex service install --data
"$env:LOCALAPPDATA\ContextIndex" --no-start` (PowerShell, elevated), then set your account on the *Log On* tab of the service in
`services.msc` (it also grants the *Log on as a service* right) and start it - not before, the key ring of that folder is readable only by
your account; on Linux `sudo contextindex service install --user <you> --data /home/<you>/.local/share/contextindex --web …` (the unit
keeps that folder writable despite `ProtectHome=read-only`); on macOS the launch agent below runs as you anyway. Moving it: stop the
interactive host and copy the whole data directory into the service's one (Linux:
`sudo cp -a ~/.local/share/contextindex/. /var/lib/contextindex/ && sudo chown -R contextindex: /var/lib/contextindex`). On Windows
the key ring (`keys\`) is encrypted with DPAPI for the account that created it, so after copying it to another account users sign in
again and saved database connector passwords must be entered again; with a Data Protection certificate
(`ContextIndex__DataProtection__CertificatePath`) the key ring moves with the folder on every platform.

CLI commands for a service installation need its data directory: `contextindex --data <service data directory> …`; on Linux run them as
the service user so that new files belong to it (`sudo -u contextindex /opt/contextindex/current/cli/contextindex --data
/var/lib/contextindex info`). On Windows the key ring belongs to the service account; use the web UI for anything that involves stored
secrets.

### Windows service

In an **elevated** terminal (*Run as administrator*; without it the command stops and says so), with the release archive extracted to a
machine-wide folder (the service account cannot read folders inside user profiles):

```powershell
& "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\cli\contextindex.exe" service install
contextindex service status       # state, start type, account, executable, data directory, Event Log source (exit code 0 = running)
contextindex service uninstall    # stops it (gracefully) and removes it; the data directory is kept
```

`service install` uses `web\ContextIndex.Web.exe` next to the `cli\` folder (`--web <path>` for another one) and:

1. creates the data directory (`--data`, default `C:\ProgramData\ContextIndex`) with access for SYSTEM, Administrators and the service
   account only (an existing directory keeps its permissions and the service account is added);
2. registers the service with `sc.exe create`: start *Automatic (Delayed Start)*, account `NT AUTHORITY\LocalService` (`--account
   NetworkService` or `LocalSystem`; a user account afterwards in `services.msc`, *Log On* tab), and recovery actions: restart
   after 5 s, 30 s and then every 60 s (`sc.exe failure ContextIndex reset= 86400 actions= restart/5000/restart/30000/restart/60000`,
   `sc.exe failureflag ContextIndex 1`);
3. sets the service environment `ContextIndex__DataDirectory=<data directory>` (registry value `Environment` of the service);
4. registers the Event Log source `ContextIndex` and starts the service.

More settings go into the same `Environment` value (one `NAME=value` per line, for example `ASPNETCORE_URLS=http://127.0.0.1:5200`) or
into `web\appsettings.json`. *LocalService* reads the network anonymously; source folders on a network share need `--account
NetworkService` (the computer account) or a user account. Grant the service account read access to local source folders that are not
readable by all users (`icacls D:\repos /grant "NT AUTHORITY\LocalService:(OI)(CI)RX"`). **Update:** extract the new version into its
own folder, `sc.exe stop ContextIndex`, `sc.exe config ContextIndex binPath= "\"C:\Program
Files\ContextIndex\contextindex-1.2.4-win-x64\web\ContextIndex.Web.exe\""`, `sc.exe start ContextIndex`.

### Linux (systemd)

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
shell), adds it to the `render` group (GPU access, see below; `video` on systems without `render`), creates the data directory (`--data`,
default `/var/lib/contextindex`, mode 0700), writes `/etc/systemd/system/contextindex.service` from the sample unit with this
installation's paths and runs `systemctl daemon-reload` and `systemctl enable --now contextindex.service`. Without root it writes the unit
into the current folder and prints these commands for `sudo`. Pass `--web` with the `current` link as above: without it the unit points to
the versioned folder the CLI runs from. **Update:** extract the new version, switch the link, `sudo systemctl restart contextindex`.

The unit (`contrib/systemd/contextindex.service`, also usable by hand; its comments list the commands): `Type=notify`, `User=` /
`Group=contextindex`, `WorkingDirectory=` the web folder, `Environment=ContextIndex__DataDirectory=/var/lib/contextindex`,
`StateDirectory=contextindex` (creates it with mode 0700), `Restart=on-failure`, and hardening: `NoNewPrivileges`, `ProtectSystem=strict`
with `ReadWritePaths=` the data directory, `ProtectHome=read-only`, `PrivateTmp`, `UMask=0077`, no capabilities, `ProtectKernelTunables`,
`ProtectKernelModules`, `ProtectKernelLogs`, `ProtectControlGroups`, `ProtectHostname`, `RestrictNamespaces`, `RestrictRealtime`,
`RestrictSUIDSGID`, `LockPersonality` and `RestrictAddressFamilies=AF_UNIX AF_INET AF_INET6 AF_NETLINK` (`systemd-analyze security`
rates it 3.8, *OK*). Further settings as `Environment=` lines; secrets such as a PostgreSQL connection string in an `EnvironmentFile=`
that only root can read.

- **Source folders** must be readable by the service user: `/srv/...` with suitable permissions, or grant it access
  (`setfacl -R -m u:contextindex:rX /srv/repos`). Home directories stay read-only to it and are often private (mode 0750).
- **GPU (AI chat with Vulkan).** The unit deliberately does not use `PrivateDevices=`, `ProtectClock=` (older systemd
  versions implement it with a device allow-list) or `DevicePolicy=`, which would hide `/dev/dri` and `/dev/nvidia*`, and not
  `MemoryDenyWriteExecute=` (the .NET JIT needs it off). The service user needs the group that owns the render nodes - usually `render`,
  on older systems `video` (`ls -l /dev/dri`; `sudo usermod -aG render contextindex`, or `SupplementaryGroups=render` in the unit if the
  group exists). NVIDIA's proprietary driver uses `/dev/nvidia*`, normally accessible to every user. If you restrict devices anyway
  (`DevicePolicy=closed`), allow the GPU explicitly: `DeviceAllow=char-drm rw`, `DeviceAllow=/dev/nvidiactl rw`,
  `DeviceAllow=/dev/nvidia0 rw`, `DeviceAllow=/dev/nvidia-uvm rw`. The Vulkan shader cache goes to `/var/cache/contextindex`
  (`CacheDirectory=`).
- **Port and mode:** `Environment=ASPNETCORE_URLS=http://127.0.0.1:5200`, `Environment=ContextIndex__DeploymentMode=Central`, … (see
  [Central team server](#central-team-server)).

### macOS (launchd)

`contrib/launchd/local.contextindex.plist` is a **launch agent**: it runs as your user while you are logged in, uses your data directory
(set explicitly in the file) and can read your repositories. Replace `YOUR-USER` in it, then
`cp local.contextindex.plist ~/Library/LaunchAgents/` and `launchctl bootstrap gui/$(id -u) ~/Library/LaunchAgents/local.contextindex.plist`
(`launchctl print gui/$(id -u)/local.contextindex` shows the state, `launchctl bootout gui/$(id -u)/local.contextindex` stops it).
launchd restarts it after a crash or a non-zero exit (`KeepAlive` / `SuccessfulExit=false`) and stops it with SIGTERM (graceful, within
`ExitTimeOut`). The log is `~/Library/Logs/contextindex.log`. A system-wide daemon (`/Library/LaunchDaemons`, starts without a login)
also needs a `UserName` and a data directory owned by that user - the data directory caveats above apply. There is no `service` command
for launchd; no code is involved.

## Docker with published images

`compose.release.yaml` (SQLite) and `compose.release.postgres.yaml` (PostgreSQL + pgvector overlay) run a **published** image with an
explicit version - there is deliberately no `latest` default:

```bash
cat > .env <<'EOF'
CONTEXTINDEX_IMAGE=ghcr.io/<owner>/contextindex
CONTEXTINDEX_VERSION=1.2.3
# CONTEXTINDEX_DB_PASSWORD=<random>            # PostgreSQL overlay only: the application role ContextIndex connects with
# CONTEXTINDEX_DB_SUPERUSER_PASSWORD=<random>  # PostgreSQL overlay only: the superuser 'postgres' (a different password)
EOF
docker compose -f compose.release.yaml up -d
docker compose -f compose.release.yaml -f compose.release.postgres.yaml up -d   # PostgreSQL + pgvector
```

The image (`linux/amd64`, `linux/arm64`) runs as a non-root user with a health check; the production Compose files add a read-only root
file system (writes go to the `/data` volume and a `/tmp` tmpfs), `no-new-privileges`, no Linux capabilities, restart policies, a separate
`contextindex-models` volume for embedding models and loopback-only port publishing. Mount sources read-only. With the PostgreSQL
overlay ContextIndex connects as its own role `contextindex` (`CREATEDB`, no superuser), which `docker/postgres/initdb` creates when
the volume is first initialized (keep the `docker/` folder next to the Compose files); the superuser `postgres` is only for database
administration. Volumes created before that still use the superuser: [UPGRADING.md](UPGRADING.md#postgresql-in-docker-dedicated-application-role)
shows how to switch. Verify an image before use, by the digest the release notes name:
`cosign verify` / `gh attestation verify oci://…` ([VERIFY-DOWNLOAD.md](VERIFY-DOWNLOAD.md#docker-image)).

**Update** = set `CONTEXTINDEX_VERSION` to the new version, `docker compose … pull`, `docker compose … up -d` (the container is recreated,
the volumes are kept; SQLite is backed up and upgraded on start, PostgreSQL needs the documented `migrate --confirm-backup` step).
**Rollback** = restore the pre-upgrade backup, then set the old version (rolling back the image alone does not roll back the database; the
old version refuses an upgraded database). Details: [UPGRADING.md](UPGRADING.md). ContextIndex never controls Docker itself: the web
process has no access to the Docker socket and updates are always performed by an administrator.

## Docker from source

```bash
docker compose up --build -d                                         # SQLite
docker compose -f compose.yaml -f compose.postgres.yaml up --build -d  # PostgreSQL + pgvector (needs CONTEXTINDEX_DB_PASSWORD and CONTEXTINDEX_DB_SUPERUSER_PASSWORD in .env)
docker compose logs contextindex                                     # shows the one-time setup token
docker compose exec contextindex contextindex setup-token --new      # a new setup token (the previous one stops working)
docker compose exec contextindex contextindex setup-admin admin      # alternative: create the administrator in the container
```

Mount documentation and repositories **read-only** (`- /host/docs:/sources/docs:ro`) and register `/sources/...` paths in the UI.
The container runs in local mode: the UI is reachable as `http://127.0.0.1:5184` / `http://localhost:5184`; for other host
names set `AllowedHosts` explicitly. Git refuses repositories owned by a different UID than the container user; run the
container with the owning UID (`user: "1000:1000"`) or, for trusted repositories only, set
`CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true` (see CONFIGURATION.md → Git for the risk).
The image runs as a non-root user, contains `git`, stores data in the `/data` volume and publishes port 8080 (mapped to
`127.0.0.1:5184` by Compose). Inside the container the server listens on all interfaces of the container (`http://+:8080`, required
for port publishing); what the host exposes is decided by the port mapping: `docker run -p 8080:8080 …` publishes it on **every**
interface of the host (and Docker's own firewall rules bypass host firewalls such as `ufw`), `docker run -p 127.0.0.1:8080:8080 …`
only on the loopback interface, as the Compose files do. To download the embedding model inside the container use the UI or
`docker compose exec contextindex contextindex models download` (another catalog model:
`... models download qwen3-embedding-0.6b`; EmbeddingGemma additionally needs `--accept-license`, see
[EMBEDDINGS.md](EMBEDDINGS.md)).

### Verifying a Docker deployment

`.github/workflows/ci.yml` (job *docker*) builds the image and runs both Compose deployments with the examples mounted
read-only, then executes `scripts/ci/smoke-api.sh` (login, project creation, indexing, search, read-only API key, MCP
`tools/list`/`tools/call`) and checks that the mounted sources are unchanged. The same steps work on any machine with
Docker:

```bash
docker build -f docker/Dockerfile -t contextindex:local .
# compose.ci.yaml: services.contextindex.volumes: ["./examples:/sources/examples:ro"]
docker compose -f compose.yaml -f compose.ci.yaml up -d --no-build
scripts/ci/wait-healthy.sh contextindex
docker compose -f compose.yaml -f compose.ci.yaml exec -T -e CONTEXTINDEX_ADMIN_PASSWORD='<password>' contextindex contextindex setup-admin admin
scripts/ci/smoke-api.sh http://127.0.0.1:5184 admin '<password>' /sources/examples/shop-system
```

## .NET Aspire

Start `src/ContextIndex.AppHost`:
- **Aspire (SQLite)** — web host + Aspire dashboard (traces, logs, metrics). No Docker required.
- **Aspire (PostgreSQL + pgvector, requires Docker)** — additionally starts a `pgvector/pgvector:pg17` container and wires the connection.

The AppHost is a plain `Microsoft.NET.Sdk` project (Aspire 17; the `Aspire.AppHost.Sdk` is obsolete) that registers the web
host by path (`AddDotnetProject`, package `Aspire.Hosting.Dotnet`) and builds it when it starts. It uses the Aspire CLI bundle
(orchestrator + dashboard) pinned to the `Aspire.Hosting.AppHost` package version (`AspireUseCliBundle=true`,
`AspireCliInvocationMode=DnxPinned`): on first run `dotnet dnx` fetches the matching `aspire.cli` package from NuGet and caches it
under `~/.aspire`. No global Aspire CLI installation is required.

The web host sends its traces, metrics and logs to the Aspire dashboard (Aspire sets `OTEL_EXPORTER_OTLP_ENDPOINT`; the AppHost also sets
`ContextIndex__Observability__LogsEnabled=true`). Settings saved under Administration → Observability override this.

### Development mail server (MailDev)

The AppHost starts [MailDev](https://github.com/maildev/maildev) as an executable resource (`npx --yes maildev@2.2.1`, no Docker). It needs
**Node.js** (with `npx`) on the PATH; the first start downloads MailDev into the npm cache. The dashboard lists its endpoints: **smtp**
(`127.0.0.1:1025`) and **web** (`http://127.0.0.1:1080`, the inbox). The web host gets `ContextIndex__DevMail__SmtpHost`/`SmtpPort` and, in
the Development environment, points the e-mail settings of Administration → Notifications at MailDev (plain SMTP, sender
`contextindex@example.test`) **only while no SMTP server is saved**; saved settings are never changed. Every message (notifications,
log e-mails) then appears in the MailDev inbox. Without Node.js the `maildev` resource fails to start and the web host waits for it:
start the AppHost with `ContextIndex:DevMail=false` (for example `dotnet run --project src/ContextIndex.AppHost -- --ContextIndex:DevMail=false`)
to leave it out.

## Monitoring with Grafana

Traces, metrics and logs go to any OpenTelemetry backend (Administration → Observability). `deploy/grafana/` contains an importable
Grafana dashboard (`contextindex-dashboard.json`), a docker-compose example (OpenTelemetry Collector, Prometheus, Loki, Tempo, Grafana)
and a Grafana Alloy configuration; [OBSERVABILITY.md](OBSERVABILITY.md#grafana) describes Grafana Cloud, the self-hosted stack and a setup
without Docker. The application log is kept on disk under `<data directory>/logs` (or a folder/share of your choice): include it in
backups if logs must be kept, and give the service account write access when the folder is a network share.

## Central team server

1. Set `ContextIndex__DeploymentMode=Central`, `ContextIndex__PublicBaseUrl=https://contextindex.example.org` and use PostgreSQL.
   Configure `ContextIndex__AllowedSourceRoots__0=/srv/sources` (central mode refuses all local source paths until roots are
   configured) and, for remote mirrors, optionally `ContextIndex__Git__AllowedRemoteHosts__0=git.example.org`.
2. Terminate TLS at a reverse proxy (nginx, Traefik, IIS, Azure Front Door) or configure Kestrel certificates. When behind a proxy,
   set `ContextIndex__TrustedProxies__0=<proxy ip>` (or `ContextIndex__TrustedNetworks__0=<cidr>`) and, only if the proxy talks plain HTTP to ContextIndex,
   `ContextIndex__AllowInsecureHttp=true`.
3. Configure company SSO (`ContextIndex:Oidc`, see CONFIGURATION.md) and grant project access to users, roles or groups.
4. Index approved branches with Git mode `Ref` or `RemoteMirror` and scope `Approved`; developers use API keys for remote MCP.
5. Back up the database (PostgreSQL dumps) and the data directory's `keys` folder (Data Protection keys for cookies and the
   encrypted connection string). On Linux, configure `ContextIndex__DataProtection__CertificatePath` (PFX) so the key ring is
   encrypted at rest, and restrict the data directory to the service account. On Windows the keys are protected with DPAPI
   (tied to the service account; keep the account when migrating, or the keys must be recreated and users sign in again).
6. The per-project indexing lock is a file in `<data>/locks`; it coordinates the web host and the CLI that use the same data
   directory. If several web instances share one PostgreSQL database with separate data directories, let only one of them index.

Sizing estimate (not benchmarked at that scale): start with 2 vCPU / 4 GB RAM for tens of thousands of documents and ~20 concurrent users; embedding the initial corpus
is CPU-bound (subsequent runs embed only changed text).

Measured indexing of a large repository (dotnet/efcore shallow clone: 6,386 files, 5,530 indexed, 5,875 C#; SQLite; CLI;
AMD Ryzen AI 9 HX 370, 12 cores / 24 threads, 15 GB RAM shared with other work, so expect ±20 % between runs):

| Operation | Time | Peak working set |
|---|---|---|
| Full index without embedding model | 180–220 s | 2.0 GB |
| Incremental, no changes | 11–13 s | 0.36 GB |
| Incremental, 10 changed C# files (body edits) | 18 s | 1.2 GB |
| Embedding with multilingual-e5-small int8 (CPU), 5,000-chunk subset | ≈ 56 chunks/s | 0.8 GB |
| Embedding with multilingual-e5-small fp16 on DirectML (NVIDIA GeForce RTX 5080 Laptop GPU), same subset | ≈ 240–246 chunks/s | 0.8 GB |
| Embedding with multilingual-e5-small fp16 on the CPU (fallback without GPU), same subset | ≈ 33 chunks/s | 0.9 GB |

Incremental runs re-analyze only the C# files affected by a change (see ARCHITECTURE.md); a change of base types or other
non-local declarations falls back to a full C# analysis (≈ 2 min of the full-index time above). Embedding uses one worker per
physical core; plan CPU headroom for searches during the initial embedding of a large corpus.

On the CPU (all platforms) the int8 default model is the fastest option measured: the fp32 and fp16 exports of the same model
(28–36 chunks/s), Intel's AVX-512-VNNI int8 export (47 chunks/s), more workers (16/24: 54 chunks/s), two intra-operator threads
per text (23 chunks/s) and disabling the memory arena or memory patterns (29/36 chunks/s) were all slower. A GPU is used with
DirectML on Windows (the Windows release archives; Windows 10 needs the DirectML redistributable, installable from the Hardware tab)
and, not verified yet, with CoreML on Macs with Apple Silicon; Linux and the container embed on the CPU (see
[CONFIGURATION.md](CONFIGURATION.md#gpu-acceleration)). With the fp16 model on a discrete GPU it
embeds a large corpus about 4× faster than the CPU, e.g. ≈ 5 minutes instead of ≈ 21 minutes for dotnet/efcore's 72,340 chunks
(extrapolated from the subset). Integrated GPUs can be slower than the CPU (Radeon 890M: ≈ 12–17 chunks/s with int8), so *Automatic*
uses only discrete GPUs, and fp16 models are not allowed on them (GPU resets); the hardware of each model is chosen under *Administration → Embedding models → Hardware*.

## Upgrading to 1.0: source roots

Version 1.0 enforces a source-folder policy on the server (see [CONFIGURATION.md](CONFIGURATION.md#upgrading-to-10-source-roots)):

- **Central mode** indexes only folders under `ContextIndex:AllowedSourceRoots`. A central server upgraded without roots keeps its
  projects, but every indexing run skips each local folder and reports an error (`Folder '<name>' is not indexed: …`).
- **Every mode** refuses the data directory, its parent folders and its subfolders, device paths (`\\?\…`, `\\.\…`), and UNC
  paths (`\\server\share\…`) that are not under an explicitly configured UNC root. Symbolic links and junctions are resolved first:
  a link inside a root that points outside every root is refused.
- Only administrators can change a folder's path, Git mode, remote URL or file extensions (maintainers see them read-only).

Before or right after upgrading:

1. Sign in as an administrator and open **Administration → Diagnostics → Source folder policy** (the dashboard shows the same
   warning while folders are affected), or call `GET /api/v1/admin/source-policy`. It shows the effective policy and lists every
   registered folder that violates it (project, folder, path, reason, last indexing error) with the configuration that accepts them.
2. Add the roots, either in `appsettings.json`:

   ```json
   {
     "ContextIndex": {
       "AllowedSourceRoots": [ "D:\\docs", "D:\\repos" ]
     }
   }
   ```

   or as environment variables (numbered from 0):

   ```
   ContextIndex__AllowedSourceRoots__0=D:\docs
   ContextIndex__AllowedSourceRoots__1=D:\repos
   ```

   Configuration arrays are merged by index across sources, so keep the complete list in one source (the generated snippets
   include the roots that are already configured). Docker/Linux: `ContextIndex__AllowedSourceRoots__0=/sources`. A network share
   must be listed explicitly as a UNC root (`ContextIndex__AllowedSourceRoots__2=\\fileserver\docs`). Prefer a few parent folders
   over one root per project.
3. Restart the server (the roots are read at startup), check that the list is empty, and index the affected projects.
4. Folders that configuration cannot allow (inside the data directory, device paths) must get a new path or be removed from their
   project. The project folder editor validates paths as you type and shows the reason and the configuration entry to add.

## AI chat (optional)

The chat is off until an administrator enables it under *Administration → Local AI models* ([CHAT.md](CHAT.md)). Deployment notes:

- **Hardware:** CPU-only works everywhere ContextIndex runs. Plan about 1 GB RAM for the 0.5B model and 2.5–4 GB for the 2–4B models (8k
  context) on top of ContextIndex; container memory limits are respected by the memory check. One model is loaded per instance.
- **Native runtime:** release archives and images contain only their platform's llama.cpp libraries (linux-x64 30 MB, linux-arm64 7 MB,
  win-x64 19 MB, osx-arm64 6 MB). On Linux they need `libgomp1` (part of the container image; install it on direct Linux installations,
  e.g. `apt-get install libgomp1`).
- **Models** are stored in `<data>/chat-models` (`ContextIndex:Chat:ModelsDirectory`); in Docker they are part of the `/data` volume. They are
  re-downloadable and not part of `contextindex backup`.
- **Offline / corporate networks:** copy GGUF files into the models folder (see [CHAT.md](CHAT.md#offline-installation)) or configure
  a mirror (`ContextIndex__Chat__DownloadBaseUrl`). Downloads otherwise need HTTPS access to `huggingface.co` and its CDN (`*.hf.co`).
- **Central servers:** the shared runtime queues the questions of all users (defaults: 1 concurrent generation, 8 waiting); raise the limits
  only with enough cores and memory. `ContextIndex__Chat__Allowed=false` removes the feature entirely.

## Load testing

`scripts/perf/search-load.js` (k6) simulates concurrent users mixing hybrid/keyword search, impact analysis and MCP calls:

```bash
k6 run -e BASE_URL=http://127.0.0.1:5184 -e API_KEY=cix_... -e PROJECT=<project> -e VUS=20 -e DURATION=60s scripts/perf/search-load.js
```

Each iteration runs one search (half hybrid, half keyword), in 30% of iterations an impact lookup and in 20% an MCP
`search_knowledge` call. The per-key rate limit applies (`ContextIndex:RateLimiting:ApiRequestsPerMinute`, default
`RemoteMcp:RequestsPerMinute` = 240, and `RateLimiting:ApiBurst`); raise both for load tests that share one key, e.g.
`ContextIndex__RateLimiting__ApiRequestsPerMinute=1000000` and `ContextIndex__RateLimiting__ApiBurst=100000`.

Reference measurements (Release build, SQLite, local ONNX model multilingual-e5-small, one Windows 11 laptop with 24 logical
CPUs shared with other work, rate limits raised as above):

| Corpus | Warm single request (p50) | k6, 20 virtual users, 60 s |
|---|---|---|
| Small example corpus | — | ≈600 requests/s, p95 ≈ 70 ms |
| dotnet/efcore: 5,530 documents, 72,340 chunks (384-dimensional vectors), 853 MB database | keyword 22–27 ms, semantic 38–87 ms, hybrid 58–104 ms, impact 6 ms | ≈446 requests/s, p95 103 ms (search p95 103 ms, MCP p95 112 ms), 0 errors |

Before the search optimisations of this release the same efcore index answered in 1.2 s (keyword) and 2.3 s (hybrid) and k6 reached
2.1 requests/s with p95 21 s. The lower single-request values were measured after the load test, the higher ones after a short
warm-up (the .NET JIT is still optimising then). With 5 virtual users the efcore index served ≈145 requests/s (p95 ≈ 100 ms);
with 50 it was CPU-bound at ≈350 requests/s (p95 ≈ 380 ms). Throughput is limited by CPU: exact vector scoring touches every
vector of the model (≈110 MB for 72k × 384 floats, ≈5 ms per query), and FTS5 ranks every chunk that matches a common term.
For several hundred thousand chunks or many concurrent users use PostgreSQL + pgvector (HNSW). On SQLite the first semantic
search after a write (indexing run, branch switch) rebuilds the filter cache (≈0.1 s on this index).

Measure with your own corpus before sizing a team server. Start the host from its own folder or keep the logging levels of
`appsettings.json` (also the built-in defaults); logging every database command at `Information` level makes requests queue
behind the console logger.

## Performance: Release builds and large repositories

**Run Release builds for daily use** (`dotnet publish -c Release`, the release archives or the container image). A Debug build
started from Visual Studio with the debugger attached is much slower: every first-chance exception and every module load
notifies the debugger, the Diagnostic Tools window samples the process, and the JIT does not optimize. The CPU-heavy parts of
indexing (ONNX inference, SQLite, Roslyn) run in native or optimized code in both configurations, so the *indexing* CPU limit
applies equally; interactive pages are what feels slower under a debugger. Measured on a copy of a 1.4 GB SQLite project
(16,000 documents, 117,000 chunks, EmbeddingGemma vectors) while the project was being re-embedded on a 24-thread laptop:

| | Release | Debug (Development, HTTPS, no debugger) |
|---|---|---|
| Process CPU while embedding, limit 50 % (average / 95th percentile / maximum) | 47 % / 52 % / 56 % | 47 % / 53 % / 59 % |
| Sign-in until the dashboard is interactive | 1.3–1.6 s | 1.6 s |
| First search after a start (page shown / results) | 30 ms / 1.9 s | 30 ms / 1.8 s |
| Dashboard, projects, chat (server render) | 10–70 ms | 10–50 ms |
| Project page (first / again) | 0.5–0.9 s / 20–40 ms | 0.6 s / 25–30 ms |

With the limit at 30 % the process averaged 27 % (95th percentile 33 %). Idle (no indexing) the web host uses about 1 % CPU.

**Very large repositories** (tens of thousands of files, more than ~50,000 chunks or a project database above ~1 GB):

- Keep the **indexing CPU limit** at 50 % or lower on a machine you work on ([CONFIGURATION.md](CONFIGURATION.md#indexing-cpu-limit)).
- Consider **PostgreSQL + pgvector** for the project (project page → *Knowledge database* → *Change database*): the vectors stay
  in the database with an HNSW index, while SQLite loads a model's vectors into memory on the first semantic search of the project
  (int8, about a quarter of float32: ≈ 90 MB instead of ≈ 360 MB for 117,000 768-dimensional vectors) and scores them exactly.
  The project page shows this recommendation and administrators get one notification when a SQLite project grows past
  `ContextIndex:Storage:LargeSqliteProjectChunks` (default 50,000) or `LargeSqliteProjectSizeMb` (default 1024).
- The first semantic search after a start loads the embedding model and the project's vectors (a few seconds on such a
  project); the search page appears at once and shows the search in progress. The web host loads both in the background right
  after it started, when the machine has enough free memory for them (`ContextIndex:Search:WarmUp`, default `Auto`; `Keyword`
  keeps them out of memory until the first semantic search, see [CONFIGURATION.md](CONFIGURATION.md)). The vectors are dropped again after
  `ContextIndex:Storage:VectorCacheIdleMinutes` (default 15) without semantic searches, or after one minute under memory pressure.
- Prefer the *Interval* or *Manual* indexing mode if builds write into the working tree without `.gitignore` rules.
