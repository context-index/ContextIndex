# Contributing

## Workflow: pull requests into `main`, releases are tags

- **Nobody pushes to `main` directly** — not maintainers, not automation, not Dependabot. Every change (feature, fix, dependency update)
  is a branch (`feature/…`, `fix/…`, `chore/…`, `dependabot/…`) and a pull request into `main`.
- **Before review** the full verification runs on the branch merged with the current `main`: Release build without warnings and the four
  test suites (unit, integration including PostgreSQL, bUnit, end-to-end). While GitHub Actions is not used, this runs locally and the
  results (counts, reruns of known flaky tests, screenshots for UI changes) go into the pull request description.
- **A maintainer approves and merges.** Merges use merge commits (`--no-ff`); the branch is deleted afterwards.
- **Releases are tags on `main`**, never merges of a release branch: first a prerelease `vX.Y.Z-beta.N` on a commit that passed
  verification; once the beta has proven itself, the stable tag `vX.Y.Z` goes on **the same commit** (rebuilt there with the stable
  version) — a stable release never contains a change that was not first shipped and tested as a beta. Both are made by the Release
  pipeline; see [docs/RELEASING.md](docs/RELEASING.md).
- **Hotfixes for a released version** while `main` already has unreleased work: branch `release/X.Y` from the release tag, fix there
  through a pull request, publish a beta `vX.Y.Z+1-beta.1` from that branch and promote it (the pipeline always requires the beta, also
  for hotfixes), and bring the fix to `main` with another pull request.
- **Dependency updates** (Dependabot) are grouped weekly, verified like any other change and reach a stable release only through a
  beta. Major-version updates come as separate pull requests and need an explicit decision.

## Setup and tests

1. Install the .NET 11 SDK (`global.json` pins 11.0.100 and accepts later 11.0 feature bands) and Git. Optional: Node.js (Playwright browser tests), PostgreSQL with pgvector, Docker.
2. `dotnet tool restore && dotnet build ContextIndex.sln` (warnings are errors).
3. Run the tests: `dotnet test --project tests/ContextIndex.UnitTests`, `dotnet test --project tests/ContextIndex.IntegrationTests`,
   `dotnet test --project tests/ContextIndex.Web.Tests`, `dotnet test --project tests/ContextIndex.E2ETests` — or
   `scripts/verify.ps1` / `scripts/verify.sh` (set `CONTEXTINDEX_SKIP_E2E=1` to skip the browser tests).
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

## End-to-end browser tests

`tests/ContextIndex.E2ETests` drives the real web app in headless Chromium with Playwright for .NET. Each test class
starts its own server (the production composition on a Kestrel loopback port, an isolated temporary data directory,
deterministic test embeddings unless the test needs the real model) and every test gets a fresh browser context.

1. Build once, then install the browser that matches the pinned Playwright version (skip if it is already installed in
   `%LOCALAPPDATA%\ms-playwright` / `~/.cache/ms-playwright`):
   `dotnet build tests/ContextIndex.E2ETests` and `pwsh tests/ContextIndex.E2ETests/bin/Debug/net11.0/playwright.ps1 install chromium`
   (on Linux add `--with-deps`).
2. Run: `dotnet test --project tests/ContextIndex.E2ETests`. A single class or test:
   `dotnet test --project tests/ContextIndex.E2ETests -- --filter-class "*SearchTests"` / `--filter-method "*Folders*"`.
3. Optional environment variables:
   - `CONTEXTINDEX_TEST_POSTGRES` – PostgreSQL (with pgvector) connection string; enables the database-selection test,
     which switches a server to PostgreSQL and drops its temporary database afterwards.
   - `CONTEXTINDEX_TEST_MODEL_DIR` – folder containing `model.onnx` and `tokenizer.json` of multilingual-e5-small;
     enables the model download test (served from a local mirror via `ContextIndex:Models:DownloadBaseUrl`, no internet).
   - `CONTEXTINDEX_E2E_HEADED=1` – show the browser.
4. Failures: a full-page screenshot and a Playwright trace are written to
   `tests/ContextIndex.E2ETests/bin/<Configuration>/net11.0/playwright-artifacts/`; open a trace with
   `pwsh .../playwright.ps1 show-trace <file>.trace.zip`.

Conventions: prefer role/label selectors and add `data-testid` attributes for structural elements; wait for Blazor
interactivity with `GotoAsync` (it waits for `#ci-interactive[data-interactive=true]`) and for state with Playwright
assertions, never fixed delays. Tests fail on unexpected console errors, failed requests or the Blazor error banner.
