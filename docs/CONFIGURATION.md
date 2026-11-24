# Configuration

Configuration uses standard ASP.NET Core sources: `appsettings.json`, `appsettings.{Environment}.json`, user secrets,
environment variables (`ContextIndex__Section__Key`) and command-line arguments. Most runtime settings are edited in the UI
(**Administration → Settings**) and stored in the database.

## Host settings (`ContextIndex` section)

| Key | Default | Description |
|---|---|---|
| `DataDirectory` | OS app-data folder | Database (SQLite), models, Data Protection keys, Git mirrors, plugins. Env: `ContextIndex__DataDirectory` or `CONTEXTINDEX_DATA`. The default belongs to the account the process runs as: set it explicitly for a Windows or systemd service ([DEPLOYMENT.md](DEPLOYMENT.md#data-directory-of-a-service)). |
| `DeploymentMode` | `Local` | `Local`: binds to `127.0.0.1:5184` unless URLs are configured. `Central`: team server behind TLS (secure cookies, HSTS, forwarded headers). |
| `PublicBaseUrl` | – | External URL in central deployments. Also fixes the OAuth issuer and the MCP resource identifier (`<PublicBaseUrl>/mcp`); without it both are derived from the request host. |
| `AllowInsecureHttp` | `false` | Central mode only: allow plain HTTP behind a TLS-terminating proxy. |
| `TrustedProxies` | `[]` | Proxy IPs whose `X-Forwarded-*` headers are trusted (central mode). |
| `TrustedNetworks` | `[]` | Proxy networks in CIDR notation (e.g. `10.0.0.0/8`) whose `X-Forwarded-*` headers are trusted (central mode). Invalid entries stop startup. |
| `AllowedSourceRoots` | `[]` | Folders under which source folders may be registered. Empty: local mode accepts any local fixed path, central mode accepts **none** (configure it). UNC paths only under an explicit UNC root. The data directory is always refused. See [Source roots](#source-roots) and [Upgrading to 1.0](#upgrading-to-10-source-roots). |
| `Git:AllowedRemoteHosts` | `[]` | Host names remote mirrors may use (empty = any). |
| `Git:SshCommand` | `ssh -o BatchMode=yes -o IdentityAgent=none` | `GIT_SSH_COMMAND` for remote mirrors, e.g. `ssh -i /keys/deploy -o IdentitiesOnly=yes -o BatchMode=yes`. |
| `DataProtection:CertificatePath` / `CertificatePassword` | – | PFX certificate that encrypts the Data Protection key ring (recommended on Linux/macOS; Windows uses DPAPI). |
| `Setup:TokenLifetime` | `00:30:00` | How long a first-run setup token is valid (1 minute to 24 hours; other values fall back to 30 minutes). The token is always required; see [SECURITY.md](SECURITY.md#first-run-setup) and [DEPLOYMENT.md](DEPLOYMENT.md#first-run-setup-token). |
| `Security:SessionRevalidationInterval` | `00:01:00` | How often cookies and UI circuits are re-validated against the user database (security stamp, enabled, roles). |
| `RateLimiting:AuthPermitLimit` / `AuthWindow` | `10` / `00:05:00` | Sign-in, setup (setup token), recovery code, "Forgot password?" and reset form posts per client address; also the second sign-in step, sign-in links and the anonymous passkey endpoints. |
| `Passkeys:ServerDomain` | host of `PublicBaseUrl`, else the request's host | Relying party id of passkeys: the host name they are bound to (e.g. `contextindex.example.com`, or a parent domain such as `example.com`). Must be the page's host or a parent of it; never an IP address. Changing it later makes registered passkeys unusable. See [Passkeys behind a reverse proxy](#passkeys-behind-a-reverse-proxy). |
| `Passkeys:Origins` | origin of `PublicBaseUrl`, else the request's origin | Origins a passkey response may come from (e.g. `["https://contextindex.example.com"]`). |
| `RateLimiting:ApiRequestsPerMinute` / `ApiBurst` / `ApiQueueLimit` | `RemoteMcp:RequestsPerMinute` / `ApiRequestsPerMinute` / `20` | API/MCP token bucket per API key, user or client address: it holds `ApiBurst` requests (by default a whole minute, 240) and refills continuously at `ApiRequestsPerMinute`; up to `ApiQueueLimit` further requests wait, then `429` with `Retry-After`. |
| `RateLimiting:InteractiveConcurrency` | `4` | Concurrent UI queries (search, impact, reports) per user. |
| `RateLimiting:PluginAdminRequestsPerMinute` | `30` | Requests per minute and user to `/api/v1/admin/plugins` (approving and re-scanning hash and load files). |
| `Database:Provider` | `Sqlite` | `Sqlite` or `PostgreSql`. When set, overrides the UI selection. |
| `Database:ConnectionString` | SQLite file in data dir | Management database; required for PostgreSQL. Keep it in environment variables or a secret store. |
| `Database:Migrations:AutomaticUpgrade` | `Safe` | Who upgrades an existing database: `Safe` (web host upgrades SQLite after a verified backup, refuses PostgreSQL until `contextindex migrate --confirm-backup`), `Always` (also PostgreSQL; backups are the operator's responsibility), `Never` (only `contextindex migrate`). Also `BackupDirectory` (`<data>/backups`) and `LockTimeoutSeconds` (`120`). See [UPGRADING.md](UPGRADING.md#migration-policy). |
| `Updates:*` | check off until enabled in the UI | Optional update check against GitHub Releases: `Allowed` (`true`; `false` disables checks and downloads), `Repository`, `ApiBaseUrl`, `AllowedDownloadHosts`, `MaxDownloadBytes`, `DownloadDirectory`. See [UPDATES.md](UPDATES.md). |
| `Storage:*` | see [DATABASE.md](DATABASE.md#configuration) | Per-project databases: `AllowSharedStorage` (compatibility mode), `SqliteDirectory`, `MaxOpenDatabases`, `IdleCloseMinutes`, `VectorCacheIdleMinutes` (15: in-memory SQLite vectors dropped after this many minutes without semantic search), `LargeSqliteProjectChunks` (50000) and `LargeSqliteProjectSizeMb` (1024: PostgreSQL + pgvector recommended above, 0 = off), `PostgresMaxPoolSizePerDatabase` (5 connections per PostgreSQL project database) and `PostgresMaxOpenDatabases` (14; at most 14 × (5 + 1) = 84 server connections per process, see the [connection budget](DATABASE.md#postgresql-connection-budget) for `max_connections`), `FederatedQueryConcurrency`, `ProjectQueryTimeoutSeconds`, `CatalogRefreshSeconds`. The PostgreSQL connection of project databases is configured in the UI (*Administration → Database connections*), not in settings files. |
| `Plugins:Enabled` | `false` | Master switch for external plugins (deployment decision; not switchable in the UI). See [PLUGINS.md](PLUGINS.md). |
| `Plugins:Directory` | `<data>/plugins` | Where plugins are discovered (relative paths are resolved against the data directory). Symbolic links and junctions are not followed. |
| `Plugins:MaxPackageSizeMegabytes` | `64` | Largest plugin package (`.cipkg`) accepted for upload (1-512). |
| `Plugins:Signing:TrustedPublisherKeys` | `[]` | Publisher keys trusted by configuration: `[{ "Name": "Acme", "PublicKey": "<Base64 SubjectPublicKeyInfo or PEM>" }]` (read-only in the UI). |
| `Plugins:Signing:RequireTrustedSignature` | `false` | Only packages signed by a trusted publisher can be installed; administrators cannot allow unverified packages. |
| `Plugins:ApprovedSha256` | `[]` | SHA-256 hashes of plugin assemblies and dependency files approved by configuration (read-only in the UI). Administrators can also approve plugins under *Administration → Plugins* (stored in the database). |
| `Chat:*` | chat off until enabled in the UI | Optional AI chat with local models ([CHAT.md](CHAT.md)): `Allowed` (`true`; `false` disables the chat and model administration entirely), `ModelsDirectory` (`<data>/chat-models`), `DownloadBaseUrl` (mirror for catalog chat models; HTTPS, plain HTTP only on loopback), `AllowedDownloadHosts` (default `huggingface.co`, `*.huggingface.co`, `*.hf.co`), `MaxDownloadBytes` (40 GB), `AdditionalCatalog` (operator catalog entries with pinned revision and SHA-256), `WebSearchAllowed` (`true`; `false` removes web search entirely - administrators cannot enable it). Models (default, activated, per project), answer-mode defaults, per-conversation limits, memory, web search (SearXNG URL, results, pages, limits), generation, CPU/GPU, queue, timeout, retention and endpoint settings are runtime settings in the UI (GPU acceleration Auto/Off, GPU, GPU layers: no configuration keys; the standard `GGML_VK_VISIBLE_DEVICES` environment variable hides Vulkan devices, the build property `-p:ContextIndexLlamaVulkan=false` builds without the Vulkan backend, see [CHAT.md](CHAT.md#gpu-acceleration)). |
| `Models:DownloadBaseUrl` | upstream (Hugging Face) | Mirror for catalog model downloads with the Hugging Face path layout (`{base}/{org}/{repo}/resolve/{revision}/{file}`), e.g. an internal artifact proxy. Files are still verified by SHA-256. |
| `Embeddings:Acceleration` | `Auto` | The deployment's default and limit for the built-in ONNX provider; administrators choose the hardware per model under *Administration → Embedding models → Hardware* (stored in the database). `Auto`: *Automatic* uses a discrete GPU (DirectML) for models made for it (the fp16 catalog model) and the CPU for the others. `Cpu`: only the CPU, whatever is chosen in the UI (GPU options are disabled there). `DirectML`: *Automatic* uses the GPU for every model (on a Mac with Apple Silicon the CoreML device). Always falls back to the CPU; see [GPU acceleration](#gpu-acceleration). |
| `Embeddings:DirectMlFeed` | nuget.org | NuGet v3 feed (service index URL) the DirectML redistributable is downloaded from where Windows' own DirectML is too old for GPU embeddings (Windows 10): empty for `https://api.nuget.org/v3/index.json`, an internal mirror's URL, or `off` to offer no download (the Hardware tab then says GPU embeddings need Windows 11). The package must match the SHA-512 of the feed's catalog (on nuget.org also the hash ContextIndex expects). |
| `Embeddings:DeviceId` | empty | DirectML adapter index (DXGI order, `0` = the adapter of the main display) that *Automatic* uses; empty: the discrete GPU with the most video memory. A GPU chosen in the UI wins. |
| `Search:WarmUp` | `Auto` | What the web host prepares in the background after it started, so that the first search is not slow: `Auto` (a keyword search over the enabled projects - databases, full-text indexes, queries, compiled code - and the local ONNX embedding models the projects use with their vectors, the models only on machines with at least 4 GB of memory and enough free memory for them; models of embedding servers are never called), `Keyword` (no models or vectors; for machines with little memory), `Off`. Startup and requests never wait for it; it stops after 3 minutes. |
| `RemoteMcp:Enabled` | `true` | Expose authenticated Streamable HTTP MCP at `/mcp`. |
| `RemoteMcp:RequestsPerMinute` | `240` | Per-user/key rate limit for API and MCP (default for `RateLimiting:ApiRequestsPerMinute`). |
| `RemoteMcp:AllowDynamicClientRegistration` | `false` | Allow anonymous RFC 7591 registration of public OAuth clients at `/connect/register` (loopback/HTTPS redirect URIs only). |
| `OAuth:Enabled` | `true` | Embedded OAuth 2.1 authorization server for remote MCP clients (`/connect/*`), see [MCP.md](MCP.md#oauth-for-remote-mcp-clients). |
| `OAuth:AccessTokenLifetimeMinutes` | `60` | Access token lifetime (5–1440). |
| `OAuth:RefreshTokenLifetimeDays` | `14` | Refresh token lifetime (1–365); refresh tokens rotate on use. |
| `OAuth:SigningCertificatePath`, `OAuth:SigningCertificatePassword` | – | Optional PKCS#12 certificate for token signatures. Default: RSA key generated once in `<data>/keys`, encrypted with Data Protection. |
| `OAuth:EncryptionCertificatePath`, `OAuth:EncryptionCertificatePassword` | – | Optional PKCS#12 certificate for access token encryption (same default). |
| `Support:*` | page shown with the maintainer's links (`appsettings.json`) | *Support ContextIndex* page for all users: `Enabled` (`true`; `false` hides the page, its navigation entry and every link), `BuyMeACoffee` (page name or URL; QR card, default `Husam`), `Stripe` (Payment Link `https://buy.stripe.com/...` or `https://donate.stripe.com/...`; QR card), `GitHubSponsors` (account name or `https://github.com/sponsors/...`; button, default `husam-ebish`), `PayPal` (PayPal.Me name or `https://paypal.me/...` / `https://www.paypal.com/...`; button, empty by default), `PayPalQrCode` (show the bundled PayPal QR code as a third QR card without a button or link, scanned with the PayPal app, while `PayPal` is empty; `true`). An empty value hides that channel. QR codes are generated locally from the configured link; `Sponsors` (list of `Name`, optional https `Url`, `Tier` = `gold`/`silver`/`bronze`/`backer`). Only https links on the provider's own hosts are shown; nothing is fetched from the internet. |
| `Monitoring:*` | enabled, local only | Resource monitor, request analytics, alerts and indexing budgets, see [Monitoring](#monitoring). |

Root-level `AllowedHosts` (ASP.NET Core host filtering): in **local mode** the default `*` is narrowed to
`localhost;127.0.0.1;[::1]` (DNS-rebinding protection; other `Host` headers get 400). To reach a local-mode instance under another
name, set `AllowedHosts` to the explicit names (e.g. `localhost;contextindex.lan`). Central mode uses the configured value.
| `Oidc:*` | disabled | External OpenID Connect sign-in, see below. |

### Passkeys behind a reverse proxy

Passkeys (WebAuthn) work only in a secure context with a host name: **HTTPS**, or `http://localhost` on the machine itself. The local-mode
default address `http://127.0.0.1:5184` is an IP address, so open `http://localhost:5184` to use passkeys there (the pages say so). In
central mode behind a TLS-terminating proxy:

- set `PublicBaseUrl` (e.g. `https://contextindex.example.com`): the relying party id becomes its host and the only allowed origin its
  origin; or set `Passkeys:ServerDomain` and `Passkeys:Origins` explicitly (for several host names of one installation, list every
  origin and use their common parent domain as `ServerDomain`);
- forward `Host`/`X-Forwarded-Host` and `X-Forwarded-Proto` and list the proxy in `TrustedProxies`/`TrustedNetworks`, so that the
  request's scheme is https;
- choose the relying party id before users register passkeys: passkeys are bound to it.

The other sign-in methods (authenticator apps, codes by e-mail and SMS, sign-in links), the policy and the SMS provider are runtime
settings under *Administration → Sign-in methods* ([SECURITY.md](SECURITY.md#sign-in-methods)). Sign-in links and e-mail codes need working
e-mail (*Administration → Notifications*); links also need `PublicBaseUrl` or the public address of the notification settings (in local mode a
direct loopback request uses its own address).

### External sign-in (OpenID Connect)

```json
"ContextIndex": {
  "Oidc": {
    "Enabled": true,
    "DisplayName": "Company sign-in",
    "Authority": "https://login.example.com/realms/dev",
    "ClientId": "contextindex",
    "ClientSecret": "<from secret store>",
    "Scopes": ["openid", "profile", "email", "groups"],
    "GroupsClaim": "groups",
    "AdministratorGroups": ["contextindex-admins"],
    "MaintainerGroups": ["contextindex-maintainers"],
    "AutoProvisionUsers": true
  }
}
```

Register the redirect URI `https://<host>/signin-oidc` as a confidential client (authorization code + PKCE, `client_secret_post`).
External users are provisioned as **Reader** unless a group maps to a role; project access is granted per user, role or external
group under **Administration → Users & Access**.

- Users are matched by the provider's `sub` claim only (never by user name or e-mail). With `AutoProvisionUsers=false`, only
  accounts that already exist for that subject can sign in. Disabled accounts are refused.
- The role is derived from `AdministratorGroups`/`MaintainerGroups` on **every** sign-in (the provider is authoritative).
- Groups are read from the ID token and the userinfo endpoint (`GroupsClaim`, default `groups`); group-based project grants apply
  to the interactive session. Providers that emit group IDs instead of names (Entra ID) need the IDs in the settings and grants;
  Entra ID's "groups overage" (more than 200 groups) is not resolved.
- Provider errors, cancelled sign-ins and invalid state/nonce responses return to the sign-in page with an error.
- HTTPS metadata is required except in the `Development` environment with an `http://` authority (local trials only).
- RP-initiated logout at the provider is not performed; signing out ends the ContextIndex session only.

**Verification status:** the external sign-in flow (redirects, PKCE, state/nonce/correlation checks, userinfo groups,
provisioning, linking, role/group mapping, error handling) is covered by automated tests against a **simulated** provider
(`tests/ContextIndex.TestIdentityProvider`). It has not been verified against a specific company IdP; test with yours before
rollout. The simulated provider can also be run manually:
`dotnet run --project tests/ContextIndex.TestIdentityProvider -- http://127.0.0.1:5199 http://127.0.0.1:5184/signin-oidc`
(users `alice`/`alice` in `contextindex-admins`, `bob`/`bob` in `team-alpha`, `carol`/`carol` without groups; never use it in
production).

## Runtime settings (UI, stored in the database)

Indexing defaults (mode, interval, startup indexing, watch debounce, retries), documentation and code file extensions (the code
extensions include every language of [ANALYZERS.md](ANALYZERS.md): `.cs`, `.sql`, `.dart`, `.ts`, `.py`, `.java`, `.go`, `.rs`, ...,
`.yaml`, `.json`, `.toml`), global exclusion patterns (gitignore syntax; the defaults also exclude dependency and cache folders such as
`node_modules/`, `vendor/`, `.venv/`, `__pycache__/`, `.gradle/`, `.terraform/`, and the package folders of the legacy NuGet
`packages/` folder with `**/packages/*.[0-9]*.[0-9]*/` — monorepo workspaces in `packages/*` are indexed), maximum file size, chunk sizes, search defaults (mode, page sizes), graph limits, and
retention (usage metrics, audit, diagnostics). Query text is **not** recorded in usage metrics unless enabled (then it is cleared
after the monitoring setting `queryTextRetentionDays`). Monitoring has its own runtime settings, see [Monitoring](#monitoring).

### Indexing CPU limit

**Settings → Indexing CPU limit** (`indexingMaxCpuPercent`, 10–100 %, default **50 %**) is the share of all logical processors
that background indexing may keep busy — together, for all projects and runs of the process. The field shows what the share
means on the server ("12 of 24 processor threads"). It covers the CPU-heavy indexing stages: decoding, analyzing, chunking and
storing changed files (including the full-text index), linking, corpus (code) analysis with Roslyn, hashing Git working trees,
tokenizing and embedding passages. Each stage takes slots of one process-wide budget, so two runs in parallel
(`Monitoring:Budgets:MaxConcurrentIndexingRuns` > 1) share the limit instead of doubling it, and a change applies to running
jobs at once. Parallel indexing work runs on dedicated threads with below-normal priority; search, chat, the HTTP API, MCP and
the web UI are **not** limited and are scheduled first by the operating system.

The limit is a number of busy threads, not a measured percentage: indexing stays close to it (plus a small margin for a run's
coordinating thread and the database writer) and does not use idle processors beyond it. The reactive throttle
`Monitoring:Budgets:IndexingCpuLimitPercent` (off by default, see [Monitoring](#monitoring)) can additionally pause between files
while the *whole process* (including interactive load) is above a threshold.

Recommended for very large repositories (tens of thousands of files, 100 000+ chunks, multi-GB project databases):

- keep the default 50 % on a workstation you work on at the same time (30 % on a laptop on battery or a busy machine); use
  75–100 % on a dedicated server or for a one-time initial index overnight;
- the default of two parallel runs applies to SQLite and PostgreSQL alike (each project has its own database); set
  `MaxConcurrentIndexingRuns` to 1 when several very large projects would otherwise compete for a slow disk;
- prefer the **Interval** or **Manual** indexing mode over **Watch** when build output is not excluded by `.gitignore` (every
  build would otherwise queue a run);
- run Release builds, see [DEPLOYMENT.md](DEPLOYMENT.md#performance-release-builds-and-large-repositories).

## Source folders (per project)

| Setting | Description |
|---|---|
| Path | Absolute server path, subject to `AllowedSourceRoots` (administrators only). |
| Kind | `Documentation` (doc formats + `.sql` as documented DDL), `Code` (code + README files), `Mixed`. |
| Include extensions | Overrides the defaults for this folder (administrators only). Code and mixed folders *without* their own list also index well-known build files (`Dockerfile`, `Makefile`, `CMakeLists.txt`, `Gemfile`, `Jenkinsfile`, `.editorconfig`, `.env.example`) and extensionless scripts in `scripts/` and `script/` (language from the shebang). Secret files (`.env`, private keys, credential files, see [ANALYZERS.md](ANALYZERS.md#secrets)) are never indexed, even when their extension is listed. |
| Exclude patterns | Gitignore-style patterns in addition to the global ones (validated when saved). |
| Git mode | `Auto`/`WorkingTree` (Git file list, uncommitted files flagged), `Ref` (committed content of a branch/tag/commit), `RemoteMirror` (private mirror of an `https://`/`ssh://` remote + ref, no credentials in the URL), `None` (plain file system). Administrators only. |
| Scope | `Local` (developer working copy) or `Approved` (central knowledge). Search can be restricted to approved knowledge. |
| Respect .gitignore | On by default. |

Users who can manage a project (administrators, and Maintainers with a *Manage* grant to themselves, to their role or to one of their
external groups; for Readers every grant counts as *Read*, see [SECURITY.md](SECURITY.md#authorization)) can rename it, change its schedule, enable/disable folders, edit exclusions, remove folders and start
indexing; adding folders and changing paths, Git modes, remote URLs or extensions requires an administrator (maintainers see
these fields read-only). Links to other projects require manage permission on the linked project.

### Source roots

`ContextIndex:AllowedSourceRoots` decides which server paths can be registered as folders. The same check runs when a folder
is saved (UI and API) and again at the start of every indexing run, so a folder that a changed configuration rejects is skipped
with an error diagnostic instead of being read.

| Situation | Result |
|---|---|
| Local mode, no roots | Any path on a local fixed drive (not network, optical or unknown drives). |
| Central mode, no roots | **No** local folder is accepted or indexed. Configure roots. |
| Roots configured (any mode) | Only folders inside a root (after resolving symbolic links and junctions). |
| Data directory, its parents, its subfolders | Always refused (keys, database, Git mirrors). |
| UNC path (`\\server\share\…`) | Refused unless it lies under a root that is itself a UNC path. |
| Device path (`\\?\…`, `\\.\…`), relative path | Always refused. |
| Link inside a root whose target is outside every root | Refused (the resolved target decides). |

Roots are read at startup; restart the server after changing them. Administrators see the effective policy in the project
folder editor (the path is validated while typing, with the reason and the configuration entry to add) and under
**Administration → Diagnostics → Source folder policy** (also `GET /api/v1/admin/source-policy`). Remote mirrors are checked
against `ContextIndex:Git:AllowedRemoteHosts` in the same way.

### Upgrading to 1.0: source roots

Projects registered before 1.0 are not changed by the upgrade, but folders that violate the policy are no longer indexed (each
run reports `Folder '<name>' is not indexed: …`). Central servers are affected for every local folder until roots are configured.
The dashboard and **Administration → Diagnostics** list the affected folders (project, folder, path, reason) together with the
complete configuration that accepts them, for example:

```json
{
  "ContextIndex": {
    "AllowedSourceRoots": [ "D:\\docs", "\\\\fileserver\\handbook" ]
  }
}
```

```
ContextIndex__AllowedSourceRoots__0=D:\docs
ContextIndex__AllowedSourceRoots__1=\\fileserver\handbook
```

Configuration arrays are merged by index across sources (`appsettings.json`, environment variables, command line), so keep the
complete list in one source. Folders inside the data directory cannot be allowed by configuration: give them a new path or remove
them. See [DEPLOYMENT.md](DEPLOYMENT.md#upgrading-to-10-source-roots) for the upgrade checklist.

Worktrees can be registered as separate folders; each document keeps its branch and commit, and search can filter by branch.
When two or more working-tree folders (`Auto`/`WorkingTree`) of one project resolve to the same Git repository (same common
Git directory) but to different worktrees or branches, the projects *mix* worktrees. What happens is the system setting
**Administration → Settings → Mixing worktrees/branches of one repository in a project** (`worktreeMixing` in
`GET/PUT /api/v1/admin/settings`):

| Value | Behaviour |
|---|---|
| `Automatic` (default) | `Warn` in Local mode, `Block` in Central mode |
| `Warn` | allowed: the indexing run records a warning diagnostic (component `git`, visible under **Indexing → Diagnostics** and `GET /api/v1/manage/runs/diagnostics`) and the project page shows a hint after **Refresh Git info** |
| `Block` | saving such a project (UI or `POST/PUT /api/v1/manage/projects`) fails with a validation error on each involved folder (`Folders[<name>].Worktree`) that names the folders and branches and how to fix it; a project configured that way earlier (before the policy applied, e.g. via the API) is **not indexed** — its runs fail with the error diagnostic `Indexing skipped: …` (component `git`) — and must be fixed before it can be saved again |

The default reflects the deployments: on a developer machine combining a feature worktree with `main` can be intentional (and
results stay filterable by `branch`), while on a central server a project is shared knowledge and should describe one branch.
Fixes: one project per worktree/branch, index the other branch as a committed snapshot (Git mode `Ref` with the branch name — `Ref`
folders never count as mixing), or disable one of the folders. Several folders inside the same worktree and branch (e.g. `docs/`
and `src/`) and `Ref`/`RemoteMirror` folders (committed snapshots) never trigger the warning or the block. Graph and search results
can additionally be restricted with `branch`, `approvedOnly` and `committedOnly` (see [MCP.md](MCP.md#tools)).

## Monitoring

Resource monitor, request analytics, alerts and budgets; details in [OBSERVABILITY.md](OBSERVABILITY.md). Collection is local:
data stays in the application database; only a configured OTLP endpoint (see [Observability](#observability-opentelemetry-export-and-log-store))
receives telemetry.

Host settings (`ContextIndex:Monitoring`):

| Key | Default | Description |
|---|---|---|
| `Monitoring:Enabled` | `true` | Master switch. `false`: no resource sampling, request analytics or alert evaluation (the APIs return empty data). |
| `Monitoring:InstanceName` | machine name | Name of this instance in stored metrics (several central instances on one database). Stdio MCP processes append `/stdio-<pid>`. |
| `Monitoring:MaxSeriesPerMinute` | `5000` | Distinct dimension combinations per minute in request analytics; more are merged into `(other)`. |
| `Monitoring:Budgets:MaxConcurrentIndexingRuns` | `2` (every database) | Parallel indexing runs (1–16). Projects have their own SQLite file or PostgreSQL database, so different projects index in parallel. |
| `Monitoring:Budgets:IndexingCpuLimitPercent` | `0` (off) | Background indexing pauses between files while the ContextIndex process uses more CPU (percent of all logical processors). |
| `Monitoring:Budgets:IndexingMemoryLimitMb` | `0` (off) | Background indexing pauses between files while the process working set is larger. |
| `Monitoring:Budgets:MaxThrottleDelayMs` | `2000` | Longest pause per file when a budget is exceeded. |
| `Monitoring:SystemMonitor:CollectGpu` | `true` | GPU utilization and memory (Windows GPU counters, NVIDIA driver library, Linux DRM). |
| `Monitoring:SystemMonitor:NvidiaQueryIntervalSeconds` | `10` | Windows: query the NVIDIA driver library (temperature, power, total memory) at most this often when the GPU counters already report the adapter (driver queries can keep a hybrid laptop's discrete GPU awake); `0` = never. Linux with NVML as the only source: every sample. |
| `Monitoring:SystemMonitor:CollectSensors` | `true` | Temperatures (Windows ACPI thermal zones, Linux hwmon/thermal zones). |
| `Monitoring:SystemMonitor:IncludeVirtualNetworkInterfaces` | `false` | Also show virtual adapters (Hyper-V/WSL switches, Docker bridges, veth, VPN/tunnel adapters). Loopback and NDIS filter layers are never shown. |
| `Monitoring:SystemMonitor:ExcludedNetworkInterfaces` | – | Interfaces to hide, by name or description (case-insensitive, `*` and `?` wildcards), e.g. `["vEthernet*", "Bluetooth*"]`. |

Runtime settings (administrators, `GET/PUT /api/v1/admin/monitoring/settings`, stored in the database, audited):

| Setting | Default | Description |
|---|---|---|
| `collectionEnabled` | `true` | Record request analytics and resource history. |
| `resourceSampleIntervalSeconds` | `1` | Resource sampling interval (1–300); 1 s gives per-second live charts. |
| `rawMetricsRetentionDays` | `7` | Minute buckets of resource and request metrics (1–90). |
| `rollupRetentionDays` | `90` | Hourly rollups (at least the raw retention, at most 3650). |
| `indexRunRetentionDays` | `365` | Finished indexing runs; the latest run and latest successful run of each project are always kept. |
| `notificationRetentionDays` | `90` | Resolved notifications. |
| `queryTextRetentionDays` | `7` | Query text recorded with *Record query text* (system settings, off by default) is cleared after this many days. |
| `storeMcpClientLabels` | `true` | Keep the MCP `clientInfo` name as an untrusted label. |
| `alertsEnabled` | `true` | Evaluate alerts every minute. |
| `cpuWarningPercent` / `memoryWarningPercent` | `90` / `90` | Host CPU (5-minute average) and memory thresholds. |
| `diskFreeWarningPercent` | `10` | Free space threshold of the data directory's volume (critical below half of it). |
| `diskFreeAllVolumes` | `false` | Apply the free space threshold to every fixed volume (one alert per volume). |
| `diskActiveWarningPercent` | `0` (off) | Average active time of a physical disk over 5 minutes. |
| `networkErrorsWarningPerMinute` | `0` (off) | Receive + send errors of an interface per minute, averaged over 5 minutes. |
| `gpuMemoryWarningPercent` | `0` (off) | Dedicated memory use of a GPU (local models often fill GPU memory on purpose). |
| `temperatureWarningCelsius` | `0` (off) | Any sensor or GPU, averaged over 5 minutes (critical 10 °C above). |
| `apiErrorRateWarningPercent` / `apiErrorMinimumRequests` | `10` / `20` | HTTP API error spike over 15 minutes. |
| `mcpAuthFailureWarningCount` | `20` | Rejected (401/403) MCP requests in 15 minutes. |
| `slowRequestWarningMs` | `3000` | P95 latency warning in the analytics responses. |
| `staleIndexHours` | `72` | Scheduled/watched projects without a successful run for this long are reported as stale. |

## Observability (OpenTelemetry export and log store)

Configured under Administration → Observability ([OBSERVABILITY.md](OBSERVABILITY.md#opentelemetry-export)); applied at once without a
restart. **Precedence:** settings saved in the dashboard win; until the first save the `ContextIndex:Observability` section applies; an
empty endpoint, protocol or header list falls back to the standard OpenTelemetry variables.

| Key | Default | Description |
|---|---|---|
| `Observability:ExportEnabled` | `true` | OTLP export on or off (nothing is sent without an endpoint). |
| `Observability:Endpoint` | – | OTLP endpoint; empty: `OTEL_EXPORTER_OTLP_ENDPOINT`. |
| `Observability:Protocol` | – | `grpc` or `http/protobuf`; empty: `OTEL_EXPORTER_OTLP_PROTOCOL`, else gRPC. |
| `Observability:ExportIntervalSeconds` | `10` | 1–60; before the first save also `OTEL_METRIC_EXPORT_INTERVAL` (ms). |
| `Observability:MetricsEnabled`, `Observability:Metrics:<set>` | `true`, every set except `api.keys` | Metric sets, e.g. `Observability__Metrics__api.keys=true`, `Observability__Metrics__system.resources=false` (sets: [OBSERVABILITY.md](OBSERVABILITY.md#metrics)). |
| `Observability:TracesEnabled`, `Observability:TraceSampleRatio` | `true`, `1` | Traces and their sample ratio (0.01–1). |
| `Observability:LogsEnabled`, `Observability:LogMinimumLevel` | `false`, `Information` | OTLP log export. |
| `Observability:IncludeUserNames` | `false` | `user.name` in API, MCP and chat metrics. |
| `Observability:LocalLogs:Enabled` | `true` | The local log store (JSON Lines). |
| `Observability:LocalLogs:Directory` | `<data>/logs` | Folder (local, mapped drive, UNC share). |
| `Observability:LocalLogs:MinimumLevel`, `:MaxFileSizeMb`, `:DiskFreeWarningMb` | `Information`, `32`, `2048` | Level, rotation size, free space warning. |
| `Observability:LocalLogs:Retention:RetentionDays`, `:MaxTotalSizeMb`, `:SizeCapAction` | `0` (forever), `0` (no cap), `stop` | Application log limits; `delete-oldest` deletes the oldest files at the cap. |
| `Observability:LocalLogs:SecurityRetention:…` | same | The security log's limits. |

Standard variables read as fallbacks: `OTEL_EXPORTER_OTLP_ENDPOINT`, `OTEL_EXPORTER_OTLP_PROTOCOL`, `OTEL_EXPORTER_OTLP_HEADERS` (secret: only
passed to the exporter), `OTEL_METRIC_EXPORT_INTERVAL`, `OTEL_SERVICE_NAME` (default `contextindex`), `OTEL_RESOURCE_ATTRIBUTES`.
Headers saved in the dashboard are encrypted with the Data Protection key ring. `Logging:LogLevel` applies to the log store and the OTLP
log export first (provider aliases `LogStore` and `OpenTelemetry`, for example `Logging:LogStore:LogLevel:Default`).

Development (the Aspire AppHost sets these): `ContextIndex:DevMail:SmtpHost`, `:SmtpPort`, `:WebUrl` — in the Development environment
the e-mail settings of Administration → Notifications are pointed at that server while they name no SMTP server
([DEPLOYMENT.md](DEPLOYMENT.md#development-mail-server-maildev)).

## Notifications

`ContextIndex:Notifications`: `Enabled` (default `true`; `false` drops all events), `TelegramApiBaseUrl` (a self-hosted Telegram Bot API
server; default `https://api.telegram.org`), `DispatchIntervalSeconds` (default 5). Channels, defaults and the delivery rules are set in
the UI (Administration → Notifications) and stored in the database; links in messages use `ContextIndex:PublicBaseUrl` unless the settings
name another address. See [NOTIFICATIONS.md](NOTIFICATIONS.md).

E-mail runtime setting (Administration → Notifications → Channels → E-mail, also in the optional e-mail step of the first-run setup):
**Password reset by e-mail** (on by default). "Forgot password?" on the sign-in page is offered only while it is on, the e-mail channel
is on and its last test message with the current SMTP settings succeeded, and a public address for links is known
(`ContextIndex:PublicBaseUrl` or the notification settings; in local mode a direct loopback request uses its own address). Reset links
are valid 30 minutes and work once. Recovery codes need no configuration. See [SECURITY.md](SECURITY.md#forgotten-passwords).

## Embeddings

The default profile uses the built-in ONNX model `multilingual-e5-small` (download once under **Administration → Embedding
models** or `contextindex models download`; air-gapped: copy `model.onnx` and `tokenizer.json` into
`<data>/models/multilingual-e5-small`). The catalog also contains EmbeddingGemma-300m, Qwen3-Embedding-0.6B, BGE-M3 and
Snowflake Arctic Embed L v2.0, all running locally with the built-in ONNX provider; **[EMBEDDINGS.md](EMBEDDINGS.md)** explains how
to choose, the measured quality/speed comparison, switching and re-embedding, and the licenses. Additional profiles can use
**Ollama** (`http://127.0.0.1:11434`, e.g. `bge-m3`) or an **OpenAI-compatible** local server (LM Studio, llama.cpp, vLLM).
Endpoints are loopback-only unless "allow remote endpoint" is set. Projects follow the default profile or choose their own model
(when they are created, on the project page, or for several or all projects under **Administration → Embedding models →
Projects**, see [EMBEDDINGS.md](EMBEDDINGS.md#embedding-model-per-project)); changing a project's model triggers re-embedding on
the next run. **Settings → Index automatically after a model download** (default on) queues
indexing runs for the projects that use a freshly downloaded model and still have chunks without vectors.

### GPU acceleration

The int8 default model runs on the CPU on every platform (Linux x64/ARM64, macOS ARM64, Windows). GPU embeddings use an execution
provider of ONNX Runtime that needs no extra installation:

| Platform | Execution provider | Where it comes from |
|---|---|---|
| Windows (x64, ARM64) | DirectML, any DirectX 12 GPU | The Windows release archives use the DirectML build of ONNX Runtime (1.24.4, the last DirectML release). A build from source needs `-p:ContextIndexDirectML=true` (e.g. `dotnet publish src/ContextIndex.Web -c Release -r win-x64 -p:ContextIndexDirectML=true`); without it the build embeds on the CPU only and the Hardware tab says so. |
| macOS on Apple Silicon | CoreML (GPU, Neural Engine, CPU) | Part of the normal ONNX Runtime package. One device, *Apple GPU / Neural Engine (CoreML)* (`gpu:coreml`), used only when an administrator chooses it. **Not verified on real hardware yet**: loading or embedding that fails falls back to the CPU. |
| Linux, Intel Macs, the container | none | The CPU only: GPU builds of ONNX Runtime for Linux need CUDA 12 and cuDNN 9 installed by the user and are not included. |

**DirectML on Windows 10.** ContextIndex never ships `DirectML.dll`; ONNX Runtime uses the one of Windows, which must be DirectML
1.14.0 or newer (measured with ONNX Runtime 1.24.4; Windows 11 brings 1.15.x, Windows 10 1.0-1.1). The Hardware tab shows the
version in use; when it is too old (`directml-outdated`) the GPUs are listed but cannot be chosen and the models run on the CPU. Either
update to the current Windows 11, or install Microsoft's DirectML redistributable from the Hardware tab: ContextIndex downloads the
official NuGet package `Microsoft.AI.DirectML` 1.15.4 (about 193 MB) from `Embeddings:DirectMlFeed`, checks it against the SHA-512 of
the NuGet catalog, shows its license from the package and, after you accept it, keeps only `DirectML.dll` of this architecture and the
license in `<data>/native/directml/1.15.4` (about 18 MB) and loads it from there. It takes effect without a restart unless another
DirectML was loaded before; *Remove DirectML* deletes it (when it is in use, at the next start). The same as API:
`POST /api/v1/admin/embedding-hardware/directml/download` (returns the license and its SHA-256), `POST .../directml/install`
(`{"licenseAccepted": true, "licenseSha256": "…"}`), `DELETE .../directml`; audited as `embedding-hardware.directml-downloaded`,
`embedding-hardware.directml-installed` and `embedding-hardware.directml-removed`.

To use a GPU:

1. Run a Windows release archive (or a build with `-p:ContextIndexDirectML=true`), or the macOS arm64 archive.
2. Download the catalog model **multilingual-e5-small (fp16)** (`contextindex models download multilingual-e5-small-fp16`) and
   select it in the embedding profile. It is a different vector space (own model key), so switching re-embeds all chunks once.
3. Choose the hardware under **Administration → Embedding models → Hardware**: a default for all local models (*Automatic*, *CPU*
   or one GPU) and, per embedding profile, *Default* or its own choice. *Automatic* uses a discrete GPU for the fp16 model and the
   CPU for the int8 models; it never uses an integrated GPU (measured several times slower than the CPU) or the CoreML device (not
   verified yet), which can be chosen explicitly. Half-precision (fp16) models are never put on an integrated GPU used through
   DirectML: one batch can take longer than Windows' GPU timeout (TDR, 2 s), and Windows then resets the GPU (measured on a Radeon
   890M, `887A0006`); the option is disabled with that explanation and a choice stored before runs on the CPU (`integrated-fp16`).
   int8 models can use an integrated GPU, with a warning. Options that cannot work on the machine are disabled with the reason
   (no DirectML or CoreML in this build, Linux, a DirectML older than 1.14.0, `Embeddings:Acceleration = Cpu`, too little GPU memory
   for the model, fp16 on an integrated GPU); options that work but are usually slower or not verified carry a warning (an integrated
   GPU, a model made for the CPU on a GPU, CoreML). The same is available as `GET /api/v1/admin/embedding-hardware`,
   `PUT .../default` and `PUT .../profiles/{id}`; every change is audited (`embedding-hardware.default-changed`,
   `embedding-hardware.profile-changed`).

**GPU numbering.** DirectML numbers GPUs in Windows' adapter order (DXGI), which can differ from the Vulkan order of the chat
runtime (on a laptop with an NVIDIA GPU and an AMD iGPU, DXGI may list the NVIDIA GPU first while Vulkan lists the iGPU first).
ContextIndex matches the two lists by the adapter LUID, shows both numbers on the Hardware tab and stores a choice by the GPU's
stable id (the same id as a chat model's device pin), never by its position.

**Changes apply without a restart.** A loaded model whose placement changes is loaded again on the new hardware at its next
embedding call; calls that are running finish on the old sessions, so a running indexing run continues on the new hardware.
The tab shows where each model will run (and why not on a GPU) and where the loaded model runs now; *Load now* loads it. It and the catalog
model cards also show the expected indexing speed on the CPU and each GPU, measured here where possible
([EMBEDDINGS.md](EMBEDDINGS.md#expected-indexing-speed)).

The provider logs the hardware it uses ("Embedding model … runs on DirectML (GPU 0: NVIDIA …)", "… runs on CoreML (…)") and shows it in
the model's availability message. If DirectML or CoreML is missing from the build, DirectML is too old, no adapter is usable, the model does not fit the GPU memory, or
loading or the first inference fails, it uses the CPU and logs why; a GPU that fails during embedding (driver reset, device
removed) is not used again until the hardware choice changes (audited as `embedding-hardware.fell-back`). The fp16 model gives the same vectors on the GPU and on the CPU (minimum cosine 0.99999), so a fallback never mixes vector
spaces; on the CPU it is slower than the int8 model. Measured quality (retrieval-quality gate, 111 queries): fp16 semantic
Recall@10 96.4 % / MRR@10 0.675, hybrid 96.4 % / 0.691; int8 semantic 91.9 % / 0.680, hybrid 95.5 % / 0.687.

## Code analysis

TypeScript, JavaScript, the scripts of Vue and Svelte components, Python, Java, Go, Rust, PHP, Ruby, C, C++, Scala, shell scripts,
Haskell and Julia are analyzed with Tree-sitter syntax trees when the native library loads on the platform
([ANALYZERS.md](ANALYZERS.md#tree-sitter)); *Administration → Plugins → Supported languages* shows the level that applies on the
machine and, for a language that fell back to the structural analyzer, why. `CONTEXTINDEX_TREE_SITTER=0` (environment variable of the web host and the CLI; also `false`,
`off`, `no`) turns it off: these files are then analyzed by the structural analyzer, without call relations.

## Git

`git` on `PATH` enables Git-aware indexing. Repositories owned by another OS user are refused by Git ("dubious ownership").
Prefer running ContextIndex as the owner of the repositories (in Docker: `user:` with the owning UID). As an explicit opt-in,
`CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true` passes `safe.directory=*` — only do this for repositories you trust, because the
configuration of a foreign repository then applies (ContextIndex itself never runs filters, hooks or fsmonitor, but Git
configuration can still influence read commands). It is **not** set in the Docker image.
