# ContextIndex architecture and next modules

The intended architecture is a local-first, cross-platform, provider-agnostic modular monolith with Clean Architecture boundaries. The baseline consists of:

- `ContextIndex.Domain`: immutable documents, chunks, entities, relations, result types.
- `ContextIndex.Application`: contracts and source parsers; indexing orchestration.
- `ContextIndex.Infrastructure`: SQLite storage with FTS5, filesystem project registry, local account security.
- `ContextIndex.Web`: management HTTP endpoints, authenticated browser UI, background indexing coordinator.
- `ContextIndex.Mcp`: local stdio read-only MCP starter.
- `ContextIndex.Cli`: command-line indexing and administrator setup.
- `ContextIndex.Tests`: executable smoke/assertion harness requiring the .NET SDK.

## Source-of-truth boundaries

Original Markdown, TXT and source-code files are always read, never modified. Project/folder registry and cached knowledge are application-owned data in the `data` directory. Each folder has its own stable ID; indexed paths use `<project>/<folder>/<relative-file>` to avoid collisions across multiple roots. Reindexing uses content hashes to skip unchanged files. The project registry is atomically replaced after updates.

The service binds to `127.0.0.1:5184` by default. Docker Compose publishes only to `127.0.0.1:5184` on the host and supports optional `:ro` source-folder mounts. No remote users should use the application until TLS, network and access controls have been reviewed.

## Release blockers

1. Actual `dotnet restore`, `dotnet build`, .NET test execution and end-to-end API security verification.
2. EF/database migration strategy and independently tested PostgreSQL + pgvector implementation.
3. Complete SQLite vector index (e.g. sqlite-vec), local multilingual embedding inference and true hybrid search.
4. Structured cross-file knowledge graph, reliable SQL schema extractor, Roslyn C# semantic extractor, Dart analyzer, Mermaid and HTML diagram interpreters.
5. Git branches, worktrees, commit provenance, isolated branch indexes and controlled cross-project expansion.
6. Comprehensive MCP tool schemas, citations and authenticated central MCP server.
7. Detailed statistics, PDF report export, background-job progress and deletion reconciliation.
8. Role-based and project-based authorization, OpenID Connect/OpenIddict integration and audited deployment security.
9. Plugin loader, complete localization, tested Aspire AppHost, reproducible Docker builds and F5 acceptance tests.

None of these remaining capabilities should be represented as delivered or production verified.
