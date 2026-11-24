# HTTP API (v1)

Interactive documentation: **`/api/docs`** (Scalar, signed-in users). OpenAPI document: **`/openapi/v1.json`**.
All responses are JSON (`camelCase`, enums as strings, nulls omitted). Errors use RFC 7807 problem details
(`400` validation, `401` unauthenticated, `403` forbidden, `404` not found or not accessible, `409` ambiguous entity — with
`candidates` — or conflicting state, `429` rate limited). Every problem has `type`, `title`, `status`, `detail` (validation problems:
the first error as `field: message`, all of them in `errors`) and `traceId`. Error and validation messages of the HTTP API and MCP are English
(independent of `Accept-Language`); the web UI shows the same service messages in the UI culture: they are defined once as
templates with codes (`ContextIndex.Core.Text.ServiceMessages`) and translated through the `Svc_<Code>` resources.

## Errors

Every error of `/api/...` is an RFC 7807 problem (`application/problem+json`) with `title`, `status`, `detail` and `traceId` —
in every environment, Development included (the HTML developer exception page is only used for UI pages). Invalid input is a
`400` validation problem whose `errors` object names each offending field, and `detail` repeats the first one:

```json
{ "title": "Invalid request", "status": 400, "detail": "q: The search text is required.",
  "errors": { "q": ["The search text is required."] }, "traceId": "00-…" }
```

- Missing or blank required parameters (`q`, `key`, `path`, `repository`), values outside a closed set (`mode`, `direction`,
  `minimumCertainty`, `storage`, `format`, … — the message lists the allowed values), numbers below their minimum (`page=0`,
  `offset=-1`) and values that cannot be bound (`page=abc`, `sourceId=not-a-guid`) are rejected before the endpoint runs. Values
  above a documented maximum are reduced to the server limit, as before.
- Malformed JSON bodies point at the position (`body: The request body is not valid JSON (line 1, position 14).`), wrong value
  types at the field (`expiresInDays: Expected a whole number …`); a missing body is `body: A JSON request body is required.`,
  a body that is not JSON a `415`.
- Body-less error statuses get a problem body as well: `401` (no valid credentials), `403` (valid credentials, missing role,
  permission, browser session or CSRF header), `404` (also unknown API routes and projects you cannot read), `405`.
- Unexpected errors are logged and answered with a generic `500`; responses never contain stack traces, SQL, request headers or
  cookies.

The descriptions, defaults, allowed values, limits and examples of every parameter come from one catalog
(`ContextIndex.Api.Documentation.ApiParameterCatalog`) that also drives this validation; request body examples come from
`ApiRequestExamples` (built from the request types, so they stay valid).

## Authentication

