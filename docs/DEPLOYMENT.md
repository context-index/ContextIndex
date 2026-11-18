# Deployment

## Local (default)

`dotnet run --project src/ContextIndex.Web` or F5 in Visual Studio. Listens on `http://127.0.0.1:5184` only. SQLite in the user's
application-data folder. Indexing runs in the background while the app is running. Supported on Windows, Linux and macOS
(x64/arm64; the ONNX runtime ships native libraries for these platforms).

Publish a self-contained build:

```bash
dotnet publish src/ContextIndex.Web -c Release -o out/web
dotnet publish src/ContextIndex.Cli -c Release -o out/cli
```

## Docker

```bash
docker compose up --build -d                                         # SQLite
docker compose -f compose.yaml -f compose.postgres.yaml up --build -d  # PostgreSQL + pgvector (needs CONTEXTINDEX_DB_PASSWORD in .env)
docker compose logs contextindex                                     # shows the one-time setup token
docker compose exec contextindex contextindex setup-admin admin      # alternative: create the administrator in the container
```

Mount documentation and repositories **read-only** (`- /host/docs:/sources/docs:ro`) and register `/sources/...` paths in the UI.
The container runs in local mode: the UI is reachable as `http://127.0.0.1:5184` / `http://localhost:5184`; for other host
names set `AllowedHosts` explicitly. Git refuses repositories owned by a different UID than the container user; run the
container with the owning UID (`user: "1000:1000"`) or, for trusted repositories only, set
`CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true` (see CONFIGURATION.md → Git for the risk).
The image runs as a non-root user, contains `git`, stores data in the `/data` volume and publishes port 8080 (mapped to
`127.0.0.1:5184` by Compose). To download the embedding model inside the container use the UI or
`docker compose exec contextindex contextindex models download`.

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

The AppHost uses the Aspire CLI bundle (orchestrator + dashboard) pinned to the AppHost SDK version
(`AspireUseCliBundle=true`, `AspireCliInvocationMode=DnxPinned`): on first run `dotnet dnx` fetches the matching
`aspire.cli` package from NuGet and caches it under `~/.aspire`. No global Aspire CLI installation is required.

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

Incremental runs re-analyze only the C# files affected by a change (see ARCHITECTURE.md); a change of base types or other
non-local declarations falls back to a full C# analysis (≈ 2 min of the full-index time above). Embedding uses one worker per
physical core; plan CPU headroom for searches during the initial embedding of a large corpus.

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

## Load testing

`scripts/perf/search-load.js` (k6) simulates concurrent users mixing hybrid/keyword search, impact analysis and MCP calls:

```bash
k6 run -e BASE_URL=http://127.0.0.1:5184 -e API_KEY=cix_... -e PROJECT=<project> -e VUS=20 -e DURATION=60s scripts/perf/search-load.js
```

Note that the per-user/key rate limit (`ContextIndex:RemoteMcp:RequestsPerMinute`, default 240) applies; raise it for load tests
that share one key. Reference measurement (SQLite, local ONNX model, small example corpus, one workstation): 20 virtual users,
≈600 requests/s, p95 ≈ 70 ms, 0 errors. Measure with your own corpus before sizing a team server.
