# ContextIndex HTTP API — preliminary implementation

**This API is a development baseline, not security-audited production infrastructure.**

## Local start and authentication

Run `dotnet run --project src/ContextIndex.Web`. Visit http://127.0.0.1:5184. First-run administrator setup is only permitted from a loopback address and requires a password of at least 12 characters. The account file is stored in `data/admin.json` (PBKDF2-SHA256 hash and unique salt, never plaintext). On further visits use the login screen.

A successful browser login issues a secure-by-transport, HttpOnly, SameSite=Strict session cookie. State-changing browser API requests must include a matching Origin header. Both setup and login are rate limited to 10 requests per five minutes per remote address.

For non-browser API clients, set a long, randomly generated `CONTEXTINDEX_API_KEY` environment variable before starting Web. Pass it as `X-ContextIndex-Key`. The configured key is never stored in the project registry. The backend uses a constant-time SHA-256 digest comparison. API-key requests are accepted only when the request is HTTPS or the caller is loopback. Do not expose the service directly to an untrusted network or serve password login over HTTP to remote users; configure TLS through a reverse proxy and appropriate network controls. Role-specific and project-specific permissions are **not yet implemented**.

The local stdio MCP server is a separate process (no HTTP listener); it reads the SQLite index. Do not grant MCP access to untrusted local processes.

## Main endpoints

The OpenAPI JSON is accessible to authenticated callers at `/api/openapi.json`, from the Developer API screen. It describes:

- `GET /api/search?q=orders&project=legacy-platform&limit=10` — SQLite FTS5 (lexical) hits with file and line provenance.
- `GET /api/document?id=legacy-platform:docs/orders.md&start=1&end=30` — excerpt.
- `GET /api/entities?name=Orders` — SQL entity lookup.
- `GET /api/relations?entityId=legacy-platform:table:dbo.orders` — candidate relationships.
- `GET /api/projects` — registered source folders and indexing settings.
- `POST /api/projects` — register project. Request example: `{ "id": "legacy", "name": "Legacy", "folders": [], "enabled": true }`.
- `PUT /api/projects/{id}` — configure one or more source folders. Folder example: `{ "id":"docs", "path":"C:\\Work\\Docs", "kind":"documentation", "enabled":true }`.
- `DELETE /api/projects/{id}` — unregister project; source documents are never deleted.
- `PUT /api/settings` — `{ "indexingMode": "interval", "intervalMinutes": 5, "includeCode": true }`.
- `POST /api/index` — index all projects with `{ "projectId": null }`, or one with `{ "projectId":"legacy" }`.
- `GET /api/stats` — progress, errors, projects and indexed document count.
- `GET /api/reports/summary.html` — basic HTML index summary.

The web UI automatically supplies the browser's session cookie. Example script-only client for a loopback server:

```sh
curl -H "X-ContextIndex-Key: $CONTEXTINDEX_API_KEY" \
  "http://127.0.0.1:5184/api/search?q=orders"
```

## Limitations

- `search` is **lexical only** in this baseline. Multilingual embeddings, vector retrieval, hybrid reranking, model selection and provider-specific data stores remain unfinished.
- The OpenAPI specification is handcrafted and requires ongoing validation as endpoints change.
- No remote MCP OAuth/OIDC, SSO, OpenIddict federation, or per-project RBAC yet.
- The existing stdio MCP tools remain an unverified protocol prototype.

## Bounded impact exploration

`GET /api/impact?entityId=legacy:table:dbo.orders&depth=2&limit=20` returns a read-only breadth-first exploration of indexed relationships. Defaults to **confirmed evidence only**. To inspect less reliable parser-derived candidates, explicitly set `includeCandidates=true`. `depth` is 1–5 and `limit` 1–200; the response has `truncated` and `disclaimer` fields. This is *not* a proof of runtime dependency coverage. The corresponding stdio MCP tool is `analyze_impact`.

## Extended endpoints (unverified runtime implementation)

| Method | Path | Notes |
|---|---|---|
| GET | `/api/stats/projects` | Per-project documents, chunks, entities, relations, vector count |
| GET | `/api/projects/{id}/git` | Read Git branch, commit and tracked changed-file count for source folders |
| GET | `/api/settings/storage` | Active database provider and server-side PostgreSQL setup status |
| PUT | `/api/settings/storage` | Select `{"provider":"sqlite"}` or `{"provider":"postgres"}`; restart + reindex required |
| GET | `/api/reports/summary.pdf` | Lightweight ASCII-compatible PDF summary download |
| GET | `/api/oidc/status` | Whether optional SSO has been configured |
| GET | `/api/oidc/login` | Begin configured OIDC authorization-code/PKCE sign-in |

Except `/api/oidc/status` and `/api/oidc/login`, these are administrator-authenticated endpoints. Browser mutations require same-origin requests; a developer client may use `X-ContextIndex-Key` over TLS or loopback. Do not put API keys in URLs, command history, or Git.

Example with a development-only API key (loopback):

```bash
curl -H 'X-ContextIndex-Key: <YOUR-API-KEY>' \
  'http://127.0.0.1:5184/api/search?q=Orders&project=legacy&limit=10'
```

Only indexing data is accessible through the HTTP API. The API never writes to original documentation or source-code files. Project manager mutations change **application configuration**, not source files. PDF export uses a minimal ASCII font implementation and does not yet fully support non-Latin project names. Graph analysis is based on indexed evidence and does not prove runtime impact.

## Local embeddings

`CONTEXTINDEX_EMBEDDING_MODEL=bge-m3` enables an offline, multilingual Ollama embedding provider. Query texts are embedded locally, and search returns reciprocal-rank-fused lexical and semantic hits. When embedding inference is unavailable, search falls back to text search. The provider accepts loopback endpoints only.

## API limitations

The generated OpenAPI document at `/api/openapi.json` is a manually maintained baseline, not a verified automatic reflection of every route or response schema. API authentication, provider switching, PDF export, MCP, and OIDC have **not** undergone end-to-end security or compatibility verification in this environment.

## Project-scoped searches

`/api/search?q=Orders&project=legacy` searches the selected project and, if results are insufficient, expands only to explicitly configured related projects. To search globally, the caller must pass `allProjects=true` explicitly. MCP `search_knowledge` uses the same `projectId` or `allProjects=true` contract. Link IDs are set through **Projects & folders** in the admin UI. This does not provide per-project user permissions; all authorized accounts currently have administrative access.

## Dependency diagrams

Authenticated `GET /api/impact/mermaid?entityId=...&depth=2` returns an offline Mermaid flowchart of indexed technical evidence. `get_impact_diagram` exposes the equivalent result to local MCP agents. Relationships marked unverified require `includeCandidates=true`; dashed edges represent candidate relationships. The diagram does not prove runtime dependencies.


### Search modes (Phase 5)

`GET /api/search?q=Customer&project=legacy&mode=hybrid` selects reciprocal-rank fusion (default).
Set `mode=keyword` for strict lexical results without contacting the embedding model;
set `mode=semantic` for vector-only retrieval (empty if the configured local model is unavailable).
The API rejects unsupported values. The MCP `search_knowledge` tool accepts the same `mode`.

`GET /api/hierarchy?project=legacy` reconstructs parent-child references based solely on
numbered Markdown headings. It flags `missingParent` and `ambiguousParent`, does not
conflate identical numbers between projects, and never treats Wiki hierarchy as a
verified source-code or SQL dependency. MCP: `get_document_hierarchy`.

**API-key permissions:** Keys are retrieval-only. They cannot access project/folder
administration or change configuration, and are forbidden from all modifying methods.
A browser session is required for administrative endpoints.