| Method | How | Allowed |
|---|---|---|
| Browser session | cookie from `/account/login` | everything the user's roles/permissions allow; state-changing requests must send `X-Requested-With: ContextIndex` |
| API key | `X-Api-Key: cix_...` or `Authorization: Bearer cix_...` | **read-only** knowledge endpoints for the owner's projects (optionally restricted per key); never management or administration |
| OAuth access token | `Authorization: Bearer <access token>` from the embedded authorization server ([MCP.md](MCP.md#oauth-for-remote-mcp-clients)) | **read-only** knowledge endpoints and `/mcp` for the user's projects; the token must be issued for the resource `https://<host>/mcp`; never management or administration |

Create keys under **API keys** in the UI (`POST /api/v1/account/api-keys` with a browser session). Keys are shown once, stored as
SHA-256 hashes, can expire and are revocable immediately. Revoking a user's access revokes their keys' access as well.

In the API reference (`/api/docs`, Scalar) requests are sent from the page itself: when you are signed in, the browser attaches
the session cookie automatically (the *Cookie* scheme needs no input; Scalar cannot set an HttpOnly cookie, and a value typed
there would only become a `Cookie` header that browsers drop). To call the API with a key, choose **Bearer** in the
authentication panel (preselected) and paste `cix_…`; an empty Bearer token falls back to the session. Nothing is persisted in
the browser. State-changing operations list the required `X-Requested-With: ContextIndex` header, prefilled. Every parameter
and JSON body has realistic, named examples (the example selector fills the request), and the page loads nothing from outside
the server (no telemetry, AI agent, MCP integration or web fonts).

The OpenAPI document declares these as security schemes — `ApiKey` (header `X-Api-Key`), `Bearer` (HTTP bearer with a `cix_`
key) and `Cookie` (browser session) — and every operation lists the schemes it accepts: knowledge endpoints all three,
management and administration endpoints only `Cookie`; `GET /api/v1/health` is anonymous. Each operation documents its
problem responses (`400`, `401`, `403`, `404`, `429`, plus `409` where applicable). The document covers `/api/v1` only
(browser form endpoints under `/account` and the MCP endpoint are described elsewhere).

## Knowledge (cookie or API key)

| Method & path | Purpose |
|---|---|
| `GET /api/v1/search?q=&mode=hybrid|keyword|semantic&project=&kind=&branch=&pathPrefix=&approvedOnly=&committedOnly=&includeLinked=&collapseDuplicates=&page=&pageSize=` | Search (default hybrid, 10/page, max 50) in one, several or all readable projects — each in its own database. Repeat `project`/`kind` for several values. Results carry `projectName`, `storage` and `citation`; `failedProjects`/`partial` report databases that could not be searched. |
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

## Architecture & graph explorer (cookie or API key)

Bounded, read-only graphs for the explorer (see [GRAPH.md](GRAPH.md)). Same authorization as the knowledge endpoints: every
project is authorized individually (unknown or unreadable projects are a `404`) and read from its own database.

| Method & path | Purpose |
|---|---|
| `GET /api/v1/graph/explorer/files?project=&path=&focus=&expand=&direction=both|outgoing|incoming&kind=&relationKind=&maxNodes=&maxEdges=` + graph filters¹ | File graph of one project: source folders and directories (groups, opened lazily with `expand=d:…`), files and the file-level dependencies derived from the relations of the entities they define, plus the database objects they use. `focus` (path, `source/path` or document key) adds a file's outgoing and incoming dependencies. |
| `GET /api/v1/graph/explorer/architecture?project=&expand=&kind=&relationKind=&maxNodes=&maxEdges=` + graph filters¹ | Architecture map: components (applications, modules, services, workers, API controllers with their endpoints, entry points, data access, database objects, features) grouped by project and module, roles with `roleCertainty`, communication aggregated from member relations (`crossBoundary`). |
| `GET /api/v1/graph/explorer/knowledge?focus=&project=&depth=&direction=&expand=&kind=&relationKind=&includeStructure=&maxNodes=&maxEdges=` + graph filters¹ | Neighbourhood of an entity (`409` with candidates when the name is ambiguous). `expand=out:{nodeId}` / `in:{nodeId}` / `{nodeId}` adds one level around a node. |
| `GET /api/v1/graph/explorer/cross-project?project=&focus=&expand=&relationKind=&maxNodes=&maxEdges=` + graph filters¹ | Projects with their database, configured project links (`declared`) and relations resolved across projects, aggregated per project pair; `focus={projectId}` or `expand=p:{projectId}` lists them entity by entity. |
| `GET /api/v1/graph/explorer/{view}/mermaid?…` | Mermaid flowchart (text/plain) of a view with the same parameters; groups become subgraphs. |

Responses (`ExplorerGraph`) carry `nodes` (stable, project-qualified ids such as `e:shop-db|table:sales.orders`, `f:…` files,
`d:…` directories, `m:…` modules, `p:…` projects; `parent` for grouping, `collapsed`, `memberCount`, `counts`, `role`,
`roleCertainty`, `certainty`, `location` with provenance), `edges` (`kind`, strongest `certainty`, `verified`, `inferredOnly`,
`count` of aggregated relations, `aggregated`, `crossProject`, `crossBoundary`, `inCycle`, `declared` and up to six `evidence`
rows with document, lines, certainty, resolution and origin), `cycles`, `completeness` (`truncated`, `omittedNodes`,
`omittedEdges`, `filteredNodes`, `depthLimitReached`, `scanLimitReached`, `unresolvedReferences`, `excludedInferred`, `notes`),
`projects` and `failedProjects` (partial result when a project's database cannot be read). `maxNodes`, `maxEdges` and `depth`
are capped by the graph limits of the system settings; at most 40 `expand` values are accepted.

## Management (browser session; role checks per project)

`GET/POST /api/v1/manage/projects`, `GET/PUT/DELETE /api/v1/manage/projects/{id}`, `POST /api/v1/manage/projects/{id}/index`
(`{"fullRebuild": false}`; `202`, `Location`: `GET /api/v1/monitoring/indexing/runs/{runId}`), `GET /api/v1/manage/projects/{id}/git`, `GET /api/v1/manage/runs`, `POST /api/v1/manage/runs/{id}/cancel`,
`GET /api/v1/manage/runs/diagnostics`, `GET/POST /api/v1/account/api-keys`, `DELETE /api/v1/account/api-keys/{id}`, `GET /api/v1/reports/statistics`,
`GET /api/v1/reports/summary.html`, `GET /api/v1/reports/summary.pdf`. Administrators: `GET/PUT /api/v1/admin/settings`,
`GET /api/v1/admin/embedding-profiles`, `PUT /api/v1/admin/embedding-profiles/{id}`, `GET /api/v1/admin/models`, `POST /api/v1/admin/models/{id}/download`,
embedding models from Hugging Face (see [EMBEDDINGS.md](EMBEDDINGS.md#models-from-hugging-face)): `GET /api/v1/admin/models/huggingface/search`,
`GET /api/v1/admin/models/huggingface/repository`, `GET/POST /api/v1/admin/models/huggingface/downloads`, `DELETE /api/v1/admin/models/huggingface/downloads/{id}`,
`GET /api/v1/admin/models/huggingface/installed`, `DELETE /api/v1/admin/models/huggingface/installed/{id}`,
`GET /api/v1/admin/users`, `GET /api/v1/admin/permissions` (each grant with its `level`, the `effectiveLevel` after the role ceiling, and
`ceiling`: `None`, `Role` with the capping `ceilingRole`, or `MemberRole` for a group's *Manage* grant, which manages only for members
whose role allows it; see [SECURITY.md](SECURITY.md#authorization)), `GET /api/v1/admin/audit` (filters `actor`, `action`, `area`, `channel`, `target`,
`from`/`to`, `failuresOnly`; `X-Total-Count`) and `GET /api/v1/admin/audit/export?format=csv|json` (audited; see [SECURITY.md](SECURITY.md#audit)), OAuth clients:
`GET/POST /api/v1/admin/oauth-clients`, `GET/PUT/DELETE /api/v1/admin/oauth-clients/{clientId}`
(body `{"clientId": "optional", "displayName": "My agent", "redirectUris": ["http://127.0.0.1/callback"]}`; deleting a client
revokes its consents and tokens). Source policy (read-only): `GET /api/v1/admin/source-policy` returns the effective policy
(deployment mode, `AllowedSourceRoots`, denied data directory, allowed remote hosts), every registered folder that violates it
(project, folder, path, reason, message, suggested root, last indexing diagnostic) and the configuration that fixes them
(`appSettingsSnippet`, `environmentSnippet`); `GET /api/v1/admin/source-policy/check?path=D:\docs` (or `?gitMode=RemoteMirror&remoteUrl=…`)
checks one location without saving (`accepted`, `reason`, `message`, `suggestedEnvironmentVariable`). Saving a project with a
rejected folder returns a validation problem whose field error (`Folders[<name>].Path`) carries the same message. Invalid system
settings (`PUT /api/v1/admin/settings`) return a validation problem keyed by the setting's property name (for example
`SearchDefaultPageSize`); a rule between two values is reported on the value that breaks it.

Embedding model per project (see [EMBEDDINGS.md](EMBEDDINGS.md#embedding-model-per-project)). `POST /api/v1/manage/projects` and
`PUT /api/v1/manage/projects/{id}` take the profile in the body (`embeddingProfileId`, `null` = follow the system default; an
unknown profile is a validation error) or an installed catalog model as `?embeddingModel=<catalog model id>`: an existing profile of
the model is used, otherwise its preset profile is created (administrators only; not installed models are rejected). The projects
overview and changes of several projects are administrator-only (browser session, `X-Requested-With: ContextIndex`; API keys are
rejected) and audited (`project.embedding-changed` per project, `project.embedding-bulk-changed` with the counts):

| Endpoint | Purpose |
|---|---|
| `GET /api/v1/admin/project-embeddings?search=` | `{defaultProfileId, defaultProfileName, choices, projects}`: the choices (`key` = `default`, `profile:<id>` or `model:<catalog id>`, `kind`, `displayName`, `provider`, `model`, `dimensions`, `installed`, `selectable`, `recommendation`, `chunksPerSecond`) and per project `profileId` (`null` = follows the default, `inheritsDefault`), the effective profile, `dimensions`, `chunks`, `embeddedChunks`, `pendingChunks`, `estimatedSeconds`, `lastIndexedAt`, `lastRunStatus`, `indexingActive`. `search` matches project name/id, profile, provider and model. |
| `POST /api/v1/admin/project-embeddings/preview` | What a change would do, without changing anything: `projectIds` (those that change), `unchanged`, `kept`, `chunks`, `pendingChunks` (to re-embed), `estimatedSeconds`, `estimatedVectorBytes`, `profileWillBeCreated`. Body as for `change`. |
| `POST /api/v1/admin/project-embeddings/change` | `{"profileId": "bge-m3"}`, `{"embeddingModel": "embeddinggemma-300m"}` or `{"useDefault": true}` (exactly one), plus `"projectIds": ["shop", "erp"]` or `"allProjects": true` with `"confirmation": "CHANGE ALL"` (`"keepOwnProfiles": true` changes only projects that follow the default). `"reembed": true` (default) queues an indexing run per changed, enabled project with chunks lacking vectors of the new model (coalesced with queued runs, limited by the indexing concurrency). Returns `profileId`, `profileCreated`, `changedProjectIds`, `unchanged`, `kept`, `pendingChunks`, `queuedRuns`. Old vectors stay until the maintenance removes unused ones. |

Plugins (administrators, browser session, `X-Requested-With: ContextIndex` for changes, own rate limit, bodies up to 16 KB; see
[PLUGINS.md](PLUGINS.md)):

| Endpoint | Purpose |
|---|---|
| `GET /api/v1/admin/plugins` | Discovered plugins (status, path, size, SHA-256, package SHA-256, dependency files, contributions) and all approvals. |
| `POST /api/v1/admin/plugins/approvals` | Approve and activate: `{"path": "proto/My.Plugin.dll", "sha256": "…", "manifestSha256": "…", "confirmPluginId": "my-plugin", "note": "review ref"}`. Hashes must equal the files on disk (409 otherwise). Outcome `activated` or `restart-required`. |
| `DELETE /api/v1/admin/plugins/approvals/{sha256}` | Revoke the database approval and deactivate (`deactivated`, or `restart-required` for connector/embedding plugins). Configuration approvals: 409. |
| `POST /api/v1/admin/plugins/rescan` | Re-scan the directory; activate approved plugins that are not loaded, deactivate loaded plugins without approval. |
| `POST /api/v1/admin/plugins/reindex` | Queue an indexing run for every project (`{"fullRebuild": false}`), 202. |
| `POST /api/v1/admin/plugins/packages` | Install or update a `.cipkg` package (raw body, `?fileName=`); validated, signature-checked, moved into `<plugins>/<id>/`; returns `PluginInstallResult` (`installed`, `updated`, `unchanged`). 400 with the reason when rejected, 413 when too large. Approval still required. |
| `DELETE /api/v1/admin/plugins/packages/{pluginId}` | Revoke, deactivate (without a restart for analyzer plugins) and delete an installed plugin; its license and data are kept. |
| `GET /api/v1/admin/plugins/publishers` | Trusted publisher keys (`official`, `configuration`, `database`). |
| `POST /api/v1/admin/plugins/publishers/preview` | `{"publicKey": "…"}` → fingerprint and algorithm. |
| `POST /api/v1/admin/plugins/publishers` | Trust a key: `{"name": "Acme", "publicKey": "…", "expectedFingerprint": "…", "note": null}`; the fingerprint must match (400 otherwise). |
| `DELETE /api/v1/admin/plugins/publishers/{fingerprint}` | Stop trusting an administrator-added key (204; configured/built-in keys: 409). |
| `PUT /api/v1/admin/plugins/package-policy` | `{"allowUnverified": false}`; 409 when the deployment requires trusted signatures. |
| `GET /api/v1/admin/plugins/licenses/{pluginId}` | Installed license file and the status the plugin reported. |
| `PUT /api/v1/admin/plugins/licenses/{pluginId}` | Install/replace a license file (raw body, at most 64 KB); the plugin re-checks immediately. |
| `DELETE /api/v1/admin/plugins/licenses/{pluginId}` | Remove the license file (the plugin's data is kept). |

## Database connectors, project databases and migrations

Interactive administrator sessions only — API keys (also an administrator's), OAuth tokens and maintainers get `403`; the
administrator role is re-checked in the database per request; state changes need `X-Requested-With: ContextIndex`. Responses never
contain passwords or connection strings. Concepts, safety rules and the PostgreSQL preparation: [DATABASE.md](DATABASE.md).

| Endpoint | Purpose |
|---|---|
| `GET /api/v1/admin/database-connectors` | Connector types (`postgresql`) with `supported` and the single `profile` (or null). |
| `GET /api/v1/admin/database-connectors/root-certificates` | Certificate files in `<data>/certificates` that a profile may reference. |
| `GET/POST/PUT/DELETE /api/v1/admin/database-connectors/{type}` | Read, create (`201`; `409` when a profile exists — one per type, also under concurrency), edit (blank `password` keeps the stored one; send `version`), remove (`409` while projects use the server). |
| `POST /api/v1/admin/database-connectors/{type}/test` | Connection checks of the saved profile (`{}`) or of unsaved values (`{"draft": {…}}`); `allowProvisioningProbe: true` authorizes a temporary database. |
| `GET/PUT /api/v1/admin/storage/defaults` | Database of new projects: `{"defaultProvider": "sqlite"}` (`postgresql`, or `shared` in compatibility mode). |
| `GET /api/v1/admin/storage/databases?projectId=` | Project databases (active, retired, failed) with provider, location, slot and health. |
| `DELETE /api/v1/admin/storage/databases/{id}?confirmProjectName=` | Remove a retired or failed database permanently. |
| `GET /api/v1/admin/storage/connections?processes=2` | Database connections (*Administration → Database connections*): per PostgreSQL server the pools of this process (management database, shared knowledge tables, project databases, schema owner) with their effective settings (Max/Min Pool Size, timeouts, idle lifetime, application name — never passwords or connection strings) and the connections in use and idle (Npgsql pool statistics), `max_connections`, `superuser_reserved_connections`, `reserved_connections` and the sessions of ContextIndex's databases by application and state (`pg_stat_activity`); `budgets` compares the worst case (pool sizes × `processes`) with the available connections (`canExceed`). SQLite: file, journal mode, busy and command timeout. |
| `GET /api/v1/admin/storage/jobs?projectId=`, **GET** `/api/v1/admin/storage/jobs/{id}` | Migration and reindexing jobs: progress, phase, message, error, validation report. |
| `GET /api/v1/manage/projects/{projectId}/storage` | Provider, health, size, last connection check, indexing and migration status (project managers; `location` for administrators). |
| `POST /api/v1/manage/projects/{projectId}/storage/check` | Check the connection to the project database now. |
| `POST /api/v1/manage/projects/{projectId}/storage/plan` | `{"targetProvider": "postgresql", "method": "copy"}` → estimates, warnings, blockers. |
| `POST /api/v1/manage/projects/{projectId}/storage/change` | `{"targetProvider": "sqlite", "method": "copy" \| "reindex", "confirmed": true, "confirmProjectName": "<project name>"}` → `202` with the job (`Location`: the job). |
| `POST /api/v1/manage/projects/{projectId}/storage/revert` | `{"storageId": "<retired database>" \| null, "confirmProjectName": "…"}` — reactivate an earlier database (null: the shared tables). |
| `POST /api/v1/manage/projects/{projectId}/storage/purge-shared-copy` | `{"confirmProjectName": "…"}` — remove the rows a project left in the shared tables. |

`POST /api/v1/manage/projects` accepts `storage=sqlite|postgresql|shared`; when PostgreSQL cannot provision the project database
nothing is created and the response is `409` with `code: "storage-unavailable"`, `reasons` and `fallbackProvider: "sqlite"`;
`storage=sqlite&fallbackConfirmed=true&fallbackReason=…` then creates the project on SQLite (audited). Calls that need an unavailable
project database return `503` with `code: "project-database-unavailable"`.

The examples below are responses recorded by `StorageApiTests` (`CONTEXTINDEX_API_EXAMPLES=<file>`); ids and times differ per run.

Create the PostgreSQL profile — **POST** `/api/v1/admin/database-connectors/postgresql`
`{"host": "127.0.0.1", "port": 1, "username": "ci_owner", "password": "…", "sslMode": "prefer", "certificateValidation": "full", "connectTimeoutSeconds": 2}` → `201`:

```json
{
  "id": "61202597-859b-4aba-b642-f67e9b6656fc", "connectorType": "postgresql", "name": "PostgreSQL", "host": "127.0.0.1", "port": 1,
  "username": "ci_owner", "hasPassword": true, "hasRuntimePassword": false, "sslMode": "prefer", "certificateValidation": "full",
  "connectTimeoutSeconds": 2, "commandTimeoutSeconds": 120, "maintenanceDatabase": "postgres", "createdBy": "admin",
  "projectDatabaseCount": 0, "version": "1c264e55914242848bca2b531a359c77"
}
```

A second `POST` → `409`: `{"title": "Conflict", "status": 409, "detail": "A postgresql connection profile already exists. Edit or replace it; a second profile is not allowed."}`

Test the saved profile (server unreachable) — **POST** `/api/v1/admin/database-connectors/postgresql/test` `{}` → `200` (abridged):

```json
{
  "checks": [
    { "id": "connectivity", "status": "Failed", "message": "127.0.0.1:1 did not respond within 2 seconds. Check host name, port and firewall." },
    { "id": "authentication", "status": "Unknown", "message": "Not tested (the server could not be reached)." },
    { "id": "create-database", "status": "Unknown", "message": "Not tested (no connection)." },
    { "id": "runtime-role", "status": "Unknown", "message": "No separate runtime role is configured: the provisioning role also reads and writes project databases." },
    { "id": "provisioning-probe", "status": "Unknown", "message": "Not run. Authorize the provisioning test to create and remove a temporary database." }
  ],
  "elapsedMs": 2031, "canProvision": false, "reachable": false
}
```

Against a prepared server every check reports `Verified`, e.g. `{"id": "tls", "status": "Verified", "message": "TLSv1.3 (TLS_AES_256_GCM_SHA384); certificate and host name validated."}`
and `{"id": "pgvector-installable", "status": "Verified", "message": "pgvector 0.8.1 is installed in template1: new project databases inherit it."}`.

Plan a database change — **POST** `/api/v1/manage/projects/api-b/storage/plan` `{"targetProvider": "sqlite", "method": "copy"}` → `200` (abridged):

```json
{
  "projectId": "api-b", "projectName": "api-b",
  "current": { "projectId": "api-b", "provider": "Sqlite", "layout": "Dedicated", "state": "active", "label": "sqlite" },
  "targetProvider": "sqlite", "method": "copy", "canStart": true, "blockers": [],
  "warnings": [
    "Copying keeps documents, chunks, facts, relationships, analyzer state and vectors with their identifiers inside the new database. Knowledge ids shown in links or bookmarks change because they include the database slot.",
    "The current database is kept unchanged until the new one is validated, and is not deleted automatically afterwards."
  ],
  "source": { "documents": 1, "chunks": 1, "sections": 1, "entities": 2, "relations": 1, "resolvedRelations": 0, "embeddingsByModel": {}, "contentBytes": 46,
              "documentFingerprint": "6d8f04c82f6638da248308919b9553228b6c7f43f30ec840a6c73fed1ed9b534" },
  "estimatedBytes": 4196016, "freeBytes": 87030722560, "estimatedSeconds": 5, "embeddingModels": []
}
```

Start it — **POST** `/api/v1/manage/projects/api-b/storage/change` `{"targetProvider": "sqlite", "method": "copy", "confirmed": true, "confirmProjectName": "api-b"}`
→ `202`; a wrong name → `400`. The job when finished — **GET** `/api/v1/admin/storage/jobs/{id}` (abridged):

```json
{
  "id": "08b6ae56-2191-433f-9ff4-6d61d4aa51dc", "projectId": "api-b", "method": "copy", "status": "succeeded", "targetProvider": "sqlite",
  "progress": 100, "phase": "completed",
  "message": "The project now uses the new database. The previous database was kept and can be reactivated or removed by an administrator.",
  "validation": {
    "checks": [
      { "name": "documents", "passed": true, "detail": "1 of 1" }, { "name": "relations", "passed": true, "detail": "1 of 1" },
      { "name": "content", "passed": true, "detail": "document paths and content hashes match" },
      { "name": "search", "passed": true, "detail": "keyword search for \"warehouse\" finds src/b.md" }
    ],
    "passed": true
  }
}
```

Project database status — **GET** `/api/v1/manage/projects/api-fallback/storage`:

```json
{
  "projectId": "api-fallback", "storage": "sqlite", "provider": "sqlite", "layout": "dedicated", "state": "active", "sizeBytes": 147456,
  "location": "api-fallback-a37ff55f.db", "databaseId": "57d83bbc-48ee-48ce-8faa-eba8ae4c8b96", "fallbackReason": "no connector",
  "schemaVersion": 1, "indexingRunning": false, "sharedCopyDocuments": 0
}
```

Federated search over two project databases — **GET** `/api/v1/search?q=ledger%20warehouse&mode=keyword&project=api-a&project=api-b` (abridged):

```json
{
  "query": "ledger warehouse", "modeRequested": "keyword", "modeUsed": "keyword", "totalResults": 2, "projectsSearched": ["api-a", "api-b"],
  "results": [
    { "documentId": 1099511627777, "projectId": "api-a", "projectName": "api-a", "storage": "sqlite", "source": "src", "path": "a.md",
      "startLine": 1, "endLine": 3, "excerpt": "The ledger reconciles warehouse invoices.", "score": 1, "matchedBy": "keyword",
      "citation": "api-a/src/a.md:1-3", "alsoFoundIn": [] },
    { "documentId": 3298534883329, "projectId": "api-b", "projectName": "api-b", "storage": "sqlite", "source": "src", "path": "b.md",
      "startLine": 1, "endLine": 3, "excerpt": "The ledger exports warehouse reports.", "score": 0.9839, "matchedBy": "keyword",
      "citation": "api-b/src/b.md:1-3", "alsoFoundIn": [] }
  ],
  "projects": [ { "id": "api-a", "name": "api-a", "storage": "sqlite", "status": "searched" },
                { "id": "api-b", "name": "api-b", "storage": "sqlite", "status": "searched" } ],
  "failedProjects": [], "partial": false
}
```

When a project database fails, the search still answers: that project is listed in `failedProjects`
(`{"projectId": "beta", "reason": "The SQLite knowledge database of project 'beta' is unavailable. …"}`), `partial` is `true` and its
entry in `projects` has `"status": "failed"`.

## AI chat (browser session)

Signed-in browser sessions only (API keys and OAuth tokens are read-only and get `403`); state changes need `X-Requested-With: ContextIndex`.
Conversations are private: other users (administrators included) get `404`. See [CHAT.md](CHAT.md).

| Endpoint | Purpose |
|---|---|
| `GET /api/v1/chat/status` | Whether the chat is enabled, the selectable (activated) models (availability, resource warnings, remote flag), the caller's preselected model (`preferredModel`: last choice while still active), generation defaults and per-conversation `limits`, answer-mode defaults (`defaultProjectSearch`, `defaultWebSearch`), `webSearchAvailable` with provider and host (for the privacy notice), memory availability, context window, retention. |
| `GET /api/v1/chat/models/states` | The live state of the selectable models: `{"local:qwen3-4b-q4km": {"state": "generating", "running": 2, "queued": 1, "maxParallel": 2}}` (models not listed are not loaded). Also `device` (the GPU of a loaded local model), `onCpu`, `memoryBytes` (loaded, or the estimate with its parallel chats), `autoLoad` (local models), `lastLoadMs`, `error` (a failed load; server paths removed for users who are not administrators), `loadProgress` while it loads (`phase` `queued`/`reading`/`offloading`/`creating-context`/`self-test`/`ready`, `percent` 0-100 - 100 only when ready -, `fraction`, `estimated` (no native progress: from the last load time or the file size), `elapsedSeconds`, `remainingSeconds`, `selfTest`, and once the placement is planned `totalLayers` and `gpuLayers`) and the server-wide counts `serverRunning` and `serverMaxConcurrent` - counts only, never other users' questions. The status above carries the same as `load` per model. |
| `GET/POST /api/v1/chat/conversations` | List the caller's conversations; create one: `{"scopeMode": "project|projects|all", "projectIds": ["shop"], "projectSearch": true, "webSearch": false, "model": "local:qwen3-4b-q4km", "options": {"temperature": 0.2, "maxOutputTokens": 1024, "contextBudgetTokens": 3000, "maxEvidence": 8, "historyTurns": 6}}` (`contextBudgetTokens` is the *Evidence budget* of the UI) (unreadable projects: `404`; a model that is not activated or `webSearch: true` while web search is not enabled: `400`; `projectSearch: null` = on when projects are named (`project`/`projects` scope), otherwise the administrator's default (off: a general chat); `webSearch: null` = the administrator's default; options are clamped to the administrator's limits). |
| `DELETE /api/v1/chat/conversations` | Delete all of the caller's conversations (`{"deleted": n}`). |
| `GET/PATCH/DELETE /api/v1/chat/conversations/{id}` | Messages with evidence (`P1`…), web sources (`W1`…), memory notes (`M1`, `M2`), validated citations, invalid citations, per-paragraph `attribution`, warnings and metrics, plus `modelUnavailable` when the conversation's model was deactivated; rename or change model, scope, `projectSearch`, `webSearch` and options (`null` = unchanged, `""` model = default; the chosen model is preselected for the caller's next conversation); delete. |
| `POST /api/v1/chat/conversations/{id}/messages` | Ask `{"question": "…", "uiLanguage": "de"}` or `{"regenerate": true}` (replace the last answer; `uiLanguage` - default: the request culture - is the reply language for short or ambiguous questions; a clearly identifiable question language wins, and a language the user asks for is kept for the conversation); the answer streams as `text/event-stream`. Events: `started` (stored question), `tool` (`projectData`: project data a read-only tool looked up - `id` `D#`, `tool` `list_projects`/`get_project_statistics`/`find_entities`/`find_files`/`read_file`, or `get_release_notes` (the release notes of the installed build, no project), `trigger` `question` (before the answer) or `model` (function calling), project, subject, text, error), `evidence` (project passages P1…Pn with project, path, lines, reason; empty without project search), `web` (web results W1…Wn with URL, domain, title, whether the page was read; only with web search), `queued` (`queuePosition` in the model's queue, 1 = next, `model`, `parallelChats`, `ownParallelChats`, `serverLimit`; sent again whenever the position or the parallel chats change), `loading` (the model is loaded for this question; `loadReason` `{kind: energy-idle|energy-schedule, idleMinutes, schedule}` when energy saving had unloaded it), `load-progress` (`loadProgress`: the load's phase, percent, estimated, elapsed and remaining seconds; a few times a second while the model loads - also for a question waiting for another question's load of the same model - and once with phase `ready`), `generating`, `reasoning` (the model's thinking as `text` when the conversation has `showReasoning`; a single event without text when a model thinks anyway), `token` (`text`), then `done` (stored answer: `content`, `status` complete/stopped, `citations`, `invalidCitations`, `webSources`, `memory`, `projectData`, `reasoning` and `reasoningMs`, `attribution` - the origin of every paragraph (`project`, `web`, `memory`, `data` (project data `[D#]`), `model`, `mixed`, `none` for headings) with projects, domains, offsets and invalid citations, plus a summary with `noProjectEvidence` - `memoryProposal` after "remember that …", `warnings`, token counts, timings) or `error` (`code`: busy, timeout, model-unavailable, `model-not-loaded` (automatic loading is off), `model-no-room` (memory budget or loaded models), `model-load-failed` (with the reason), `model-ejected` (an administrator stopped it), failed; for the three model codes `alternatives`: models that can answer now with `ref`, `displayName`, `state` and `running`, loaded ones first). Answers stored by earlier versions keep `S1`… ids and the status `no-evidence`. Errors before the stream (`400` empty question, `404`, `409` disabled chat, unavailable model or an answer already running) are problem responses. Disconnecting stops the generation; the partial answer is stored as `stopped`. |
| `GET /api/v1/chat/usage`, `GET /api/v1/chat/usage.csv` | The caller's own chat usage (`?range=1h|24h|7d|30d|90d|365d&model=` (`1y` = `365d`), or `from=&to=` for a custom range): conversations, questions, prompt and answer tokens, tokens per second, answer time (average, p95, first token), errors, stopped answers, ratings, tool calls and web searches - totals, per model and per day; CSV per day and model. Never another user's data, also for administrators. |
| `POST /api/v1/chat/conversations/{id}/stop` | Stop the running answer (`204`; `409` when nothing runs). Also stops an answer that the chat page runs in the background. |
| `POST /api/v1/chat/conversations/{id}/viewed` | Mark the conversation as seen (`204`): its last answer is no longer unseen. The conversation list (`GET …/conversations`) carries `generating` (an answer runs now), `lastAnswerStatus` (`complete`, `stopped`, `error`, `interrupted`, `consent`), `lastAnswerAt` and `unseen` (the last answer arrived after the owner last opened the conversation). |
| `GET/PUT /api/v1/chat/conversations/{id}/memory` | The conversation's memory notes: `{"enabled": true, "memory": "- …"}` (`null` = unchanged, `""` clears; at most 20,000 characters; secret-like values are replaced, `redacted: true` in the response; `409` while an administrator does not allow memory). |
| `GET /api/v1/chat/conversations/{id}/memory.md` | Export the conversation's memory as Markdown. |
| `POST/DELETE /api/v1/chat/conversations/{id}/messages/{messageId}/memory-proposal` | Accept (append and switch the memory on) or dismiss a proposed note. |
| `POST /api/v1/chat/conversations/{id}/messages/{messageId}/consent` | Decide an access request. Without project search, a question about the user's own projects is not given to the model: the stream is `started`, `consent-required` (`consent`: `state` pending or no-projects, `reason`, `projects` - the readable projects with id and name -, `access`) and `done` with the stored request (`status` `consent`); an answer that says it cannot see the projects may be followed by a `consent-required` event as well. Body: `{"allow": true}` (all readable projects), `{"allow": true, "projectIds": ["shop"]}`, `{"allow": true, "once": true}` (allow once: this answer only) or `{"allow": false}`. Allowing re-checks the permissions (unreadable projects: `404`) and switches the conversation to project search with that scope; allowing once re-checks them the same way, stores the request as `allowed-once` and leaves the conversation's scope unchanged (the answer to `consentMessageId` reads the chosen projects; the next question about the projects asks again); a decided request: `404`. Returns the conversation. Then answer the same question with `POST .../messages` and `{"consentMessageId": <messageId>}` (no new question is stored; declined or no projects: a general answer). |
| `PUT /api/v1/chat/conversations/{id}/messages/{messageId}/feedback` | Rate an answer: `{"feedback": "up"}` (helpful), `"down"` (not helpful) or `""`/`null` to remove the rating; returns the message (`feedback`). Questions cannot be rated (`404`); other values: `400`. |
| `GET/PUT /api/v1/chat/memory`, `GET /api/v1/chat/memory.md` | The caller's memory for all conversations (only while an administrator allows user memory); export. |

Model administration (interactive administrators only, re-checked per request; API keys — also an administrator's — and OAuth tokens get `403`;
every change is audited):

| Endpoint | Purpose |
|---|---|
| `GET /api/v1/admin/chat/models` | Catalog (pinned repository, revision, file, SHA-256, size, license, memory estimate, compatibility), installed models, downloads, runtime health, settings, which secrets are stored. |
| `GET /api/v1/admin/chat/health` | Shared runtime: running/waiting generations and limits (all models), the model loaded last and all loaded models (`loadedModels`), native library, last throughput, last errors. The per-model state is `GET /api/v1/admin/chat/runtime`. |
| `PUT /api/v1/admin/chat/settings` | `{"settings": {…}, "remoteEndpointsConsent": false, "webSearchConsent": false}` — enabling remote endpoints or web search requires the matching consent flag (`409` without it; audited as `chat.remote-endpoints-consented` / `chat.web-search-consented`). Settings include `activeModels`, `defaultProjectSearch`, `defaultWebSearch`, `limits` (`maxOutputTokens`, `maxContextBudgetTokens` - the highest evidence budget -, `maxEvidence`, `maxHistoryTurns`), `conversationMemoryAllowed`, `userMemoryAllowed`, `memoryBudgetTokens`, `webSearch` (`enabled`, `provider: "searxng"`, `endpoint`, `maxResults`, `fetchPages`, `pageTimeoutSeconds`, `maxPageKilobytes`, `budgetTokens`, `allowHttpPages`, `safeSearch`), `maxConcurrentGenerations` (all models), `maxQueueLength` (per model) and `runtime` (`defaultParallelChats`, `maxLoadedModels`, `autoLoad`, `memoryBudgetPercent`, `unloadIdleForRoom`, `energySaving`, `idleUnloadMinutes`, `schedules` - `name`, `days` (`"Monday"` …), `from`, `to` (`HH:mm`, server time zone), `minIdleMinutes`, `enabled` - and `models`: model reference → `maxParallelChats`, `autoLoad`, `idleUnloadMinutes`, `neverUnload`, `ignoreSchedules`). Parallel chats that do not fit into the memory budget at the configured context: `400` (`Runtime.DefaultParallelChats` or `Runtime.Models[ref].MaxParallelChats`). |
| `POST /api/v1/admin/chat/downloads/resolve` | Resolve `{"catalogId": "…"}`, `{"repository": "org/name", "fileName": "x.gguf", "revision": "main"}` or `{"url": "https://huggingface.co/…/resolve/…/x.gguf"}` to commit, size, SHA-256 and license. |
| `GET/POST /api/v1/admin/chat/downloads` | List downloads; start or resume one (same body plus `"licenseAccepted": true`), `202`. |
| `DELETE /api/v1/admin/chat/downloads/{modelId}` | Cancel (partial file kept for a resume) or `?discard=true`. |
| `DELETE /api/v1/admin/chat/models/{modelId}` | Remove an installed model (`409` while it generates). |
| `POST /api/v1/admin/chat/models/{modelId}/verify` | Compute the SHA-256; a manually copied catalog file becomes a verified installation. |
| `PUT /api/v1/admin/chat/models/{ref}/device` | One model's own device (the model cards use it): `{"device": null}` (automatic: the default GPU for all models), `{"device": "cpu"}` or `{"device": "gpu:<stable id>"}` of a detected GPU (`GET /api/v1/admin/chat/models` → `acceleration.devices[].stableId`). `{ref}` is the URL-encoded model reference (`local%3Aqwen3-4b`). Only that model's `device`/`deviceName` change; its other per-model values and all other settings stay as stored - the change is applied to the stored settings under the same write lock as `PUT …/settings`, so a concurrent settings save is not lost. `400` for an invalid reference or device, a GPU that is not detected (an existing pin to a missing GPU may be kept) or not usable, or when the memory check of the settings fails. Audited as `chat.model-device-pinned` (and `chat.settings-changed`). Returns `{"model", "device", "deviceName", "changed", "applies"}`: `applies` is `next-load` (not loaded with another device), `reload` (loaded and idle: `POST …/runtime/reload` applies it now, otherwise it reloads when next idle and used) or `after-answers` (answering: the running answers finish on the old device, nothing is interrupted). The live status says the same per model: `devicePending`, `loadedDevicePin`. |
| `GET /api/v1/admin/chat/runtime` | The live runtime (the *Loaded models* panel uses the same data): `running`, `queued`, `maxConcurrent`, `maxQueue` (per model), `loadedModels`/`maxLoadedModels`, `memoryTotalBytes`, `memoryBudgetBytes`, `memoryReservedBytes`, `autoLoad`, `unloadIdleForRoom`, `energySaving`, `idleUnloadMinutes`, `schedules` (labels of the enabled schedules), `activeSchedule`/`activeScheduleEndsAt`, `nextSchedule`/`nextScheduleAt`, the server's `timeZoneId`, `timeZoneName`, `utcOffsetMinutes`, `system` (machine totals: `processCpuPercent`, `systemCpuPercent`, `gpuPercent` - not per model), and `models`: every loaded, loading, unloading or failed model and those with events in the last 24 hours - `ref`, `displayName`, `provider`, `resident`, `state` (`not-loaded`, `loading`, `ready`, `generating`, `unloading`, `failed`, `external`), `running`, `queued`, `maxParallel`, `loadedAt`, `lastUsedAt`, `uptimeSeconds`, `idleSeconds`, `tokensPerSecondNow`, `lastTokensPerSecond`, `lastLoadMs`, `placement` (`backend`, `deviceName`, `layersOffloaded`, `totalLayers`, `ramBytes`, `vramBytes`, `vramMeasured`, `threads`, `contextLength`, `slots`, `reason`), `memory` (`ramBytes`, `vramBytes`, `slotBytes` - one parallel chat -, `slots`), `autoLoad`, `neverUnload`, `ignoresSchedules`, `idleUnloadMinutes`, `ownParallelChats`, `ownIdleUnload`, `unloadAt`, `ejectPending`, `reloadPending`, `isDefault`, `lastError`, `loadProgress` (the load in progress, all instances together; also per instance in `instances[]`; null when not loading) and `events` (newest first: `at`, `kind` - `loaded`, `auto-loaded`, `reloaded`, `load-failed`, `eject-requested`, `ejected`, `ejected-forced`, `unloaded-idle`, `unloaded-schedule`, `unloaded-room`, `refused` -, `actor`, `reason`, `detail`, `minutes`, `schedule`, `forModel`, `loadMs`). |
| `POST /api/v1/admin/chat/runtime/load` | Load a model (`{"model": "local:…"}`) ahead of the first question, next to the loaded ones (`409` without room: memory budget or loaded models; idle models may be unloaded first when allowed). |
| `POST /api/v1/admin/chat/runtime/reload` | Load a model again (`{"model": "local:…"}`; new settings, a fresh GPU plan), `204`; `409` while it answers. |
| `POST /api/v1/admin/chat/runtime/eject` | Unload one model: `{"model": "local:…", "force": false}`. Returns `{"unloaded": true, "waiting": 0}`, or `{"unloaded": false, "waiting": 2}` when it waits for its running answers (new questions wait and load it again when automatic loading allows it); `force: true` stops them with the message that an administrator unloaded the model. `409` when it is not loaded. |
| `POST /api/v1/admin/chat/runtime/unload` | Eject every loaded model (each waits for its running answers), `204`. |
| `GET /api/v1/admin/chat/huggingface/search` | `?q=` — GGUF repositories on Hugging Face (one outbound request). |
| `GET /api/v1/admin/chat/huggingface/models` | `?q=&sort=downloads|likes|updated|trending&minParams=&maxParams=&quantization=Q4_K_M&fitsInMemory=true&maxFileBytes=&permissiveOnly=true&language=de&task=chat|any` — GGUF models with parameters, architecture, context length, quantization variants, license (permissive or not), languages, downloads, likes and last update; `found` (before the local filters) and the memory available to the server. One outbound request. |
| `POST /api/v1/admin/chat/web-search/test` | Body: the `webSearch` settings (need not be saved). Sends the query `test` and reports `status`: `ok` (with `results`), `no-results`, `json-disabled` (HTTP 403 or an HTML page: the JSON format is off, typical for public instances), `rate-limited` (HTTP 429), `unreachable`, `invalid` or `failed`, with a message. Audited as `chat.web-search-tested`. |
| `GET /api/v1/admin/chat/analytics`, `GET /api/v1/admin/chat/analytics.csv` | Chat analytics of all users (`?range=&userId=&model=`, or `from=&to=` for a custom range): totals, per user, per model and per day; CSV per day, user and model. No question or answer text; the records follow the usage retention (`UsageRetentionDays`). |
| `GET /api/v1/admin/chat/huggingface/repository` | `?repository=org/name&revision=main` — commit, license, gating and GGUF files with size, SHA-256 and support status. |
| `GET /api/v1/admin/chat/secrets`, `PUT/DELETE /api/v1/admin/chat/secrets/{name}` | Whether `huggingface-token` / `openai-api-key` are stored; store (`{"value": "…"}`, encrypted) or remove one. Values are never returned. |

## Monitoring and observability

Browser session only (API keys and OAuth tokens never get monitoring data); changes need `X-Requested-With: ContextIndex`.
What is collected, retention and privacy: [OBSERVABILITY.md](OBSERVABILITY.md). Time ranges: `range=15m|1h|6h|24h|7d|30d|90d`
(default `24h`) or `from`/`to` (ISO 8601, at most 400 days); up to 6 hours minute buckets, beyond that hourly rollups.

**Project level** (`/api/v1/monitoring`, project read permission; server paths in messages are redacted for callers who cannot
manage the project, and always in exports):

| Endpoint | Response |
|---|---|
| `GET /api/v1/monitoring/notifications?projectId=&includeResolved=&limit=` | `NotificationList` `{open, critical, warning, items: [{id, kind, severity, title, message, projectId, createdAt, updatedAt, occurrences, resolvedAt, acknowledgedAt, acknowledgedBy, transient}]}` — project alerts for readers of the project, system alerts for administrators |
| `POST /api/v1/monitoring/notifications/{id}/acknowledge` | `NotificationItem` (project alerts: project managers; system alerts: administrators) |
| `GET /api/v1/monitoring/projects/{projectId}/indexing?history=50` | `ProjectIndexingAnalytics` `{projectId, name, enabled, files {registered, indexed, documentationFiles, codeFiles, otherFiles, unsupported, failed, pendingEmbeddings}, content {contentBytes, chunks, embeddedChunks, embeddingCoveragePercent, entities, relations, unresolvedRelations, sections, documentsByKind, entitiesByKind}, durations {lastRunSeconds, lastFullRebuildSeconds, averageFullRebuildSeconds, averageIncrementalSeconds, averageQueueWaitSeconds, filesPerSecond, readMegabytesPerSecond, embeddingsPerSecond}, freshness {lastSuccessfulIndex, ageHours, stale, lastRunStatus, running, queuedRuns, progress, effectiveIndexingMode}, embedding {profileId, provider, model, dimensions, modelKey, usesDefault, enabled}, reindex {documents, chunks, contentBytes, estimatedSeconds, basis}, history: [{runId, queuedAt, startedAt, durationSeconds, fullRebuild, status, trigger, filesDiscovered, filesChanged, filesFailed, chunksEmbedded, timings}]}` |
| `GET /api/v1/monitoring/projects/{projectId}/quality` | `KnowledgeQualityReport` `{relations, unresolvedRelations, ambiguousRelations, topUnresolvedTargets, brokenDocumentReferences, brokenDocumentReferenceSamples, missingHierarchyParents, ambiguousHierarchyParents, duplicateNumberings, hierarchyIssueSamples, duplicateEntityNames, duplicateEntitySamples, undocumentedEntities, undocumentedEntitiesByKind, undocumentedEntitySamples, entities, score}` |
| `GET /api/v1/monitoring/projects/{projectId}/usage?range=&groupBy=operation` (`range` 15m … 1y, or `from=&to=`) | `RequestAnalytics` of the project's API and MCP requests; `groupBy` = `operation`, `status`, `statusClass`, `channel` or `transport` (no per-user or per-key data) |
| `GET /api/v1/monitoring/indexing/runs?projectId=&status=&trigger=&from=&to=&file=&fullRebuild=&offset=&limit=` | `{total, items: [IndexRunSummary]}`; runs now carry `timings` `{queueWaitMs, scanMs, readMs, parseMs, storeMs, corpusMs, linkMs, embedMs, bytesRead, cpuTimeMs, cpuPercent, peakWorkingSetBytes, filesPerSecond, embeddingsPerSecond}` (also in `/manage/runs` and `/indexing/status`) |
| `GET /api/v1/monitoring/indexing/runs/{runId}` | `{run, progress, diagnosticsBySeverity, diagnosticsByStage, failedFiles, canManage}` |
| `GET /api/v1/monitoring/indexing/runs/{runId}/log?level=&stage=&file=&q=&descending=&offset=&limit=` | `{total, items: [{timestamp, level (Debug/Information/Warning/Error), stage, component, path, line, attempts, message, diagnosticId}], pathsRedacted}`; `level` is the minimum level |
| `GET /api/v1/monitoring/indexing/runs/{runId}/log/export?format=json` (or `csv`, plus the log filters) | File download (`contextindex-index-log-<project>-<time>-<id>.json` / `.csv`) |
| `POST /api/v1/monitoring/indexing/runs/{runId}/retry-failed?fullRebuild=false` | 202 `{run, retriedFiles, analyzerErrorFiles, note}` (project managers; 409 when the run has no failed files) |

**Administrators** (`/api/v1/admin/monitoring`; the administrator role is re-checked in the database on every request):

| Endpoint | Response |
|---|---|
| `GET/PUT /api/v1/admin/monitoring/settings` | `MonitoringSettings` (validated; changes are audited as `monitoring-settings.updated`) |
| `GET /api/v1/admin/monitoring/dashboard` | `OperationsDashboard` `{generatedAt, version, deploymentMode, uptimeSeconds, monitoringEnabled, projects {total, enabled, indexed, stale, failing, running, queued}, knowledge {documents, chunks, embeddedChunks, entities, relations, unresolvedRelations, contentBytes}, indexing {runsLast24h, failedRunsLast24h, fileErrorsLast24h, pendingEmbeddings, lastSuccessfulIndex}, activity {apiLastHour, mcpLastHour, apiLast24h, mcpLast24h, mcpActiveStdioSessions, mcpActiveHttpClients}, resources (indicator), resourceDetails (snapshot), storage {provider, databaseSizeBytes, modelsBytes, dataDirectoryFreeBytes}, notifications}` |
| `GET /api/v1/admin/monitoring/resource-indicator` | `{timestamp, cpuPercent, processCpuPercent, memoryUsedPercent, memoryUsedBytes, memoryTotalBytes, processMemoryBytes, gpuPercent, gpuAvailable, networkReceiveBytesPerSecond, networkSendBytesPerSecond, diskActivePercent, sampleIntervalSeconds, activeIndexingRuns, status}` (`ok`, `warning`, `unknown`) |
| `GET /api/v1/admin/monitoring/resources` | `ResourceSnapshot` `{timestamp, platform, architecture, operatingSystem, runtime, cpu {model, physicalCores, logicalCores, hostPercent, processPercent, cores [{index, percent, frequencyMhz}], userPercent, kernelPercent, interruptPercent, ioWaitPercent, stealPercent, frequencyMhz, baseFrequencyMhz, maxFrequencyMhz}, memory {hostTotalBytes, hostAvailableBytes, hostUsedBytes, hostUsedPercent, hostFreeBytes, hostCachedBytes, hostReclaimableBytes, committedBytes, commitLimitBytes, swapTotalBytes, swapUsedBytes, swapUsedPercent, processWorkingSetBytes, processPrivateBytes, gcHeapBytes, gcCommittedBytes}, system {uptimeSeconds, bootTime, processes, threads, handles, loadAverage1, loadAverage5, loadAverage15}, container {inContainer, cgroupVersion, cpuLimitCores, cpuUsageCores, memoryLimitBytes, memoryUsageBytes, pidsCurrent, pidsLimit, hostLogicalCores, hostMemoryBytes}, gpus [{name, source, kind (gpu, npu), utilizationPercent, engines [{type, percent}], memoryUsedBytes, memoryTotalBytes, memoryUsedPercent, sharedMemoryUsedBytes, sharedMemoryTotalBytes, temperatureCelsius, powerWatts}], gpuStatus, disk {volume, totalBytes, freeBytes, freePercent, readBytesPerSecond, writeBytesPerSecond, processReadBytesPerSecond, processWriteBytesPerSecond}, disks [{name, readBytesPerSecond, writeBytesPerSecond, readsPerSecond, writesPerSecond, activePercent, queueLength, latencyMilliseconds, holdsDataDirectory}], volumes [{name, label, format, totalBytes, freeBytes, usedBytes, usedPercent, isDataVolume}], network [{name, description, kind, up, receiveBytesPerSecond, sendBytesPerSecond, receivePacketsPerSecond, sendPacketsPerSecond, errorsPerSecond, discardsPerSecond, linkSpeedBitsPerSecond}], temperatures [{name, source, celsius, criticalCelsius}], process {id, startedAt, uptimeSeconds, threads, handles, threadPoolThreads, threadPoolPendingWorkItems, gen0Collections, gen1Collections, gen2Collections, gcPausePercent, allocatedBytesPerSecond, version}, unavailable {group: reason}, collectionMilliseconds, gpuUtilizationPercent, networkReceiveBytesPerSecond, networkSendBytesPerSecond, networkErrorsPerSecond, diskActivePercent, temperatureMaxCelsius}`; `unavailable` reasons: `platform`, `container`, `none`, `disabled`, `warmup`, `error` |
| `GET /api/v1/admin/monitoring/resources/live?seconds=300` | The samples kept in memory (`ResourceSnapshot[]`, oldest first; one per sampling interval, at most the last 15 minutes) |
| `GET /api/v1/admin/monitoring/resources/history?metric=host.cpu.percent&range=1h&instance=` (or `from=&to=` in UTC, at most 3,660 days) | `{range, from, to, resolutionMinutes (0 raw, 1, 60, 1440), resolution (raw, minute, hour, day), instance, instances, rowsRead, series: [{metric, points: [{start, average, min, max, samples, p95}]}]}`; `range` is 1h, 24h, 7d, 30d, 90d or 1y (also 15m, 6h); the resolution follows the range ([OBSERVABILITY.md](OBSERVABILITY.md#time-ranges-and-resolution)); `metric` is repeatable: `host.cpu.percent`, `process.cpu.percent`, `host.cpu.frequency_mhz`, `host.memory.used_percent`, `host.memory.used_bytes`, `host.memory.cached_bytes`, `host.swap.used_bytes`, `process.memory.working_set_bytes`, `process.memory.private_bytes`, `process.memory.gc_heap_bytes`, `gpu.utilization_percent`, `gpu.memory.used_bytes`, `gpu.temperature_celsius`, `disk.free_bytes`, `disk.read_bytes_per_second`, `disk.write_bytes_per_second`, `disk.active_percent`, `network.receive_bytes_per_second`, `network.send_bytes_per_second`, `network.errors_per_second`, `sensors.temperature_max_celsius`, `process.threads`, `process.handles`, `indexing.active_runs`, `indexing.db_write_rows_per_second`, `indexing.db_write_bytes_per_second` (recorded only while something is written), `container.memory.used_bytes`, `container.cpu.usage_cores` |
| `GET /api/v1/admin/monitoring/requests?channel=api&range=&groupBy=&projectId=&userId=&apiKeyId=&clientId=&authMethod=&instance=&operation=&transport=&maxGroups=` | `RequestAnalytics` `{channels, range, from, to, resolutionMinutes, groupBy, totals, statusCodes, groups: [{key, stats}], series: [{start, requests, failures, rateLimited, authFailures, averageMs, p95Ms}], distinctCallers, warnings, truncated}`; `stats` = `{requests, requestsPerSecond, failures, errorRatePercent, timeouts, timeoutRatePercent, cancellations, rateLimited, authFailures, averageMs, p50Ms, p95Ms, p99Ms, maxMs, requestBytes, responseBytes, averageResponseBytes, estimatedTokens}`; `channel` (repeatable) = `api`, `mcp-http`, `mcp`, `oauth`; `groupBy` = `operation`, `status`, `statusClass`, `channel`, `transport`, `user`, `apiKey`, `client`, `clientLabel`, `caller`, `project`, `authMethod`, `instance` |
| `GET /api/v1/admin/monitoring/requests/export?format=csv` (or `json`, plus the filters above) | Aggregated groups as CSV (formula-safe) or the `RequestAnalytics` JSON |
| `GET /api/v1/admin/monitoring/mcp?range=&groupBy=&projectId=&userId=&apiKeyId=&clientId=&transport=` | `McpAnalytics` `{tools (RequestAnalytics of tool calls), endpoint (stats of /mcp requests incl. auth failures and rate limits), byTransport, byClient, byClientLabel (untrusted), byUser, byProject, activeStdioSessions, activeHttpClients}` |
| `GET /api/v1/admin/monitoring/indexing?history=10` | `[ProjectIndexingAnalytics]` of every project |
| `GET /api/v1/admin/monitoring/search-quality?days=7` (or `from=&to=`) | `{periodDays, searches, failures, zeroResults, zeroResultPercent, lowConfidence, lowConfidencePercent, degraded, latencyByMode, latencyByChannel, days, rollupDays (whole days read from the daily rollups; the figures are the same as from the events), topZeroResultQueries (only with query text recording), queryTextRecorded, freshness, referenceQueries}` |
| `GET/POST /api/v1/admin/monitoring/reference-queries`, `GET/DELETE /api/v1/admin/monitoring/reference-queries/{id}` | Reference queries (`{"query": "orders table", "expectedPath": "docs/orders.md", "projectId": "shop", "mode": "hybrid"}`; at most 200; audited) |
| `POST /api/v1/admin/monitoring/reference-queries/evaluate` | `{queries, evaluated, hitAt1Percent, hitAt3Percent, hitAt10Percent, meanReciprocalRank, averageLatencyMs, items: [{id, query, projectId, expectedPath, mode, lastEvaluatedAt, lastRank, lastLatencyMs}]}` |
| `GET /api/v1/admin/monitoring/models?check=false` | `{profiles: [{profileId, displayName, provider, model, modelKey, dimensions, enabled, isDefault, projects, available, availabilityMessage, chunks, embeddedChunks, pendingChunks, reindexRequired, embeddingsPerSecond, queryAverageMs, queryP95Ms, queries, modelFilesBytes}], inactiveModelVectors, processWorkingSetBytes, embeddingParallelism, embeddingAcceleration, modelsDirectoryBytes, note}` |
| `GET /api/v1/admin/monitoring/budgets` | `{deploymentMode, items: [{category, name, value, unit, configuredBy, description}], indexingThrottleWaits, processWorkingSetBytes, processCpuPercent, notes}` |
| `GET /api/v1/admin/monitoring/diagnostics-package?format=zip` | `zip` (default: `diagnostics.json`, `recent-errors.csv`, `indexing-runs.csv`, `README.txt`), `html` (a self-contained report) or `pdf` (the same report), labels in the UI language (the culture cookie `.AspNetCore.Culture` of `/culture/set`; without it English); identical redaction in every format; audited as `diagnostics.exported` |
| `GET /api/v1/admin/monitoring/storage` | `{databaseProvider, measuredAt, items: [{key, rowsPerDay, bytesPerRow, retentionDays, measured, settingsUrl, rows}]}`: storage estimate per kind of history (`resource.minute|hour|day`, `requests.minute|hour|day`, `usage`, `indexRuns`, `notifications`, `audit`, `chat.usage`, `chat.conversations`) |
| `POST /api/v1/admin/monitoring/alerts/evaluate` | Evaluates the alert thresholds now; `NotificationList` (409 when monitoring is disabled) |
| `POST /api/v1/admin/monitoring/retention/run` | Applies the monitoring retention now: `{minuteBuckets, hourlyBuckets, requestMinuteBuckets, requestHourlyBuckets, notifications, indexRuns, queryTexts, dailyBuckets, requestDailyBuckets}` (audited) |

**Observability and logs** (administrators, browser session; [OBSERVABILITY.md](OBSERVABILITY.md#opentelemetry-export)). Header values are
write-only: requests may set them, responses only list their names. Every change, test, export, e-mail and deletion is audited.

| Endpoint | Response |
|---|---|
| `GET /api/v1/admin/observability` | `{settings, export {active, inactiveReason, endpoint, protocol, source, headerCount, metrics, traces, logs, exportIntervalSeconds, activeSince, lastSuccessAt, lastErrorAt, lastError}, logs (LogStoreStatus), savedInDashboard, environmentEndpoint, defaultLogFolder}` |
| `PUT /api/v1/admin/observability` | Body `{settings, headers}` (`headers`: `null` keeps, `""` removes, `name=value` pairs replace); applied at once; 400 with field errors |
| `POST /api/v1/admin/observability/test` | Body `{settings, headers}`: `{success, endpoint, protocol, signals: [{signal, success, error}], milliseconds}` |
| `GET /api/v1/admin/logs?stream=app&text=&minLevel=&from=&to=&category=&traceId=&requestId=&userId=&projectId=&channel=&cursor=&pageSize=100` | `{entries: [{timestamp, level, category, message, exception, eventId, eventName, traceId, spanId, requestId, userId, projectId, channel, scope, action, actor, target, success, ipAddress, hash, previousHash, file, line}], next, truncated, scannedLines}`, newest first; `stream` = `app` or `security` |
| `GET /api/v1/admin/logs/newer?after=` (plus the filters) | `{entries, latest}` (live tail) |
| `GET /api/v1/admin/logs/status`, `GET /api/v1/admin/logs/folder-check?folder=` | Store state; `{folder, writable, problem, freeBytes}` |
| `GET /api/v1/admin/logs/export?format=jsonl` (or `csv`, plus the filters) | JSON Lines or CSV download (audited as `logs.exported`) |
| `GET /api/v1/admin/logs/files?stream=app&from=2026-11-01&to=2026-11-22` | ZIP of the whole files (audited as `logs.downloaded`) |
| `POST /api/v1/admin/logs/email` | Body `{to, query}` or `{to, filesStream, filesFrom, filesTo}`: `{sent, error, attachmentBytes}` (at most 10 MB; audited as `logs.emailed`) |
| `POST /api/v1/admin/logs/delete` | Body `{stream, olderThan, confirmation: "DELETE"}`: `{stream, files, entries, firstDay, lastDay, lastDeletedHash}` (audited as `logs.deleted` / `logs.security-deleted`) |
| `GET /api/v1/admin/logs/security/verify` | `{entries, breaks, anchorHash, intact}` |

## Notifications

Browser session only (API keys and OAuth tokens never); changes need `X-Requested-With: ContextIndex`. Channels, event types, permissions
and security: [NOTIFICATIONS.md](NOTIFICATIONS.md). Secrets are **write-only**: requests may set them (`null` keeps, `""` removes), responses
only say whether they are set; webhook URLs are never returned (only `display`: scheme, host and port).

**Administrators** (`/api/v1/admin/notifications`; the role is re-checked on every request):

| Endpoint | Response |
|---|---|
| `GET /api/v1/admin/notifications` | `NotificationAdminView` `{settings {enabled, publicBaseUrl, email {enabled, host, port, security (none, starttls, tls), userName, fromAddress, fromName}, telegram {enabled, botUsername}, webhooks {allowInternalTargets, allowHttp, allowPersonalWebhooks, timeoutSeconds}, delivery {dedupWindowMinutes, maxPerRecipientPerHour, maxAttempts, retentionDays}, channels {inapp/email/telegram/webhook: {allowUsers, minSeverity}}, types {typeId: {administratorsOnly, mandatory, channels}}}, hasSmtpPassword, hasTelegramToken, configuredBaseUrl, types [{id, group, typicalSeverity, administratorsOnly, administratorsOnlyByDefault, mandatory, defaultChannels, catalogDefaultChannels, scope}], webhooks [WebhookView], pendingDeliveries, failedDeliveries24h}` |
| `PUT /api/v1/admin/notifications/settings` | body `{settings, smtpPassword?, telegramBotToken?}` → `NotificationAdminView` (validated: 400 with field keys such as `email.host`; audited as `notifications.settings-updated` / `notifications.secret-stored` without values) |
| `POST /api/v1/admin/notifications/test/email` | body `{to?}` → `NotificationTestResult` `{success, error, deliveryId, detail}` (default recipient: the caller's own address) |
| `POST /api/v1/admin/notifications/test/telegram` | body `{to?}` (chat id) → `NotificationTestResult` (`getMe` first; without a chat only the bot is checked, `detail` = `@bot`) |
| `GET/POST /api/v1/admin/notifications/webhooks` | `[WebhookView]` / body `WebhookRequest` `{name, url, format (generic, teams, slack, discord), secretHeaderName, secretHeaderValue, signingKey, eventTypes ([] = all), minSeverity, language, enabled}` → 201 `WebhookView` `{id, name, display, format, secretHeaderName, hasSecretHeader, hasSigningKey, eventTypes, minSeverity, language, enabled, personal, createdAt, lastSuccessAt, lastFailureAt, lastError}`; 400 when the URL is not https (unless allowed), has user info, or resolves to an internal address (unless allowed) |
| `GET/PUT/DELETE /api/v1/admin/notifications/webhooks/{id}` | `WebhookView` / `WebhookView` (`url: null` keeps the stored URL) / 204 |
| `POST /api/v1/admin/notifications/webhooks/{id}/test` | `NotificationTestResult` |
| `GET /api/v1/admin/notifications/deliveries?status=&channel=&type=&userId=&limit=100&before=` | `DeliveryPage` `{items [{id, eventId, eventType, severity, channel, userId, userName, target, title, status (pending, sending, retrying, sent, failed, suppressed), attempts, lastError, createdAt, updatedAt, sentAt, nextAttemptAt, culture}], nextBeforeId, statusCounts (24 h)}` |
| `POST /api/v1/admin/notifications/deliveries/{id}/retry` | `DeliveryView` (failed, suppressed or retrying rows; audited) |
| `GET /api/v1/admin/notifications/telegram` | `[{userId, userName, chatId, verifiedAt, verifiedBy}]` |
| `PUT /api/v1/admin/notifications/users/{userId}/telegram` | body `{chatId}` (`null` removes) → 204 (audited) |

**Every signed-in user, for themselves only** (`/api/v1/account/notifications`):

| Endpoint | Response |
|---|---|
| `GET /api/v1/account/notifications` | `MyNotificationsView` `{userId, email, isAdministrator, telegram {available, botUsername, connected, chatId, verifiedAt, verifiedBy, codeExpiresAt}, personalWebhooksAllowed, webhook, quietHoursStart, quietHoursEnd, timeZoneId, language, channels [{channel, allowed, configured, hasTarget, minSeverity}], types [{type, group, typicalSeverity, scope, cells [{channel, subscribed, default, lock (mandatory, channel-not-allowed)}]}]}` - only the types the caller may receive |
| `PUT /api/v1/account/notifications/preferences` | body `[{type, channel, enabled}]` → `MyNotificationsView`; 403 for types reserved for administrators, 400 for unknown types, unavailable channels or turning off a mandatory channel |
| `DELETE /api/v1/account/notifications/preferences` | back to the defaults → `MyNotificationsView` |
| `PUT /api/v1/account/notifications/settings` | body `{quietHoursStart, quietHoursEnd (minutes after midnight), timeZoneId, language}` → `MyNotificationsView` |
| `POST /api/v1/account/notifications/telegram/code` | `{code, botUsername, link, expiresAt}` (one-time code, 15 minutes) |
| `POST /api/v1/account/notifications/telegram/verify` | `{view, error}` (looks for the code among the bot's recent messages now) |
| `DELETE /api/v1/account/notifications/telegram` | `MyNotificationsView` |
| `PUT/DELETE /api/v1/account/notifications/webhook` | personal webhook (`WebhookRequest`; 403 unless personal webhooks are allowed) → `MyNotificationsView` |
| `POST /api/v1/account/notifications/test` | body `{channel}` → `NotificationTestResult` (to the caller's own target) |

Personal in-app messages appear in `GET /api/v1/monitoring/notifications` for their recipient only (`personal: true`, `link`).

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
