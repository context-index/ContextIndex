# Contributing

1. Install the .NET 10 SDK and Git. Optional: Node.js (Playwright browser tests), PostgreSQL with pgvector, Docker.
2. `dotnet tool restore && dotnet build ContextIndex.sln` (warnings are errors).
3. Run the tests: `dotnet test tests/ContextIndex.UnitTests`, `dotnet test tests/ContextIndex.IntegrationTests`,
   `dotnet test tests/ContextIndex.Web.Tests` — or `scripts/verify.ps1` / `scripts/verify.sh`.
   Optional suites (skipped, with the reason, when the variable is not set):
   - `CONTEXTINDEX_TEST_POSTGRES` — a PostgreSQL connection string (user with CREATEDB, pgvector installable). Each test
     creates and drops its own database. Runs the PostgreSQL store tests and the full pipeline (`EndToEndIndexingTests`,
     `CrossProjectImpactTests` and concurrent indexing/search) on PostgreSQL in addition to SQLite.
   Test layout: `ContextIndex.UnitTests` holds the analyzer tests and must not reference EF Core (the C# analyzer tests
   rely on EF Core types being unresolvable), so fast tests of the modules (search fusion, hierarchy, graph, file filter,
   retry policy, database bootstrap, settings validation, entity keys/resolution) live in
   `ContextIndex.IntegrationTests/Modules`. MCP, Git fixture, indexing coordinator, report, plugin isolation, OpenAPI and
   relevance tests are in the folders of the same name.
   - `CONTEXTINDEX_TEST_MODEL_DIR` — a folder with `model.onnx` + `tokenizer.json` (e.g. multilingual-e5-small) for the
     real embedding model tests.
4. Database changes: add EF Core migrations for **both** providers:
   `dotnet ef migrations add <Name> --project src/ContextIndex.Infrastructure.Sqlite --startup-project src/ContextIndex.Infrastructure.Sqlite --context ContextIndexDbContext --output-dir Migrations`
   and the same for `src/ContextIndex.Infrastructure.PostgreSql`. Knowledge-table changes are provider-specific SQL inside migrations.
5. Analyzer changes: bump the analyzer `Version` so existing documents are re-analyzed, keep entity keys stable, and add tests with
   exact line numbers and certainty.

Guidelines: keep modules decoupled (Core has no dependencies; modules depend on Core ports; infrastructure implements them),
never write to indexed sources, never present inferred relationships as verified, keep MCP tools read-only and token-efficient.
