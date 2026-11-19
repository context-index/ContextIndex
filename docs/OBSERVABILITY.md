# Observability

ContextIndex monitors itself locally: system resources, HTTP API and MCP usage, indexing jobs, knowledge and search
quality, embedding models, health alerts and resource budgets. Everything is stored in the application database (SQLite or
PostgreSQL) and is subject to bounded retention. **Nothing leaves the machine** unless an OpenTelemetry OTLP endpoint is
configured (`OTEL_EXPORTER_OTLP_ENDPOINT`), which then also receives the `ContextIndex` meter.

The data is served by the HTTP API under `/api/v1/monitoring` (project level) and `/api/v1/admin/monitoring` (system level);
see [API.md](API.md#monitoring-and-observability). Configuration: [CONFIGURATION.md](CONFIGURATION.md#monitoring);
privacy and access rules: [SECURITY.md](SECURITY.md#monitoring-data).

## What is collected

| Area | Collected | Not collected |
|---|---|---|
| System resources (web host) | Host CPU % (whole machine; on Windows the "% Processor Utility" counter Task Manager shows, falling back to time-based CPU), ContextIndex process CPU %, processor model, physical/logical cores, architecture, OS and runtime; host total/available/used memory, process working set, private bytes and GC heap; container limits (Linux cgroup v1/v2: CPU quota, memory limit and usage); disk capacity and free space of the data directory's volume, host disk read/write throughput, process I/O; GPU utilization, memory and temperature where available; threads, thread pool, GC counts, uptime, version; active indexing runs | Other processes' details, environment variables, command lines |
| HTTP API (`/api`), MCP endpoint (`/mcp`) and OAuth (`/connect`) requests | Route **template** and method (`GET /api/v1/projects/{projectId}`), unmatched routes as `(unmatched)`, status code, latency histogram, request and response sizes, timeouts, cancellations, rate limiting (429) and authentication/authorization failures (401/403); caller as internal user id, API key **id**, OAuth client id and authentication method; project id from the route/query; instance | Raw URLs, query strings, request or response bodies, API key secrets, tokens, cookies, IP addresses, user agents or any other request header |
| MCP tool calls (HTTP and stdio) | Tool name, transport (`http`/`stdio`), outcome, latency, argument and result sizes, estimated returned tokens, project, caller ids as above; the client's `clientInfo` name as an **untrusted label** (can be switched off) | Arguments, prompts, results |
| Searches (existing usage events) | Mode used, result count, latency, zero results, *low confidence* (hybrid search whose best hit was found by only one retriever), *degraded* (semantic search unavailable) | Query text — unless the administrator enables *Record query text* (system settings); then it is kept for `QueryTextRetentionDays` only |
| Indexing runs | Counters (discovered, added, changed, unchanged, deleted, renamed, skipped, failed files; chunks, embeddings, entities, relations), queue wait, phase timings (scan, read, parse, store, corpus analysis, linking, embedding), bytes read, process CPU time and peak working set; per-file diagnostics (existing) | Document contents |

The token estimate is *returned characters / 4* — a common heuristic for English text, not a tokenizer count.
Latency percentiles (P50/P95/P99) are computed from fixed-bucket histograms (bounds 1, 2, 5, 10, 20, 50, 100, 200, 300, 500,
750, 1000, 1500, 2000, 3000, 5000, 10000, 30000, 60000 ms) with linear interpolation inside a bucket; the error is bounded by the
bucket width and histograms merge exactly across time buckets, instances and dimensions.

### GPU metrics by platform

| Platform | Source | Available |
|---|---|---|
| Windows + NVIDIA driver | NVIDIA Management Library (`nvml.dll`, installed with the driver) | name, utilization, memory used/total, temperature |
| Windows, other GPUs | Windows performance counters (`GPU Engine`, `GPU Adapter Memory`) | utilization (busiest engine type per adapter), dedicated memory in use; no name, total memory or temperature |
| Linux + NVIDIA driver | `libnvidia-ml.so.1` | as on Windows |
| Linux, AMD/Intel | `/sys/class/drm/card*/device` (`gpu_busy_percent`, `mem_info_vram_*`, `hwmon`) | utilization, memory, temperature where the driver exposes them |
| macOS | – | reported as unavailable (would need IOKit/Metal performance APIs) |

Nothing is installed for this; when no source answers, `gpuStatus` explains why. Disk throughput is unavailable on macOS
(`/proc/diskstats` on Linux, performance counters on Windows); process I/O is unavailable on macOS.

## How it is collected (and what it costs)

- Requests are recorded by a middleware (before authentication and rate limiting, so rejected requests count) and an MCP
  call-tool filter into an **in-memory aggregator**: one dictionary update per request under a short lock, no database access on
  the request path. A background service persists the buckets every 30 seconds (and on shutdown) as one-minute rows plus hourly
  rollups, merging into existing rows. Each process (web host, stdio MCP server) writes its own instance rows.
- Cardinality is bounded: at most `MaxSeriesPerMinute` (default 5,000) dimension combinations per minute; further combinations are
  merged into an `(other)` series per channel and status.
- Resources are sampled every `ResourceSampleIntervalSeconds` (default 10) in the web host; the last two hours of samples stay in
  memory for live views, alerts and the indexing throttle.
- Measured overhead: search through the HTTP API, 300 requests each, collection off vs on (same host, interleaved batches,
  Windows, SQLite): median 7.59 → 7.76 ms and 8.38 → 8.57 ms in two runs (**+0.17–0.19 ms, about 2 %**), P95 unchanged within
  noise. The test `MonitoringOverheadTests` repeats this measurement (set `CONTEXTINDEX_OVERHEAD_REPORT` to a file path to keep
  the numbers). Indexing adds a few timestamps per file and a working-set reading every 32 files.

## Where it is stored and how long

| Table | Content | Retention (monitoring settings) |
|---|---|---|
| `ci_metric_samples` | Resource metrics per minute and per hour (count, sum, min, max) | minute rows `RawMetricsRetentionDays` (7), hourly rows `RollupRetentionDays` (90) |
| `ci_request_metrics` | Request buckets per minute and hour and per dimension combination | same as above |
| `ci_notifications` | Notifications | resolved notifications `NotificationRetentionDays` (90); open ones are kept |
| `ci_reference_queries` | Reference queries and their last evaluation | until deleted |
| `ci_index_runs` (extended) | Runs with timings and resource use | `IndexRunRetentionDays` (365); the latest run and the latest successful run of each project are always kept, diagnostics of removed runs are removed with them |
| `ci_index_diagnostics` | Per-file diagnostics (existing) | `DiagnosticsRetentionDays` (system settings, 30) |
| `ci_usage_events` (extended) | Usage events with search mode and quality flags | `UsageRetentionDays` (system settings, 90); query text (if recorded) `QueryTextRetentionDays` (7) |

The daily maintenance service applies retention (`POST /api/v1/admin/monitoring/retention/run` applies it immediately).
Queries use minute buckets for ranges up to 6 hours and hourly rollups for 24 h, 7 d, 30 d and 90 d.

## Features

- **Resource monitor** — current snapshot, history (minute/hour series per metric and instance) and a compact indicator for the
  navigation bar (CPU, RAM, GPU when available, status `ok`/`warning`).
- **Indexing logs and diagnostics** — runs filterable by project, status, trigger, date range and file; per run a chronological,
  searchable log (Debug: phase timings and resources; Information: queued/started/finished; Warning/Error: diagnostics) with
  filters for level, stage, file and text; JSON/CSV export; live progress; retry of failed files (an incremental run retries
  files that could not be read or stored; files with analyzer errors were stored and need a change or `fullRebuild=true`);
  cancellation stays at `POST /api/v1/manage/runs/{id}/cancel`.
- **MCP analytics** — requests and rate, success/failure, latency percentiles per tool, HTTP vs stdio, request/response sizes,
  estimated tokens, cancellations; per user, project, authenticated client (OAuth client id or API key id) and untrusted client
  label; endpoint-level authentication failures; active stdio sessions (distinct stdio processes with calls in the last 5 minutes)
  and active HTTP clients (distinct authenticated callers in the last 5 minutes — the HTTP transport is stateless).
- **HTTP API analytics** — totals, requests per second, status distribution, latency percentiles, error and timeout rates,
  payload sizes, rate-limited requests, authentication/authorization failures; grouped by operation, status, status class,
  channel, transport, user, API key id, OAuth client, caller, project, authentication method or instance; filterable by the same
  dimensions and time range; aggregated CSV/JSON export; threshold warnings (error rate, P95 latency).
- **Indexing statistics per project** — registered, indexed, unsupported and failed files, documentation vs code files,
  content size, chunks and embedding coverage, entities and relations, full vs incremental durations, throughput (files/s,
  MB/s, embeddings/s), queue wait, last success and freshness, embedding provider/model/dimensions, an estimated full reindex
  duration, and the run performance history for charts.
- **Operations dashboard** — one call with projects (total, enabled, indexed, stale, failing, running, queued), knowledge totals,
  index health (runs, failures and file errors in 24 h, pending embeddings), API/MCP activity (1 h and 24 h), resources, storage
  (database size, models size, free disk) and open notifications.
- **Knowledge quality report** (per project) — unresolved and ambiguous relations with the most frequent targets, broken
  documentation links/references, missing and ambiguous hierarchy parents and duplicate numbering, entities with the same kind and
  name but different keys, documentable entities (tables, views, procedures, functions, endpoints, services, features) that no
  documentation describes, mentions or links to, and a rough 0–100 score.
- **Search quality** — zero-result, low-confidence and degraded searches, latency by mode and channel, daily series, index
  freshness per project, and an administrator-managed **reference query set** (query + expected document path) evaluated against
  the live index (rank within the top 10, hit@1/3/10, mean reciprocal rank, latency). Evaluation searches are excluded from the
  signals.
- **Model performance** — per embedding profile: provider, model, dimensions, projects, embedded vs pending chunks (reindex
  requirement), indexing throughput, query latency of semantic/hybrid searches, model files size, optional availability check;
  vectors of model keys no profile uses any more. Read-only use of the embedding services.
- **Notifications and health alerts** — evaluated every minute in the web host: failed indexing runs and runs with failed files,
  stale indexes (scheduled/watched projects without a successful run for `StaleIndexHours`), embedding model availability (every 5
  minutes), database connectivity (kept in memory while the database is unreachable), CPU (5-minute average), memory and free
  disk thresholds, HTTP API error spikes and rejected MCP requests (15 minutes). Notifications are deduplicated by key, count
  occurrences, resolve automatically and can be acknowledged.
- **Diagnostics package** — a ZIP for support: version, OS/runtime, modules and versions, embedding providers and profiles
  (without endpoints), database provider and reachability, resources, system and monitoring settings, configuration findings,
  project summaries with sanitized last failures, open notifications, the last 200 errors (sanitized) and the last 1,000 runs.
  It never contains secrets, tokens, connection strings, embedding endpoints, document contents, query texts or server paths
  (replaced by `<project/folder>`, `<data>`, `<home>`, `<temp>`, `<path>`). Downloads are audited.
- **Usage and resource budgets** — read-only view of the limits in effect: indexing concurrency and the optional CPU/memory
  budget of background indexing (with the number of throttling pauses), embedding workers, maximum file size, response size
  limits (search page size, graph nodes and depth, document lines) and the HTTP/MCP rate limits; notes on Local vs Central mode.

## User interface

The web UI uses the same services as the HTTP API (in-process, with the same permission checks); administrator pages re-check
the role in the database on every load and action. Navigation entries of administrator pages are hidden for other users.

| Where | Who | Content | Data source (`/api/v1/…monitoring`) |
|---|---|---|---|
| Top bar: resource indicator | Administrators | `CPU 24 % \| RAM 18.4 GB \| GPU 42 %` (GPU only when measured), a warning mark when a threshold is exceeded, icon only below 1280 px; refreshed every 5 s while the browser tab is visible (paused while it is hidden); opens the system monitor | `resource-indicator` |
| Top bar: notification bell | Everyone (project alerts of readable projects, system alerts for administrators) | Number of open, unacknowledged alerts; side sheet with severity, localized title, server message, project link and occurrences; **Acknowledge** (project managers or administrators); "show resolved"; new alerts are announced in a polite live region (critical ones also in an alert region); refreshed every 30 s while visible | `notifications`, `notifications/{id}/acknowledge` |
| **Operations dashboard** `/operations` | Administrators | Projects, documents, index health (24 h), MCP and API activity, CPU · RAM; panels for resource use (1 h), indexing activity, API/MCP trend (24 h), service health, recent indexing errors, recent events and storage, each linked to its detail page. The Overview (`/`) stays the general landing page and links here | `dashboard`, `resources/history`, `requests`, run and diagnostic queries |
| **System monitor** `/monitoring/system` | Administrators | Host vs. process CPU and memory, processor, cores and architecture, disk capacity, free space and I/O, database and index size, GPU (or "unavailable" with the reason), container limits when present, threads, thread pool, GC, uptime, version and active runs; live chart of the samples since the page was opened; history 1 h / 24 h / 7 d / 30 d (instance selector when several instances wrote samples); refresh interval 2–60 s or paused; warnings at the configured thresholds | `resources`, `resources/history`, `settings` |
| **Indexing** `/indexing` | Readers of the projects | Run history filterable by project, status, trigger, run kind (full or incremental), date range and file; every run links to its log | `indexing/runs` |
| **Indexing run** `/indexing/runs/{id}` | Readers of the project | Status, trigger, metrics, throughput, CPU and peak memory, phase timings, diagnostics by level and stage, live progress while running; chronological log with minimum level, stage, file and text filters and paging; JSON/CSV export with the current filters (server paths always redacted); **Retry failed files** and **Cancel** for project managers | `indexing/runs/{id}`, `…/log`, `…/log/export`, `…/retry-failed`, `manage/runs/{id}/cancel` |
| **Statistics & quality** `/projects/{id}/statistics` (button on the project page) | Readers of the project | Indexing statistics, freshness (stale warning), durations and throughput, reindex estimate and its basis, embedding model, content by kind, run duration chart and recent runs; tab *Knowledge quality* (score, unresolved and ambiguous relations, broken references, hierarchy issues, duplicates, undocumented entities with samples); tab *Usage* (API and MCP requests of the project) | `projects/{id}/indexing`, `projects/{id}/quality`, `projects/{id}/usage` |
| **API analytics** `/monitoring/api` | Administrators | Filters: time range, channel (HTTP API, MCP endpoint, OAuth), group by, user, project, API key, authentication method, OAuth client and endpoint; totals, rate, failures, latency P50/P95/P99, payload sizes, rejected requests, timeouts, distinct callers, request/error and latency trends, status codes, slowest groups and a sortable group table; CSV/JSON export of the aggregates | `requests`, `requests/export` |
| **MCP analytics** `/monitoring/mcp` | Administrators | Filters: time range, group by, transport, user, project, API key, authentication method, OAuth client and tool; active stdio sessions and HTTP clients, `/mcp` endpoint requests and rejections, tool analytics (as above plus estimated tokens), breakdowns by transport, authenticated client, **client label (marked "self-reported (untrusted)")**, user and project; CSV export | `mcp`, `requests/export?channel=mcp` |
| **Search quality** `/monitoring/search` | Administrators | Zero-result, low-confidence and degraded searches, searches per day, latency by mode and channel, the most frequent zero-result queries (only with query text recording), index freshness per project; reference queries: add, delete, evaluate (hit@1/3/10, MRR, latency, rank per query) | `search-quality`, `reference-queries`, `reference-queries/evaluate` |
| **Model performance** `/monitoring/models` | Administrators | Per embedding profile: model, dimensions, projects, coverage and pending chunks, embeddings/s, query latency, model files size, optional availability check; vectors of unused models (read-only; models are managed on `/admin/models`) | `models` |
| **Monitoring** `/admin/monitoring` | Administrators | Settings (collection, client labels, sampling interval, retention periods, alert thresholds; validated and audited), *Run retention now*, *Evaluate alerts now*, budgets in effect, **Download diagnostics package** | `settings`, `retention/run`, `alerts/evaluate`, `budgets`, `diagnostics-package` |

Charts are plain SVG (`LineChart`, `BarChart` and `BarList` of the design system) with a text alternative; missing samples
are shown as gaps, never interpolated or invented. Every view has loading, empty, error and permission states and fits a
390 px wide screen. Notification titles, analytics warnings, budget names and reindex estimate bases are localized in the UI;
other server texts (notification messages, budget units, configuration keys) are shown as the server returns them.

## Indexing budgets

`ContextIndex:Monitoring:Budgets` (see [CONFIGURATION.md](CONFIGURATION.md#monitoring)) can limit background indexing:
`MaxConcurrentIndexingRuns` overrides the default (1 on SQLite, 2 on PostgreSQL); with `IndexingCpuLimitPercent` or
`IndexingMemoryLimitMb` the pipeline pauses before each changed file (250 ms steps, at most `MaxThrottleDelayMs` per file) while
the process is above the budget, so indexing always progresses. Without a budget nothing is checked per file.

## OpenTelemetry

When `OTEL_EXPORTER_OTLP_ENDPOINT` is set, traces and metrics of ASP.NET Core and HttpClient **and** the `ContextIndex` meter are
exported: `contextindex.requests` (counter; tags `channel`, `operation`, `status_class`), `contextindex.request.duration`
(histogram, ms), `contextindex.indexing.throttled`, and the gauges `contextindex.process.cpu`, `contextindex.host.cpu`,
`contextindex.process.working_set`, `contextindex.host.memory.used`. Prometheus can scrape them through an OpenTelemetry
Collector (`prometheus` exporter); ContextIndex itself does not expose an unauthenticated `/metrics` endpoint.

## Not implemented

- **Git dependency-change overview** (comparing knowledge graphs across revisions): a source folder indexes exactly one working
  tree or ref and re-indexing replaces its facts, so no historical graph exists to compare. It would need per-revision snapshots
  of entities and relations (a separate storage model); comparing two refs today means indexing them as two folders/projects.
- A built-in Prometheus `/metrics` endpoint (see above) and per-client quotas beyond the existing per-key/per-user rate limiter.
