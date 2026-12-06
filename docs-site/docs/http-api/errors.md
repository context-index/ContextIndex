---
title: Errors
description: The problem details format (RFC 9457) of every HTTP API error, the problem codes, validation errors, rate limiting, size limits, and the cause and solution of each.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Every error of `/api/...` is a **problem details** object (RFC 9457, formerly RFC 7807) with the content type
`application/problem+json`, in every environment, Development included. Responses never contain stack traces, SQL, file system
internals of the server, request headers or cookies: unexpected errors are logged on the server and answered with a generic message.

## The format {#the-format}

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Not found",
  "status": 404,
  "detail": "The document was not found or you do not have access to it.",
  "traceId": "00-af04fd4b3ac6e222689bbb080e2995f4-f07eb072d99f86e4-02"
}
```

| Member | Meaning |
|---|---|
| `type` | A link to the HTTP status in RFC 9110 (for `429`: RFC 6585, `https://tools.ietf.org/html/rfc6585#section-4`; `about:blank` for a status without such a link). It describes the status, not the ContextIndex problem. |
| `title` | A short, fixed summary of the problem kind, for example `Invalid request`, `Forbidden`, `Conflict`; otherwise the reason phrase of the status. |
| `status` | The HTTP status code, repeated. |
| `detail` | What exactly went wrong, in English. Show it to the user. A problem without a message of its own gets a sentence for its status, for example <span class="ci-msg">The request conflicts with the current state of the resource.</span> |
| `traceId` | The W3C trace id of the request. Quote it when you report a problem: the server log entry of the request carries the same id. |
| `errors` | Validation problems only: an object with one entry per offending field, each a list of messages. |
| `code` | Only for problems a client should handle in code: a stable identifier, see [Problem codes](#problem-codes). |
| Further members | Some problems add data: `candidates`, `reasons`, `role`, `fix`, `fallbackProvider`, `projectId`, `releasesUrl`. |

Every problem the server writes has `type`, `title`, `status` and `detail`, plus `traceId`: the server completes the members a problem
lacks before it is sent. Write clients against `status` and, where present, `code`. `title` and `detail` are for people: `detail` can change between versions.

:::note[English messages]

API and MCP error messages are English in every UI language and for every `Accept-Language`. The web interface shows the same service
messages translated.

:::

## Validation errors (400) {#validation-errors}

Parameters are validated before the endpoint runs. A validation problem names every offending field in `errors`, and `detail` repeats the
first one as `field: message`:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Invalid request", "status": 400,
  "detail": "mode: 'fuzzy' is not allowed. Allowed values: hybrid, keyword, semantic.",
  "errors": { "mode": ["'fuzzy' is not allowed. Allowed values: hybrid, keyword, semantic."] },
  "traceId": "00-…"
}
```

| Message (in `errors`) | Cause | Solution |
|---|---|---|
| The parameter's own message, for example <span class="ci-msg">The search text is required.</span> (`q`); otherwise <span class="ci-msg">This parameter is required.</span> | A required parameter is missing or blank (`q`, `key`, `path`, `repository`, …) | Send the parameter. |
| <span class="ci-msg">'\{value}' is not allowed. Allowed values: \{list}.</span> | A value outside a closed set (`mode`, `direction`, `minimumCertainty`, `storage`, `format`, `range`, `groupBy`, …), compared case-insensitively | Use one of the listed values. |
| <span class="ci-msg">Must be at least \{n}.</span> | A number below its minimum (`page=0`, `offset=-1`, `pageSize=0`) | Use a number at or above the minimum. Values **above** a maximum are not an error: they are reduced to the limit. |
| <span class="ci-msg">At most \{n} characters are allowed.</span> | A text longer than its maximum (for example `q` longer than 1,000 characters) | Shorten the text. |
| <span class="ci-msg">'\{value}' is not valid here: expected \{what}.</span> | A value that cannot be read as the parameter's type: `page=abc` (<span class="ci-msg">expected a whole number</span>), `sourceId=not-a-guid` (<span class="ci-msg">expected a GUID such as 3f9c2a7e-5b1d-4c8e-9a6f-2d7b8e1c4a90</span>), a date (<span class="ci-msg">expected a date and time such as 2026-11-22T08:30:00Z</span>), `true`/`false` | Send the value in the expected form. For closed sets the message lists the allowed values. |

A different `400` without `errors`, title `Invalid request`:

| Detail | Cause | Solution |
|---|---|---|
| <span class="ci-msg">At most 50 values are allowed for '\{name}'.</span> | A repeated parameter (`project`, `kind`, `relationKind`, …) was sent more than 50 times | Send at most 50 values, or leave the filter out to use all. |

### Request bodies {#request-bodies}

| Status | Message | Cause | Solution |
|---|---|---|---|
| 400 | <span class="ci-msg">body: The request body is not valid JSON (line 1, position 14).</span> | JSON syntax error; the position points at it | Fix the JSON. |
| 400 | <span class="ci-msg">expiresInDays: Expected a whole number (line 1, position 32).</span> | A value of the wrong type; the field is named (nested fields as `options.temperature`, list items as `folders[0].path`). The expected type is one of: a whole number, a number, true or false, a text value (JSON string), a GUID, a date and time, a list (JSON array), an object, or an enum (<span class="ci-msg">one of: …</span>). | Send the value with the right JSON type. |
| 400 | <span class="ci-msg">This property is required.</span> (per missing property) | Required properties of the body are missing | Add them. |
| 400 | <span class="ci-msg">body: A JSON request body is required.</span> | The endpoint needs a body and none was sent | Send a JSON body (`{}` where everything is optional). |
| 415 | <span class="ci-msg">Send the request body as JSON with the header Content-Type: application/json.</span> (title `Unsupported media type`) | The body was sent with another content type | Set `Content-Type: application/json`. |

### Rules checked by the services {#service-validation}

Rules that depend on more than one value or on stored data (a project folder outside the allowed roots, an unknown embedding profile,
invalid system settings, an API key name) are checked by the service. They are a `400` with title `Validation failed` and `errors`
keyed by the property, for example `Folders[docs].Path` for a folder of a project or `SearchDefaultPageSize` for a system setting. A rule
between two values is reported on the value that breaks it. Like the other validation problems, `detail` repeats the first error as
`field: message`; `errors` holds all of them.

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed", "status": 400,
  "detail": "Folders[docs].Path: An absolute folder path is required.",
  "errors": { "Folders[docs].Path": ["An absolute folder path is required."] },
  "traceId": "00-…"
}
```

