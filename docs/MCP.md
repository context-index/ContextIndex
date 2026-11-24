# Model Context Protocol (MCP)

ContextIndex exposes the same read-only tools over two transports:

| Transport | Endpoint | Authentication | Use |
|---|---|---|---|
| stdio | `contextindex mcp` (CLI) | local process (reads the local data directory) | a developer's own machine |
| Streamable HTTP | `http(s)://<host>/mcp` | OAuth 2.1 access token (`Authorization: Bearer <token>`, see below) or API key (`Authorization: Bearer cix_...` / `X-Api-Key`) | shared/central servers |

No tool can modify sources, documentation, Git history or configuration. Results are limited to the projects the caller can read.

The Streamable HTTP endpoint is stateless: every JSON-RPC message is a `POST`, the server issues no `Mcp-Session-Id` and opens no
server-initiated stream. `GET /mcp` and `DELETE /mcp` (session termination) are therefore answered with `405 Method Not Allowed`,
`Allow: POST` and a problem body, as the MCP specification provides for servers without such a stream or session termination.

## OAuth for remote MCP clients

ContextIndex embeds an OAuth 2.1 authorization server (OpenIddict) following the MCP authorization specification, so MCP clients
can sign users in interactively instead of handling API keys:

1. An unauthenticated request to `/mcp` returns `401` with
   `WWW-Authenticate: Bearer resource_metadata="https://<host>/.well-known/oauth-protected-resource/mcp"`.
2. The protected resource metadata (RFC 9728, also at `/.well-known/oauth-protected-resource`) names the resource
   `https://<host>/mcp`, the authorization server `https://<host>/` and the scope `contextindex.read`.
3. The client reads the authorization server metadata (`/.well-known/oauth-authorization-server` or
   `/.well-known/openid-configuration`) and starts the **authorization code flow with PKCE (S256 only)** at `/connect/authorize`,
   passing `resource=https://<host>/mcp` (RFC 8707). Every client is public, so the metadata lists `none` as the only
   `token_endpoint_auth_methods_supported` and `revocation_endpoint_auth_methods_supported`.
4. The user signs in to ContextIndex (local account or company SSO) and approves the **consent page** (client name, requested
   scopes, read-only notice). The decision is remembered per user and client until revoked.
5. The client redeems the code at `/connect/token` and receives an access token (1 h) and, with `offline_access`, a rotating
   refresh token (14 days). Tokens can be revoked at `/connect/revoke` (RFC 7009).

Access tokens are **read-only** and bound to the MCP resource (audience): they work on `/mcp` and the read endpoints of the HTTP
API, never on management or administration endpoints, and only for the projects the user can read. Every request re-checks the
user: disabling or deleting the account, a password change or an administrator role change invalidates all of the user's tokens.

**Register a client** under *Administration → OAuth clients* (or `POST /api/v1/admin/oauth-clients`, see [API.md](API.md)):
display name, optional client ID, and redirect URIs. Clients are public (no secret). Loopback redirect URIs registered **without a
port** (e.g. `http://127.0.0.1/callback`, `http://localhost/callback`) accept any port, as native/CLI agents use ephemeral ports
(RFC 8252); HTTPS and reverse-domain private-use schemes (`com.example.app:/oauth`) are also allowed.

**Dynamic client registration** (RFC 7591, `POST /connect/register`) is disabled by default. Enable it with
`ContextIndex:RemoteMcp:AllowDynamicClientRegistration=true` for clients that can only self-register; it accepts public clients
with loopback or HTTPS redirect URIs only, is rate limited and audited, and the consent page warns that such clients were not
reviewed by an administrator.

Configure the MCP client with the server URL only (`https://<host>/mcp`); clients that support OAuth discover everything else.
If a client cannot self-register, give it the client ID created by the administrator and a matching loopback redirect URI.
Plain HTTP is accepted only from loopback clients (local mode) or with `ContextIndex:AllowInsecureHttp` behind a TLS proxy.

## Client configuration

**Claude Code**

```bash
claude mcp add contextindex -- dotnet run --project /path/to/ContextIndex/src/ContextIndex.Cli -- mcp
claude mcp add --transport http contextindex https://contextindex.example.org/mcp --header "Authorization: Bearer cix_..."
```

**VS Code** (`.vscode/mcp.json`)

