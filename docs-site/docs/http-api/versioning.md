---
title: Versioning and limits
description: The API version and the compatibility rules, rate limits with their configuration, page sizes, request size limits and long-running operations.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

## Versions {#versions}

The version of the API is part of the path: **`/api/v1`**. It is the only version; the OpenAPI document is `/openapi/v1.json`.

The API is versioned together with the product. ContextIndex follows [Semantic Versioning](https://semver.org): one version describes the
whole product, and the web interface, the HTTP API, both MCP transports, the CLI and the container image of a build carry the same
version. `GET /api/v1/health` (anonymous) tells which version a server runs:

```json
{ "status": "ok", "product": "ContextIndex", "version": "0.9.0-beta.1" }
```

| Release | What it may change in the API |
|---|---|
| **MAJOR** (`2.0.0`) | Incompatible changes of the HTTP API, the MCP tools, the configuration or the plugin API |
| **MINOR** (`1.3.0`) | New features: new endpoints, new optional parameters, new response properties |
| **PATCH** (`1.2.4`) | Fixes only |

:::warning[Public beta: 0.x versions]

While the major version is `0` (`0.9.0`, `0.10.0`, …) ContextIndex is a public beta: incompatible changes are still possible in a MINOR
release. They are called out in the CHANGELOG (in the app: <span class="ci-ui" data-key="ChatOriginReleaseNotes">Release notes</span>). The rules above apply from
`1.0.0` on.

:::

ContextIndex sends no deprecation or sunset headers. To stay compatible:

- read the release notes before an upgrade, and check the version with `/api/v1/health`;
- generate clients from the `/openapi/v1.json` of the version you run (it is generated from the code of that version);
- ignore response properties your client does not know: new properties can appear in MINOR releases, and properties whose value is
  `null` are left out of responses.

## Rate limits {#rate-limits}

Rate limits protect the server from runaway scripts and from guessing passwords and tokens. A rejected request gets `429` with
`Retry-After` (seconds) and, for API, MCP and OAuth callers, a [problem response](./errors.md#too-many-requests).

| Policy | Applies to | Partition | Default | Configuration (`ContextIndex:RateLimiting:…`) |
|---|---|---|---|---|
| API | Every `/api/v1` endpoint except `/health` and plugin administration; the MCP endpoint `/mcp` | API key, else user, else client address | Token bucket: holds **240** requests (`ApiBurst`, by default a whole minute), refilled with **240** tokens every minute (`ApiRequestsPerMinute`) but never above the bucket size; up to **20** further requests wait in a queue (`ApiQueueLimit`) | `ApiRequestsPerMinute` (default: `ContextIndex:RemoteMcp:RequestsPerMinute`, which is `240`), `ApiBurst` (default: the same as `ApiRequestsPerMinute`; an explicit value wins), `ApiQueueLimit` (`20`) |
| Plugin administration | `/api/v1/admin/plugins…` | API key, else user, else client address | **30** requests per minute (fixed window, no queue) | `PluginAdminRequestsPerMinute` |
| Sign-in | The sign-in form, the first-run setup, dynamic client registration (`/connect/register`) | Client address | **10** attempts per **5 minutes** (fixed window) | `AuthPermitLimit`, `AuthWindow` (`00:05:00`) |
| OAuth | `/connect/authorize`, `/connect/token`, `/connect/revoke` | Client address | **60** requests per minute (fixed window) | – (fixed) |

- **Partition.** Each API key has its own budget, independent of its owner's other keys and of the owner's browser session. Requests
  without a key count per user; anonymous requests per client address. In Central mode behind a reverse proxy, the client address is
  taken from `X-Forwarded-For` only for trusted proxies (`ContextIndex:TrustedProxies`, `ContextIndex:TrustedNetworks`).
- **A whole minute at once.** By default a caller can send all 240 requests of a minute without waiting. Earlier versions set the bucket
  to half the per-minute limit, so a caller was rejected after 120 requests; set `ApiBurst` explicitly if you want short bursts to be
  smaller than the per-minute limit.
- **Queued requests wait.** When the bucket is empty, up to `ApiQueueLimit` requests of the same caller wait (oldest first) until the
  next refill, which can take up to a minute. Clients with short timeouts see these as timeouts, not as `429`.
- **Not limited:** `GET /api/v1/health`, `/openapi/v1.json`, `/api/docs` and the pages of the web interface. Searches, impact analyses
  and reports in the web interface run inside the browser connection and have their own limit: at most 4 at the same time per user
  (`InteractiveConcurrency`); more are queued, and beyond the queue the interface shows
  <span class="ci-msg">Too many operations are running for your account. Please wait and try again.</span>
- **Changes** of these settings take effect after a restart.
- Rejected requests are counted in the request analytics (`rateLimited`), see [API analytics](../user-guide/api-analytics.mdx).

:::tip[Many requests from one script]

Give each script or CI job its own API key: it gets its own budget, and the analytics show which one used it. Read `Retry-After` and wait
that long; do not retry immediately. When a single job really needs more, raise `ApiRequestsPerMinute`; `ApiBurst` follows it unless you set it.

:::

Example configuration (environment variables of the web host):

```bash
ContextIndex__RateLimiting__ApiRequestsPerMinute=600
ContextIndex__RateLimiting__ApiBurst=300      # optional: by default the bucket holds 600, a whole minute
ContextIndex__RateLimiting__ApiQueueLimit=50
```

All configuration keys: [Configuration reference](../administration/configuration-reference.mdx).

## Page sizes {#page-sizes}

Values below the minimum are a `400`; values above the maximum are reduced to the maximum without an error.

| Endpoint | Parameters | Default | Maximum |
|---|---|---|---|
| `GET /api/v1/search` | `page` (from 1), `pageSize` | 10 per page (system setting `SearchDefaultPageSize`) | 50 (system setting `SearchMaxPageSize`) |
| `GET /api/v1/entities` | `page`, `pageSize` | 25 | 100 |
| `GET /api/v1/documents/{id}`, `GET /api/v1/projects/{projectId}/document` | `startLine`, `endLine`, `maxLines` | 400 lines | 2,000 lines |
| `GET /api/v1/projects/{projectId}/documents` | `offset`, `limit` | 100 | 500 |
| `GET /api/v1/projects/{projectId}/hierarchy` | `maxDepth`, `maxNodes` | 6 levels, 500 sections | – |
| `GET /api/v1/entities/details` | `limit` (relationships per direction) | 50 | – |
| `GET /api/v1/graph/trace`, `/graph/impact`, `/graph/mermaid` | `depth`, `maxNodes` | 3 levels (`GraphDefaultDepth`), 100 nodes (`GraphDefaultNodeLimit`) | 8 levels (`GraphMaxDepth`), 1,000 nodes (`GraphMaxNodeLimit`) |
| `GET /api/v1/graph/explorer/…` | `maxNodes`, `maxEdges`, `depth`, `expand` | 1–2 levels; four edges per node | the graph limits of the system settings; at most 40 `expand` values |
| `GET /api/v1/indexing/status` | – | the 20 most recent runs | – |
| `GET /api/v1/manage/runs` | `limit` | 50 | – |
| `GET /api/v1/manage/runs/diagnostics` | `offset`, `limit` | 100 | – |
| `GET /api/v1/monitoring/indexing/runs` | `offset`, `limit` | 50 | – |
| `GET /api/v1/monitoring/indexing/runs/{runId}/log` | `offset`, `limit` | 200 | – |
| `GET /api/v1/monitoring/notifications` | `limit` | 100 | – |
| `GET /api/v1/admin/audit` | `limit` | 200 | 2,000 |
| `GET /api/v1/admin/notifications/deliveries` | `limit`, `before` | 100 | – |
| `GET /api/v1/admin/storage/jobs` | `limit` | 50 | – |
| `GET /api/v1/admin/monitoring/resources/live` | `seconds` | 300 | 900 |
| `GET /api/v1/reports/statistics` and the reports | `days` | 30 | 3,660 |

The system settings are changed under [Settings](../administration/settings.mdx). Every endpoint's parameters, with their defaults and
limits, are also listed in `/api/docs`.

## Request size limits {#request-size-limits}

| What | Limit |
|---|---|
| Repeated query parameters (`project`, `kind`, `relationKind`, …) | 50 values per parameter |
| Search text `q` | 1,000 characters |
| JSON bodies of plugin administration | 16,384 bytes (16 KB) |
| Plugin license files | 64 KB |
| Plugin packages (`.cipkg`) | `ContextIndex:Plugins:MaxPackageSizeMegabytes`, default 64 MB (1–512) |
| Chat memory notes | 20,000 characters |
| Every other request body | The web server's default limit (30,000,000 bytes, about 28.6 MB) |

Larger requests are answered with `413`, see [Errors](./errors.md#too-large).

## Long-running operations and timeouts {#long-running-operations}

The API sets no request timeout of its own. Operations that take long do not keep the request open: they start a background job and answer
`202 Accepted` with the job, which you then poll.

| Operation | Start | Follow |
|---|---|---|
| Indexing run | `POST /api/v1/manage/projects/{id}/index` | `GET /api/v1/indexing/status?projectId=…`, `GET /api/v1/manage/runs` |
| Moving a project to another database | `POST /api/v1/manage/projects/{projectId}/storage/change` | `GET /api/v1/admin/storage/jobs/{id}` (the `Location` header) |
| Embedding model download | `POST /api/v1/admin/models/{id}/download` | `GET /api/v1/admin/models` |
| Chat model download | `POST /api/v1/admin/chat/downloads` | `GET /api/v1/admin/chat/downloads` |
| Update download | `POST /api/v1/admin/updates/download` | `GET /api/v1/admin/updates/download` |

A chat answer streams over the open request (`text/event-stream`); closing the connection stops the generation and stores the partial
answer as stopped. Graph queries are bounded by the node, edge and depth limits above, not by time; a result that hit a limit says so in
its completeness information (`truncated`, `depthLimitReached`).

## Related pages {#related-pages}

- [HTTP API](./index.md), [Authentication](./authentication.md), [Errors](./errors.md).
- [Configuration reference](../administration/configuration-reference.mdx) and [Settings](../administration/settings.mdx).
- [API analytics](../user-guide/api-analytics.mdx): requests, failures and rate-limited calls.
