---
title: "Tests"
description: "The four test suites, how to run and filter them, every opt-in environment variable, the flaky-test policy, conventions for reliable tests and where the security regression tests are."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex has four test suites, all on **xUnit v3** with **Microsoft.Testing.Platform** (`global.json`). Every change runs all four
before it reaches `main` ([Contributing](./contributing.md#workflow)). The first steps (building, installing Chromium, the PostgreSQL
variable) are on [Run from Visual Studio](./visual-studio#tests); this page is the reference.

## The four suites {#the-four-suites}

| Suite | What it tests | Notes |
|---|---|---|
| `tests/ContextIndex.UnitTests` | The analyzers (C#, SQL, Markdown, Mermaid, HTML, Dart, the structural code analyzer, configuration, manifests), versioning, small security helpers | **Must not reference EF Core**: the C# analyzer tests rely on EF Core types being unresolvable. Fast tests of the modules therefore live in the integration tests (`Modules/`). |
| `tests/ContextIndex.IntegrationTests` | Modules, search and relevance, the knowledge stores on SQLite and PostgreSQL, MCP (also the real stdio server), Git, plugins, OAuth, security, the OpenAPI document, upgrades and migrations, chat, notifications, monitoring, usage statistics | Starts the CLI as a child process; the web app runs in-process (`WebTestFactory`). Folders are named after the area (`Mcp/`, `Git/`, `Upgrades/`, `Relevance/`, `Performance/`, …). |
| `tests/ContextIndex.Web.Tests` | Blazor components with bUnit, the resource files of all nine languages | Fast, no browser. |
| `tests/ContextIndex.E2ETests` | The real web app in headless Chromium with Playwright for .NET | Each test class starts its own server (the production composition on a free loopback port, a temporary data directory, deterministic test embeddings unless a test needs the real model); every test gets a fresh browser context. Runs test collections in parallel with at most 4 threads (`xunit.runner.json`). |

`tests/ContextIndex.TestIdentityProvider` is a simulated OpenID Connect provider used by the sign-in tests and for trying single sign-on
by hand ([Run from Visual Studio](./visual-studio#contextindextestidentityprovider)); it is not a suite.

## Running the tests {#running-the-tests}

```bash
dotnet build ContextIndex.sln -c Release
dotnet test --project tests/ContextIndex.UnitTests -c Release --no-build
dotnet test --project tests/ContextIndex.IntegrationTests -c Release --no-build
dotnet test --project tests/ContextIndex.Web.Tests -c Release --no-build
dotnet test --project tests/ContextIndex.E2ETests -c Release --no-build
```

All in one go: `pwsh ./scripts/verify.ps1` (Windows PowerShell 5.1: `powershell -ExecutionPolicy Bypass -File scripts\verify.ps1`) or
`bash scripts/verify.sh`. The scripts restore the tools, build Release and run the suites; they stop with a hint when Chromium for
Playwright is not installed. `CONTEXTINDEX_SKIP_E2E=1` skips the browser tests.

Filters are options of Microsoft.Testing.Platform, after `--`:

```bash
dotnet test --project tests/ContextIndex.E2ETests -- --filter-class "*SearchTests"
dotnet test --project tests/ContextIndex.E2ETests -- --filter-method "*Folders*"
dotnet test --project tests/ContextIndex.IntegrationTests -- --filter-not-trait "Category=Performance"
```

The performance tests carry the trait `Category=Performance`; leave them out on a busy machine.

### What CI runs {#what-ci-runs}

`.github/workflows/ci.yml` builds Release and runs the four suites on `ubuntu-latest`, `windows-latest`, `macos-latest` (Apple Silicon)
and `ubuntu-24.04-arm`. Only on `ubuntu-latest` it also:

- starts a `pgvector/pgvector:pg17` service and sets `CONTEXTINDEX_TEST_POSTGRES` and `CONTEXTINDEX_TEST_POSTGRES_ADMIN`, so the
  PostgreSQL tests run;
- downloads the default embedding model with `contextindex models download` and sets `CONTEXTINDEX_TEST_MODEL_DIR`, so the real-model
  tests run;
- checks that no runtime data or secrets are committed.

A failing browser test uploads its screenshots and traces as the artifact `playwright-artifacts-<os>`. GitHub Actions runs once the
repository is public; until then the same verification runs locally ([Contributing](./contributing.md#workflow)).

## Opt-in tests and their variables {#opt-in-variables}

Tests that need something the default machine does not have are **skipped with a reason** when their variable is not set (for example
<span class="ci-msg">Set CONTEXTINDEX_TEST_POSTGRES to a PostgreSQL (with pgvector) connection string to run this test.</span>). A
skipped test is not a passed test: say in the pull request which optional suites ran.

### PostgreSQL tests {#postgresql-tests}

| Variable | Effect |
|---|---|
| `CONTEXTINDEX_TEST_POSTGRES` | A PostgreSQL connection string (a user with CREATEDB that can enable pgvector). Runs the PostgreSQL store tests, the PostgreSQL upgrade tests and the full pipeline (`EndToEndIndexingTests`, `CrossProjectImpactTests`, concurrent indexing and search) on PostgreSQL as well; in the E2E suite the database-selection test. Each test class creates its own database `ci_test_<random>` and drops it afterwards. |
| `CONTEXTINDEX_TEST_POSTGRES_ADMIN` | A **superuser** connection of a password-authenticated server for the connector and role tests (they create and drop their own roles) and `DockerInitScriptTests`. |
| `CONTEXTINDEX_TEST_POSTGRES_ROOT_CERT` | Optional: the root certificate for the TLS checks of the connector tests. |
| `CONTEXTINDEX_TEST_EVAL_POSTGRES=1` | Runs the retrieval-quality evaluation on PostgreSQL too (with `CONTEXTINDEX_TEST_MODEL_DIR`). |

A local server: `docker run -d -p 5432:5432 -e POSTGRES_PASSWORD=<password> pgvector/pgvector:pg17`. Never point these variables at a
database with real data.

### Embedding models and relevance {#embedding-models-and-relevance}

| Variable | Effect |
|---|---|
| `CONTEXTINDEX_TEST_MODEL_DIR` | A folder with `model.onnx` and `tokenizer.json` of multilingual-e5-small. Runs the real embedding model tests, the retrieval-quality bounds and, in the E2E suite, the model download test (served from a local mirror through `ContextIndex:Models:DownloadBaseUrl`, no internet). |
| `CONTEXTINDEX_TEST_MODELS_ROOT` | A folder with one sub-folder per catalog model id: tokenizer golden ids and reference vectors of the other catalog models. |
| `CONTEXTINDEX_TEST_COMPARE_MODELS` | Comma-separated catalog model ids for the model comparison (`EmbeddingModelComparisonTests`); needs `CONTEXTINDEX_TEST_MODELS_ROOT` and `CONTEXTINDEX_TEST_EFCORE_DIR`. Measurement only, no thresholds; writes `eval-<id>.json` and `throughput.txt` to `CONTEXTINDEX_TEST_EVAL_REPORT_DIR` (default: the temporary directory). Run each test method on its own for meaningful throughput. |
| `CONTEXTINDEX_TEST_EFCORE_DIR` | A checkout of `https://github.com/dotnet/efcore` (the numbers were recorded at commit `f1dcd5a7bea8d821c39f3784fbd95e4e9a81a98c`): the corpus of the retrieval-quality gate (`RetrievalQualityTests`, with `CONTEXTINDEX_TEST_MODEL_DIR`; Recall@10 and MRR@10 must stay within one point of `TestData/retrieval-eval/baseline.json`) and of the model comparison. Indexing it takes a few minutes. |
| `CONTEXTINDEX_TEST_EVAL_REPORT` | A file for the per-query report of the retrieval-quality evaluation. |
| `CONTEXTINDEX_TEST_COMPARE_PRECISION=1` | Compares model precisions (with `CONTEXTINDEX_TEST_FP16_MODEL_DIR` for the fp16 model). |
| `CONTEXTINDEX_TEST_EMBEDDINGS_ACCELERATION` | The hardware of the built-in ONNX provider in the relevance tests: `Auto` (default), `Cpu` or `DirectML`. |
| `CONTEXTINDEX_MEASURE_SEARCH_QUALITY=1` | Runs the search-quality measurement. |

### AI chat models and GPU {#ai-chat-models-and-gpu}

| Variable | Effect |
|---|---|
| `CONTEXTINDEX_TEST_CHAT_MODEL` | A GGUF file (for example the catalog's `qwen2.5-0.5b-instruct-q4_k_m.gguf`): real local generation in the integration and E2E tests. `CONTEXTINDEX_TEST_CHAT_TRANSCRIPT` writes the transcript to a file. |
| `CONTEXTINDEX_TEST_REASONING_MODELS_DIR` | A folder with catalog chat models for the real assistant tests; `CONTEXTINDEX_TEST_REASONING_MODEL` picks the model (default `qwen3-4b-q4km`, `qwen3-1.7b-q8` for the GPU status screenshot test). |
| `CONTEXTINDEX_TEST_GPU=1` | Runs the real GPU tests. `CONTEXTINDEX_TEST_GPU_MODE` (`auto` by default, or `off`), `CONTEXTINDEX_TEST_GPU_LAYERS`, `CONTEXTINDEX_TEST_GPU_FORCE=1` and `CONTEXTINDEX_TEST_GPU_RESULTS` (a file for the JSON results) refine them. |
| `CONTEXTINDEX_TEST_GPU_PLACEMENT=1` | Runs the model placement tests; `CONTEXTINDEX_TEST_SECOND_MODEL` names the second model (default `qwen3-4b-q4km`). |
| `CONTEXTINDEX_TEST_PINNED_MODELS_DIR` | A folder with the Qwen3 4B and Gemma 3 4B catalog files: per-model device pinning. |
| `CONTEXTINDEX_TEST_PARALLEL_MODELS_DIR` | A folder with the Qwen3 1.7B and Gemma 3 4B catalog files: two models and parallel chats. |
| `CONTEXTINDEX_TEST_VISION_MODELS_DIR` | A folder with the Qwen3-VL 2B catalog files (model and projector); with `CONTEXTINDEX_TEST_VISION_IMAGE` (a PNG that shows the number 4417): a real model reads an attached image. `CONTEXTINDEX_TEST_VISION_CPU=1` runs it without the GPU. |
| `CONTEXTINDEX_TEST_LOAD_PROGRESS=1` | The model load progress tests (`CONTEXTINDEX_TEST_LOAD_PROGRESS_RESULTS` for the results). |

These tests download nothing: put the model files there yourself (for example with the CLI, [`contextindex models`](../cli/models.md), or
the *Local AI models* page of a scratch installation).

### Measurements, benchmarks and screenshots {#measurements-benchmarks-and-screenshots}

| Variable | Effect |
|---|---|
| `CONTEXTINDEX_BENCHMARK` | Project counts for the multi-project benchmark, for example `1,10,30`; `CONTEXTINDEX_BENCHMARK_STORAGE`, `…_LAYOUT`, `…_DATABASE`, `…_CONNECTOR` and `…_OUT` choose the setup and the report file. |
| `CONTEXTINDEX_TEST_VECTOR_DB`, `CONTEXTINDEX_TEST_VECTOR_PROJECT` | Vector memory measurement against an existing SQLite project database. |
| `CONTEXTINDEX_STRESS_PLUGIN_CONTEXTS=1` | Runs the stress tests of the plugin load contexts (`PluginLoadContextStressTests`: 200 activations and six test hosts in one process); `CONTEXTINDEX_STRESS_PLUGIN_CONTEXTS_ROUNDS` changes the number of activations. |
| `CONTEXTINDEX_OVERHEAD_REPORT` | A file for the monitoring overhead report. |
| `CONTEXTINDEX_PERF_REPORT` | A file for the graph explorer performance report. |
| `CONTEXTINDEX_API_EXAMPLES` | A file for the recorded storage API examples. |
| `CONTEXTINDEX_E2E_SCREENSHOTS` | A folder: runs the screenshot tests of the E2E suite. `CONTEXTINDEX_GS_SCREENSHOTS` does the same for the global search. |
| `CONTEXTINDEX_E2E_HEADED=1` | Shows the browser while the E2E tests run. |
| `CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1` | Records the migration hashes ([Database migrations](./database-migrations.md#the-recorded-migration-history)). |

The documentation screenshots are not tests: they come from the generator in `tools/showcase` ([Documentation and
screenshots](./documentation.md)).

## Writing reliable tests {#writing-reliable-tests}

- **Isolation.** Every test owns its data: a temporary data directory, its own PostgreSQL database (`ci_test_<random>`), its own server
  in the E2E suite. Never depend on the order of tests or on the developer's data directory. Clean up what you create (databases, roles,
  files), also when the test fails.
- **No fixed delays.** In browser tests wait with Playwright assertions (`Expect(…).ToHaveTextAsync`), never with `Task.Delay`.
  `GotoAsync` of the E2E infrastructure waits for Blazor interactivity (`#ci-interactive[data-interactive=true]`). In integration tests
  wait for a condition with a timeout, not for a time.
- **Selectors.** Prefer role and label selectors (`GetByRole`, `GetByLabel`) with the English UI texts; add `data-testid` attributes for
  structural elements that have no accessible name.
- **The E2E suite fails on unexpected console errors, failed requests or the Blazor error banner.** Fix the cause instead of filtering
  the message.
- **Deterministic embeddings.** E2E and most integration tests use deterministic test embeddings; only tests marked for the real model
  need `CONTEXTINDEX_TEST_MODEL_DIR`.
- **Bounds for timing assertions** are generous (loaded CI machines); measured values belong in a report variable, not in the
  assertion.
- **Analyzer tests** assert exact line numbers and certainty; when an analyzer changes, raise its `Version` ([Analyzers and
  languages](./analyzers.md#where-the-code-is)).
- **Failures of browser tests** write a full-page screenshot and a Playwright trace to
  `tests/ContextIndex.E2ETests/bin/<Configuration>/net11.0/playwright-artifacts/`; open a trace with
  `pwsh tests/ContextIndex.E2ETests/bin/<Configuration>/net11.0/playwright.ps1 show-trace <file>.trace.zip`.

## Flaky tests {#flaky-tests}

A test that sometimes fails without a code change is a bug, in the test or in the product. The policy:

1. **Treat every failure as real first.** Read the failure, the screenshot and the trace before running anything again.
2. **Rerun the failing test alone** (`--filter-class` / `--filter-method`). If it passes alone and fails only together with others or
   under load, it is flaky: a timing assumption, shared state or a missing wait.
3. **Report it.** The pull request description lists reruns of known flaky tests with the counts (the template asks for it under
   *Verification*). Open an issue for a new flaky test.
4. **Fix the cause** (a missing wait, a shared resource, a race in the product). Do not add retries, longer fixed delays or blanket
   skips; a test that cannot be fixed at once is skipped only with an explicit reason that names the issue.
5. A failure that reproduces alone is a real failure: it blocks the merge.

## Security regression tests {#security-regression-tests}

Integration tests in `tests/ContextIndex.IntegrationTests` unless the suite is named:

| Area | Test classes |
|---|---|
| Local accounts, password policy, lockout, CLI recovery | `AuthenticationSecurityTests`, `CentralModeAuthenticationTests`, `CliAccountRecoveryTests` |
| First-run setup | `SetupSecurityTests` |
| Sessions, cookies, CSRF, antiforgery | `SessionSecurityTests`, `HttpHardeningTests`, `CentralModeHardeningTests`, `AuthenticationSecurityTests` |
| Authorization, project isolation, admin re-checks | `ProjectIsolationTests`, `AuthorizationMatrixTests`, `WebSecurityTests`, `LinkAndPathExposureTests`, `Reports/ReportTests`, UnitTests `Security/AccessScopeTests` |
| API keys | `ApiKeySecurityTests`, `WebSecurityTests` |
| OAuth server, external OpenID Connect | `OAuth/OAuthAuthorizationServerTests`, `OAuth/OAuthDynamicRegistrationTests`, `OAuth/ExternalOidcSignInTests` |
| Headers, CSP, HSTS, host filtering, forwarded headers | `HttpHardeningTests`, `CentralModeHardeningTests`, `ExplicitAllowedHostsTests`, `SetupSecurityTests`, E2E `ContentSecurityPolicyTests` |
| Rate limiting, request limits | `RateLimitingTests`, `AnonymousRateLimitingTests`, `HttpHardeningTests`, `ProjectIsolationTests` |
| Error sanitizing | `ErrorSanitizingTests`, UnitTests `Security/SafeErrorsTests` |
| Source policy, Git hardening, read-only sources, opened files | `SourcePolicyTests`, `Git/GitHardeningTests`, `Git/GitSourceTests`, `IndexingRobustnessTests`, `Indexing/IndexingLeaseAndReadOnlyTests`, UnitTests `Security/OpenedFilesTests` |
| MCP read-only tools | `Mcp/McpHttpProtocolTests`, `Mcp/McpStdioProtocolTests` |
| Plugins | `PluginLoaderTests`, `PluginIntegrityTests`, `Indexing/SecureDefaultsTests` |
| Key ring protection, secrets in logs, audit | `DataProtectionKeyTests`, `OAuth/SecretLoggingTests`, `Audit/AuditCoverageTests`, `Audit/ConfigurationAuditTests` |
| Outbound connections (models, embeddings) | `OutboundConnectionTests`, `Indexing/SecureDefaultsTests` |
| AI chat: isolation, authorization, citations, prompt injection, redaction, downloads, remote-endpoint consent | `Chat/ChatPipelineTests`, `Chat/ChatDownloadTests`, `Chat/ChatRagUnitTests`, `Chat/ChatConcurrencyTests`, `OpenApi/OpenApiDocumentTests`, Web.Tests `ChatUiTests` |
| AI chat: answer modes, attribution, web search, memory | `Chat/ChatModesTests`, `Chat/ChatWebSearchTests`, `Chat/ChatAttributionTests`, `OutboundConnectionTests` |
| Docker PostgreSQL role scripts | `PostgreSql/DockerInitScriptTests` |
| Committed files (no runtime data, secrets or AI notes; the CCA workflow names the agreement's version and hash) | `RepositoryHygieneTests` |

A change to one of these areas adds or extends a test in the listed classes.

## Related pages {#related-pages}

- [Run from Visual Studio: tests](./visual-studio#tests)
- [Database migrations: testing upgrades](./database-migrations.md#testing-upgrades)
- [Contributing and releases](./contributing.md)
- [Localization](./localization.md): the resource tests
