# Configuration

Configuration uses standard ASP.NET Core sources: `appsettings.json`, `appsettings.{Environment}.json`, user secrets,
environment variables (`ContextIndex__Section__Key`) and command-line arguments. Most runtime settings are edited in the UI
(**Administration → Settings**) and stored in the database.

## Host settings (`ContextIndex` section)

| Key | Default | Description |
|---|---|---|
| `DataDirectory` | OS app-data folder | Database (SQLite), models, Data Protection keys, Git mirrors, plugins. Env: `ContextIndex__DataDirectory` or `CONTEXTINDEX_DATA`. |
| `DeploymentMode` | `Local` | `Local`: binds to `127.0.0.1:5184` unless URLs are configured. `Central`: team server behind TLS (secure cookies, HSTS, forwarded headers). |
| `PublicBaseUrl` | – | External URL in central deployments. Also fixes the OAuth issuer and the MCP resource identifier (`<PublicBaseUrl>/mcp`); without it both are derived from the request host. |
| `AllowInsecureHttp` | `false` | Central mode only: allow plain HTTP behind a TLS-terminating proxy. |
| `TrustedProxies` | `[]` | Proxy IPs whose `X-Forwarded-*` headers are trusted (central mode). |
| `Database:Provider` | `Sqlite` | `Sqlite` or `PostgreSql`. When set, overrides the UI selection. |
| `Database:ConnectionString` | SQLite file in data dir | Required for PostgreSQL. Keep it in environment variables or a secret store. |
| `Plugins:Enabled` | `false` | Load external plugins from `<data>/plugins`. |
| `Plugins:ApprovedSha256` | `[]` | SHA-256 hashes of approved plugin assemblies. |
| `RemoteMcp:Enabled` | `true` | Expose authenticated Streamable HTTP MCP at `/mcp`. |
| `RemoteMcp:RequestsPerMinute` | `240` | Per-user/key rate limit for API and MCP. |
| `RemoteMcp:AllowDynamicClientRegistration` | `false` | Allow anonymous RFC 7591 registration of public OAuth clients at `/connect/register` (loopback/HTTPS redirect URIs only). |
| `OAuth:Enabled` | `true` | Embedded OAuth 2.1 authorization server for remote MCP clients (`/connect/*`), see [MCP.md](MCP.md#oauth-for-remote-mcp-clients). |
| `OAuth:AccessTokenLifetimeMinutes` | `60` | Access token lifetime (5–1440). |
| `OAuth:RefreshTokenLifetimeDays` | `14` | Refresh token lifetime (1–365); refresh tokens rotate on use. |
| `OAuth:SigningCertificatePath`, `OAuth:SigningCertificatePassword` | – | Optional PKCS#12 certificate for token signatures. Default: RSA key generated once in `<data>/keys`, encrypted with Data Protection. |
| `OAuth:EncryptionCertificatePath`, `OAuth:EncryptionCertificatePassword` | – | Optional PKCS#12 certificate for access token encryption (same default). |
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

Register the redirect URI `https://<host>/signin-oidc` as a confidential client (authorization code + PKCE, `client_secret_post`).
External users are provisioned as **Reader** unless a group maps to a role; project access is granted per user, role or external
group under **Administration → Users & permissions**.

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

## Embeddings

The default profile uses the built-in ONNX model `multilingual-e5-small` (download once under **Administration → Embedding
models** or `contextindex models download`; air-gapped: copy `model.onnx` and `tokenizer.json` into
`<data>/models/multilingual-e5-small`). Additional profiles can use **Ollama** (`http://127.0.0.1:11434`, e.g. `bge-m3`) or an
**OpenAI-compatible** local server (LM Studio, llama.cpp, vLLM). Endpoints are loopback-only unless "allow remote endpoint" is set.
Projects can override the default profile; changing a project's model triggers re-embedding on the next run.

## Git

`git` on `PATH` enables Git-aware indexing. Repositories owned by another OS user are refused by Git; container deployments that
mount such folders read-only can set `CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true` (set in the Docker image).
