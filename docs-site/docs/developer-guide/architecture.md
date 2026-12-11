---
title: "Architecture"
description: "The modular monolith: the projects and their dependencies, storage routing, the indexing pipeline, search and graph, the chat runtime, MCP, the HTTP API and the plugin host."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

ContextIndex is a **modular monolith** in the style of Clean Architecture: a dependency-free plugin SDK and domain core, application
modules with clear boundaries, provider-specific infrastructure and thin hosts. Modules call each other directly and communicate through
in-process domain events, so the product deploys as one process but could be split later.

This page is the map for a new developer. The screens are described in the [user guide](../user-guide/index.md), the settings in
[Administration](../administration/index.md); this page explains how the parts fit together and where the code is.

## The projects {#the-projects}

Every application project targets **.NET 11** (`net11.0`, `Directory.Build.props`; SDK pinned by `global.json`). The plugin SDK, the
licensing helpers, the plugin developer tool and the sample plugins also build for `net10.0`, so that plugins for the previous .NET
still compile.

| Project | Layer | Responsibility |
|---|---|---|
| `ContextIndex.Plugins.Sdk` | Contracts | Plugin contracts (analyzers, diagram parsers, source connectors, embedding providers, model placement), the analysis model, the manifest, SemVer. No dependencies. |
| `ContextIndex.Plugins.Licensing` | Contracts | Helpers for licensed plugins (license files, signatures, clock-rollback protection). |
| `ContextIndex.Core` | Domain | Domain model, ports (interfaces such as `IKnowledgeIndexReader`), domain events, product version (`ProductInfo`), the changelog parser. Forwards the plugin contracts to the SDK. |
| `ContextIndex.Analyzers` | Domain | The built-in analyzers: Markdown, text, HTML/SVG, Mermaid, SQL, C# (Roslyn), Dart, the Tree-sitter analyzer and its call graph, the structural code analyzer, configuration and build manifests ([Analyzers and languages](./analyzers.md)). |
| `ContextIndex.Modules.Projects` | Module | Projects, source folders, project links: validation, audit, events. |
| `ContextIndex.Modules.Indexing` | Module | The indexing pipeline, change detection, the analyzer registry, the linker, embeddings, the coordinator (queue and scheduler). |
| `ContextIndex.Modules.Knowledge` | Module | Search, documents, hierarchy, graph traversal, impact analysis, tables, the graph explorer. |
| `ContextIndex.Modules.Identity` | Module | Users, roles, project permissions, API keys, access scopes, audit, first-run setup. |
| `ContextIndex.Modules.Reports` | Module | Usage metrics, statistics, HTML and PDF reports. |
| `ContextIndex.Modules.Monitoring` | Module | Resource monitor, request and MCP analytics, indexing logs, search quality, alerts, rollups. |
| `ContextIndex.Modules.Chat` | Module | AI chat: conversations, the RAG pipeline, project tools, web search, the shared model runtime, the model catalog. |
| `ContextIndex.Modules.Notifications` | Module | Event catalog, subscriptions and permissions, the outbox dispatcher, e-mail, Telegram, webhook and in-app channels. |
| `ContextIndex.Modules.ClientSync` | Module | Client agent: devices, enrollment codes, personal projects, client sources and sync sessions (schema), the client agent policy and the administrator notice. |
| `ContextIndex.Infrastructure` | Infrastructure | The EF Core context and the management database, settings, the event publisher, Git, connectors, embedding providers, the plugin runtime, storage routing, the chat endpoint backends, updates, usage statistics. |
| `ContextIndex.Infrastructure.Sqlite` | Infrastructure | SQLite: the knowledge store (FTS5, in-process SIMD vector search) and the EF Core migrations of the SQLite provider. |
| `ContextIndex.Infrastructure.PostgreSql` | Infrastructure | PostgreSQL: the knowledge store (`tsvector`, pgvector HNSW), the server connector and the EF Core migrations of the PostgreSQL provider. |
| `ContextIndex.Infrastructure.LlamaCpp` | Infrastructure | Local GGUF chat models with llama.cpp through LLamaSharp; the native runtime is loaded on the first generation, never at startup. |
| `ContextIndex.Api` | Host part | The versioned HTTP API (minimal APIs) and its OpenAPI document ([HTTP API](../http-api/index.md)). |
| `ContextIndex.Mcp` | Host part | The read-only MCP tools (`KnowledgeTools`), used by both transports ([MCP](../mcp/index.md)). |
| `ContextIndex.Web` | Host | Blazor Server UI, the API, the remote MCP endpoint, authentication, background work. |
| `ContextIndex.Cli` | Host | The command-line tool: the stdio MCP server, headless indexing, administration ([CLI reference](../cli/index.md)). |
| `ContextIndex.AppHost` | Host | Optional .NET Aspire orchestration ([Run from Visual Studio](./visual-studio#contextindexapphost-net-aspire)). |

### Project dependencies {#project-dependencies}

The arrows are `ProjectReference`s. Modules depend only on Core and on modules below them; infrastructure implements the ports and
composes the modules; hosts only compose infrastructure.

```mermaid
flowchart TD
    Web[ContextIndex.Web] --> Api[ContextIndex.Api]
    Web --> Mcp[ContextIndex.Mcp]
    Web --> Llama[Infrastructure.LlamaCpp]
    Web --> Sqlite[Infrastructure.Sqlite]
    Web --> Pg[Infrastructure.PostgreSql]
    Web --> Analyzers[ContextIndex.Analyzers]
    Cli[ContextIndex.Cli] --> Mcp
    Cli --> Sqlite
    Cli --> Pg
    Cli --> Analyzers
    Api --> Infra[ContextIndex.Infrastructure]
    Mcp --> Infra
    Sqlite --> Infra
    Pg --> Infra
    Llama --> Chat
    Infra --> Projects[Modules.Projects]
    Infra --> Indexing[Modules.Indexing]
    Infra --> Knowledge[Modules.Knowledge]
    Infra --> Identity[Modules.Identity]
    Infra --> Reports[Modules.Reports]
    Infra --> Monitoring[Modules.Monitoring]
    Infra --> Chat[Modules.Chat]
    Infra --> Notifications[Modules.Notifications]
    Infra --> ClientSync[Modules.ClientSync]
    Infra --> Licensing[Plugins.Licensing]
    Chat --> Knowledge
    Knowledge --> Indexing
    Monitoring --> Knowledge
    Monitoring --> Reports
    Reports --> Indexing
    Notifications --> Identity
    Indexing --> Projects
    Identity --> Projects
    ClientSync --> Projects
    Projects --> Core[ContextIndex.Core]
    Analyzers --> Core
    Core --> Sdk[ContextIndex.Plugins.Sdk]
    Licensing --> Sdk
```

Rules that keep it this way (also in [Contributing](./contributing.md#code-guidelines)):

- Core has no dependencies besides the SDK; modules depend on Core ports; infrastructure implements them.
- `ContextIndex.UnitTests` holds the analyzer tests and must not reference EF Core: the C# analyzer tests rely on EF Core types being
  unresolvable ([Tests](./testing.md#the-four-suites)).
- Indexed sources are never written: only ContextIndex's own databases change.

## Hosts and composition {#hosts-and-composition}

All three hosts call the same composition root, `AddContextIndex` (`src/ContextIndex.Infrastructure/DependencyInjection.cs`), with a
host kind (`ContextIndexHostKind`):

| Host kind | Process | What it composes |
|---|---|---|
| `Web` | `ContextIndex.Web` | Everything, plus the background services (below). |
| `Cli` | `contextindex <command>` | The modules in-process, **without** background scheduling: `contextindex index` runs the pipeline directly. |
| `McpStdio` | `contextindex mcp` | Read-only retrieval. The local MCP server never creates or upgrades a schema ([Database migrations](./database-migrations.md#who-applies-migrations)). |

### Background work in the web host {#background-work-in-the-web-host}

Only the web host runs hosted services:

| Service | Purpose |
|---|---|
| `IndexingCoordinator` | Durable indexing queue (persisted as runs), coalescing, the interval scheduler, debounced file-system watchers, recovery of interrupted runs at startup. Runs two indexing runs at the same time by default (`ContextIndex:Monitoring:Budgets:MaxConcurrentIndexingRuns`, at most 16): projects have their own databases, so different projects index in parallel. |
| `StorageJobRunner` | Moving a project to another database and reindexing jobs. |
| `DatabaseConnectorHealthMonitor`, `FirstRunConnectorImport` | Health of the saved PostgreSQL connection; import of a connection given at first-run setup. |
| `NotificationDispatcher` | The durable outbox `ci_notification_deliveries` with retries and backoff. |
| `ResourceMonitor`, `AlertEvaluator`, `MetricRollupService`, `TelemetryFlushService` | System resources, alerts, metric rollups and request/MCP telemetry. |
| `UsageFlushService`, `UsageStatisticsBackgroundService` | Usage metrics; the anonymous usage statistics. |
| `ChatRuntimeMaintenanceService`, `ModelEventFlushService` | Energy saving and maintenance of loaded chat models; the model event log. |
| `UpdateCheckBackgroundService` | The optional update check. |
| `MaintenanceService` | Daily retention maintenance. |
| `PluginAuditFlushService`, `ServiceLifecycleNotifier` | Plugin events recorded before the database was ready; service start and stop notifications. |

### Domain events {#domain-events}

`ContextIndex.Core.Events` defines the in-process events (`IndexRunQueued`, `IndexRunStarted`, `IndexRunProgressed`,
`IndexRunCompleted`, `ProjectChanged`, `SettingsChanged`, `ModelInstalled`) and the publisher `IDomainEventPublisher`. Handlers
implement `IDomainEventHandler<TEvent>` and are registered in the module's `Add…Module` method; handler failures are logged and never
reach the publisher. For example, the indexing coordinator handles `ProjectChanged` and `SettingsChanged` to reschedule projects.

### Blazor Server and the circuit dispatcher {#blazor-server-and-the-circuit-dispatcher}

The interactive UI is Blazor Server. A circuit's dispatcher handles its events, renders and navigations one at a time, and
Microsoft.Data.Sqlite, EF Core on SQLite and ONNX inference run "async" work synchronously, so a slow query on the dispatcher would hold
back every click of that user. Therefore pages never run service work on the dispatcher:

- Pages derive from `AppComponentBase` and call services through `QueryAsync` / `ExecuteAsync` (with a per-user operation limit) or
  `WithServicesAsync` / `InBackgroundAsync`. They run the work on the thread pool (`CircuitWork`) and stop waiting for it when the page
  is left; results are assigned after the `await`, back on the dispatcher.
- The global search of the top bar (`ContextIndex.Web.QuickSearch`) runs its groups the same way with one cancellation token per
  keystroke, so a superseded query stops at once (on SQLite through `sqlite3_interrupt`).

## Storage: one management database, one database per project {#storage}

A **management database** (SQLite or PostgreSQL, one per installation) holds users, roles, permissions, API keys, OAuth data
(OpenIddict), projects, source folders, project links, indexing runs, diagnostics, audit, usage, settings, plugin approvals, the
database connector profile, the per-project database assignments and storage jobs. Its schema is versioned by EF Core migrations
([Database migrations](./database-migrations.md)).

**Project knowledge** (documents, chunks, sections, entities, relations, vectors) lives in one database per project: a managed SQLite
file in `<data>/projects`, or a PostgreSQL database provisioned through the single saved PostgreSQL connection. Projects created
before per-project databases, and installations in compatibility mode (`ContextIndex:Storage:AllowSharedStorage`), use the shared
knowledge tables (`kn_*`) of the management database. The knowledge tables have their own schema version (`kn_meta.schema_version`).

```mermaid
flowchart LR
    Modules["Modules<br/>(search, graph, chat, MCP, API)"] -->|IKnowledgeIndexReader / Writer| Router[KnowledgeStoreRouter]
    Router -->|project id: active database| Pool[KnowledgeStorePool]
    Router -->|id: storage slot| Pool
    Pool --> S1[("SQLite file<br/>data/projects/docs-8f4c1c76.db")]
    Pool --> P1[("PostgreSQL database<br/>ci_orders_3f2a9c1b07")]
    Pool --> Shared[("Shared kn_* tables<br/>in the management database")]
```

- **`KnowledgeStoreRouter`** is the one logical store the modules see (`IKnowledgeIndexReader` / `IKnowledgeIndexWriter`). Project
  calls go to the project's **active** database; id calls are routed by the storage slot encoded in the id; multi-project reads fan out
  to the databases of the projects with bounded concurrency. Rows are only ever returned from a project's active database, so stale
  copies left in another database are hidden.
- **Merging rankings.** Lists whose scores are comparable (the same full-text engine, or cosine similarity of the same embedding model)
  are merged by score; keyword lists of several databases of one engine are first re-scored with corpus-wide statistics (corpus-wide
  IDF, re-normalized chunk lengths). Both engines compute FTS5's BM25 on the same tokens (knowledge schema version 2), so SQLite and
  PostgreSQL keyword lists rank alike; lists of different scales (keyword against semantic, different embedding models) are fused by
  rank (reciprocal-rank fusion). Failing or slow databases are reported per project (`failedProjects`) and skipped.
- **`KnowledgeStorePool`** opens project databases lazily (the schema is checked once per process), shares them between callers,
  closes them after `ContextIndex:Storage:IdleCloseMinutes` (default 10) without use and closes the least recently used ones beyond
  `ContextIndex:Storage:MaxOpenDatabases` (default 64). Closing releases pooled connections, caches and the SQLite in-memory vector snapshots; a database is never closed
  while it is leased. For PostgreSQL the idle connections of idle databases are closed beyond the connection budget.
- **Knowledge ids** carry the database's slot in the high bits: `id = slot × 2^40 + local id`. The shared tables are slot 0 (ids of
  older installations do not change), dedicated databases use slots 1–8191, and ids stay below 2^53 (exact in JavaScript and JSON).
  After a project moves to another database its ids change; paths and entity keys do not, so clients cite `project/source/path:lines` or
  entity keys (`KnowledgeIds.cs`).
- **SQLite** uses WAL, `busy_timeout`, memory-mapped reads and one in-process writer per file, so different projects index in parallel.
  **PostgreSQL** uses a `tsvector` with FTS5's tokens (`kn_chunks.search_vector`, written by `PostgresFullText`, GIN index) ranked with
  FTS5's BM25, and pgvector with an HNSW index per embedding model
  ([Keyword search on PostgreSQL](../administration/database.mdx#keyword-search-on-postgresql)).

Choosing between them, the connection, provisioning and moving projects are administration topics:
[Database](../administration/database.mdx) and [Database connections](../administration/database-connections.mdx).

## The indexing pipeline {#the-indexing-pipeline}

`IndexingPipeline` (`ContextIndex.Modules.Indexing/Pipeline`) turns the files of a project's source folders into knowledge. A
per-project lease (`ProjectIndexLease`) makes sure a project is indexed by one run at a time, also across the web host and the CLI.

```mermaid
flowchart LR
    A[Connector<br/>lists files] --> B[Change detection<br/>blob id, size and mtime, SHA-256]
    B --> C[Analyzers<br/>content, fragment, corpus]
    C --> D[Storage<br/>atomic replace per document]
    D --> E[Linker<br/>resolve relation targets]
    E --> F[Embeddings<br/>missing vectors per model]
    F --> G[(Project database)]
```

1. **Sources.** A connector lists the files of a folder: a Git working tree (`git ls-files`, honours `.gitignore`, flags uncommitted
   files, linked worktrees supported), a Git ref or a private mirror of a remote repository (reads committed blobs, never the working
   tree) or the plain file system (`.gitignore` parsed). File selection (`FileSelection/FileFilter.cs`) applies the extension lists, the
   exclusions and the secret-file rules.
2. **Change detection.** Git blob ids or size and modification time skip unchanged files; a content SHA-256 confirms a change. Deleted
   files are removed only after a complete scan; renames are detected by content hash (their embeddings are reused).
3. **Analysis.** The applicable analyzers run isolated, with timeouts and a circuit breaker. Fenced code blocks and HTML blocks in
   documentation are routed to fragment analyzers (SQL, Mermaid, HTML). Corpus analyzers (C# with Roslyn, build manifests) see a whole
   folder. Each analyzer reports entities, relations with their certainty, sections and chunks with exact line ranges. Languages with a
   Tree-sitter grammar (TypeScript, Python, Java, Go, Rust, C/C++, ...) are handled by the `tree-sitter` analyzer and their calls across
   files by the `tree-sitter-calls` corpus analyzer; the other languages (Kotlin, Swift, PowerShell, ...) by the structural `code`
   analyzer, which is also the Tree-sitter analyzer's fallback, and configuration formats by the `config` analyzer. The analyzer
   version is part of every document's fingerprint, so a new analyzer version re-analyzes its files. Details:
   [Analyzers and languages](./analyzers.md).
4. **Storage.** A document with its chunks, sections and facts is replaced atomically. Facts are scoped by origin (`file`,
   `corpus:<analyzer>`, `linker:mentions`).
5. **Linking** (`KnowledgeLinker`, `EntityResolver`). Relation targets are resolved within the project and its linked projects: exact
   key, then unique name (`resolution: name`), otherwise `ambiguous`, `unresolved` or `external`. Potential relationships (text mentions,
   diagram labels) are added as *inferred*.
6. **Embeddings** (`EmbeddingIndexer`). Missing vectors are computed per (model, text hash); different models never share a vector
   space, and unchanged text is never embedded again. The built-in ONNX provider infers each text unpadded (batch size 1) with
   single-threaded operators and runs one text per physical core concurrently on a shared session, so vectors do not depend on which
   texts share a call and are reproducible; a search query during indexing does not wait for the indexing batch.

Retries (`RetryPolicy`), cancellation, progress (`IndexProgressTracker`, the `IndexRunProgressed` event) and per-file diagnostics are part
of the pipeline; the indexing CPU budget throttles it (`IIndexingThrottle`).

### The incremental C# corpus analyzer {#the-incremental-c-corpus-analyzer}

The C# corpus analyzer is incremental (`IIncrementalCorpusAnalyzer`). It still compiles every file of the folder, but after a change it
extracts facts again only for the changed files and the files that name a changed declaration:

- It compares the previous and the current **declaration surface** (signatures, attributes, field initializers; no bodies, comments or
  whitespace). A body-only edit re-analyzes just the edited file; a renamed, retyped or removed member also re-analyzes every file that
  mentions its name, so callers lose or move their call relations.
- Changes whose effect cannot be traced by name trigger a full analysis: base types, operators, indexers and delegates, global usings,
  members bound by language patterns (`GetEnumerator`, `Deconstruct`, query operators, …), header changes of types other types derive
  from, and changes reaching more than half of the files.
- EF Core facts (entities, `ToTable` / `[Table]` mappings) are kept per file in the analyzer state (`kn_meta`, key
  `corpus-state:<analyzer>:<folder>`); when they change, the declaring files and all DbContexts are re-analyzed. The state is cleared
  while facts are written and when an analysis fails, so an interrupted run is followed by a full analysis; a full rebuild ignores it.

The name-based selection is a conservative approximation that is cross-checked against full analyses in tests, not a proof; a full
rebuild re-derives everything. Diagnostics of files that are not re-analyzed are not reported again.

## The knowledge model {#the-knowledge-model}

- **Entity keys** are normalized and stable per project: `table:sales.orders`, `column:sales.orders.customerid`,
  `type:myapp.orders.orderservice`, `method:myapp.orders.orderservice.save(order)`, `endpoint:get /api/orders/{id}`,
  `document:docs/orders.md`, `section:docs/orders.md#l12`. Name-only references use `any:<name>`.
- **Certainty** is attached to every entity definition and relation and is never upgraded: `verified` (parser or compiler),
  `documented` (stated in documentation), `inferred` (potential, name-based; only on request), `unknown`. DDL in a `.sql` file of a
  code folder is *verified*; DDL in documentation is *documented*. Default retrieval includes verified and documented facts; inferred
  facts need `includeInferred=true` and are labelled.
- **Provenance**: project, source folder, path, line range, Git branch and commit, and whether the file had uncommitted changes.

## Search and retrieval {#search-and-retrieval}

Keyword search (FTS5 on SQLite, `tsvector` on PostgreSQL) and semantic search (an exact SIMD scan of in-memory vector snapshots on
SQLite, pgvector on PostgreSQL) run per project database. Hybrid mode fuses the two lists with reciprocal-rank fusion. When the query
names a symbol that a source file among the results defines (its file name or an indexed entity), hits in test files lose a mild,
configurable share of their score (*Settings → Search defaults → Test file penalty*, default 10 %, 0 = off), so the definition ranks
above its tests; queries about tests are not affected (`TestFiles`, [Definitions before their tests](../user-guide/search.mdx#definitions-before-tests)).
Results are grouped per document and paged; across projects the router merges the per-database rankings as described [above](#storage). Graph
queries (dependencies, impact analysis, entity relationships) traverse resolved relations with certainty filters, breadth first, with
depth and node limits.

### The graph explorer {#the-graph-explorer}

The explorer (`/graph` in the UI, `/api/v1/graph/explorer/…`, the MCP tools `get_architecture_map`, `get_file_dependencies` and
`get_cross_project_map`) is built only from indexed, source-backed facts. Its views are described in the user guide
([Graph explorer](../user-guide/graph-explorer.mdx)); the internals:

- **Node ids** are project-qualified and stable: `e:{project}|{entity key}` (entities), `f:{project}/{source}/{path}` (files), `d:…`
  (directories), `s:…` (source folders), `m:…` (modules), `p:{project}` (projects). Entities of different projects are never merged,
  not even when they share a key. A relationship leaves a project only when the linker resolved it through a configured project link;
  relations resolved across projects **by name only** are reported as inferred, and endpoints with exactly the same key in two projects
  connected by a *depends on* link appear as an inferred `implemented_by` edge (resolution `link-key`).
- **Architecture roles** carry a `roleCertainty`: *verified* when a compiler-resolved base type proves the role (`BackgroundService`,
  `IHostedService`, `DbContext`, `ControllerBase`, SignalR `Hub`) or the type exposes an endpoint, *documented* for kinds declared in
  documentation, *inferred* for naming conventions (`…Service`, `…Repository`, `…Client`, `Program`, `main`). Module boundaries are
  top-level folders (inferred).
- **Authorization.** Every requested project is authorized individually and read from its own database; relations into projects the
  caller cannot read appear as unresolved references. Failing projects are listed in `failedProjects`; the rest is still returned.
- **Bounds.** `depth`, `maxNodes` (default 150, at most the configured graph node limit) and `maxEdges` (default four per node) are capped
  by the graph limits of the settings; at most 40 nodes are expanded per request. Per request the file graph lists at most 20,000 files and
  analyzes the dependencies of at most 600; every view reads at most 30,000 entity keys and 60,000 relation rows; the architecture map
  keeps at most 400 components per project. When a bound is hit, the result says so (`truncated`, `omittedNodes`, `omittedEdges`,
  `scanLimitReached`, notes).
- **Stateless and cached.** The request carries the complete view state (links are shareable). Cycles are detected on the returned
  graph (strongly connected components, up to 20 listed, edges flagged `inCycle`). Complete results are cached for 90 seconds per
  caller, readable projects, request and knowledge generation; partial results and the cross-project map are not cached.
- **Canvas.** Cytoscape.js (MIT), self-hosted under `wwwroot/lib/cytoscape`, with a deterministic layout. The table view is the
  complete accessible alternative and replaces the canvas below 720 px.

`tests/ContextIndex.IntegrationTests/Performance/GraphExplorerPerformanceTests.cs` checks every view against a synthetic project of
4,000 files (4,000 classes, 20,000 methods, 40,000 calls).

## The chat runtime {#the-chat-runtime}

The optional AI chat (off by default) lives in `ContextIndex.Modules.Chat`. The user-facing behaviour is in
[AI chat](../user-guide/ai-chat.mdx) and [Local AI models](../user-guide/local-ai-models).

```mermaid
flowchart LR
    Q[Question] --> Scope[Scope and model<br/>permissions re-checked]
    Scope --> Ev[EvidenceRetriever<br/>hybrid search, P1 ...]
    Scope --> Tools[Project tools<br/>D1, D2 ...]
    Scope --> Web[Web search<br/>W1 ..., optional]
    Ev --> Prompt[PromptBuilder]
    Tools --> Prompt
    Web --> Prompt
    Prompt --> Rt[ChatModelRuntime<br/>slots, queues, residency]
    Rt --> L[LlamaCppChatBackend]
    Rt --> O[Ollama and OpenAI-compatible<br/>endpoint backends]
    Rt --> Att[AnswerAttribution<br/>citations validated]
```

- **RAG pipeline** (`Rag/`): `QuestionAnalyzer` (language, retrieval query, identifiers), `EvidenceRetriever` (hybrid search over the
  projects' own databases with a bounded relationship expansion, at most two passages per document, balanced across projects),
  `SecretRedactor`, `MemoryNotes`, `ReplyLanguage`, `PromptBuilder` (sources are untrusted data: each is wrapped in a `<source …>`
  element whose closing tag carries a random per-request nonce) and `AnswerAttribution` (every citation marker is validated against
  the sources given to the model; unknown ids are flagged as unverified).
- **Project tools** (`Tools/`): read-only tools the model may call, authorized per project and call; the project structure and the
  release notes are tools too. The model cannot run code, commands or queries, open links or change files.
- **`ChatModelRuntime`** (`Runtime/`) is the one shared runtime of the process. It keeps state per model: parallel generations per model
  and a server-wide limit, a queue per model, several resident models within a memory budget, automatic loading, unloading of the least
  recently used idle model when allowed, energy saving, load progress and the model event log. Before every load the placement is
  resolved (`ModelPlacementResolver`): the pinned GPU or the CPU, otherwise the automatic choice; a `model-placement` plugin may plan a
  layer split or several replicas.
- **Backends** implement `IChatBackend`: `LlamaCppChatBackend` (`ContextIndex.Infrastructure.LlamaCpp`, GGUF files in-process, CPU or
  llama.cpp's Vulkan backend, a GPU self-test per device) and the endpoint backends `OllamaChatBackend` and
  `OpenAiCompatibleChatBackend` (`ContextIndex.Infrastructure/Chat`). The LLamaSharp assembly and the native library are loaded on the
  first generation of an enabled chat, never at startup.
- **Background answers** (`Background/ChatAnswerManager`): answers keep generating when the page is left and are recovered after a
  restart (`ChatAnswerRecovery`). Streaming goes to the page over SignalR and to the API as server-sent events.

Only signed-in browser sessions and, over the HTTP API, API keys with the `write` or `admin` scope can chat (read-only keys and OAuth tokens cannot), conversations are private to their owner, and every
question re-checks the project permissions.

## MCP {#mcp}

`ContextIndex.Mcp` contains the tools (`KnowledgeTools`, every tool read-only), the server instructions and the telemetry
(`McpTelemetry`). Both transports use the same tool class:

| Transport | Host | Access |
|---|---|---|
| stdio | `contextindex mcp` (`AddContextIndexMcpStdio`) | The local reader: the index on this machine, read-only, never changes the schema. |
| Streamable HTTP | `/mcp` in the web host | API keys or OAuth access tokens; the caller's project permissions apply. |

The tools, their parameters and results: [Tool reference](../mcp/tools.md); connecting clients: [Connect a coding agent](../mcp/connect-a-client.md).

## The HTTP API {#the-http-api}

`ContextIndex.Api` maps the versioned API under `/api/v1` as minimal APIs (`ApiEndpoints.cs` and one file per area), validates
parameters, answers errors as problem details (`ApiProblems.cs`) and describes itself as an OpenAPI document (`/openapi/v1.json`, the
localized reference at `/api/docs`). Authentication (session cookie, API key, OAuth bearer token) and the CSRF rule are handled by the web
host (`src/ContextIndex.Web/Security`). See [HTTP API](../http-api/index.md).

## The plugin host {#the-plugin-host}

Plugins are disabled by default. The host side lives in `ContextIndex.Infrastructure/Plugins`:

| Type | Role |
|---|---|
| `PluginPackageScanner` | Discovers packages and reads their metadata; no plugin code runs. |
| `PluginApproval`, `PluginApprovalBootstrap`, `PluginTrustStore` | Approval by the SHA-256 of the whole package (configuration or *Administration → Plugins*), trusted publisher keys and signatures. |
| `PluginLoader` | Loads an approved plugin from verified bytes into its own load context (not collectible: a replaced version stays in memory until a restart). |
| `PluginRuntime` | Owns the loaded plugins. Analyzer contributions (content, corpus and fragment analyzers, diagram parsers) are published to the `AnalyzerRegistry` as immutable snapshots and can be activated and deactivated at runtime; source connectors and embedding providers become dependency-injection services at startup, so plugins that contribute them take effect after a restart. |
| `PluginPackageInstaller`, `PluginLicenseService`, `PluginAdministrationService` | Installing, updating and removing packages, licenses of licensed plugins, the administration API. |
| `PluginPlacementStrategySource` | Model-placement strategies of active plugins for the chat runtime. |

ContextIndex only accepts plugins signed by ContextIndex. An administrator reviews the requested permissions and approves the installation or update before the plugin runs.

## Notifications for developers {#notifications-for-developers}

Raise an event through `INotificationPublisher` (`ContextIndex.Core.Notifications`). New event types are added to
`NotificationEventTypes`, `NotificationCatalog` and the `NtfType_` / `NtfTitle_` / `NtfBody_` resources in all nine languages
([Localization](./localization.md)). Publishing never throws.

The AI model runtime uses `IAiModelNotifications` (registered in every host; a no-op outside the web host):

| Method | Event type |
|---|---|
| `ModelLoadedAsync(model, device)` | `ai.model.loaded` |
| `ModelUnloadedAsync(model, reason?)` | `ai.model.unloaded` |
| `ModelLoadFailedAsync(model, reason)` | `ai.model.load_failed` |
| `OutOfMemoryAsync(model, device, requiredBytes?, availableBytes?)` | `ai.model.out_of_memory` |
| `EnergySaveUnloadAsync(model, idle)` | `ai.model.energy_save_unload` |
| `DownloadFinishedAsync(model, bytes, userId?)` | `ai.model.download_finished` |
| `DownloadFailedAsync(model, reason, userId?)` | `ai.model.download_failed` |
| `InstanceLoadedAsync`, `InstanceUnloadedAsync`, `InstanceLoadFailedAsync`, `InstanceEnergySaveUnloadAsync` | the same types, per model instance |

- The instance-aware methods put the model's instance id into `NotificationEvent.Data` (`model`, `instance`). The core has one instance per
  model (`0`); replicas of a placement plugin add "(instance N)" to the text and are deduplicated per instance.
- Pass model ids or display names, device names and short reasons without file paths, prompts or secrets; texts are cut to one line of
  120 characters. The deduplication key is type + model, so a model that fails repeatedly is reported once per window.
- The runtime sends its notifications in the background: a slow or failing notification never delays or fails a load, an unload or an
  answer. Endpoint models (Ollama, OpenAI-compatible) hold no memory on the server and are not notified.

The channels, permissions and delivery settings are administration topics: [Notifications](../administration/notifications.mdx).

## Related pages {#related-pages}

- [Analyzers and languages](./analyzers.md)
- [Database migrations](./database-migrations.md)
- [Tests](./testing.md)
- [Run from Visual Studio](./visual-studio)
- [MCP tool reference](../mcp/tools.md) and [HTTP API](../http-api/index.md)
