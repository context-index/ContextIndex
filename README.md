# ContextIndex

**Status: expanded implementation baseline — not a fully tested or complete release.**

ContextIndex is a planned open-source, local-first knowledge engine for developer documentation and AI coding assistants. The source in this archive includes an early .NET vertical slice and a project administration UI. It has **not** passed a .NET build or application runtime test in the authoring environment because the .NET SDK and Docker are unavailable there.

## Included in source

- .NET solution with Domain, Application, Infrastructure, Web, CLI, MCP, tests and optional Aspire AppHost.
- Read-only project source indexing for `.md`, `.markdown`, `.txt`, `.cs`, `.sql` and `.dart`, with SHA-256 skip-unchanged logic.
- Markdown heading numbering, text chunking, structured Markdown column extraction and preliminary SQL table/trigger/index/reference extraction.
- SQLite WAL, FTS5 and optional local embedding cosine search, documents, chunks, entities and relations with source file/line provenance.
- Multi-project registry with multiple individually named documentation/code folders.
- Configurable indexing mode (manual, approximate immediate, scheduled interval) plus manual indexing and a background worker.
- Local administrator first-run setup, password-based login/logout, API authorization, optional API key, rate limiting, origin protection and response hardening headers.
- Responsive dark web dashboard with project folder settings, indexing preferences, search, stats and developer API page.
- Handcrafted OpenAPI 3.1 document at authenticated `/api/openapi.json`, minimal HTML report, local stdio read-only MCP prototype, CLI.
- Docker Compose and launch settings for Visual Studio.

## Prerequisites

- Visual Studio 2022 with .NET 9 SDK support, or .NET SDK 9+ with compatible roll-forward.
- Initial NuGet access to restore `Microsoft.Data.Sqlite`.
- No Docker, cloud service, external AI API, PostgreSQL or GPU needed for the **implemented lexical baseline**.

## F5 — local Windows / Visual Studio

1. Extract the archive to a directory where you have write access.
2. Open `ContextIndex.sln` in Visual Studio. Select `ContextIndex.Web` as the startup project (a `ContextIndex.slnLaunch` profile is included for supporting Visual Studio versions).
3. Restore NuGet packages; press **F5**. The launch profile points to `http://127.0.0.1:5184`.
4. On the first visit, set an administrator password of at least 12 characters. Subsequent visits require a login.
5. Open **Projects & sources**, create a project, then add one or more **absolute folder paths** for documentation or code. Existing folders must exist on the server computer. Select `documentation` to include only `.md/.markdown/.txt`, or `code`/`mixed` to include supported source files as well.
6. Select **Indexing settings** to choose manual or automatic scheduling. Select **Index now** or **Index all projects**, then use Knowledge search.

**F5 is the target workflow, not yet verified.** Runtime dependencies or C# build issues may still need correction.

## Command line

```sh
dotnet restore ContextIndex.sln
dotnet build ContextIndex.sln
dotnet run --project src/ContextIndex.Tests
dotnet run --project src/ContextIndex.Cli -- index demo ./examples/legacy-docs ./data/contextindex.db
dotnet run --project src/ContextIndex.Web
```

To preconfigure the administrator interactively (e.g., when first-run local access is unavailable):

```sh
dotnet run --project src/ContextIndex.Cli -- setup-admin ./data
```

## Docker Compose

```sh
docker compose up --build -d
docker compose exec -it contextindex dotnet /app/cli/ContextIndex.Cli.dll setup-admin /app/data
```

Edit `compose.yaml` to mount required documentation/code folders under `/sources` with the `:ro` suffix. Enter the **container-side** folder path in the UI. Docker Compose binds the HTTP port to host loopback only. Do not expose Docker's HTTP endpoint directly to other computers. Configure a reviewed TLS reverse proxy for team use.

## MCP

Configure an MCP client to execute `dotnet run --project /absolute/path/src/ContextIndex.Mcp` with `CONTEXTINDEX_DB` set to the same SQLite file as the web application. It currently exposes `search_knowledge`, `get_document`, `find_entities`, `trace_relations`, `analyze_impact`, `get_impact_diagram` and `get_index_statistics` as an **unverified stdio protocol baseline**. Searches require `projectId` or explicit `allProjects=true`. Full MCP compliance and tool coverage remain pending.

