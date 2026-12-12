<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-CISAL-1.1 -->
# Contributing to ContextIndex

Use the [issue forms](https://github.com/context-index/ContextIndex/issues/new/choose) for bugs, feature requests and questions. For vulnerabilities, follow the [security policy](SECURITY.md). The [code of conduct](CODE_OF_CONDUCT.md) applies to issues, pull requests and reviews.

## License and contributor agreement

ContextIndex Core is distributed under the custom **ContextIndex Source Available License (CISAL)**. It is source-available, **not an OSI-approved license**. Read `LICENSE.md` before contributing.

**External contributions can be incorporated into the official repository only after the actual rights holder(s) have validly accepted the reviewed [Contributor Copyright Assignment Agreement](CONTRIBUTOR_ASSIGNMENT.md) (CCA).** The CCA provides for a conditional transfer of the Contributor's transferable economic rights to **Husam Ebish at the moment an Accepted Contribution is incorporated into the official repository**. It does not transfer rights merely because someone opens a Pull Request or a maintainer clicks Merge.

A designated, independently recorded electronic acceptance workflow must display the exact agreement version and capture affirmative agreement. If you have already validly accepted that unchanged version, you normally need not sign it again for each Pull Request, but every PR must pass the contribution-agreement check. A changed version may require renewed acceptance.

**Until the electronic acceptance workflow is enabled, externally authored contributions are not incorporated.**

## Who has the rights to contribute?

You must have legal authority over the rights you propose to transfer. Before submitting:

- Confirm whether an employer, contracting client, company, co-author, or third party owns or controls any rights in your code or documentation. If so, obtain appropriate authorization from that rights holder, or ask them to accept through an authorized representative.
- Identify all contributors whose original copyright-protected material is in the PR, including co-authors and contributors to commits you import or cherry-pick. The PR opener's acceptance does not cover everyone automatically.
- Disclose third-party materials and their licenses, and any material with uncertain provenance, including relevant code introduced using external tools.
- Do not submit confidential or proprietary material without authority, trade secrets, passwords, tokens, secrets, or unlawfully disclosed personal information.

The CCA cannot transfer rights a Contributor does not own or control. If any required authorization is missing or uncertain, the contribution cannot be incorporated until resolved.

## How to submit a change

1. For substantial changes, open an issue first when practical.
2. Fork the repository and work on a focused branch.
3. Make your change, add appropriate tests, and preserve relevant copyright and third-party notices.
4. Open a Pull Request using the supplied template, explaining the change, verification, and authorship/provenance concerns.
5. When the [CCA workflow](.github/workflows/cla.yml) asks you to sign, read the linked agreement and post the exact acceptance sentence from its comment on the pull request. The sentence identifies the version and SHA-256 of the text you accept. Earlier versions of the agreement are kept unchanged in [docs/legal](docs/legal/).
6. Respond to any questions about employers, organizations, co-authors, imported commits, or third-party material. All relevant rights holders must be covered.
7. Wait for code review, automated checks (including the CCA check), and authorized maintainer approval. Only authorized maintainers may incorporate changes.

A PR is a proposal, **not** an Accepted Contribution. If the required agreement or authority is missing, maintainers must not incorporate it by merge, squash, rebase, or cherry-pick. New commits or authors may require a renewed check even if an earlier check passed.

## Plugins are separate

Submitting a contribution does not grant authorization to develop, create, distribute, or sell ContextIndex plugins where CISAL restricts that conduct. Such work may require separate written authorization, subject to applicable law.

*Contributor Copyright Assignment Agreement version 1.0, CISAL 1.1.*

---

# Development workflow

## Workflow: pull requests into `main`, releases are tags

- **Nobody pushes to `main` directly** — not maintainers, not automation, not Dependabot. Every change (feature, fix, dependency update)
  is a branch (`feature/…`, `fix/…`, `chore/…`, `dependabot/…`) and a pull request into `main`.
- **Before review** the full verification runs on the branch merged with the current `main`: Release build without warnings and the four
  test suites (unit, integration including PostgreSQL, bUnit, end-to-end). When CI is unavailable, verification runs locally and the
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
   Then run `pwsh scripts/licence-headers.ps1` (or `python3 tools/release/licence_headers.py`): the generated migration, designer and
   snapshot files need the licence header, and the licence check fails without it.
5. Analyzer changes: bump the analyzer `Version` so existing documents are re-analyzed, keep entity keys stable, and add tests with
   exact line numbers and certainty.

Guidelines: keep modules decoupled (Core has no dependencies; modules depend on Core ports; infrastructure implements them),
never write to indexed sources, never present inferred relationships as verified, keep MCP tools read-only and token-efficient.

UI changes and the documentation screenshots and videos: follow the media maintenance rules in [AGENTS.md](AGENTS.md) (for people
and AI agents alike): find the affected screenshots and videos with `dotnet run --project tools/media/ContextIndex.Media -- affected`,
run media sync and validate, and leave affected captures marked for the pre-public regeneration pass ([tools/media/README.md](tools/media/README.md)).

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