A service rule that names a query parameter (for example <span class="ci-msg">'from' must be before 'to'.</span>) is a validation problem
for that parameter (title `Invalid request`).

## Authentication and authorization {#authentication-and-authorization}

| Status | Title | Detail | Cause | Solution |
|---|---|---|---|---|
| 401 | `Unauthorized` | <span class="ci-msg">Authentication is required: sign in to the web UI (browser session) or send an API key as 'Authorization: Bearer cix_...'.</span> | No credential, or an unknown, expired or revoked API key, or the key's owner is disabled, or an invalid OAuth token | Send a valid key; create a new one if it expired. |
| 403 | `Forbidden` | <span class="ci-msg">You are authenticated but not allowed to do this: the endpoint needs another role or project permission, an API key with the write or admin scope (beyond knowledge reads), or a browser session.</span> | An API key without the needed scope, or an OAuth token, on a management, chat, monitoring or administration endpoint, or a missing role | Use a key with the needed [scope](./authentication.md#key-scopes) or a browser session with the needed role, see [Who may call what](./authentication.md#who-may-call-what). |
| 403 | `Forbidden` | <span class="ci-msg" data-key="AdministratorRequired">Administrator permission is required.</span> | An administration endpoint, called by a non-administrator (re-checked in the database on every request) | Ask an administrator. |
| 403 | `Forbidden` | <span class="ci-msg" data-key="CannotManageProject">You cannot manage this project.</span> or <span class="ci-msg">You cannot manage project '\{0}'.</span> | Changing, indexing or cancelling runs of a project without the manage permission | Ask for the Manage permission on the project. |
| 403 | `Forbidden` | <span class="ci-msg" data-key="Svc_ProjectCreateAdminOnly">Only administrators can create projects.</span> | Creating a project without the administrator role | Ask an administrator. |
| 403 | `CSRF check failed` | <span class="ci-msg">Missing X-Requested-With: ContextIndex header.</span> | A state-changing request with the session cookie but without the CSRF header | Add `X-Requested-With: ContextIndex`, see [the CSRF header](./authentication.md#the-csrf-header). |

Other `403` messages come from the services, for example the API key messages on [Authentication](./authentication.md#creating-a-key).

## Not found and method not allowed {#not-found}

| Status | Detail | Cause | Solution |
|---|---|---|---|
| 404 | <span class="ci-msg">No API endpoint matches \{METHOD} \{path}. See /api/docs for the available endpoints.</span> | The path does not exist (a typo, a missing `/v1`, or an endpoint of another version) | Check the path in `/api/docs`. |
| 404 | <span class="ci-msg">The resource does not exist or is not accessible.</span>, or a specific message such as <span class="ci-msg" data-key="DocumentNotFound">The document was not found or you do not have access to it.</span>, <span class="ci-msg">Project '\{id}' was not found.</span>, <span class="ci-msg">No indexed entity matches '\{key}'.</span> | The object does not exist, **or** you may not read it (the two cases are deliberately indistinguishable) | Check the id or key; ask for read access to the project. Document ids change when a project moves to another database. |
| 405 | <span class="ci-msg">\{METHOD} is not supported by \{path}. Allowed: \{methods}.</span> (title `Method not allowed`) | Wrong HTTP method | Use one of the allowed methods. |
| 405 | <span class="ci-msg">\{METHOD} is not supported: this MCP endpoint uses Streamable HTTP without sessions (no Mcp-Session-Id), so there is no server-initiated stream to open and no session to terminate. Send JSON-RPC messages with POST.</span> (title `Method not allowed`, header `Allow: POST`) | `GET /mcp` or `DELETE /mcp` (see [MCP](../mcp/index.md#protocol-versions)) | Send JSON-RPC messages with `POST`. |

## Conflicts (409) {#conflicts}

A `409` means the request is valid but the current state does not allow it. Most have the title `Conflict` and a `detail` that says what to
do, for example <span class="ci-msg" data-key="RunNotPausable">The run is not running or queued.</span>, <span class="ci-msg" data-key="Svc_UpdateDownloadRunning">A download is already running.</span>,
<span class="ci-msg">No download is running.</span>, <span class="ci-msg" data-key="AlertsDisabledByConfiguration">Alerts are disabled by configuration.</span>, a model that is
answering, an existing connection profile
(<span class="ci-msg">A postgresql connection profile already exists. Edit or replace it; a second profile is not allowed.</span>), or a
server that is still used by projects. Wait, or change the state first, as the message says.

### Ambiguous entity {#ambiguous-entity}

`title`: `Ambiguous entity`. A name given as `key` or `focus` (graph trace, impact, entity details, explorer) matches several entities.
The problem carries `candidates`, the matching entities with their keys:

```json
{ "title": "Ambiguous entity", "status": 409, "detail": "…", "candidates": [ { "key": "table:sales.orders", "…": "…" }, { "key": "class:Shop.Orders", "…": "…" } ] }
```

Repeat the request with the full `key` of the candidate you mean.

## Problem codes {#problem-codes}

Problems a client should react to in code carry a `code`. This is the complete list:

| Code | Status | Title | Where | Meaning and extra members | Solution |
|---|---|---|---|---|---|
| `storage-unavailable` | 409 | `Project database unavailable` | `POST /api/v1/manage/projects` | The chosen database (PostgreSQL) cannot provision the new project's database. Nothing was created. `reasons`: why; `fallbackProvider`: `"sqlite"` when SQLite can be used instead. | Fix the PostgreSQL connection ([Database connections](../administration/database-connections.mdx)), or repeat with `storage=sqlite&fallbackConfirmed=true&fallbackReason=…` to create the project on SQLite (audited). |
| `project-database-unavailable` | 503 | `Project database unavailable` | Any endpoint that needs a project's database | The project's database cannot be reached now. `projectId`: the project. | Check the database server and the project's database under [Database](../administration/database.mdx); retry. A federated search does not fail: it reports the project in `failedProjects`. |
| `create-database-privilege-missing` | 409 | `Database creation privilege missing` | Saving a PostgreSQL connection profile, making PostgreSQL the default for new projects, selecting a PostgreSQL management database | The PostgreSQL role cannot create databases (CREATEDB), which every project database needs. `role`: the role; `fix`: the statement to run, for example `ALTER ROLE "contextindex" CREATEDB;`; `reasons`: the blocking problems. The detail reads <span class="ci-msg">'\{role}' cannot create databases. Each project can get its own PostgreSQL database, so this role needs CREATEDB. Grant it with: ALTER ROLE "\{role}" CREATEDB;</span> after <span class="ci-msg">The PostgreSQL connection was not saved.</span> or <span class="ci-msg">PostgreSQL cannot be the default for new projects.</span> | A database administrator runs the `fix` statement; then repeat. See [pgvector is not available](../troubleshooting/pgvector-not-available) for preparing the server. |
| `plugin-install-unavailable` | 409 | `Plugin installation not available` | `POST /api/v1/admin/plugins/packages` | <span class="ci-msg">Installing plugin packages is turned off on this server (ContextIndex:Plugins:PackageInstallAvailable).</span> `releasesUrl`: the release page, unless support links are turned off. | An administrator turned installing off; turn it on again with `ContextIndex:Plugins:PackageInstallAvailable = true` ([Plugins](../administration/plugins.mdx#installing-a-plugin)). |
| `usage-statistics-disabled` | 409 | `Usage statistics cannot be sent` | `POST /api/v1/admin/usage-statistics/send` | <span class="ci-msg">Usage statistics are turned off.</span> | Turn usage statistics on first, or do not send. |
| `usage-statistics-no-endpoint` | 409 | `Usage statistics cannot be sent` | `POST /api/v1/admin/usage-statistics/send` | <span class="ci-msg">No usage statistics receiver is configured (ContextIndex:UsageStatistics:Endpoint).</span> | Configure the receiver, see [Configuration reference](../administration/configuration-reference.mdx). |

### Error codes in the chat stream {#chat-stream-codes}

The chat answer (`POST /api/v1/chat/conversations/{id}/messages`) streams as `text/event-stream`. Errors **before** the stream starts
(an empty question, an unknown conversation, a disabled chat, a model that is not available, an answer that is already running) are
normal problem responses (`400`, `404`, `409`). Errors **during** the answer arrive as an `error` event with a `code`:

| Code | Meaning |
|---|---|
| `busy` | Too many answers are running or waiting. |
| `timeout` | The answer took too long. |
| `model-unavailable` | The conversation's model cannot be used. |
| `model-not-loaded` | The model is not loaded and automatic loading is off. |
| `model-no-room` | The model does not fit: memory budget or number of loaded models. |
| `model-load-failed` | Loading the model failed (with the reason). |
| `model-ejected` | An administrator unloaded the model. |
| `failed` | Any other error (the message is generic; details are in the server log). |

For `model-not-loaded`, `model-no-room` and `model-load-failed` the event also lists `alternatives`: models that can answer now. See
[AI chat](../user-guide/ai-chat.mdx).

## Too large (413) {#too-large}

| Detail | Where | Solution |
|---|---|---|
| <span class="ci-msg">The request body must not exceed 16384 bytes.</span> (title `Request too large`) | Plugin administration (`/api/v1/admin/plugins`, JSON bodies) | Send a smaller body. |
| <span class="ci-msg">The request body must not exceed 64 KB.</span> | Plugin license files (`PUT /api/v1/admin/plugins/licenses/{pluginId}`) | Check that you upload the license file. |
| <span class="ci-msg">The package must not exceed \{n} MB.</span> | Plugin packages (`ContextIndex:Plugins:MaxPackageSizeMegabytes`, default 64) | Use a smaller package or raise the limit. |
| <span class="ci-msg">The request body is too large.</span> (title `Payload too large`) | Any other endpoint, above the server's general request size limit | Send less data per request. |

All limits: [Versioning and limits](./versioning.md#request-size-limits).

## Too many requests (429) {#too-many-requests}

```text
HTTP/1.1 429 Too Many Requests
Retry-After: 60
Content-Type: application/problem+json

{"type":"https://tools.ietf.org/html/rfc6585#section-4","title":"Too many requests","status":429,"detail":"Too many requests. Wait before retrying.","traceId":"00-…"}
```

The caller used up its rate limit. `Retry-After` is the number of seconds to wait. Wait that long, then retry; do not retry in a loop.
API, MCP and OAuth callers get this problem body; a rejected sign-in form shows the error page. The limits and how to change them:
[Rate limits](./versioning.md#rate-limits).

## Server errors (500, 503) {#server-errors}

| Status | Detail | Cause | Solution |
|---|---|---|---|
| 500 | <span class="ci-msg">The request could not be completed. The error has been logged.</span> (title `Unexpected error`) | An unexpected error on the server. Its details are only in the server log. | Retry once. If it repeats, look up the `traceId` in the server log or the [Diagnostics](../administration/diagnostics.mdx) package and report the problem. |
| 503 | see `project-database-unavailable` | A project's database cannot be reached | See [Problem codes](#problem-codes). |

## Errors outside the problem format {#other-errors}

- **`400 Bad Request` for an unknown host name.** In Local mode the server only answers requests addressed to `localhost`, `127.0.0.1`
  or `[::1]` (protection against DNS rebinding). A request to another name (for example the machine name) gets a plain `400`. Configure
  `AllowedHosts` with the names you use, or use Central mode: see [Deployment modes](../administration/deployment-modes.mdx).
- **The OAuth endpoints** (`/connect/token`, `/connect/authorize`) answer with OAuth error responses (`error`, `error_description`) as
  the OAuth specifications require.

## Related pages {#related-pages}

- [HTTP API](./index.md), [Authentication](./authentication.md), [Versioning and limits](./versioning.md).
- [Diagnostics](../administration/diagnostics.mdx): the diagnostics package for problem reports.
