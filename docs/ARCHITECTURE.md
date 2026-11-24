# Architecture

ContextIndex is a **modular monolith** following Clean Architecture: a dependency-free domain/plugin SDK, application
modules with clear boundaries, provider-specific infrastructure and thin hosts. Modules call each other directly and
communicate through in-process domain events, so the system deploys as one process but can be split later.

Every project targets **.NET 11** (`net11.0`, `Directory.Build.props`; SDK pinned by `global.json`). The plugin SDK, the licensing
helpers and the publisher tool also build for `net10.0` so that plugins targeting .NET 10 still compile
([PLUGIN-SDK.md](PLUGIN-SDK.md#target-frameworks)).

```
src/
  ContextIndex.Plugins.Sdk          Plugin contracts (analyzers, diagram parsers, connectors, embeddings), analysis model, manifest, SemVer
  ContextIndex.Core                 Domain model, ports, product version (forwards the plugin contracts to the SDK)
  ContextIndex.Analyzers            Built-in analyzers: Markdown, text, HTML/SVG, Mermaid, SQL, C# (Roslyn), Dart, generic code (25+ languages), configuration
  ContextIndex.Modules.Projects     Projects, source folders, links (validation, audit, events)
  ContextIndex.Modules.Indexing     Pipeline, change detection, analyzer host, linker, embeddings, scheduler/queue
  ContextIndex.Modules.Knowledge    Search, documents, hierarchy, graph traversal, impact analysis, tables, graph explorer (GRAPH.md)
  ContextIndex.Modules.Identity     Users, roles, project permissions, API keys, access scopes, audit, setup
  ContextIndex.Modules.Reports      Usage metrics, statistics, HTML/PDF reports
  ContextIndex.Modules.Monitoring   Resource monitor, request/MCP analytics, indexing logs, quality, alerts (OBSERVABILITY.md)
  ContextIndex.Modules.Chat         AI chat: conversations, RAG pipeline (retrieval via search, citations), shared model runtime, catalog (CHAT.md)
  ContextIndex.Modules.Notifications  Notifications: event catalog, subscriptions and permissions, outbox dispatcher, e-mail/Telegram/webhook/in-app (NOTIFICATIONS.md)
  ContextIndex.Infrastructure       EF Core context, settings, events, Git, connectors, embedding providers, plugins
  ContextIndex.Infrastructure.Sqlite      SQLite knowledge store (FTS5, SIMD vectors) + migrations
  ContextIndex.Infrastructure.PostgreSql  PostgreSQL knowledge store (tsvector, pgvector HNSW) + migrations
  ContextIndex.Infrastructure.LlamaCpp    Local GGUF chat models (llama.cpp via LLamaSharp), loaded lazily by the web host
  ContextIndex.Api                  Versioned HTTP API (minimal APIs)
  ContextIndex.Mcp                  Read-only MCP tools (stdio + Streamable HTTP)
  ContextIndex.Web                  Host: Blazor UI, API, remote MCP, auth, background indexing
  ContextIndex.Cli                  Host: stdio MCP, headless indexing, administration
  ContextIndex.AppHost              Optional .NET Aspire orchestration
```

## Data flow

1. **Sources** — a *connector* lists files of a folder: Git working tree (`git ls-files`, honors `.gitignore`, flags uncommitted
   files), Git ref / remote mirror (reads committed blobs, never the working tree) or plain file system (`.gitignore` parsed).
2. **Change detection** — Git blob ids or size/mtime skip unchanged files; content SHA-256 confirms; deleted files are removed
   only after a complete scan; renames are detected by content hash (embeddings are reused).
3. **Analysis** — applicable analyzers run in isolation (timeouts, circuit breaker); fenced code blocks and HTML blocks are routed to
   fragment analyzers (SQL, Mermaid, HTML). Corpus analyzers (Roslyn) re-run over a folder when any of its files changed.
   Each analyzer reports entities, relations (with certainty), sections and chunks with exact line ranges. Languages with a
   Tree-sitter grammar (TypeScript, Python, Java, Go, Rust, C/C++, ...) are handled by the `tree-sitter` analyzer and their calls across
   files by the `tree-sitter-calls` corpus analyzer, the other languages (Kotlin, Swift, PowerShell, ...) by the structural `code`
   analyzer, which is also the Tree-sitter analyzer's fallback, and configuration formats by the `config` analyzer; the supported languages and the depth of each are listed in [ANALYZERS.md](ANALYZERS.md).
   The C# corpus analyzer is incremental (`IIncrementalCorpusAnalyzer`): it still compiles every file of the folder, but after a
   change it extracts facts again only for the changed files and the files that name a changed declaration. It compares the
   previous and current *declaration surface* (signatures, attributes, field initializers; no bodies, comments or whitespace):
   a body-only edit re-analyzes just the edited file; a renamed, retyped or removed member also re-analyzes every file that
   mentions its name (so callers lose or move their call relations). Changes whose effect cannot be traced by name — base
   types, operators/indexers/delegates, global usings, members bound by language patterns (`GetEnumerator`, `Deconstruct`,
   query operators, ...), header changes of types other types derive from — and changes reaching more than half of the files
   trigger a full analysis. EF Core facts (entities, `ToTable`/`[Table]` mappings) are kept per file in the analyzer state
   (`kn_meta`, key `corpus-state:<analyzer>:<folder>`); when they change, the declaring files and all DbContexts are re-analyzed.
   The state is cleared while facts are written and when an analysis fails, so an interrupted run is followed by a full
   analysis; a full rebuild ignores it. Trade-off: the name-based selection is a conservative approximation that is
   cross-checked against full analyses in tests, not a proof; a full rebuild re-derives everything. Diagnostics of files that
   are not re-analyzed are not reported again.
4. **Storage** — a document, its chunks, sections and facts are replaced atomically. Facts are scoped by origin
   (`file`, `corpus:<analyzer>`, `linker:mentions`).
5. **Linking** — relation targets are resolved per project and linked projects: exact key → unique name (`name`) →
   `ambiguous` / `unresolved` / `external`. Potential relationships (text mentions, diagram labels) are added as *inferred*.
6. **Embeddings** — missing vectors are computed per (model, text hash); different models never share a vector space.
   The local ONNX provider infers each text unpadded (batch size 1) with single-threaded operators and runs one text per
   physical core concurrently on a shared session; vectors therefore do not depend on which texts share a call and are
   reproducible. Concurrent callers (a search query during indexing) do not wait for each other.
7. **Retrieval** — keyword (FTS5/tsvector) and semantic (exact SIMD scan on SQLite, pgvector on PostgreSQL) results are fused with
   reciprocal-rank fusion, grouped per document and paged. When a query names a symbol that a source file among the results
   defines (file name or indexed entity), hits in test files (`tests/`, `*Tests.cs`, `*_test.go`, `test_*.py`, `*.spec.ts`, ...)
   lose a mild, configurable share of their score (*Settings → Search defaults → Test file penalty*, default 10 %, 0 = off) so the
   definition ranks above its tests; queries about tests are not affected. Graph queries traverse resolved relations with certainty
   filters.

## Knowledge model

- **Entity keys** are normalized and stable per project, e.g. `table:sales.orders`, `column:sales.orders.customerid`,
  `type:myapp.orders.orderservice`, `method:myapp.orders.orderservice.save(order)`, `endpoint:get /api/orders/{id}`,
  `document:docs/orders.md`, `section:docs/orders.md#l12`. Name-only references use `any:<name>`.
- **Certainty** (`verified` < `documented` < `inferred` < `unknown`) is attached to every entity definition and relation and is
  never upgraded. DDL in a `.sql` file of a code folder is *verified*; DDL in documentation is *documented*.
- **Default retrieval** includes verified and documented facts; inferred facts require `includeInferred=true` and are labeled.
- **Provenance**: project, source folder, path, line(s), Git branch/commit and whether the file had uncommitted changes.

## Persistence

A **management database** (SQLite or PostgreSQL) holds projects, users, OpenIddict OAuth data, permissions, API keys, runs,
diagnostics, audit, usage, settings, the database connector profile, the per-project database assignments and storage jobs (EF Core
migrations). **Project knowledge** lives in one database per project — a managed SQLite file or a PostgreSQL database provisioned
through the single PostgreSQL connector — or, for existing installations and in compatibility mode, in the shared knowledge tables of
the management database. The modules see one `IKnowledgeIndexReader`/`IKnowledgeIndexWriter`: the `KnowledgeStoreRouter` routes
project calls to the project's active database, id calls by the storage slot encoded in the id, and fans multi-project reads out with
bounded concurrency (rankings of different engines are merged by rank). Project databases are opened lazily and closed when idle
(`KnowledgeStorePool`). Details: [DATABASE.md](DATABASE.md). SQLite uses WAL and one in-process writer per file; different projects
index in parallel (two runs by default).

## Hosts and background work

The web host also runs the notification dispatcher (durable outbox `ci_notification_deliveries`, retries with backoff; [NOTIFICATIONS.md](NOTIFICATIONS.md)). The web host runs the indexing coordinator (durable queue persisted as runs, coalescing, interval scheduler, debounced file-system
watchers, startup recovery of interrupted runs), the usage-metrics flusher and daily retention maintenance. The CLI and stdio
MCP server compose the same modules without background scheduling.

The interactive UI (Blazor Server) never runs service work on a circuit's dispatcher, which handles the circuit's events, renders
and navigations one at a time: Microsoft.Data.Sqlite and EF Core on SQLite run "async" commands synchronously, and ONNX loads and
infers synchronously, so a slow query there would hold back every click of that user. Pages call services through
`AppComponentBase.QueryAsync`/`ExecuteAsync` (per-user operation limit) or `WithServicesAsync`/`InBackgroundAsync`, which run the work
on the thread pool (`CircuitWork`) and stop waiting for it when the page is left; results are assigned after the await, on the
dispatcher. The global search of the top bar (`ContextIndex.Web.QuickSearch`, [design system](design-system.md#global-search)) runs its
database groups the same way with one cancellation token per keystroke, so a superseded query stops at once (`sqlite3_interrupt`).
