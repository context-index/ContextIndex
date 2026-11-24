<h1 align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/brand/contextindex-lockup-horizontal-dark.svg">
    <img src="docs/brand/contextindex-lockup-horizontal-light.svg" alt="ContextIndex" width="376" height="80">
  </picture>
</h1>

<p align="center"><em>Project knowledge, ready for your AI agents.</em></p>

**ContextIndex is a source-available, offline-first knowledge and context engine for software developers and AI coding agents.**
It indexes documentation (Markdown, text, HTML/SVG diagrams, Mermaid), source code (C#, SQL and Dart/Flutter semantically;
TypeScript, JavaScript, Vue, Svelte, Python, Java, Go, Rust, PHP, Ruby, C/C++, Scala, shell, Haskell and Julia with syntax trees and their
calls across files; Kotlin, Swift, PowerShell, Lua and more structurally) and
configuration (YAML, JSON, TOML, INI, Dockerfiles, Makefiles) from any number
of read-only folders and Git repositories, extracts a knowledge graph (applications, features, services, classes, methods,
endpoints, tables, columns, keys, indexes, triggers, procedures and their relationships), and serves precise, source-backed
answers through a web UI, an HTTP API and the **Model Context Protocol (MCP)**.

Instead of reading thousands of files, an agent can ask *"Which applications, services, tables and triggers may be affected if I
change the Orders table?"* and get a grouped answer with dependency paths, certainty and exact file/line citations.

## Highlights

- **Read-only sources.** Original files and repositories are never modified; only ContextIndex's own database changes.
- **Hybrid search** (BM25 keyword + local multilingual embeddings, reciprocal-rank fusion), filters (project, kind, branch, path,
  approved-only), pagination (10 per page, max 50), compact excerpts with line numbers, full-document retrieval.
- **Offline multilingual embeddings** with a built-in ONNX model (multilingual-e5-small, CPU-friendly): German/English
  documentation, queries in many languages incl. French and Italian. Optional Ollama or OpenAI-compatible local servers
  (request format, batching, dimension checks and error handling are tested against a local fake server in
  `tests/ContextIndex.IntegrationTests/Embeddings/HttpEmbeddingProviderTests.cs`; real Ollama/OpenAI-compatible servers are
  not part of the automated tests). Per-project embedding profiles: vectors of different models are never mixed; unchanged
  text is never re-embedded.
- **Language-aware analyzers:** Roslyn semantic model for C#, T-SQL ScriptDom with a generic DDL parser for PostgreSQL/SQLite/MySQL,
  a Dart/Flutter lexer/parser, Markdown (numbered hierarchies, front matter, structured column/relationship tables, links),
  Mermaid (flowchart, ER, sequence, class) and HTML/SVG diagrams (data attributes, Graphviz); a structural analyzer for 25+ further
  languages (declarations with line ranges, imports as graph edges, declaration-aligned chunks) and key-path-aware chunks for
  configuration files; secret files (`.env`, keys, credential files) are never indexed. See [docs/ANALYZERS.md](docs/ANALYZERS.md).
- **Explicit certainty** on every relationship: *verified* (parser/compiler), *documented* (stated in documentation),
  *inferred* (potential, name-based; only on request), *unknown*. Unresolved and ambiguous references are reported, never guessed.
- **Knowledge graph & impact analysis:** downstream/upstream tracing, cross-project resolution via project links, cycle
  detection, deterministic limits, completeness notes and Mermaid diagrams.
- **Documentation hierarchy** from numbered headings (e.g. `1.2.3`) with missing/ambiguous/duplicate parent detection.
- **Git awareness:** working trees and linked worktrees (`.gitignore` honored, uncommitted changes flagged), approved branches
  read directly from Git objects, private mirrors of remote repositories.
- **Incremental indexing:** content hashes, Git blob ids, rename detection, deletions, retries, cancellation, progress,
  scheduled/watch/manual modes, per-file diagnostics.
- **One database per project:** managed SQLite files (default, zero configuration, FTS5 + in-process SIMD vector search) or PostgreSQL +
  pgvector (HNSW) databases provisioned through one PostgreSQL connection; safe migration and reindexing between them, and
  federated search across projects in different databases.
- **Security:** local accounts (ASP.NET Core Identity), first-run setup, optional company SSO (OpenID Connect), roles and
  project permissions, read-only revocable API keys, audit log, rate limiting, hardened headers.
