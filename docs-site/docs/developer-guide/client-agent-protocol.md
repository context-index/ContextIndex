---
title: "Client agent sync protocol"
description: "How the client agent syncs folders into the per-user content store: sessions, manifests, missing content, packs, resumable uploads, commit, takeover, quotas and backpressure, cleanup."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

The client agent syncs folders of an employee's computer into their personal project. The server keeps the files in a **content store**:
one area per user, where every file is stored once by its SHA-256 hash, and every commit of a folder writes a new **generation** of its
manifest (the list of paths with their hashes). Indexing reads the committed generation, never the agent's disk.

The protocol lives under `/api/agent/v1` (constants in `ClientAgentProtocol`, records in `ContextIndex.Core.ClientAgents`). Only a device
principal reaches it: a device token of an enrolled, not revoked device whose owner may use the client agent. Other credentials (sign-in
sessions, API keys, OAuth tokens) are refused. The endpoints are not part of the public OpenAPI document.

## One sync, step by step {#one-sync}

| Step | Request | What the server does |
|---|---|---|
| 1. Open a session | `POST /sources/{sourceId}/sessions` with the base generation and the mode (`full` or `delta`) | Checks the policy, the device and the folder; refuses a second open session of the folder (`409 session-open`) and an outdated base generation (`409 generation-conflict`). A session lives 24 hours, renewed by every request. |
| 2. Send the manifest | `PUT /sessions/{id}/manifest` (full) or `PUT /sessions/{id}/changes` (delta): Brotli-compressed NDJSON | Validates every entry (path rules, hash, size limit, exclusions such as secrets, duplicates, case and Unicode conflicts, the file limit) and answers the rejected entries and the hashes the owner's area lacks. |
| 3. Page through missing content | `GET /sessions/{id}/missing?page=<cursor>` | 10,000 hashes per page; `nextPage` is null on the last page. |
| 4. Upload | `POST /blobs/packs` (small files) or a resumable upload (large files) | Verifies every hash against the content before it stores it; content that does not match is reported as `invalid` and never stored. |
| 5. Commit | `POST /sessions/{id}/commit` | Refuses while content is missing (`409 missing-blobs` with the list), writes the new generation and raises `ClientSourceCommitted`, which starts indexing. |

A delta carries `upsert`, `delete` and `rename` lines against the base generation; a full manifest replaces it. Only hashes the base
generation does not reference are checked, so an unchanged file never travels again. `DELETE /sessions/{id}` aborts a session.

### Git-aware sync {#git-aware}

A folder that is a Git working copy with a remote adds `gitBase=<commit>` (up to three times: HEAD, the upstream of its branch,
`origin/HEAD`) to `PUT …/manifest` and `PUT …/changes`. When a company project has a remote-mirror folder of the same repository (remotes
compared without scheme, credentials and `.git`) that the folder's owner can read, the server picks the first of these commits on that
folder's indexed branch, or else the branch's tip, and takes every missing content whose path that folder indexes and whose content at
that commit has the reported hash (also with CRLF line endings) from its bare mirror. `seeded` in the answer counts them: they are not in
`missing`, count against the quota like uploaded content, and the commit's audit entry reports them. Content over 16 MB, and everything
when Git is not installed on the server, is uploaded as usual. Usage is counted under `agent.sync.git-seeded`.

### Packs and resumable uploads {#packs-and-uploads}

A pack is a Brotli-compressed stream of frames: 32 bytes of hash, an 8-byte big-endian length and the content. A pack is limited to
32 MB after decompression, so a decompression bomb ends with `413 too-large`. Files from 8 MB up use a resumable upload:
`POST /blobs/uploads` with the hash and size starts it (the same hash finds the same upload again), `PUT /blobs/uploads/{id}/parts/{n}`
sends part `n` (8 MB, numbered from 0, the last part shorter), `GET /blobs/uploads/{id}` lists the parts already received, and
`POST /blobs/uploads/{id}/complete` assembles and verifies the file. After an interruption the agent asks which parts are there and sends
the rest.

## Isolation {#isolation}

Every user has their own area, named by an HMAC of the user id with a secret of the store (`v1/owner-key`), so neither the user name nor
the id appears on disk. All lookups go to the caller's own area: whether another user holds some content is never revealed (no hash
oracle), so the same file of two users is uploaded and stored twice. A session, upload or folder of another user answers `404`. Put the
store on an encrypted volume; it holds the same source code as the indexes.

## One device per folder {#takeover}

A folder is synced by one device at a time. Another device of the same owner gets `409 source-taken-over` until it calls
`POST /sources/{sourceId}/takeover`: then it syncs the folder, the open session of the previous device is aborted, and the previous device
gets `409 source-taken-over` from then on. The takeover is audited as `agent.source-taken-over`.

## Folders {#folders}

