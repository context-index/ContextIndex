---
title: MCP
description: How ContextIndex gives coding agents project knowledge through the Model Context Protocol, locally over stdio or remotely over Streamable HTTP, with read-only built-in tools.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex is an **MCP server**. A coding agent (Claude Code, Codex CLI, GitHub Copilot in VS Code, Cursor and any other MCP
client) connects to it and calls its tools instead of reading thousands of files: hybrid search with line citations, full
documents, database tables, entity relationships, dependency traces, impact analysis, architecture and project structure.

The same built-in tools (listed in the [tool reference](./tools.md)) are offered over two transports. They are **read-only**: no
built-in tool can change a source file, documentation, Git history, the index or the configuration of ContextIndex. Tools of plugins
that change data are possible only on `/mcp`, after an administrator enabled them and with the scope `mcp:write`; see
[Plugin tools](./tools.md#plugin-tools).

## Local or remote {#local-or-remote}

| | Local (stdio) | Remote (Streamable HTTP) |
|---|---|---|
| How it runs | The agent starts `contextindex mcp`, a command of the [CLI](../cli/mcp.md), as a child process and talks to it over stdin and stdout | The agent connects to `http(s)://<host>/mcp` of a running ContextIndex web host |
| Where | On the machine where the agent runs, next to the index (the data directory) | Any machine that can reach the server |
| Authentication | None: whoever can read the data directory can read every project in it | An [API key](./remote-mcp.md#api-keys) or an [OAuth access token](./remote-mcp.md#oauth) of a user |
| What it can see | Every enabled project of the local index | The enabled projects the user may read (an API key can be limited further to some projects) |
| Database | Opens the index read-only; never creates, upgrades or changes a database | The web host's own connection |
| Rate limit | None | Token bucket per API key, user or address (`RemoteMcp:RequestsPerMinute`, default 240) |
| Analytics | Tool calls are recorded with the transport `stdio` and the caller `local` | Tool calls are recorded with the transport `http` and the user, API key id or OAuth client id |
| Typical use | A developer's own machine with ContextIndex installed locally | A team server (central mode), or a container |

Both transports serve the same tools with the same arguments and results; the [tool reference](./tools.md) applies to both. They can
be used at the same time: several agents can run their own stdio server while the web host serves `/mcp`.

:::tip[Which one should I use?]

If ContextIndex runs on your own computer, use **local (stdio)**: no key, no network, nothing to configure but the command. If
ContextIndex runs on a server, in Docker or for a team, use **remote (HTTP)** with an API key, or OAuth if your client supports it.
[Connect a coding agent](./connect-a-client.md) has the ready-made configuration for each client.

:::

## What the server tells the agent {#what-the-server-tells-the-agent}

When a client connects (`initialize`), ContextIndex reports:

| Field | Value |
|---|---|
| `serverInfo.name` | `contextindex` |
| `serverInfo.version` | The product version, the same as `contextindex --version` and the web interface (for example `0.9.0-beta.1`) |
| `capabilities` | `tools`, `prompts`, `resources` and `logging`: the prompt `cite_sources` and the resource template of the cited passages, see [Prompt and resources](./tools.md#prompt-and-resources). |
| `instructions` | The server instructions below. Most agents add them to their system prompt. |

The server instructions, word for word:

> ContextIndex provides read-only, source-backed knowledge about indexed software projects (documentation, source code, database
> schemas and their relationships). For questions about ContextIndex itself (its dashboard, settings and features)
> call search_documentation first and do not guess a feature it does not describe. For the indexed projects
> start with search_knowledge; open full text with get_document; use get_table_details,
> get_entity_relationships, trace_dependencies and analyze_impact for structural questions. For sub-projects, solutions, workspaces,
> modules, layers and how a project is organized call get_project_structure (get_project_information lists source folders, not
> sub-projects). For one value of a large JSON file call get_json_value with its JSON Pointer (e.g. /cases/12/result) instead of
> reading the whole document. Cite numbered sources in evidence order. Use the supplied clickable file:line Markdown links, preferring
> the local file when available, then the indexed dashboard. Relationship certainty: verified (proven by a parser/compiler),
> documented (stated in documentation), inferred (potential; only when includeInferred=true).

Every built-in tool carries the MCP annotations `readOnlyHint: true`, `destructiveHint: false`, `idempotentHint: true` and
`openWorldHint: false`. Clients that ask for confirmation before "write" tools can therefore let them run without a prompt.

### Protocol versions and transport details {#protocol-versions}

Clients using `initialize` can open an HTTP session for workspace roots. Protocol 2026-07-28 and later uses stateless HTTP. [Clickable citations in coding assistants](./clickable-citations.md)

- the request must accept both `application/json` and `text/event-stream`, otherwise the answer is `406 Not Acceptable`;
- responses carry `Cache-Control: no-store` (the stream: `no-cache,no-store`).

## What it never does {#what-it-never-does}

- **No writes by the built-in tools.** No built-in tool modifies source files, documentation, Git history, the index, settings, users or
  keys; only enabled [plugin tools](./tools.md#plugin-tools) with the scope `mcp:write` can change data. Indexing, project
  configuration and administration are only available in the web interface, the HTTP API (with a browser session) and the CLI.
- **Nothing outside the index.** Tools return what was indexed. They do not open arbitrary files, run commands or reach the network.
- **No chat and no models.** MCP exposes neither the AI chat nor model administration.
- **No secrets.** Results never contain API keys, tokens or connection strings. Server paths of source folders are shown only to
  callers who may manage the project; API keys, OAuth tokens and the local stdio server never see them.
- **No information about other projects.** Results are limited to the projects the caller may read. A project the caller cannot
  read is reported exactly like one that does not exist: <span class="ci-msg">Project '…' was not found or you do not have access
  to it.</span>
- **No stored arguments.** MCP analytics record the tool name, duration, outcome and sizes, never the arguments or the results.
- **The local server never changes a database.** `contextindex mcp` refuses to start when the database is missing or older than the
  program; see [contextindex mcp](../cli/mcp.md).

## Certainty and local knowledge in a nutshell {#certainty}

Every entity and relationship in a result carries a **certainty**:

| Certainty | Meaning | Included by default |
|---|---|---|
| `verified` | Proven by a parser or compiler from a source artifact (a DDL constraint, a resolved C# symbol, a build manifest) | Yes |
| `documented` | Stated explicitly by documentation (structured tables, diagrams, front matter, links) | Yes |
| `inferred` | Derived heuristically (name matches, text mentions, naming conventions): a potential relationship only | No: pass `includeInferred=true` or `minimumCertainty=inferred` |
| `unknown` | The target could not be determined (an unresolved or ambiguous reference) | No: reported as unresolved references |

Evidence also says where a fact comes from: `scope` (a `local` working copy or an `approved` source), the Git `branch` and `commit`,
and `uncommitted` for files with local changes. Agents that must rely on reviewed knowledge pass `approvedOnly=true` and/or
`committedOnly=true`. The [tool reference](./tools.md#common-filters) explains these filters.

## Use cases {#use-cases}

- **Before changing a table:** "Which applications, services, tables and triggers may be affected if I change the Orders table?"
  The agent calls `analyze_impact` and gets a grouped answer with dependency paths, certainty and file and line citations.
- **Onboarding:** "How is this repository organized, and what depends on the billing module?" → `get_project_structure`,
  `get_architecture_map`, `trace_dependencies`.
- **Grounded answers:** the agent searches with `search_knowledge`, opens the cited lines with `get_document` and quotes them
  instead of guessing.
- **Several repositories:** one ContextIndex holds many projects, each in its own database; `search_knowledge` searches all of them
  at once and names the originating project of every result.

## Related pages {#related-pages}

- [Connect a coding agent](./connect-a-client.md): configuration for each client.
- [Remote MCP over HTTP](./remote-mcp.md): API keys, OAuth, limits and errors.
- [Tool reference](./tools.md): every tool, argument and result field.
- [contextindex mcp](../cli/mcp.md): the local stdio server.
- [MCP analytics](../user-guide/mcp-analytics.mdx): who calls which tool, how often and how fast.
