# HTTP API (v1)

Interactive documentation: **`/api/docs`** (Scalar, signed-in users). OpenAPI document: **`/openapi/v1.json`**.
All responses are JSON (`camelCase`, enums as strings, nulls omitted). Errors use RFC 7807 problem details
(`400` validation, `401` unauthenticated, `403` forbidden, `404` not found or not accessible, `409` ambiguous entity — with
`candidates` — or conflicting state, `429` rate limited). Error and validation messages of the HTTP API and MCP are English
(independent of `Accept-Language`); the web UI shows the same service messages in the UI culture: they are defined once as
templates with codes (`ContextIndex.Core.Text.ServiceMessages`) and translated through the `Svc_<Code>` resources.

## Authentication

| Method | How | Allowed |
|---|---|---|
| Browser session | cookie from `/account/login` | everything the user's roles/permissions allow; state-changing requests must send `X-Requested-With: ContextIndex` |
| API key | `X-Api-Key: cix_...` or `Authorization: Bearer cix_...` | **read-only** knowledge endpoints for the owner's projects (optionally restricted per key); never management or administration |
| OAuth access token | `Authorization: Bearer <access token>` from the embedded authorization server ([MCP.md](MCP.md#oauth-for-remote-mcp-clients)) | **read-only** knowledge endpoints and `/mcp` for the user's projects; the token must be issued for the resource `https://<host>/mcp`; never management or administration |

Create keys under **API keys** in the UI (`POST /api/v1/account/api-keys` with a browser session). Keys are shown once, stored as
SHA-256 hashes, can expire and are revocable immediately. Revoking a user's access revokes their keys' access as well.

The OpenAPI document declares these as security schemes — `ApiKey` (header `X-Api-Key`), `Bearer` (HTTP bearer with a `cix_`
key) and `Cookie` (browser session) — and every operation lists the schemes it accepts: knowledge endpoints all three,
management and administration endpoints only `Cookie`; `GET /api/v1/health` is anonymous. Each operation documents its
problem responses (`400`, `401`, `403`, `404`, `429`, plus `409` where applicable). The document covers `/api/v1` only
(browser form endpoints under `/account` and the MCP endpoint are described elsewhere).

## Knowledge (cookie or API key)

| Method & path | Purpose |
|---|---|
| `GET /api/v1/search?q=&mode=hybrid|keyword|semantic&project=&kind=&branch=&pathPrefix=&approvedOnly=&committedOnly=&includeLinked=&page=&pageSize=` | Search (default hybrid, 10/page, max 50). Repeat `project`/`kind` for several values. |
| `GET /api/v1/documents/{id}?startLine=&endLine=&maxLines=&outline=` | Document text with line paging (default 400 lines). |
| `GET /api/v1/projects/{projectId}/document?path=` | Document by path (`source/relative/path` or `relative/path`). |
| `GET /api/v1/projects/{projectId}/documents?pathPrefix=&kind=&offset=&limit=` | List documents. |
| `GET /api/v1/projects/{projectId}/hierarchy?documentId=&numberingPrefix=&includeUnnumbered=&maxDepth=&maxNodes=` | Documentation hierarchy + issues. |
| `GET /api/v1/entities?name=&kind=&project=&exact=&page=&pageSize=&branch=&approvedOnly=&committedOnly=` | Find entities. |
| `GET /api/v1/entities/details?key=&includeInferred=&limit=` + graph filters¹ | Definitions and direct relationships. |
| `GET /api/v1/tables/{name}?includeInferred=` + graph filters¹ | Consolidated table/view details. |
| `GET /api/v1/graph/trace?key=&direction=downstream|upstream|both&depth=&relationKind=&includeInferred=&includeUnresolved=&maxNodes=` + graph filters¹ | Dependency traversal. |
| `GET /api/v1/graph/impact?key=&depth=&includeInferred=&maxNodes=&diagram=` + graph filters¹ | Impact analysis. |
| `GET /api/v1/graph/mermaid?key=&direction=&depth=&includeInferred=` + graph filters¹ | Mermaid diagram (text/plain). |
| `GET /api/v1/projects`, `GET /api/v1/projects/{id}` | Project information and statistics. |
| `GET /api/v1/indexing/status?projectId=` | Indexing status. |

¹ Graph filters: `minimumCertainty=verified|documented|inferred` (default: verified and documented; overrides
`includeInferred`; anything else is a `400`), `branch=`, `approvedOnly=`, `committedOnly=`. The evidence filters apply to the
documents a fact was found in — a fact counts when at least one evidence document passes, and only passing evidence is returned
(mixed committed/uncommitted evidence passes `committedOnly` through the committed document). Evidence locations carry `scope`
(`local`/`approved`), `branch`, `commit` and `uncommitted`; entities, relationships, nodes and edges backed only by uncommitted
or only by local evidence are labelled `uncommittedOnly` / `localOnly`, impact items reached only through uncommitted relationships
`pathUncommitted`. See [MCP.md](MCP.md#tools) for the certainty values (`verified`, `documented`, `inferred`, `unknown`).

## Management (browser session; role checks per project)

`GET/POST /api/v1/manage/projects`, `PUT/DELETE /api/v1/manage/projects/{id}`, `POST /api/v1/manage/projects/{id}/index`
(`{"fullRebuild": false}`), `GET /api/v1/manage/projects/{id}/git`, `GET /api/v1/manage/runs`, `POST /api/v1/manage/runs/{id}/cancel`,
`GET /api/v1/manage/runs/diagnostics`, `GET/POST /api/v1/account/api-keys`, `DELETE /api/v1/account/api-keys/{id}`, `GET /api/v1/reports/statistics`,
`GET /api/v1/reports/summary.html`, `GET /api/v1/reports/summary.pdf`. Administrators: `GET/PUT /api/v1/admin/settings`,
`GET /api/v1/admin/embedding-profiles`, `PUT /api/v1/admin/embedding-profiles/{id}`, `GET /api/v1/admin/models`, `POST /api/v1/admin/models/{id}/download`,
`GET /api/v1/admin/users`, `GET /api/v1/admin/permissions`, `GET /api/v1/admin/audit`, OAuth clients:
`GET/POST /api/v1/admin/oauth-clients`, `GET/PUT/DELETE /api/v1/admin/oauth-clients/{clientId}`
(body `{"clientId": "optional", "displayName": "My agent", "redirectUris": ["http://127.0.0.1/callback"]}`; deleting a client
revokes its consents and tokens). Source policy (read-only): `GET /api/v1/admin/source-policy` returns the effective policy
(deployment mode, `AllowedSourceRoots`, denied data directory, allowed remote hosts), every registered folder that violates it
(project, folder, path, reason, message, suggested root, last indexing diagnostic) and the configuration that fixes them
(`appSettingsSnippet`, `environmentSnippet`); `GET /api/v1/admin/source-policy/check?path=D:\docs` (or `?gitMode=RemoteMirror&remoteUrl=…`)
checks one location without saving (`accepted`, `reason`, `message`, `suggestedEnvironmentVariable`). Saving a project with a
rejected folder returns a validation problem whose field error (`Folders[<name>].Path`) carries the same message.

Plugins (administrators, browser session, `X-Requested-With: ContextIndex` for changes, own rate limit, bodies up to 16 KB; see
[PLUGINS.md](PLUGINS.md)):

| Endpoint | Purpose |
|---|---|
| `GET /api/v1/admin/plugins` | Discovered plugins (status, path, size, SHA-256, package SHA-256, dependency files, contributions) and all approvals. |
| `POST /api/v1/admin/plugins/approvals` | Approve and activate: `{"path": "proto/My.Plugin.dll", "sha256": "…", "manifestSha256": "…", "confirmPluginId": "my-plugin", "note": "review ref"}`. Hashes must equal the files on disk (409 otherwise). Outcome `activated` or `restart-required`. |
| `DELETE /api/v1/admin/plugins/approvals/{sha256}` | Revoke the database approval and deactivate (`deactivated`, or `restart-required` for connector/embedding plugins). Configuration approvals: 409. |
| `POST /api/v1/admin/plugins/rescan` | Re-scan the directory; activate approved plugins that are not loaded, deactivate loaded plugins without approval. |
| `POST /api/v1/admin/plugins/reindex` | Queue an indexing run for every project (`{"fullRebuild": false}`), 202. |

## Monitoring and observability

Browser session only (API keys and OAuth tokens never get monitoring data); changes need `X-Requested-With: ContextIndex`.
What is collected, retention and privacy: [OBSERVABILITY.md](OBSERVABILITY.md). Time ranges: `range=15m|1h|6h|24h|7d|30d|90d`
(default `24h`) or `from`/`to` (ISO 8601, at most 400 days); up to 6 hours minute buckets, beyond that hourly rollups.

**Project level** (`/api/v1/monitoring`, project read permission; server paths in messages are redacted for callers who cannot
manage the project, and always in exports):

| Endpoint | Response |
|---|---|
| `GET /api/v1/monitoring/notifications?projectId=&includeResolved=&limit=` | `NotificationList` `{open, critical, warning, items: [{id, kind, severity, title, message, projectId, createdAt, updatedAt, occurrences, resolvedAt, acknowledgedAt, acknowledgedBy, transient}]}` — project alerts for readers of the project, system alerts for administrators |
| `POST /api/v1/monitoring/notifications/{id}/acknowledge` | `NotificationItem` (project alerts: project managers; system alerts: administrators) |
| `GET /api/v1/monitoring/projects/{projectId}/indexing?history=50` | `ProjectIndexingAnalytics` `{projectId, name, enabled, files {registered, indexed, documentationFiles, codeFiles, otherFiles, unsupported, failed, pendingEmbeddings}, content {contentBytes, chunks, embeddedChunks, embeddingCoveragePercent, entities, relations, unresolvedRelations, sections, documentsByKind, entitiesByKind}, durations {lastRunSeconds, lastFullRebuildSeconds, averageFullRebuildSeconds, averageIncrementalSeconds, averageQueueWaitSeconds, filesPerSecond, readMegabytesPerSecond, embeddingsPerSecond}, freshness {lastSuccessfulIndex, ageHours, stale, lastRunStatus, running, queuedRuns, progress, effectiveIndexingMode}, embedding {profileId, provider, model, dimensions, modelKey, usesDefault, enabled}, reindex {documents, chunks, contentBytes, estimatedSeconds, basis}, history: [{runId, queuedAt, startedAt, durationSeconds, fullRebuild, status, trigger, filesDiscovered, filesChanged, filesFailed, chunksEmbedded, timings}]}` |
| `GET /api/v1/monitoring/projects/{projectId}/quality` | `KnowledgeQualityReport` `{relations, unresolvedRelations, ambiguousRelations, topUnresolvedTargets, brokenDocumentReferences, brokenDocumentReferenceSamples, missingHierarchyParents, ambiguousHierarchyParents, duplicateNumberings, hierarchyIssueSamples, duplicateEntityNames, duplicateEntitySamples, undocumentedEntities, undocumentedEntitiesByKind, undocumentedEntitySamples, entities, score}` |
| `GET /api/v1/monitoring/projects/{projectId}/usage?range=&groupBy=operation` | `RequestAnalytics` of the project's API and MCP requests; `groupBy` = `operation`, `status`, `statusClass`, `channel` or `transport` (no per-user or per-key data) |
| `GET /api/v1/monitoring/indexing/runs?projectId=&status=&trigger=&from=&to=&file=&fullRebuild=&offset=&limit=` | `{total, items: [IndexRunSummary]}`; runs now carry `timings` `{queueWaitMs, scanMs, readMs, parseMs, storeMs, corpusMs, linkMs, embedMs, bytesRead, cpuTimeMs, cpuPercent, peakWorkingSetBytes, filesPerSecond, embeddingsPerSecond}` (also in `/manage/runs` and `/indexing/status`) |
| `GET /api/v1/monitoring/indexing/runs/{runId}` | `{run, progress, diagnosticsBySeverity, diagnosticsByStage, failedFiles, canManage}` |
| `GET /api/v1/monitoring/indexing/runs/{runId}/log?level=&stage=&file=&q=&descending=&offset=&limit=` | `{total, items: [{timestamp, level (Debug/Information/Warning/Error), stage, component, path, line, attempts, message, diagnosticId}], pathsRedacted}`; `level` is the minimum level |
| `GET /api/v1/monitoring/indexing/runs/{runId}/log/export?format=json` (or `csv`, plus the log filters) | File download (`contextindex-index-log-<project>-<time>-<id>.json` / `.csv`) |
| `POST /api/v1/monitoring/indexing/runs/{runId}/retry-failed?fullRebuild=false` | 202 `{run, retriedFiles, analyzerErrorFiles, note}` (project managers; 409 when the run has no failed files) |

**Administrators** (`/api/v1/admin/monitoring`; the administrator role is re-checked in the database on every request):

| Endpoint | Response |
|---|---|
| `GET/PUT /api/v1/admin/monitoring/settings` | `MonitoringSettings` (validated; changes are audited as `monitoring-settings.updated`) |
| `GET /api/v1/admin/monitoring/dashboard` | `OperationsDashboard` `{generatedAt, version, deploymentMode, uptimeSeconds, monitoringEnabled, projects {total, enabled, indexed, stale, failing, running, queued}, knowledge {documents, chunks, embeddedChunks, entities, relations, unresolvedRelations, contentBytes}, indexing {runsLast24h, failedRunsLast24h, fileErrorsLast24h, pendingEmbeddings, lastSuccessfulIndex}, activity {apiLastHour, mcpLastHour, apiLast24h, mcpLast24h, mcpActiveStdioSessions, mcpActiveHttpClients}, resources (indicator), resourceDetails (snapshot), storage {provider, databaseSizeBytes, modelsBytes, dataDirectoryFreeBytes}, notifications}` |
| `GET /api/v1/admin/monitoring/resource-indicator` | `{timestamp, cpuPercent, processCpuPercent, memoryUsedPercent, memoryUsedBytes, memoryTotalBytes, processMemoryBytes, gpuPercent, gpuAvailable, activeIndexingRuns, status}` (`ok`, `warning`, `unknown`) |
| `GET /api/v1/admin/monitoring/resources` | `ResourceSnapshot` `{timestamp, platform, architecture, operatingSystem, runtime, cpu {model, physicalCores, logicalCores, hostPercent, processPercent}, memory {hostTotalBytes, hostAvailableBytes, hostUsedBytes, hostUsedPercent, processWorkingSetBytes, processPrivateBytes, gcHeapBytes, gcCommittedBytes}, container {inContainer, cgroupVersion, cpuLimitCores, memoryLimitBytes, memoryUsageBytes}, gpus [{name, source, utilizationPercent, memoryUsedBytes, memoryTotalBytes, temperatureCelsius}], gpuStatus, disk {volume, totalBytes, freeBytes, freePercent, readBytesPerSecond, writeBytesPerSecond, processReadBytesPerSecond, processWriteBytesPerSecond}, process {id, startedAt, uptimeSeconds, threads, threadPoolThreads, threadPoolPendingWorkItems, gen0Collections, gen2Collections, version}}` |
| `GET /api/v1/admin/monitoring/resources/history?metric=host.cpu.percent&range=1h&instance=` | `{range, from, to, resolutionMinutes, instance, instances, series: [{metric, points: [{start, average, min, max, samples}]}]}`; `metric` is repeatable: `host.cpu.percent`, `process.cpu.percent`, `host.memory.used_percent`, `host.memory.used_bytes`, `process.memory.working_set_bytes`, `process.memory.gc_heap_bytes`, `gpu.utilization_percent`, `gpu.memory.used_bytes`, `gpu.temperature_celsius`, `disk.free_bytes`, `disk.read_bytes_per_second`, `disk.write_bytes_per_second`, `process.threads`, `indexing.active_runs`, `container.memory.used_bytes` |
| `GET /api/v1/admin/monitoring/requests?channel=api&range=&groupBy=&projectId=&userId=&apiKeyId=&clientId=&authMethod=&instance=&operation=&transport=&maxGroups=` | `RequestAnalytics` `{channels, range, from, to, resolutionMinutes, groupBy, totals, statusCodes, groups: [{key, stats}], series: [{start, requests, failures, rateLimited, authFailures, averageMs, p95Ms}], distinctCallers, warnings, truncated}`; `stats` = `{requests, requestsPerSecond, failures, errorRatePercent, timeouts, timeoutRatePercent, cancellations, rateLimited, authFailures, averageMs, p50Ms, p95Ms, p99Ms, maxMs, requestBytes, responseBytes, averageResponseBytes, estimatedTokens}`; `channel` (repeatable) = `api`, `mcp-http`, `mcp`, `oauth`; `groupBy` = `operation`, `status`, `statusClass`, `channel`, `transport`, `user`, `apiKey`, `client`, `clientLabel`, `caller`, `project`, `authMethod`, `instance` |
| `GET /api/v1/admin/monitoring/requests/export?format=csv` (or `json`, plus the filters above) | Aggregated groups as CSV (formula-safe) or the `RequestAnalytics` JSON |
| `GET /api/v1/admin/monitoring/mcp?range=&groupBy=&projectId=&userId=&apiKeyId=&clientId=&transport=` | `McpAnalytics` `{tools (RequestAnalytics of tool calls), endpoint (stats of /mcp requests incl. auth failures and rate limits), byTransport, byClient, byClientLabel (untrusted), byUser, byProject, activeStdioSessions, activeHttpClients}` |
| `GET /api/v1/admin/monitoring/indexing?history=10` | `[ProjectIndexingAnalytics]` of every project |
| `GET /api/v1/admin/monitoring/search-quality?days=7` | `{periodDays, searches, failures, zeroResults, zeroResultPercent, lowConfidence, lowConfidencePercent, degraded, latencyByMode, latencyByChannel, days, topZeroResultQueries (only with query text recording), queryTextRecorded, freshness, referenceQueries}` |
| `GET/POST /api/v1/admin/monitoring/reference-queries`, `DELETE /api/v1/admin/monitoring/reference-queries/{id}` | Reference queries (`{"query": "orders table", "expectedPath": "docs/orders.md", "projectId": "shop", "mode": "hybrid"}`; at most 200; audited) |
| `POST /api/v1/admin/monitoring/reference-queries/evaluate` | `{queries, evaluated, hitAt1Percent, hitAt3Percent, hitAt10Percent, meanReciprocalRank, averageLatencyMs, items: [{id, query, projectId, expectedPath, mode, lastEvaluatedAt, lastRank, lastLatencyMs}]}` |
| `GET /api/v1/admin/monitoring/models?check=false` | `{profiles: [{profileId, displayName, provider, model, modelKey, dimensions, enabled, isDefault, projects, available, availabilityMessage, chunks, embeddedChunks, pendingChunks, reindexRequired, embeddingsPerSecond, queryAverageMs, queryP95Ms, queries, modelFilesBytes}], inactiveModelVectors, processWorkingSetBytes, embeddingParallelism, embeddingAcceleration, modelsDirectoryBytes, note}` |
| `GET /api/v1/admin/monitoring/budgets` | `{deploymentMode, items: [{category, name, value, unit, configuredBy, description}], indexingThrottleWaits, processWorkingSetBytes, processCpuPercent, notes}` |
| `GET /api/v1/admin/monitoring/diagnostics-package` | ZIP (`diagnostics.json`, `recent-errors.csv`, `indexing-runs.csv`, `README.txt`), sanitized; audited as `diagnostics.exported` |
| `POST /api/v1/admin/monitoring/alerts/evaluate` | Evaluates the alert thresholds now; `NotificationList` (409 when monitoring is disabled) |
| `POST /api/v1/admin/monitoring/retention/run` | Applies the monitoring retention now: `{minuteBuckets, hourlyBuckets, requestMinuteBuckets, requestHourlyBuckets, notifications, indexRuns, queryTexts}` (audited) |

## OAuth 2.1 / OpenID Connect endpoints

| Endpoint | Purpose |
|---|---|
| `GET /.well-known/oauth-authorization-server`, `GET /.well-known/openid-configuration` | Authorization server metadata (RFC 8414 / OIDC discovery) |
| `GET /.well-known/oauth-protected-resource[/mcp]` | Protected resource metadata for `/mcp` (RFC 9728) |
| `GET/POST /connect/authorize` | Authorization code flow (PKCE S256 required, `resource` = `https://<host>/mcp`), sign-in and consent |
| `POST /connect/token` | `authorization_code` and `refresh_token` grants (public clients: `client_id`, no secret) |
| `POST /connect/revoke` | Token revocation (RFC 7009) |
| `GET /.well-known/jwks` | Token signing keys |
| `POST /connect/register` | Dynamic client registration (RFC 7591), only with `RemoteMcp:AllowDynamicClientRegistration=true` |

## Examples

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/search?q=orders%20trigger&project=legacy"
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/graph/impact?key=table:sales.orders&diagram=true"
```

```csharp
using var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:5184") };
http.DefaultRequestHeaders.Add("X-Api-Key", Environment.GetEnvironmentVariable("CONTEXTINDEX_KEY"));
var search = await http.GetFromJsonAsync<JsonElement>("/api/v1/search?q=Orders&mode=hybrid&pageSize=5");
foreach (var hit in search.GetProperty("results").EnumerateArray())
    Console.WriteLine($"{hit.GetProperty("path")}:{hit.GetProperty("startLine")}  {hit.GetProperty("excerpt")}");
```
