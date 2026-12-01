---
title: "Remote mode and API keys"
description: "Run contextindex against a running server's HTTP API with an API key: --server, CONTEXTINDEX_API_KEY, key scopes, issuing keys on the server, and which commands need a running server."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

In **remote mode** a command calls a running ContextIndex server's HTTP API instead of working on the data directory itself. Use it
from another machine, from CI pipelines and scripts, and for everything a running server holds in memory: the devices of loaded
models, the chat runtime, indexing runs, the log store, the sign-in policy, notification channels and monitoring.

```bash
export CONTEXTINDEX_SERVER=https://contextindex.example.org
export CONTEXTINDEX_API_KEY=cix_...            # or: --api-key-file ~/.config/contextindex/key
contextindex projects list
contextindex embedding hardware pin multilingual-e5-small gpu:nvidia-0
contextindex runs show 3f2c... --watch
```

## Choosing the mode {#choosing-the-mode}

| What you give | Mode |
|---|---|
| Nothing | **Local**: the data directory (`--data`, `ContextIndex__DataDirectory` or the default) and its database. |
| `--server <url>` or `CONTEXTINDEX_SERVER` | **Remote** for every command that has a remote mode. Local-only commands (`migrate`, `backup`, `setup-admin`, `setup-token`, `service`, `mcp`, `info`, `version`, `support`) ignore `CONTEXTINDEX_SERVER` and refuse `--server`. |

`--server` and `--data` exclude each other. A remote-only command without a server stops with
<span class="ci-msg">error: '&lt;command&gt;' changes or reads the live state of a running server: pass --server &lt;url&gt; (or set
CONTEXTINDEX_SERVER) and an API key (CONTEXTINDEX_API_KEY or --api-key-file &lt;file&gt;).</span> The reference shows the mode of every
command: [command reference](./reference.mdx).

## The API key {#the-api-key}

The key comes from **`CONTEXTINDEX_API_KEY`** or from a file given with **`--api-key-file <file>`** (the file holds only the key). There
is deliberately no option with the key itself: it would end up in the shell history and the process list. Keep the file readable only
by you (`chmod 600`). The CLI sends it as `Authorization: Bearer cix_…`; requests with a key need no CSRF header.

The key decides what remote commands may do, never more than its owner may do in the web UI:

| Scope | Remote commands |
|---|---|
| `read` (every key) | `search`, `documents …`, `entities …`, `tables show`, `graph …`, `projects stats`, `projects structure`, `indexing status` |
| `write` | Additionally the owner's non-administrative actions: `projects show/update/enable/disable/folders/links/git`, `index`, `runs …`, `chat …`, `account …`, `alerts …`, `reports …`, `monitoring project/quality/usage` |
| `admin` | Additionally administration: `users …`, `permissions …`, `sign-in …`, `settings …`, `models …`, `embedding …`, `chat models …`, `monitoring …`, `logs …`, `audit …`, `notifications …`, `updates …`, `plugins …`, `projects add/remove`, `api-keys create` for other users. Only keys of administrators. |

Scopes are explained on [Authentication](../http-api/authentication.md#key-scopes). A refused key ends the command with exit code `4`:
<span class="ci-msg">error: Forbidden (403): … An API key needs the write scope for management and the admin scope for administration
(contextindex api-keys create --scope ...).</span>

## Issuing keys {#api-keys}

| Where | How |
|---|---|
| Web UI | *API access* (your account menu): name, projects, expiry and **Access**: read only, read and write, or administration. |
| On the server (local mode) | `contextindex api-keys create --name ci --user alice --scope write --expires-in-days 90`. Local mode can issue a key for any existing user, like `reset-password` can reset any password: whoever can run the CLI on the data directory is already trusted with everything. Local mode therefore asks for all three: `--user`, `--scope` and `--expires-in-days` (or `--no-expiry`). |
| Remote | `contextindex api-keys create --name ci --scope write` creates a key for the key's own owner; with the `admin` scope also for other users (`--user`), never with more scopes than the calling key. |

The secret is printed **once**, alone on standard output (the rest goes to standard error), so it can be captured:

```bash
contextindex api-keys create --name ci --user alice --scope write --expires-in-days 90 > ci.key
chmod 600 ci.key
contextindex projects list --server https://contextindex.example.org --api-key-file ci.key
```

`api-keys list` shows id, prefix, owner, scopes, projects, expiry and last use; `api-keys revoke <id or prefix>` revokes a key at once.
Every key creation and revocation is in the audit log (`apikey.created` with the scopes, owner and expiry; `apikey.revoked`).

## Who is the actor {#actor}

| Mode | Audit actor | Channel |
|---|---|---|
| Local | `cli:<operating-system user>` | `cli` |
| Remote | The API key's owner (with the key id) | `api` |

Every state-changing command writes the same audit entry as the same action in the web UI; the reference lists them per command.

## Errors and exit codes {#errors}

Problem responses of the server become one `error:` line with the server's message and the fields of a validation error, for example
<span class="ci-msg">error: Validation failed. name: A name of 1-100 characters is required. (400)</span>. Exit codes: `2` for refused
requests (`400`, `404`, `409`), `3` when the server cannot be reached, answers `5xx` or `429`, `4` for `401` and `403`
([all exit codes](./index.md#exit-codes)).

## Related pages {#related-pages}

- [CLI reference](./index.md) and the [command reference](./reference.mdx).
- [Authentication](../http-api/authentication.md): sessions, API keys, scopes and who may call what.
- `docs/CLI-API-PARITY.md` in the source: every action of the web UI with its endpoint and command.