| Request | What the server does |
|---|---|
| `POST /sources` with `rootId` (the agent's stable id of the local folder), `displayName` and optionally `gitRemote`, `projectName` and `existingProjectId` | Creates a personal project (random `u-` id, its own knowledge database: SQLite by default, also on PostgreSQL) with the folder, or adds the folder to `existingProjectId`, which must be a personal project of the same owner (`404` otherwise). Answers `201` with the folder, or `200` when the device already registered this `rootId` (a stopped folder is resumed). More folders than the policy allows answer `409 limit`. |
| `GET /sources` | The owner's synced folders, with their project, state, current generation and kind (code, documents or mixed, detected at the first commit). |
| `DELETE /sources/{sourceId}` | The device stops syncing the folder; only the device that syncs it may (`409 source-taken-over` otherwise). The server copy is **kept** and stays searchable by its owner. With `?deleteProject=true` the folder's index, manifests and the content only it used are deleted, and the whole personal project when it was its last folder. |
| `GET /sources/{sourceId}/status` | The folder's sync state and its last index run: `runState` (`queued`, `running`, `succeeded`, `failed`, …), `runFinishedAt`, `filesIndexed` and `diagnosticCount`. |

The agent sends only the folder's display name and a sanitized Git remote, never a local path. The folder is stored as a source folder
with the Git mode `ClientSync` and no server path; neither the dashboard nor the API can add a server path, a link or a storage change to
it.

## Indexing {#indexing}

A commit raises `ClientSourceCommitted`. After a debounce (the policy's seconds, 60 by default; more commits within it start one run),
the project is queued with the trigger `ClientSync` in its own **personal lane** of the indexing coordinator: personal runs never take
the place of company projects, at most the policy's number of them run at once (1 by default), and each is limited to the policy's CPU
percentage (50 by default). The `client-sync` connector reads the committed generation from the content store, never the agent's disk;
the generation stays pinned until the run ends, so the nightly cleanup does not remove it.

Indexing is incremental: the content hash is the change token, so an unchanged file is skipped, a changed file is reindexed alone, a
renamed file keeps its chunks, and a file removed from the manifest leaves the index. A missing manifest fails the run and keeps the
previous index. Search, documents, the AI chat and MCP return a personal project to its owner only ([Personal
projects](../administration/users-and-access#personal-projects)).

## Quotas and backpressure {#quotas-and-backpressure}

| Answer | When |
|---|---|
| `507 quota-exceeded` | The missing content of a session (or an upload) would exceed the owner's quota (uncompressed bytes; the policy, 5 GB by default, or a per-user override). The session is aborted and the folder marked `quota-exceeded` until a sync fits again. |
| `507 insufficient-storage` | Storing the content would leave less than `ContextIndex:ClientAgents:MinimumFreeSpaceMb` free on the store's volume. |
| `503 server-busy` | A new session while the volume is already below that reserve (with `Retry-After`). |
| `429 server-busy` | More than `ContextIndex:ClientAgents:MaxConcurrentUploads` uploads at once (with `Retry-After`). |
| `413 too-large` | A request or a file above its limit (the policy's maximum file size, 50 MB by default). |

Every refusal is a problem response with a `code` (`ClientAgentErrorCodes`) and, where it helps, `missing` and `Retry-After`.

## Enrollment in the browser {#browser-connect}

Besides `POST /enroll` with a one-time code, an agent can enroll through the browser (modelled on the OAuth device authorization grant):

| Step | Request | What the server does |
|---|---|---|
| 1. Start | `POST /connect` (anonymous, rate limited per address) with the device name, platform and agent version | Stores the request with hashes of a polling secret (`deviceCode`) and a short user code (`XXXX-XXXX`), and answers both with the approval page (`/account/agent/connect?code=…`), the expiry and the poll interval. |
| 2. Approve | The user opens the page in a signed-in browser session and approves or denies | Checks the policy, the user's permission and the device limit; one decision per request. |
| 3. Poll | `POST /connect/poll` with the `deviceCode` | `pending`, `slow-down` (polled too early: the interval grows by 5 seconds), `denied` or `expired`; after the approval the first poll gets `approved` with the device token, once, and every later poll `expired`. |

The request lives as long as an enrollment code (policy minutes). The token is created at the delivery, never stored in the request.

## Audit and usage {#audit-and-usage}

Each session is audited with totals, never with paths: `agent.sync-started`, `agent.sync-committed` (generation, files, bytes, added,
changed, deleted, renamed, uploaded bytes), `agent.sync-rejected` and `agent.sync-aborted`. Adding and removing a folder is audited
as `agent.source-added` and `agent.source-removed`, with ids only. The content transfer inside a session (manifests, packs, parts) is
not audited one by one. Usage is counted as `agent.sync.full`, `agent.sync.delta`, `agent.sync.conflict`, `agent.sync.rejected.quota`,
`agent.sync.rejected.policy`, `agent.source.taken-over`, `agent.source.added` and `agent.source.removed`.

## Cleanup {#cleanup}

The nightly maintenance expires sessions that saw no activity for a day (releasing their reserved space) and cleans each area: unfinished
staging and uploads older than a day, generations older than the current one unless an index run still reads them, and content no
manifest uses anymore once it is older than 48 hours. When the current manifest or content it references is missing (for example after
restoring an older backup), the folder is marked `resync-required` and the agent's next full sync uploads what is missing. Deleting a
personal project removes its folders' manifests and the content only they used. The cleanup is audited as `agent.blobs-collected`.
