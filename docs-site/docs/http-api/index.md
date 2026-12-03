---
title: HTTP API
description: The versioned HTTP API under /api/v1, its interactive reference at /api/docs, the OpenAPI document, the endpoint groups, conventions and common examples.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

ContextIndex has a JSON HTTP API under **`/api/v1`**. The web interface, scripts, CI jobs and other tools use the same API: search,
documents, the knowledge graph, impact analysis, project information and indexing status for everyone with read access; project
management, chat, monitoring, notifications and administration for signed-in users.

This section explains how to use the API. The reference of every endpoint, parameter and response is in two places: the
[API reference](./http-api/reference) of this site, generated from the OpenAPI document of this version, and the interactive
reference on **your own instance** at `/api/docs`, generated from the code of exactly the version you run.

| Page | Content |
|---|---|
| This page | Where the reference is, the endpoint groups, conventions, examples |
| [Authentication](./authentication.md) | Browser session, API keys, OAuth access tokens, the CSRF header, which endpoints need which role |
| [Errors](./errors.md) | The problem details format and every problem, status and code with its cause and solution |
| [Versioning and limits](./versioning.md) | Version policy, rate limits, page sizes and request size limits |
| [API reference](./http-api/reference) | Every endpoint with its access, parameters, request and response bodies, status codes and a `curl` example |

## The interactive reference: /api/docs {#the-interactive-reference-apidocs}

Open **`http(s)://<your host>/api/docs`** in the browser, for example `http://127.0.0.1:5184/api/docs` on a local installation. In the
web interface, the side navigation entry <span class="ci-ui" data-key="NavApiDocs">API docs</span> and the button of the same name on the
<span class="ci-ui" data-key="NavDevelopers">Developers</span> page open it in a new tab.

