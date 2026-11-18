# Configuration

Configuration uses standard ASP.NET Core sources: `appsettings.json`, `appsettings.{Environment}.json`, user secrets,
environment variables (`ContextIndex__Section__Key`) and command-line arguments. Most runtime settings are edited in the UI
(**Administration → Settings**) and stored in the database.

## Host settings (`ContextIndex` section)

| Key | Default | Description |
|---|---|---|
| `DataDirectory` | OS app-data folder | Database (SQLite), models, Data Protection keys, Git mirrors, plugins. Env: `ContextIndex__DataDirectory` or `CONTEXTINDEX_DATA`. |
| `DeploymentMode` | `Local` | `Local`: binds to `127.0.0.1:5184` unless URLs are configured. `Central`: team server behind TLS (secure cookies, HSTS, forwarded headers). |
| `PublicBaseUrl` | – | External URL in central deployments. |
| `AllowInsecureHttp` | `false` | Central mode only: allow plain HTTP behind a TLS-terminating proxy. |
| `TrustedProxies` | `[]` | Proxy IPs whose `X-Forwarded-*` headers are trusted (central mode). |
| `TrustedNetworks` | `[]` | Proxy networks in CIDR notation (e.g. `10.0.0.0/8`) whose `X-Forwarded-*` headers are trusted (central mode). Invalid entries stop startup. |
| `AllowedSourceRoots` | `[]` | Folders under which source folders may be registered. Empty: local mode accepts any local fixed path, central mode accepts **none** (configure it). UNC paths only under an explicit UNC root. The data directory is always refused. |
| `Git:AllowedRemoteHosts` | `[]` | Host names remote mirrors may use (empty = any). |
| `Git:SshCommand` | `ssh -o BatchMode=yes -o IdentityAgent=none` | `GIT_SSH_COMMAND` for remote mirrors, e.g. `ssh -i /keys/deploy -o IdentitiesOnly=yes -o BatchMode=yes`. |
| `DataProtection:CertificatePath` / `CertificatePassword` | – | PFX certificate that encrypts the Data Protection key ring (recommended on Linux/macOS; Windows uses DPAPI). |
| `Security:SessionRevalidationInterval` | `00:01:00` | How often cookies and UI circuits are re-validated against the user database (security stamp, enabled, roles). |
| `RateLimiting:AuthPermitLimit` / `AuthWindow` | `10` / `00:05:00` | Sign-in/setup attempts per client address. |
| `RateLimiting:ApiRequestsPerMinute` / `ApiBurst` / `ApiQueueLimit` | `RemoteMcp:RequestsPerMinute` / max(30, rpm/2) / `20` | API/MCP token bucket per API key, user or client address. |
| `RateLimiting:InteractiveConcurrency` | `4` | Concurrent UI queries (search, impact, reports) per user. |
| `Database:Provider` | `Sqlite` | `Sqlite` or `PostgreSql`. When set, overrides the UI selection. |
| `Database:ConnectionString` | SQLite file in data dir | Required for PostgreSQL. Keep it in environment variables or a secret store. |
| `Plugins:Enabled` | `false` | Load external plugins from `<data>/plugins`. |
| `Plugins:ApprovedSha256` | `[]` | SHA-256 hashes of approved plugin assemblies. |
| `RemoteMcp:Enabled` | `true` | Expose authenticated Streamable HTTP MCP at `/mcp`. |
| `RemoteMcp:RequestsPerMinute` | `240` | Per-user/key rate limit for API and MCP (default for `RateLimiting:ApiRequestsPerMinute`). |

Root-level `AllowedHosts` (ASP.NET Core host filtering): in **local mode** the default `*` is narrowed to
`localhost;127.0.0.1;[::1]` (DNS-rebinding protection; other `Host` headers get 400). To reach a local-mode instance under another
name, set `AllowedHosts` to the explicit names (e.g. `localhost;contextindex.lan`). Central mode uses the configured value.
| `Oidc:*` | disabled | External OpenID Connect sign-in, see below. |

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

Register the redirect URI `https://<host>/signin-oidc`. External users are provisioned as **Reader** unless a group maps to a role;
project access is granted per user, role or external group under **Administration → Users & permissions**. Any OIDC provider
works (Entra ID, Keycloak, Auth0, Okta, or an OpenIddict-based server).

## Runtime settings (UI, stored in the database)

Indexing defaults (mode, interval, startup indexing, watch debounce, retries), documentation and code file extensions, global
exclusion patterns (gitignore syntax), maximum file size, chunk sizes, search defaults (mode, page sizes), graph limits, and
retention (usage metrics, audit, diagnostics). Query text is **not** recorded in usage metrics unless enabled.

## Source folders (per project)

| Setting | Description |
|---|---|
| Path | Absolute server path, subject to `AllowedSourceRoots` (administrators only). |
| Kind | `Documentation` (doc formats + `.sql` as documented DDL), `Code` (code + README files), `Mixed`. |
| Include extensions | Overrides the defaults for this folder (administrators only). |
| Exclude patterns | Gitignore-style patterns in addition to the global ones (validated when saved). |
| Git mode | `Auto`/`WorkingTree` (Git file list, uncommitted files flagged), `Ref` (committed content of a branch/tag/commit), `RemoteMirror` (private mirror of an `https://`/`ssh://` remote + ref, no credentials in the URL), `None` (plain file system). Administrators only. |

Maintainers of a project can rename it, change its schedule, enable/disable folders, edit exclusions, remove folders and start
indexing; adding folders and changing paths, Git modes, remote URLs or extensions requires an administrator. Links to other
projects require manage permission on the linked project.
| Scope | `Local` (developer working copy) or `Approved` (central knowledge). Search can be restricted to approved knowledge. |
| Respect .gitignore | On by default. |

Worktrees can be registered as separate folders; each document keeps its branch and commit, and search can filter by branch.

## Embeddings

The default profile uses the built-in ONNX model `multilingual-e5-small` (download once under **Administration → Embedding
models** or `contextindex models download`; air-gapped: copy `model.onnx` and `tokenizer.json` into
`<data>/models/multilingual-e5-small`). Additional profiles can use **Ollama** (`http://127.0.0.1:11434`, e.g. `bge-m3`) or an
**OpenAI-compatible** local server (LM Studio, llama.cpp, vLLM). Endpoints are loopback-only unless "allow remote endpoint" is set.
Projects can override the default profile; changing a project's model triggers re-embedding on the next run.

## Git

`git` on `PATH` enables Git-aware indexing. Repositories owned by another OS user are refused by Git ("dubious ownership").
Prefer running ContextIndex as the owner of the repositories (in Docker: `user:` with the owning UID). As an explicit opt-in,
`CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true` passes `safe.directory=*` — only do this for repositories you trust, because the
configuration of a foreign repository then applies (ContextIndex itself never runs filters, hooks or fsmonitor, but Git
configuration can still influence read commands). It is **not** set in the Docker image.