## Security notes

- Original files are not modified; source content **is copied** into the local search database. Protect both the source repositories and the `data` folder.
- Local administrator setup is accessible only from the machine's loopback interface. For Docker use the interactive CLI command above to initialize the account.
- Browser session cookies and API keys protect management endpoints, but this is **not yet security-audited production software**. Remote access must use TLS, reverse proxy/network restrictions and subsequent RBAC/OIDC implementation.
- Source-folder paths are host paths; paths are not uploaded from a browser. There is no browser directory-picker because browsers cannot grant arbitrary server filesystem access. Enter or paste the absolute server path.

See [API documentation](docs/API.md), [architecture and backlog](docs/ARCHITECTURE.md), and [verification report](IMPLEMENTATION_STATUS.md).

### Relationship exploration (experimental)

The protected `GET /api/impact?entityId=<project>:table:<name>&depth=2&limit=20` endpoint and stdio MCP tool `analyze_impact` provide **bounded traversal of already indexed evidence**. By default, only confirmed relations are included. Current parser-derived cross-file references are unverified candidates: pass `includeCandidates=true` to see them, labeled as unconfirmed. Lack of results **does not** indicate absence of dependencies. This is not yet full static or runtime impact analysis.

## Extended experimental implementation (current source)

- Optional multilingual embeddings via **local Ollama `/api/embed`** (`CONTEXTINDEX_EMBEDDING_MODEL=bge-m3`); SQLite stores raw vectors and computes cosine similarity locally, merging them with FTS5 via reciprocal-rank fusion. A missing model leaves lexical search available. There is no hosted API dependency.
- Optional **PostgreSQL + pgvector** adapter selected in the admin Settings page or through `CONTEXTINDEX_STORAGE`. The PostgreSQL connection string remains in server environment variables. Switching providers requires restart and a full reindex; provider tests are pending.
- `.gitignore`-aware Git file enumeration, Git branch/commit status API, worktree-aware folder configurations, candidate Mermaid/HTML diagram edge extraction, and heuristic C#/Dart symbols.
- Additional administrator routes: project statistics, database selection, Git inspection and downloadable PDF report; optional external OIDC sign-in with required subject allowlist.
- Added `ContextIndex.AppHost` for optional Aspire orchestration and `compose.postgres.yaml` for Docker with a pgvector-enabled PostgreSQL service.
- `VERIFY_ON_WINDOWS.cmd` provides a one-command build/test gate; use the script *before* accepting this project as F5-ready.

See [configuration](docs/CONFIGURATION.md). **These new features remain uncompiled and unverified on the .NET runtime in the authoring environment**. The original `Included in source` section describes an earlier baseline, not the full feature set in the current archive.


## Phase 5: explicit search modes, document hierarchy, safer API keys

The protected endpoint `GET /api/search?q=...&project=...&mode=hybrid` accepts
`hybrid` (default), `keyword` (never calls the embedding service), and
`semantic` (vector-only, empty when no local model is configured). The
`search_knowledge` stdio MCP tool accepts the same `mode`. Results continue
to be bounded by the 50-hit maximum. The SQLite backend currently performs an
exact linear cosine scan; it is **not** an ANN/sqlite-vec implementation.

`GET /api/hierarchy?project=...` and MCP `get_document_hierarchy` expose a
virtual tree from Markdown heading numbers, with explicit markers for missing
parents and ambiguous duplicate numbers. This is documentation hierarchy,
**not** a verified software dependency graph. The project isolation is strict.

HTTP API keys are now restricted to allowlisted read-only retrieval endpoints.
They **cannot** change indexing/settings, list private source folder paths,
or manage projects. Administrator cookie sessions remain required for changes.
No project-specific RBAC has been implemented.

The browser search panel now lets users choose the search mode; the OpenAPI
specification and API documentation include the new routes.

Run `python scripts/verify_source.py` (with Python 3 and Node.js available)
for supplemental static checks. **This is not a replacement for**
`dotnet restore`, `dotnet build`, the C# test program, and runtime E2E tests.