| Property | Behaviour |
|---|---|
| Who can open it | Signed-in browser sessions only. A request with an API key or an OAuth token gets `403`. |
| What it shows | Every operation of `/api/v1`, grouped by tag, with descriptions, defaults, allowed values, limits, the problem responses and realistic named examples for parameters and JSON bodies (the example selector fills the request). |
| Trying requests | Requests are sent from the page itself. While you are signed in, the browser attaches your session cookie automatically: the *Cookie* scheme needs no input. To try a request with an API key, choose **Bearer** in the authentication panel (it is preselected) and paste `cix_…`; with the Bearer field left empty the request falls back to your session. Nothing you enter is stored in the browser. |
| State-changing operations | They list the required header `X-Requested-With: ContextIndex`, prefilled (see [the CSRF header](./authentication.md#the-csrf-header)). |
| Offline | The page loads nothing from outside your server: no telemetry, no AI agent, no MCP integration and no web fonts. |

### Language of the reference {#language-of-the-reference}

The reference follows the **UI language** you chose in ContextIndex (the language picker stores it in the culture cookie):

- the interface of the reference itself (buttons, panels) is shown in that language, right to left for Arabic;
- the descriptions of the API (introduction, group names, summaries, parameter and schema descriptions, example titles) are translated:
  the page loads the document as `/openapi/v1.json?lang=<code>` (`de`, `fr`, `es`, `it`, `pt`, `tr`, `el`, `ar`).

Machine-relevant parts are never translated: paths, operation ids, tag names, schema names, enum values, parameter names and JSON
examples are the same in every language. Without `lang` (or with `lang=en` or an unknown code) the document is English, so code
generators always get the same file.

:::note[Error messages are English]

The messages in API and MCP error responses are English in every language; they do not depend on `Accept-Language`. The web interface
shows the same service messages translated.

:::

## The OpenAPI document {#the-openapi-document}

| | |
|---|---|
| URL | `/openapi/v1.json` (optionally `?lang=<code>` for translated descriptions) |
| Format | OpenAPI **3.1** |
| Access | Any authenticated caller: browser session, API key or OAuth access token. Anonymous requests get `401`. |
| Scope | The HTTP API under `/api/v1` only. The browser form endpoints under `/account` and `/culture`, the MCP endpoint `/mcp` and the OAuth endpoints under `/connect` are not part of it. |

On the <span class="ci-ui" data-key="NavDevelopers">Developers</span> page, the button <span class="ci-ui">OpenAPI (JSON)</span> opens it in the browser. Download
it for a client generator:

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" -o contextindex-openapi.json http://127.0.0.1:5184/openapi/v1.json
```

The document declares three security schemes, and every operation lists the schemes it accepts:

| Scheme | Type | Accepted by |
|---|---|---|
| `ApiKey` | header `X-Api-Key` | Knowledge and graph explorer endpoints; management and administration endpoints with a key that has the `write` or `admin` scope |
| `Bearer` | `Authorization: Bearer cix_…` (OAuth access tokens use the same header) | Knowledge and graph explorer endpoints; management and administration endpoints with a key that has the `write` or `admin` scope |
| `Cookie` | the browser session cookie `ContextIndex.Auth` | Every protected endpoint; the only scheme of the endpoints that need an interactive session |

`GET /api/v1/health` has no security requirement. Every operation also names who may call it and its rate limit in the extensions
`x-contextindex-access` and `x-contextindex-rate-limit` (see [Access in the OpenAPI document](./http-api/reference#openapi-extensions)).

## Endpoint groups {#endpoint-groups}

The groups are the tags of the reference. "Read" means any authenticated caller with read access to the project (browser session, API
key or OAuth token); "Session" means a signed-in browser session or an API key with the `write` scope. Details per role: [Authentication](./authentication.md#who-may-call-what).

| Group (tag) | Paths | Access | What it is for |
|---|---|---|---|
| [System](./http-api/reference/system) | `GET /api/v1/health` | Anonymous | Liveness probe: `{"status": "ok", "product": "ContextIndex", "version": "…"}` |
| [Knowledge](./http-api/reference/knowledge) | `/api/v1/search`, `/documents/{id}`, `/projects`, `/projects/{projectId}`, `/projects/{projectId}/document`, `/projects/{projectId}/documents`, `/projects/{projectId}/hierarchy`, `/entities`, `/entities/details`, `/tables/{name}`, `/graph/trace`, `/graph/impact`, `/graph/mermaid`, `/indexing/status` | Read | Search, read documents, find entities, table details, dependency traces, impact analysis, Mermaid diagrams, project statistics and indexing status |
| [Graph explorer](./http-api/reference/graph-explorer) | `/api/v1/graph/explorer/files`, `/architecture`, `/knowledge`, `/cross-project`, `/{view}/mermaid` | Read | The bounded graphs of the [Graph explorer](../user-guide/graph-explorer.mdx) |
| [Project management](./http-api/reference/project-management) | `/api/v1/manage/projects…` | Session | Create, change and delete projects, queue indexing runs, Git state of the folders |
| [Indexing](./http-api/reference/indexing) | `/api/v1/manage/runs…` | Session | Recent runs, cancel a run, indexing diagnostics |
| [Project databases](./http-api/reference/project-databases) | `/api/v1/manage/projects/{projectId}/storage…`, `/api/v1/admin/storage…` | Session | The database of a project: status, connection check, moving it to another database |
| [API keys](./http-api/reference/api-keys) | `/api/v1/account/api-keys` | Session | Create, list and revoke your own API keys |
| [Reports](./http-api/reference/reports) | `/api/v1/reports/statistics`, `/summary.html`, `/summary.pdf` | Session | Statistics and the summary report |
| [Chat](./http-api/reference/chat) | `/api/v1/chat…` | Session | AI chat conversations (answers stream as `text/event-stream`), memory, your own chat usage |
| [Monitoring](./http-api/reference/monitoring) | `/api/v1/monitoring…` | Session | Alerts, indexing analytics, knowledge quality, run logs |
| [My notifications](./http-api/reference/my-notifications) | `/api/v1/account/notifications…` | Session | Your own notification preferences, Telegram and personal webhook |
| [Administration](./http-api/reference/administration) | `/api/v1/admin/settings`, `/users`, `/permissions`, `/audit`, `/source-policy`, `/models`, `/embedding-profiles`, `/project-embeddings`, `/plugins`, `/updates`, `/usage-statistics`, `/oauth-clients` | Administrator session | System settings, users and permissions, audit log, embedding models, plugins, updates, usage statistics, OAuth clients |
| [Chat administration](./http-api/reference/chat-administration) | `/api/v1/admin/chat…` | Administrator session | Chat models, downloads, runtime, settings, analytics |
| [Monitoring administration](./http-api/reference/monitoring-administration) | `/api/v1/admin/monitoring…` | Administrator session | Dashboard, resources, request and MCP analytics, search quality, diagnostics package, retention |
| [Notification administration](./http-api/reference/notification-administration) | `/api/v1/admin/notifications…` | Administrator session | Channels, webhooks, deliveries |
| [Database connectors](./http-api/reference/database-connectors) | `/api/v1/admin/database-connectors…` | Administrator session | The PostgreSQL connection for project databases |
| [Management database](./http-api/reference/management-database) | `/api/v1/admin/database…` | Administrator session | The database of users, settings and projects |
| [Plugins](./http-api/reference/plugins) | `/api/v1/ui-contributions…` | Read, Session | The pages, sections, cards, top-bar items, settings and themes of plugins: content, buttons and settings |

The OAuth 2.1 endpoints (`/.well-known/…`, `/connect/authorize`, `/connect/token`, `/connect/revoke`, `/connect/register`) serve MCP
clients; they are described in [Remote MCP over HTTP](../mcp/remote-mcp.md).

## Conventions {#conventions}

- **JSON.** Requests and responses are JSON with `camelCase` names; enums are strings (`"Queued"`, `"keyword"`); properties whose value
  is `null` are left out of responses. Send bodies with `Content-Type: application/json` (otherwise `415`).
- **Other formats:** `/api/v1/graph/mermaid` and `/graph/explorer/{view}/mermaid` answer `text/plain`, `/reports/summary.html` HTML,
  `/reports/summary.pdf` a PDF, the `*.csv` endpoints CSV and the chat answer `text/event-stream`.
- **Errors** are RFC 9457 problem details (`application/problem+json`) in every environment: see [Errors](./errors.md).
- **No caching.** Responses of `/api`, `/mcp` and `/connect` carry `Cache-Control: no-store`.
- **Per-project authorization.** Every project is authorized on its own and read from its own database. A project you cannot read
  behaves like one that does not exist (`404`), and a search over several projects only returns results of readable projects.
- **Long operations** (indexing, database moves, model downloads) start a background job and answer `202 Accepted`; follow the job with
  its status endpoint.
- **Repeated parameters.** Parameters such as `project` and `kind` can be repeated (`project=shop&project=erp`), at most 50 values each.

### Pagination {#pagination}

Three paging styles are used. All are validated: values below the minimum are a `400`, values above the documented maximum are
**reduced** to it (no error).

| Style | Parameters | Used by | Response |
|---|---|---|---|
| Pages | `page` (from 1) and `pageSize` | `/search` (10 per page, at most the system setting `SearchMaxPageSize`, 50 by default), `/entities` (25, at most 100) | `page`, `pageSize`, `totalResults`, `hasMore` (search); `items`, `hasMore` (entities) |
| Offset | `offset` (from 0) and `limit` | `/projects/{projectId}/documents` (100, at most 500), `/manage/runs/diagnostics` (100), the monitoring run lists and logs | the items, with `total` where the endpoint has one |
| Lines | `startLine`, `endLine`, `maxLines` | `/documents/{id}` and `/projects/{projectId}/document` (400 lines, at most 2,000) | `startLine`, `endLine`, `totalLines`, `truncated`, `nextStartLine` |

All defaults and maximums: [Versioning and limits](./versioning.md#page-sizes).

## Examples {#examples}

The examples use an API key in the environment variable `CONTEXTINDEX_KEY` and a local instance on `http://127.0.0.1:5184`. Create the
key under <span class="ci-ui" data-key="NavApiAccess">API Access</span> in the web interface (see [API access](../user-guide/api-access.mdx)); the secret is shown
once.

### Search {#example-search}

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" \
  "http://127.0.0.1:5184/api/v1/search?q=orders%20cancelled&project=shop-docs&pageSize=5"
```

```powershell
$headers = @{ "X-Api-Key" = $env:CONTEXTINDEX_KEY }
$r = Invoke-RestMethod -Headers $headers "http://127.0.0.1:5184/api/v1/search?q=orders%20cancelled&project=shop-docs&pageSize=5"
$r.results | Select-Object citation, excerpt
```

The response (shortened):

```json
{
  "query": "orders cancelled", "modeRequested": "hybrid", "modeUsed": "keyword", "page": 1, "pageSize": 5,
  "totalResults": 2, "hasMore": false, "projectsSearched": ["shop-docs"],
  "results": [
    { "documentId": 1099511627777, "projectId": "shop-docs", "projectName": "Shop documentation", "storage": "sqlite",
      "source": "docs", "path": "orders.md", "title": "Orders", "kind": "markdown", "headingPath": "Orders > Cancellation",
      "startLine": 5, "endLine": 7, "excerpt": "An order can be cancelled until it is shipped.", "score": 0.6811,
      "matchedBy": "keyword", "citation": "shop-docs/docs/orders.md:5-7", "alsoFoundIn": [] }
  ],
  "relatedEntities": [ { "key": "table:sales.orders", "kind": "table", "name": "orders", "projectId": "shop-docs" } ],
  "warnings": [], "projects": [ { "id": "shop-docs", "name": "Shop documentation", "storage": "sqlite", "status": "searched" } ],
  "failedProjects": [], "partial": false
}
```

- `mode` is `hybrid` (default), `keyword` or `semantic`. `modeUsed` says what was actually used: without an embedding model, hybrid
  search falls back to keyword search.
- Without `project`, all readable projects are searched, each in its own database. When a project's database cannot be read, the
  search still answers: that project is listed in `failedProjects`, its entry in `projects` has `"status": "failed"` and `partial` is
  `true`.
- Further filters: `kind` (document kinds, repeatable), `branch`, `pathPrefix`, `approvedOnly`, `committedOnly`, `includeLinked`,
  `collapseDuplicates`.
- While a search reranker plugin is selected for the projects, `reranking` says whether it re-ordered the leading results (`status`
  `applied`, `fallback` or `skipped`, with `reranker`, `name`, `candidates`, `durationMs` and `reason`); reranked results carry
  `reranked` and `rerankScore`. See [Reranking](./user-guide/search#reranking).

### Read a document {#example-document}

By id (from a search result) or by project and path:

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/documents/1099511627777?startLine=1&maxLines=200"
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/projects/shop-docs/document?path=docs/orders.md"
```

`path` is `<source folder name>/<relative path>` or the relative path alone. The response has `document` (metadata), `content` and the
paging fields; when `truncated` is `true`, request the next part with `startLine=<nextStartLine>`. `outline=true` returns the outline of
the document.

### Impact analysis {#example-impact}

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/graph/impact?key=table:sales.orders&diagram=true"
```

```powershell
Invoke-RestMethod -Headers $headers "http://127.0.0.1:5184/api/v1/graph/impact?key=table:sales.orders&depth=3"
```

`key` is an entity key (`table:sales.orders`) or a name; find keys with `GET /api/v1/entities?name=orders`. A name that matches several
entities is a `409` with the `candidates` to choose from (see [Errors](./errors.md#ambiguous-entity)). By default verified and documented
relationships are used; `minimumCertainty=inferred` (or `includeInferred=true`) adds inferred ones. `diagram=true` adds a Mermaid
diagram.

### Trigger indexing {#example-indexing}

Queuing an indexing run is a **management** operation: it needs the manage permission for the project, with a signed-in browser session
and the CSRF header or with an API key that has the `write` scope (a read-only key gets `403`). For unattended indexing, use such a key, the indexing schedule of the project or the command line
([contextindex index](../cli/index-command.md)).

A script can sign in like the browser does (a local account; not possible with single sign-on):

```powershell
$base = "http://127.0.0.1:5184"
$login = Invoke-WebRequest "$base/account/login" -SessionVariable session
$token = ($login.InputFields | Where-Object name -eq "__RequestVerificationToken").value
Invoke-WebRequest "$base/account/login" -WebSession $session -Method Post -Body @{
  "__RequestVerificationToken" = $token; userName = "admin"; password = $env:CONTEXTINDEX_PASSWORD } | Out-Null

$run = Invoke-RestMethod "$base/api/v1/manage/projects/shop-docs/index" -WebSession $session -Method Post `
  -Headers @{ "X-Requested-With" = "ContextIndex" } -ContentType "application/json" -Body '{"fullRebuild": false}'
$run.status   # Queued
```

The answer is `202 Accepted` with the run (`id`, `status` `Queued`, `trigger` `Api`). `{"fullRebuild": true}` rebuilds the whole
index. Follow the run with `GET /api/v1/indexing/status?projectId=shop-docs` (also with an API key) or
`GET /api/v1/manage/runs?projectId=shop-docs`.

The `Location` header of the answer points to `GET /api/v1/monitoring/indexing/runs/{runId}`: the run's status, timings and live
progress, with a browser session or a key with the `write` scope (like *retry failed files*). A created project (`POST /api/v1/manage/projects`) answers with the
`Location` `GET /api/v1/manage/projects/{id}`, a reference query with `GET /api/v1/admin/monitoring/reference-queries/{id}` and a system
webhook with `GET /api/v1/admin/notifications/webhooks/{id}`; all of them answer.

### C# {#example-csharp}

```csharp
using var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:5184") };
http.DefaultRequestHeaders.Add("X-Api-Key", Environment.GetEnvironmentVariable("CONTEXTINDEX_KEY"));
var search = await http.GetFromJsonAsync<JsonElement>("/api/v1/search?q=Orders&mode=hybrid&pageSize=5");
foreach (var hit in search.GetProperty("results").EnumerateArray())
    Console.WriteLine($"{hit.GetProperty("citation")}  {hit.GetProperty("excerpt")}");
```

## Related pages {#related-pages}

- [Authentication](./authentication.md), [Errors](./errors.md), [Versioning and limits](./versioning.md).
- [API access](../user-guide/api-access.mdx): creating API keys in the web interface.
- [MCP](../mcp/index.md): the same knowledge for coding agents through the Model Context Protocol.
- [CLI reference](../cli/index.md): indexing and searching from the command line.