- **Plugins** for analyzers, diagram parsers, source connectors and embedding providers (disabled by default; approved per SHA-256 of the whole package in *Administration → Plugins* or in the configuration; analyzer plugins activate and deactivate without a restart; loaded from verified bytes into their own load context with timeouts and circuit breakers; plugins run with ContextIndex's permissions, so approve only trusted code).
- **Optional AI chat with local models** (off by default): answers grounded in the authorized projects' evidence with validated citations,
  streamed, per-user conversations; curated GGUF catalog (Qwen3, Gemma 3, Phi-4-mini, IBM Granite) with pinned revisions, SHA-256
  verification and license acceptance; runs on the CPU through llama.cpp; optional local Ollama/OpenAI-compatible endpoints. See
  [AI chat](docs/CHAT.md).
- **Blazor UI** (EN/DE, dark mode), HTML/PDF reports, statistics dashboard, OpenAPI + interactive API docs.

## Quick start (Visual Studio, F5)

Prerequisites: **.NET 11 SDK** (11.0.100 or a later 11.0 feature band, pinned by `global.json`; Visual Studio 2026 with the "ASP.NET and web development" workload, VS Code or Rider), Git (optional but recommended).
No Docker, database server, GPU or cloud service is required.

1. Extract the ZIP (or clone) and open `ContextIndex.sln`.
2. `ContextIndex.Web` is the default startup project (launch profile *ContextIndex (local)*). Alternatively pick the
   multi-launch profile **ContextIndex (web, SQLite)** or **ContextIndex (Aspire)** in the toolbar.
3. Press **F5**. The browser opens `http://127.0.0.1:5184`.
4. Complete the **first-run setup** (administrator account, password ≥ 12 characters).
5. Open **Projects → New project**, add one or more documentation/source folders (absolute paths on this machine).
6. Choose the indexing schedule (manual, interval or watch) and click **Index now**.
7. Optional: **Administration → Embedding models → Download** to enable semantic search (≈ 135 MB, one-time, verified by SHA-256).
   Larger local models with better quality (EmbeddingGemma, Qwen3-Embedding, …) are in the same catalog; see
   [docs/EMBEDDINGS.md](docs/EMBEDDINGS.md).
8. Connect your coding agent via MCP (see below). Copy-ready snippets are on the **Developers & MCP** page.

Command line instead of Visual Studio:

```bash
dotnet run --project src/ContextIndex.Web              # web UI + API + remote MCP on http://127.0.0.1:5184
dotnet run --project src/ContextIndex.Cli -- help      # CLI
```

Data (database, models, keys) is stored in `%LOCALAPPDATA%\ContextIndex` (Windows), `~/Library/Application Support/ContextIndex`
(macOS) or `~/.local/share/contextindex` (Linux). Override with `ContextIndex__DataDirectory`.

Built for Windows, Linux and macOS (x64/arm64); verified on Windows x64 and Linux x64 (Ubuntu 26.04). macOS and arm64 are
expected to work but are not yet verified (see [Deployment](docs/DEPLOYMENT.md)).

## Connect an AI coding agent (MCP)

**Local (stdio)** — the agent starts ContextIndex itself and reads the local index:

```jsonc
// .vscode/mcp.json, Claude Code, Cursor, ...
{
  "servers": {
    "contextindex": {
      "command": "dotnet",
      "args": ["run", "--project", "<repo>/src/ContextIndex.Cli", "--", "mcp"]
    }
  }
}
```

(Or publish the CLI once: `dotnet publish src/ContextIndex.Cli -c Release -o <dir>` and use `<dir>/contextindex mcp`.)

From a release, use `cli/contextindex[.exe]` of the archive, or install the CLI as a .NET tool from the release's
`ContextIndex.Cli*.nupkg` files (downloaded into one folder; needs the .NET 11 SDK). Check downloads with the release's
`SHA256SUMS.txt` and its signature first ([Verify a download](docs/VERIFY-DOWNLOAD.md); it also explains the Windows SmartScreen and
macOS Gatekeeper warnings for the unsigned archives):

```bash
dotnet tool install -g ContextIndex.Cli --version <version> --source <folder>   # then: contextindex mcp
dotnet tool update -g ContextIndex.Cli --version <new-version> --source <folder>
```

`--add-source <folder>` also works but queries nuget.org as well; the packages are not published there. Details:
[Deployment](docs/DEPLOYMENT.md#cli-as-a-net-tool). Copy-ready configurations for Claude Code, Codex CLI, VS Code, Cursor and other
clients are on the **Integrations & MCP** page.

**Remote (Streamable HTTP)** — create an API key under **API keys** and connect to `http(s)://<host>/mcp`:

```bash
claude mcp add --transport http contextindex http://127.0.0.1:5184/mcp --header "Authorization: Bearer cix_..."
```

Tools: `search_knowledge`, `get_document`, `get_document_hierarchy`, `get_table_details`, `find_entities`,
`get_entity_relationships`, `trace_dependencies`, `analyze_impact`, `get_impact_diagram`, `get_project_information`,
`get_indexing_status`. All tools are read-only. See [docs/MCP.md](docs/MCP.md).

## Other ways to run

| Mode | Command | Notes |
|---|---|---|
| Direct | `dotnet run --project src/ContextIndex.Web` | SQLite, loopback only |
| CLI | `contextindex index`, `contextindex search ...`, `contextindex mcp` | headless indexing and stdio MCP |
| Docker | `docker compose up --build -d` | SQLite in a volume; mount sources read-only |
| Docker + PostgreSQL | `docker compose -f compose.yaml -f compose.postgres.yaml up --build -d` | pgvector |
| Aspire | start `src/ContextIndex.AppHost` (profile *Aspire (SQLite)*) | dashboard + telemetry; *PostgreSQL* profile needs Docker |

## Documentation

- [Architecture](docs/ARCHITECTURE.md) · [Analyzers & supported languages](docs/ANALYZERS.md) · [Configuration](docs/CONFIGURATION.md) · [Databases, project storage & migrations](docs/DATABASE.md)
- [HTTP API](docs/API.md) (interactive docs at `/api/docs`, OpenAPI at `/openapi/v1.json`) · [MCP](docs/MCP.md) · [AI chat & local models](docs/CHAT.md) · [Notifications](docs/NOTIFICATIONS.md)
- [Plugins](docs/PLUGINS.md) · [Plugin SDK & manifest](docs/PLUGIN-SDK.md) · [Deployment](docs/DEPLOYMENT.md) · [Verify a download](docs/VERIFY-DOWNLOAD.md) · [Security](docs/SECURITY.md) · [Anonymous usage statistics](docs/USAGE-STATISTICS.md) · [Contributing](CONTRIBUTING.md)
- [Versioning](docs/VERSIONING.md) · [Upgrading, rollback & backups](docs/UPGRADING.md) · [Updates](docs/UPDATES.md) · [Releasing](docs/RELEASING.md) · [Changelog](CHANGELOG.md)

## Verify

```bash
pwsh ./scripts/verify.ps1     # Windows (or: powershell -ExecutionPolicy Bypass -File scripts\verify.ps1)
./scripts/verify.sh           # Linux/macOS
```

Optional environment variables enable additional suites: `CONTEXTINDEX_TEST_MODEL_DIR` (folder with `model.onnx` +
`tokenizer.json`), `CONTEXTINDEX_TEST_MODELS_ROOT` (folder with one sub-folder per catalog model id: tokenizer golden ids and
reference vectors of the other catalog models; `CONTEXTINDEX_TEST_COMPARE_MODELS` + `CONTEXTINDEX_TEST_EFCORE_DIR` run the model
comparison of [docs/EMBEDDINGS.md](docs/EMBEDDINGS.md)), `CONTEXTINDEX_TEST_POSTGRES` (PostgreSQL connection string with
pgvector available) and `CONTEXTINDEX_TEST_POSTGRES_ADMIN` (superuser connection string of a password-authenticated PostgreSQL
server for the connector tests; optional `CONTEXTINDEX_TEST_POSTGRES_ROOT_CERT`).

## Support

If ContextIndex saves you time, you can support its development:

- [Buy me a coffee](https://buymeacoffee.com/Husam)

The same link, with a QR code for your phone, is on the *Support ContextIndex* page in the app.

## Contributing

We welcome contributions under our [Contributing Guidelines](CONTRIBUTING.md). ContextIndex Core uses the
[CISAL source-available license](LICENSE.md), not an OSI-approved license. Before externally authored code or
documentation may be incorporated into the official project, the relevant rights holder(s) must accept the reviewed
[Contributor Copyright Assignment Agreement](CONTRIBUTOR_ASSIGNMENT.md) through the project's separately recorded electronic
acceptance workflow. Merely opening a Pull Request or merging it does not by itself transfer copyright.

> [!NOTE]
> External contributions are accepted once the electronic acceptance workflow for the agreement is enabled.

## License

Source-available under the **ContextIndex Source Available License (CISAL) 1.0**: see [LICENSE.md](LICENSE.md). It is **not** an
OSI-approved license. In short: personal, educational, research, nonprofit and internal business use are allowed;
selling ContextIndex, paid hosting and developing plugins require a separate written permission. Third-party components keep their own
licenses: see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

"ContextIndex" and its logos are names and marks of Husam Ebish; see Section 13 of the license.
