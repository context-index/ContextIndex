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
| `Database:Provider` | `Sqlite` | `Sqlite` or `PostgreSql`. When set, overrides the UI selection. |
| `Database:ConnectionString` | SQLite file in data dir | Required for PostgreSQL. Keep it in environment variables or a secret store. |
| `Plugins:Enabled` | `false` | Load external plugins from `<data>/plugins`. |
| `Plugins:ApprovedSha256` | `[]` | SHA-256 hashes of approved plugin assemblies. |
| `RemoteMcp:Enabled` | `true` | Expose authenticated Streamable HTTP MCP at `/mcp`. |
| `RemoteMcp:RequestsPerMinute` | `240` | Per-user/key rate limit for API and MCP. |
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
| Kind | `Documentation` (doc formats + `.sql` as documented DDL), `Code` (code + README files), `Mixed`. |
| Include extensions | Overrides the defaults for this folder. |
| Exclude patterns | Gitignore-style patterns in addition to the global ones. |
| Git mode | `Auto`/`WorkingTree` (Git file list, uncommitted files flagged), `Ref` (committed content of a branch/tag/commit), `RemoteMirror` (private mirror of a remote URL + ref), `None` (plain file system). |
| Scope | `Local` (developer working copy) or `Approved` (central knowledge). Search can be restricted to approved knowledge. |
| Respect .gitignore | On by default. |

Worktrees can be registered as separate folders; each document keeps its branch and commit, and search can filter by branch.
When two or more working-tree folders (`Auto`/`WorkingTree`) of one project resolve to the same Git repository (same common
Git directory) but to different worktrees or branches, ContextIndex does not block this but warns: the indexing run records a
warning diagnostic (component `git`, visible under **Indexing → Diagnostics** and `GET /api/v1/manage/runs/diagnostics`) and
the project page shows a hint after **Refresh Git info**. Several folders inside the same worktree and branch (e.g. `docs/` and
`src/`) and `Ref`/`RemoteMirror` folders (committed snapshots) do not trigger the warning. Prefer separate projects per branch,
or use the branch filter when searching.

## Embeddings

The default profile uses the built-in ONNX model `multilingual-e5-small` (download once under **Administration → Embedding
models** or `contextindex models download`; air-gapped: copy `model.onnx` and `tokenizer.json` into
`<data>/models/multilingual-e5-small`). Additional profiles can use **Ollama** (`http://127.0.0.1:11434`, e.g. `bge-m3`) or an
**OpenAI-compatible** local server (LM Studio, llama.cpp, vLLM). Endpoints are loopback-only unless "allow remote endpoint" is set.
Projects can override the default profile; changing a project's model triggers re-embedding on the next run.

## Git

`git` on `PATH` enables Git-aware indexing. Repositories owned by another OS user are refused by Git; container deployments that
mount such folders read-only can set `CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true` (set in the Docker image).
