# Contributing

1. Install the .NET 10 SDK and Git. Optional: Node.js (Playwright browser tests), PostgreSQL with pgvector, Docker.
2. `dotnet tool restore && dotnet build ContextIndex.sln` (warnings are errors).
3. Run the tests: `dotnet test tests/ContextIndex.UnitTests`, `dotnet test tests/ContextIndex.IntegrationTests`,
   `dotnet test tests/ContextIndex.Web.Tests` — or `scripts/verify.ps1` / `scripts/verify.sh`.
4. Database changes: add EF Core migrations for **both** providers:
   `dotnet ef migrations add <Name> --project src/ContextIndex.Infrastructure.Sqlite --startup-project src/ContextIndex.Infrastructure.Sqlite --context ContextIndexDbContext --output-dir Migrations`
   and the same for `src/ContextIndex.Infrastructure.PostgreSql`. Knowledge-table changes are provider-specific SQL inside migrations.
5. Analyzer changes: bump the analyzer `Version` so existing documents are re-analyzed, keep entity keys stable, and add tests with
   exact line numbers and certainty.

Guidelines: keep modules decoupled (Core has no dependencies; modules depend on Core ports; infrastructure implements them),
never write to indexed sources, never present inferred relationships as verified, keep MCP tools read-only and token-efficient.
