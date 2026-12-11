---
title: "The coding agent cannot use ContextIndex"
description: "The MCP server does not start, the agent sees no tools, no projects or old data, or remote MCP is refused: causes and solutions for stdio and HTTP."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Coding agents reach ContextIndex in two ways: they start the **local MCP server** (`contextindex mcp`, stdio) themselves, or they
connect to the **remote MCP endpoint** of a running web host (`http(s)://<host>/mcp`). See [Connect a client](../mcp/connect-a-client)
for the setup.

## Local (stdio) {#local-stdio}

| Symptom or message | Cause | Solution |
|---|---|---|
| The agent reports that the server failed to start, *command not found* or *ENOENT* | The command is not on the `PATH` of the agent's process. Release archives have the CLI in `cli/`, next to `web/`; the snippets of **Integrations & MCP** then show the bare `contextindex`. | Use the **absolute path** of `cli/contextindex` (`cli\contextindex.exe` on Windows) in the configuration. |
| Codex CLI: the server does not start in time (a startup timeout in Codex's log or `/mcp` list), although the command works by hand | Codex waits 10 seconds for a stdio server to start. The first start of the CLI on a slow machine, a cold disk or `dotnet run` from a source checkout can take longer. | Add `startup_timeout_sec = 30` to the `[mcp_servers.contextindex]` table in `~/.codex/config.toml`; for a source checkout, build or publish the CLI once beforehand. |
| `contextindex` is the .NET tool and refuses the database (schema older or newer) | The tool was updated or installed at another version than the web host. | `dotnet tool update -g ContextIndex.Cli --version <web host version> --source <folder>` ([.NET tool](../cli/index.md#net-tool)). |
| macOS: the server is killed at start | Quarantine attribute of the downloaded files. | `xattr -dr com.apple.quarantine <folder>` ([macOS](../installation/macos#gatekeeper-and-quarantine)). |
| <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | The MCP server looks at a data directory where ContextIndex never ran, usually because the web host uses another one (another account, a service, `ContextIndex__DataDirectory`). | Pass the web host's data directory: `--env ContextIndex__DataDirectory=<folder>` (Claude Code) or `"env": { "ContextIndex__DataDirectory": "<folder>" }`. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | The agent starts a newer CLI than the web host that last ran. | Start the new web host once (it upgrades), or point the agent at the CLI of the same version. |
| <span class="ci-msg">The management database was upgraded by a newer ContextIndex version: …</span> | The agent starts an older CLI. | Point it at the new version's `cli` folder. |
| The tools work, but no projects are listed | Another data directory (see above), or the database is set by configuration for the web host only (`appsettings.json`), which the CLI does not read. | Set the database by environment variables (`ContextIndex__Database__Provider`, `ContextIndex__Database__ConnectionString`) in the MCP configuration too. |
| Results are outdated | The MCP server only reads; it does not index. | Keep the web host running (it indexes on its schedule), or run `contextindex index`. |
| Semantic search returns nothing, keyword search works | No embedding model is installed, or the project's embeddings are pending. | Download the model (AI → Models & Embeddings) and let the project be indexed. |

Test the command by hand, in the same environment as the agent:

```bash
/path/to/cli/contextindex info          # shows the data directory, the database and the projects
```

## Remote (HTTP) {#remote-http}

| Answer | Cause | Solution |
|---|---|---|
| `401` with `WWW-Authenticate: Bearer resource_metadata="…"` | No credentials. Clients with OAuth support start the sign-in here. | Send an API key (`Authorization: Bearer cix_…`), or let the client sign in through OAuth. |
| `401` *Authentication is required: …* | The API key is wrong, expired, revoked, or its owner is disabled. | Create a new key under **Developers → API Access**. |
| `invalid_token`: *The access token is invalid, expired or revoked.* | The OAuth token expired or was revoked (password, role or account changed). | Sign in again in the client. |
| `400` *HTTPS is required.* | OAuth over plain HTTP from another computer. | Use HTTPS. |
| `503` *The OAuth authorization server is unavailable: in central mode its issuer and resource must not be taken from the request's Host header. …* | Central mode without `PublicBaseUrl` or explicit `AllowedHosts`. | Set `ContextIndex:PublicBaseUrl`. |
| `/mcp` does not answer as an MCP endpoint (a page or *not found* instead) | Remote MCP is switched off (`ContextIndex:RemoteMcp:Enabled=false`). | Switch it on, or use the local server. |
| <span class="ci-msg">The tool '…' changes data: the API key or token needs the scope 'mcp:write'.</span> | A plugin's MCP tool that changes data was called without that scope; the scopes `write` and `admin` do not count on `/mcp`. | Create an API key with <span class="ci-ui" data-key="ApiKeyMcpWrite">Plugin MCP tools may change data (mcp:write)</span>, or sign in through OAuth again and consent. |
| `429` *Too many requests. Wait before retrying.* | The per-key limit (240 requests per minute by default). | Slow down, or raise `ContextIndex:RateLimiting:ApiRequestsPerMinute`. |
| The connection fails before any answer | The address is wrong, the server is in Local mode on another machine, or a proxy blocks it. | Check the URL in a browser: `https://<host>/health`. |

More about keys, tokens and sign-in: [Sign-in problems](./sign-in-problems#api-keys-and-mcp-clients-are-refused).

## Related pages {#related-pages}

- [Connect a client](../mcp/connect-a-client), [Remote MCP](../mcp/remote-mcp)
- [Quick start → Connect your coding agent](../getting-started/quick-start#7-connect-your-coding-agent-mcp)