```json
{
  "servers": {
    "contextindex-local": { "type": "stdio", "command": "contextindex", "args": ["mcp"] },
    "contextindex-team": {
      "type": "http", "url": "https://contextindex.example.org/mcp",
      "headers": { "Authorization": "Bearer ${input:contextindexKey}" }
    }
  },
  "inputs": [{ "id": "contextindexKey", "type": "promptString", "password": true, "description": "ContextIndex API key" }]
}
```

For OAuth instead of an API key, omit the header (`claude mcp add --transport http contextindex https://contextindex.example.org/mcp`,
or `"type": "http", "url": ".../mcp"` without `headers` in VS Code); the client then runs the sign-in flow described above.

**Codex CLI** (`~/.codex/config.toml`, or `.codex/config.toml` in a trusted project; the Codex IDE extension reads the same file)

```toml
# Local (stdio): the CLI of the release archive (cli/contextindex[.exe]) or the .NET tool (contextindex on the PATH)
[mcp_servers.contextindex]
command = "contextindex"
args = ["mcp"]

[mcp_servers.contextindex.env]
ContextIndex__DataDirectory = "/home/me/.local/share/contextindex"

# Remote (Streamable HTTP): the API key is read from the environment variable and sent as "Authorization: Bearer <key>"
[mcp_servers.contextindex-team]
url = "https://contextindex.example.org/mcp"
bearer_token_env_var = "CONTEXTINDEX_API_KEY"
```

The same entries with the command line: `codex mcp add contextindex --env ContextIndex__DataDirectory=<data directory> -- contextindex mcp`
and `codex mcp add contextindex-team --url https://contextindex.example.org/mcp --bearer-token-env-var CONTEXTINDEX_API_KEY`.
Set `CONTEXTINDEX_API_KEY` (a `cix_...` key) in the environment that starts Codex; the key itself never goes into `config.toml`.
Windows paths can be written as TOML literal strings in single quotes (`command = 'C:\ContextIndex\cli\contextindex.exe'`), which is
what the *Integrations & MCP* page and `codex mcp add` produce. Codex waits 10 seconds for a stdio server to start by default; on a slow
machine add `startup_timeout_sec = 30` to the local entry.

**Cursor / other clients:** command `contextindex`, args `["mcp"]`, or URL + header as above. Set
`ContextIndex__DataDirectory` in the server's environment if the index lives in a non-default folder.

**Copy-ready presets.** *Integrations & MCP* (`/developers`) generates these configurations for the running installation: the CLI
installed with the web host (next to it, or `cli/contextindex[.exe]` beside `web/` in the release archive; otherwise `contextindex`
on the PATH, as the .NET tool and the container image provide it, with a note on the page), its data directory and its MCP endpoint,
for Claude Code, Codex CLI, any JSON-configured client and a source checkout (local), and for Claude Code, Codex CLI, VS Code and Cursor
(remote).

## Tools

