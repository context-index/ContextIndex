# Model Context Protocol (MCP)

ContextIndex exposes the same read-only tools over two transports:

| Transport | Endpoint | Authentication | Use |
|---|---|---|---|
| stdio | `contextindex mcp` (CLI) | local process (reads the local data directory) | a developer's own machine |
| Streamable HTTP | `http(s)://<host>/mcp` | API key: `Authorization: Bearer cix_...` (or `X-Api-Key`) | shared/central servers |

No tool can modify sources, documentation, Git history or configuration. Results are limited to the projects the caller can read.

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

**Cursor / other clients:** command `contextindex`, args `["mcp"]`, or URL + header as above. Set
`ContextIndex__DataDirectory` in the server's environment if the index lives in a non-default folder.

## Tools

| Tool | Purpose | Key arguments |
|---|---|---|
| `search_knowledge` | hybrid/keyword/semantic search with excerpts and line citations | `query`, `projectIds`, `mode`, `page`, `pageSize` (≤50), `documentKinds`, `branch`, `pathPrefix`, `includeLinkedProjects`, `approvedOnly`, `committedOnly` |
| `get_document` | full text with line paging | `documentId` or `projectId`+`path`, `startLine`, `endLine`, `maxLines`, `includeOutline` |
| `get_document_hierarchy` | numbered documentation tree with missing/ambiguous parents | `projectId`, `documentId`, `numberingPrefix`, `maxDepth`, `maxNodes` |
| `get_table_details` | columns, keys, indexes, triggers, usages, documentation | `table`, `projectIds`, `includeInferred` |
| `find_entities` | find tables, classes, methods, endpoints, features … | `name`, `kinds`, `exact`, `page` |
| `get_entity_relationships` | definitions + direct relationships with certainty and evidence | `entity`, `includeInferred`, `limit` |
| `trace_dependencies` | multi-level downstream/upstream traversal with cycles and completeness | `entity`, `direction`, `depth`, `relationKinds`, `includeInferred`, `includeUnresolved`, `maxNodes` |
| `analyze_impact` | what may be affected by changing an entity, grouped by kind with paths | `entity`, `depth`, `includeInferred`, `maxNodes`, `includeDiagram` |
| `get_impact_diagram` | Mermaid diagram of the relationship graph | `entity`, `direction`, `depth`, `includeInferred` |
| `get_project_information` | projects, folders, Git state, links and statistics | `projectId` (optional) |
| `get_indexing_status` | running/last runs, pending embeddings, recent problems | `projectId` (optional) |

Errors (unknown entity, ambiguous name with candidate keys, missing access, invalid arguments) are returned as tool results with
`isError: true`. Relationship certainty in all results: `verified`, `documented`, `inferred` (only with `includeInferred`).

`search_knowledge` filters match `GET /api/v1/search`: `branch` (documents indexed from that Git branch), `approvedOnly`
(approved/central sources only) and `committedOnly` (exclude documents with uncommitted local changes in Git working trees).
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
