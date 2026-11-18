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
| `search_knowledge` | hybrid/keyword/semantic search with excerpts and line citations | `query`, `projectIds`, `mode`, `page`, `pageSize` (≤50), `documentKinds`, `branch`, `pathPrefix`, `includeLinkedProjects`, `approvedOnly` |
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