| Tool | Purpose | Key arguments |
|---|---|---|
| `search_knowledge` | hybrid/keyword/semantic search with excerpts and line citations in one, several (`projectIds`) or all readable projects, also when they use different databases (SQLite, PostgreSQL); every result names `projectId`, `projectName`, `storage`, `source`, `path`, lines and `citation`; `failedProjects`/`partial` report projects whose database could not be searched | `query`, `projectIds`, `mode`, `page`, `pageSize` (≤50), `documentKinds`, `branch`, `pathPrefix`, `includeLinkedProjects`, `approvedOnly`, `committedOnly`, `collapseDuplicates` |
| `get_document` | full text with line paging | `documentId` or `projectId`+`path`, `startLine`, `endLine`, `maxLines`, `includeOutline` |
| `get_document_hierarchy` | numbered documentation tree with missing/ambiguous parents | `projectId`, `documentId`, `numberingPrefix`, `maxDepth`, `maxNodes` |
| `get_table_details` | columns, keys, indexes, triggers, usages, documentation | `table`, `projectIds`, `includeInferred`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` |
| `find_entities` | find tables, classes, methods, endpoints, features … | `name`, `kinds`, `exact`, `page`, `branch`, `approvedOnly`, `committedOnly` |
| `get_entity_relationships` | definitions + direct relationships with certainty and evidence | `entity`, `includeInferred`, `limit`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` |
| `trace_dependencies` | multi-level downstream/upstream traversal with cycles and completeness | `entity`, `direction`, `depth`, `relationKinds`, `includeInferred`, `includeUnresolved`, `maxNodes`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` |
| `analyze_impact` | what may be affected by changing an entity, grouped by kind with paths | `entity`, `depth`, `includeInferred`, `maxNodes`, `includeDiagram`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` |
| `get_impact_diagram` | Mermaid diagram of the relationship graph | `entity`, `direction`, `depth`, `includeInferred`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` |
| `get_architecture_map` | components (applications, modules, services, workers, API controllers with endpoints, entry points, data access, database objects, features) grouped by project and module, with roles (`roleCertainty`: verified/documented/inferred) and aggregated communication (`crossBoundary`) — see [GRAPH.md](GRAPH.md) | `projectIds`, `expand`, `maxNodes`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` |
| `get_file_dependencies` | files a file depends on (imports, references, calls, inheritance, mappings, doc links), database objects it uses, files and linked projects that depend on it; edges aggregate relations with count and evidence | `projectId`, `path`, `direction`, `maxNodes`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` |
| `get_cross_project_map` | readable projects (each in its own database), configured project links and relations resolved across them; with `focusProjectId` entity by entity (never merged by name) | `projectIds`, `focusProjectId`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` |
| `get_project_information` | projects, source folders, Git state, links and statistics; with `projectId` also `subProjects` (count, names, types and ecosystems of the sub-projects found in build manifests, and a hint to `get_project_structure`). Source folders are not sub-projects. | `projectId` (optional) |
| `get_project_structure` | how a project is organized: sub-projects from build manifests (.NET solution projects, npm/pnpm/yarn workspace packages, Dart/Flutter packages, Go modules, Cargo crates, Maven/Gradle modules, Python packages) with type (`web`, `worker`, `console`, `desktop`, `app`, `apphost`, `library`, `test`), frameworks, SDK, path, manifest and line, indexed files (by kind), `dependsOn`/`usedBy`, package count (packages with versions on request); project-to-project `dependencies`; `entryPoints` (verified from the manifest, or inferred from a `main` function / `Program` class); `testProjects`; `solutions` (solutions and workspaces with their members as `folder/name`); a `folderTree` with indexed files per kind; the configured `sourceFolders` (paths only for managers); `notes` (no manifests indexed, projects outside the index, truncation). Bounded: at most 10 projects, `maxNodes` sub-projects and folders per project, 50,000 files counted. See [ANALYZERS.md](ANALYZERS.md#build-manifests-and-project-structure). | `projectId` (id or name; optional = every readable project), `depth` (folder tree, default 2, 0–4), `includePackages` (default false), `maxNodes` (default 200, ≤1000) |
| `get_indexing_status` | running/last runs, pending embeddings, recent problems | `projectId` (optional) |

Errors (unknown entity, ambiguous name with candidate keys, missing access, invalid arguments) are returned as tool results with
`isError: true`. These expected errors are logged at Information without a stack trace and counted in the MCP analytics as failed
calls with the status the HTTP API uses for the same error (400, 401, 403, 404 or 409); only unexpected server errors are logged at
Error with the stack trace (status 500, generic message to the client).

**Which tool for structure questions.** "Does X have sub-projects?", "which projects are in the solution?", "what are the modules or
layers?", "what depends on Y?" and "how is X organized?" are answered by `get_project_structure` (compact and token-efficient); the
tool descriptions and the server instructions say so, because `get_project_information` lists the *source folders configured in
ContextIndex*, which are not the project's sub-projects. `get_architecture_map` shows the same sub-projects as `module` components in a
graph together with services, controllers and data access; `trace_dependencies` / `analyze_impact` on `module:{name}` follow
`depends_on` between sub-projects. Authorization is the same as for every other tool: only readable projects; an unreadable project
is reported as not found.

**Certainty.** Every entity definition and relationship carries one of four values:

| Certainty | Meaning | Included by default |
|---|---|---|
| `verified` | proven by a parser/compiler from a source artifact (DDL constraint, resolved Roslyn symbol) | yes |
| `documented` | explicitly stated by documentation (structured tables, diagrams, front matter, documented DDL, links) | yes |
| `inferred` | derived heuristically (name matches, text mentions, naming conventions) — a potential relationship only | no: `includeInferred=true` or `minimumCertainty=inferred` |
| `unknown` | the target or nature could not be determined (unresolved or ambiguous references) | no: shown as unresolved references (`includeUnresolved` on `trace_dependencies`, notes and `unresolvedEdges` elsewhere; `get_entity_relationships` lists them with `includeInferred`) |

By default the graph tools (`get_entity_relationships`, `trace_dependencies`, `analyze_impact`, `get_impact_diagram`,
`get_table_details`) use **verified and documented** facts; inferred ones only on request. To restrict a result to facts
proven from source code or DDL, pass `minimumCertainty=verified` (documented relationships are then excluded and counted in the
completeness notes). `minimumCertainty` overrides `includeInferred` when both are given; each result states the certainties it
used in `includedCertainty`.

**Local vs approved knowledge.** `search_knowledge` filters match `GET /api/v1/search`: `branch` (documents indexed from that Git
branch), `approvedOnly` (approved/central sources only) and `committedOnly` (exclude documents with uncommitted local changes in
Git working trees). The graph, entity and table tools accept the same three filters and apply them to the **evidence documents**
of each fact: entities and relationships are stored once per document they were found in, and a fact counts when at least one of
its evidence documents passes. Mixed evidence — e.g. a relationship found in a committed file and in an uncommitted copy — therefore
passes `committedOnly` through the committed file, and only the passing evidence is returned. Every evidence location
(`evidence`, `location`, `primaryLocation`) carries `scope` (`local` or `approved`), `branch`, `commit` and `uncommitted`.
Results whose evidence is *only* uncommitted are labelled `uncommittedOnly: true` (entities, relationships, graph nodes and
edges), results with only local evidence `localOnly: true`, and impact items reached only through such relationships
`pathUncommitted: true`; a completeness note counts them. Without filters, local and uncommitted facts are included (labelled) so
that a developer sees the effect of their working copy; agents that must rely on reviewed knowledge pass `approvedOnly=true`
and/or `committedOnly=true`.
Paging: `page` (1-based) and `pageSize` (default 10, clamped to the configured maximum, 50 by default); results beyond the
first 1000 are not pageable. Graph tools clamp `depth` and `maxNodes` to the administrator limits (default 8 and 1000),
`get_document` returns at most 2000 lines per call and reports `truncated`/`nextStartLine`.

## Testing

`tests/ContextIndex.IntegrationTests/Mcp` drives both transports with the official MCP C# SDK client: Streamable HTTP
against the web host (API key via `X-Api-Key` and `Authorization: Bearer`) and stdio against the built `contextindex mcp`
process. The tests cover `tools/list` (annotations and input schemas), a call of every tool on the indexed
`examples/shop-system` corpus, error results, pagination, limit clamping, project-scoped keys and HTTP 401.

## Changes from the prototype

The prototype's hand-written stdio server (before v1) used different tool names and arguments:

| Prototype | Current |
|---|---|
| `trace_relations` (`entityId`; direct, documented candidate relations) | `get_entity_relationships` (direct relationships with certainty and evidence) or `trace_dependencies` (multi-level traversal) |
| `get_index_statistics` (per-project counts) | `get_project_information` (projects with document/entity/relationship/embedding statistics) and `get_indexing_status` (runs, pending embeddings, problems) |
| `allProjects=true` on `search_knowledge` (required unless `projectId` was set) | omit `projectIds` — every project the caller can read is searched |
| `projectId` (single) on `search_knowledge` / `find_entities`, related projects appended automatically | `projectIds` (array); linked projects only with `includeLinkedProjects=true` |
| `includeCandidates` on `analyze_impact` / `get_impact_diagram` | `includeInferred` (relationship certainty `inferred`) |
| `entityId` (`<project>:table:<name>`) | `entity` — an entity key (`table:sales.orders`) or a name; restrict projects with `projectIds` |
| `limit` | `pageSize` + `page` (search, `find_entities`), `maxNodes` (graph tools), `limit` (`get_entity_relationships`) |
| `get_document` `id` / `full` | `documentId` or `projectId` + `path`, `startLine` / `endLine` / `maxLines` |
| errors as `{ "error": ... }` with `isError: false` | errors as tool results with `isError: true` |
