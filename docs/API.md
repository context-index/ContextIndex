# HTTP API (v1)

Interactive documentation: **`/api/docs`** (Scalar, signed-in users). OpenAPI document: **`/openapi/v1.json`**.
All responses are JSON (`camelCase`, enums as strings, nulls omitted). Errors use RFC 7807 problem details
(`400` validation, `401` unauthenticated, `403` forbidden, `404` not found or not accessible, `409` ambiguous entity — with
`candidates` — or conflicting state, `429` rate limited). Error and validation messages of the HTTP API and MCP are English
(independent of `Accept-Language`); the web UI shows the same service messages in the UI culture: they are defined once as
templates with codes (`ContextIndex.Core.Text.ServiceMessages`) and translated through the `Svc_<Code>` resources.

## Authentication

| Method | How | Allowed |
|---|---|---|
| Browser session | cookie from `/account/login` | everything the user's roles/permissions allow; state-changing requests must send `X-Requested-With: ContextIndex` |
| API key | `X-Api-Key: cix_...` or `Authorization: Bearer cix_...` | **read-only** knowledge endpoints for the owner's projects (optionally restricted per key); never management or administration |
| OAuth access token | `Authorization: Bearer <access token>` from the embedded authorization server ([MCP.md](MCP.md#oauth-for-remote-mcp-clients)) | **read-only** knowledge endpoints and `/mcp` for the user's projects; the token must be issued for the resource `https://<host>/mcp`; never management or administration |

Create keys under **API keys** in the UI (`POST /api/v1/account/api-keys` with a browser session). Keys are shown once, stored as
SHA-256 hashes, can expire and are revocable immediately. Revoking a user's access revokes their keys' access as well.

The OpenAPI document declares these as security schemes — `ApiKey` (header `X-Api-Key`), `Bearer` (HTTP bearer with a `cix_`
key) and `Cookie` (browser session) — and every operation lists the schemes it accepts: knowledge endpoints all three,
management and administration endpoints only `Cookie`; `GET /api/v1/health` is anonymous. Each operation documents its
problem responses (`400`, `401`, `403`, `404`, `429`, plus `409` where applicable). The document covers `/api/v1` only
(browser form endpoints under `/account` and the MCP endpoint are described elsewhere).

## Knowledge (cookie or API key)

| Method & path | Purpose |
|---|---|
| `GET /api/v1/search?q=&mode=hybrid|keyword|semantic&project=&kind=&branch=&pathPrefix=&approvedOnly=&committedOnly=&includeLinked=&page=&pageSize=` | Search (default hybrid, 10/page, max 50). Repeat `project`/`kind` for several values. |
| `GET /api/v1/documents/{id}?startLine=&endLine=&maxLines=&outline=` | Document text with line paging (default 400 lines). |
| `GET /api/v1/projects/{projectId}/document?path=` | Document by path (`source/relative/path` or `relative/path`). |
| `GET /api/v1/projects/{projectId}/documents?pathPrefix=&kind=&offset=&limit=` | List documents. |
| `GET /api/v1/projects/{projectId}/hierarchy?documentId=&numberingPrefix=&includeUnnumbered=&maxDepth=&maxNodes=` | Documentation hierarchy + issues. |
| `GET /api/v1/entities?name=&kind=&project=&exact=&page=&pageSize=&branch=&approvedOnly=&committedOnly=` | Find entities. |
| `GET /api/v1/entities/details?key=&includeInferred=&limit=` + graph filters¹ | Definitions and direct relationships. |
| `GET /api/v1/tables/{name}?includeInferred=` + graph filters¹ | Consolidated table/view details. |
| `GET /api/v1/graph/trace?key=&direction=downstream|upstream|both&depth=&relationKind=&includeInferred=&includeUnresolved=&maxNodes=` + graph filters¹ | Dependency traversal. |
| `GET /api/v1/graph/impact?key=&depth=&includeInferred=&maxNodes=&diagram=` + graph filters¹ | Impact analysis. |
| `GET /api/v1/graph/mermaid?key=&direction=&depth=&includeInferred=` + graph filters¹ | Mermaid diagram (text/plain). |
| `GET /api/v1/projects`, `GET /api/v1/projects/{id}` | Project information and statistics. |
| `GET /api/v1/indexing/status?projectId=` | Indexing status. |

¹ Graph filters: `minimumCertainty=verified|documented|inferred` (default: verified and documented; overrides
`includeInferred`; anything else is a `400`), `branch=`, `approvedOnly=`, `committedOnly=`. The evidence filters apply to the
documents a fact was found in — a fact counts when at least one evidence document passes, and only passing evidence is returned
(mixed committed/uncommitted evidence passes `committedOnly` through the committed document). Evidence locations carry `scope`
(`local`/`approved`), `branch`, `commit` and `uncommitted`; entities, relationships, nodes and edges backed only by uncommitted
or only by local evidence are labelled `uncommittedOnly` / `localOnly`, impact items reached only through uncommitted relationships
`pathUncommitted`. See [MCP.md](MCP.md#tools) for the certainty values (`verified`, `documented`, `inferred`, `unknown`).

## Management (browser session; role checks per project)

`GET/POST /api/v1/manage/projects`, `PUT/DELETE /api/v1/manage/projects/{id}`, `POST /api/v1/manage/projects/{id}/index`
(`{"fullRebuild": false}`), `GET /api/v1/manage/projects/{id}/git`, `GET /api/v1/manage/runs`, `POST /api/v1/manage/runs/{id}/cancel`,
`GET /api/v1/manage/runs/diagnostics`, `GET/POST /api/v1/account/api-keys`, `DELETE /api/v1/account/api-keys/{id}`, `GET /api/v1/reports/statistics`,
`GET /api/v1/reports/summary.html`, `GET /api/v1/reports/summary.pdf`. Administrators: `GET/PUT /api/v1/admin/settings`,
`GET /api/v1/admin/embedding-profiles`, `PUT /api/v1/admin/embedding-profiles/{id}`, `GET /api/v1/admin/models`, `POST /api/v1/admin/models/{id}/download`,
`GET /api/v1/admin/users`, `GET /api/v1/admin/permissions`, `GET /api/v1/admin/audit`, OAuth clients:
`GET/POST /api/v1/admin/oauth-clients`, `GET/PUT/DELETE /api/v1/admin/oauth-clients/{clientId}`
(body `{"clientId": "optional", "displayName": "My agent", "redirectUris": ["http://127.0.0.1/callback"]}`; deleting a client
revokes its consents and tokens). Source policy (read-only): `GET /api/v1/admin/source-policy` returns the effective policy
(deployment mode, `AllowedSourceRoots`, denied data directory, allowed remote hosts), every registered folder that violates it
(project, folder, path, reason, message, suggested root, last indexing diagnostic) and the configuration that fixes them
(`appSettingsSnippet`, `environmentSnippet`); `GET /api/v1/admin/source-policy/check?path=D:\docs` (or `?gitMode=RemoteMirror&remoteUrl=…`)
checks one location without saving (`accepted`, `reason`, `message`, `suggestedEnvironmentVariable`). Saving a project with a
rejected folder returns a validation problem whose field error (`Folders[<name>].Path`) carries the same message.

Plugins (administrators, browser session, `X-Requested-With: ContextIndex` for changes, own rate limit, bodies up to 16 KB; see
[PLUGINS.md](PLUGINS.md)):

| Endpoint | Purpose |
|---|---|
| `GET /api/v1/admin/plugins` | Discovered plugins (status, path, size, SHA-256, package SHA-256, dependency files, contributions) and all approvals. |
| `POST /api/v1/admin/plugins/approvals` | Approve and activate: `{"path": "proto/My.Plugin.dll", "sha256": "…", "manifestSha256": "…", "confirmPluginId": "my-plugin", "note": "review ref"}`. Hashes must equal the files on disk (409 otherwise). Outcome `activated` or `restart-required`. |
| `DELETE /api/v1/admin/plugins/approvals/{sha256}` | Revoke the database approval and deactivate (`deactivated`, or `restart-required` for connector/embedding plugins). Configuration approvals: 409. |
| `POST /api/v1/admin/plugins/rescan` | Re-scan the directory; activate approved plugins that are not loaded, deactivate loaded plugins without approval. |
| `POST /api/v1/admin/plugins/reindex` | Queue an indexing run for every project (`{"fullRebuild": false}`), 202. |

## OAuth 2.1 / OpenID Connect endpoints

| Endpoint | Purpose |
|---|---|
| `GET /.well-known/oauth-authorization-server`, `GET /.well-known/openid-configuration` | Authorization server metadata (RFC 8414 / OIDC discovery) |
| `GET /.well-known/oauth-protected-resource[/mcp]` | Protected resource metadata for `/mcp` (RFC 9728) |
| `GET/POST /connect/authorize` | Authorization code flow (PKCE S256 required, `resource` = `https://<host>/mcp`), sign-in and consent |
| `POST /connect/token` | `authorization_code` and `refresh_token` grants (public clients: `client_id`, no secret) |
| `POST /connect/revoke` | Token revocation (RFC 7009) |
| `GET /.well-known/jwks` | Token signing keys |
| `POST /connect/register` | Dynamic client registration (RFC 7591), only with `RemoteMcp:AllowDynamicClientRegistration=true` |

## Examples

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/search?q=orders%20trigger&project=legacy"
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/graph/impact?key=table:sales.orders&diagram=true"
```

```csharp
using var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:5184") };
http.DefaultRequestHeaders.Add("X-Api-Key", Environment.GetEnvironmentVariable("CONTEXTINDEX_KEY"));
var search = await http.GetFromJsonAsync<JsonElement>("/api/v1/search?q=Orders&mode=hybrid&pageSize=5");
foreach (var hit in search.GetProperty("results").EnumerateArray())
    Console.WriteLine($"{hit.GetProperty("path")}:{hit.GetProperty("startLine")}  {hit.GetProperty("excerpt")}");
```
