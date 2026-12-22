---
title: "contextindex mcp"
description: "The local, read-only MCP server over stdio: what it does, what it needs, how a coding agent starts it and what its messages mean."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

`contextindex mcp` runs the **local MCP server**: it speaks the Model Context Protocol on **stdin and stdout**, so that a coding agent
(Claude Code, Codex CLI, VS Code, Cursor and others) can start it as a child process and ask the local index questions. It is the
same set of tools as the remote endpoint `/mcp` of the web app, without a network connection, an API key or a sign-in.

```text
contextindex mcp [--data <data-directory>]
```

The command has no options of its own. You normally do not run it in a terminal yourself: the agent starts it and talks to it.

## What it does {#what-it-does}

| Aspect | Behaviour |
|---|---|
| Transport | stdio. **stdout carries only the protocol**; every log line goes to stderr. |
| Server name | `contextindex`, with the product version (the same as `contextindex --version`). |
| Tools | The read-only built-in tools of the [tool reference](../mcp/tools.md): `search_documentation`, `search_knowledge`, `get_document`, `get_json_value`, `get_document_hierarchy`, `get_table_details`, `find_entities`, `get_entity_relationships`, `trace_dependencies`, `analyze_impact`, `get_impact_diagram`, `get_project_structure`, `get_project_information`, `get_indexing_status`, `get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`, `get_token_usage_summary`, `get_build_state`, `list_ui_contributions`, `list_plugin_data`, `export_plugin_data`. Every built-in tool is annotated read-only, non-destructive, idempotent and closed-world. Read-only tools of enabled plugins are added; plugin tools that change data are never offered over stdio. |
| Prompt and resources | The prompt `cite_sources` and the resource template of the cited passages (`contextindex://project/{projectId}/file/{+path}`); see [Prompt and resources](../mcp/tools.md#prompt-and-resources). |
| Access | A **local reader**: every project in the index is readable. Project permissions of user accounts do not apply, because whoever can start the process can read the data directory anyway. |
| Database | Opened **read-only with respect to the schema**: it never creates, upgrades or migrates a database. |
| Indexing | None. The server answers from the existing index. Keep the index current with the web app's schedules or [`contextindex index`](./index-command.md). |
| Lifetime | Until the client closes stdin or stops the process. |

The server also sends **instructions** to the client at the start, which tell the agent where to begin:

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

## Requirements {#requirements}

- An **initialized** data directory: the web app has run once on it (first-run setup), or `contextindex migrate` created the
  database. On an empty folder the server stops (see [Messages](#messages)).
- The **same data directory and database** as the installation that indexes: the [configuration rules](./index.md#configuration) of
  the CLI apply. The agent's environment decides which folder the server uses, so set `ContextIndex__DataDirectory` in the client
  configuration if the index is not in the default folder of that user.
- The **same schema version**: an `mcp` of a newer ContextIndex refuses an older database until the web app or `contextindex migrate`
  upgraded it, and every version refuses a database of a newer one.
- For semantic and hybrid search, the embedding model of the projects must be installed in the data directory; otherwise search
  falls back to keywords and says so in its warnings.

## Client configuration {#client-configuration}

The usual shape, as `command` and `args`:

```json
{
  "mcpServers": {
    "contextindex": {
      "command": "contextindex",
      "args": ["mcp"],
      "env": { "ContextIndex__DataDirectory": "/path/to/data" }
    }
  }
}
```

- With a release archive, use the full path of `cli/contextindex` (Windows: `cli\\contextindex.exe` in JSON) unless the folder is on
  the `PATH`. Leave out `env` when the default data directory is right.
- From a source checkout: `"command": "dotnet"`, `"args": ["run", "--project", "<repo>/src/ContextIndex.Cli", "--", "mcp"]`. The first
  start builds the project, which can take longer than a client waits; build once beforehand, or publish the CLI.
- With the [.NET tool](./index.md#net-tool), `contextindex` is on the `PATH` after `dotnet tool install -g`; keep it on the same
  version as the web app (an older or newer tool refuses a database of another schema version).
- Claude Code: `claude mcp add contextindex -- contextindex mcp`.
- Codex CLI: `codex mcp add contextindex --env ContextIndex__DataDirectory=<data directory> -- contextindex mcp`, or the
  `[mcp_servers.contextindex]` table in `~/.codex/config.toml`; Codex waits 10 seconds for the server to start
  (`startup_timeout_sec` raises it).

The exact snippets for each client (Claude Code, Codex CLI, VS Code and GitHub Copilot, Cursor and others), for both stdio and HTTP,
are on [Connect a coding agent](../mcp/connect-a-client.md).

## Trying it by hand {#trying-it-by-hand}

The server waits for JSON-RPC messages on stdin. To see that it starts, run it in a terminal: it prints nothing on stdout until a
client sends `initialize`, and ends when you close stdin (Ctrl+Z then Enter on Windows, Ctrl+D on Linux and macOS) or press Ctrl+C.
For real tests, use an MCP client or the MCP Inspector with the command `contextindex` and the argument `mcp`.

## Messages {#messages}

| Message (stderr) | Cause | Solution |
|---|---|---|
| <span class="ci-msg">error: ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | The data directory (or the configured database) is empty. Often the client starts the server with another user or another data directory than the web app. | Check the folder with `contextindex info` in the same environment; set `ContextIndex__DataDirectory` in the client configuration. On a new installation, run the web app once or `contextindex migrate`. |
| <span class="ci-msg">error: The database schema is older than this ContextIndex version (&lt;version&gt;; pending migrations: &lt;list&gt;). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | The CLI was updated before the database. | Start the new web app, or run [`contextindex migrate`](./migrate.md). |
| <span class="ci-msg">error: The management database was upgraded by a newer ContextIndex version: …</span> | The CLI is older than the database. | Use the CLI of the installed version (update the path in the client configuration). |

All three end the process with exit code `2`; the client usually reports that the server closed or failed to start, and shows the
stderr lines in its MCP log.

:::tip[The agent sees no projects]

The server reads only the projects of **its** data directory and database. If `get_project_information` returns none, the server
runs with another data directory than the web app: compare `dataDirectory` and `database` of `contextindex info`, run in the same
environment as the client, with the web app's *Administration → Database*.

:::

## Related pages {#related-pages}

- [MCP](../mcp/index.md): local versus remote MCP.
- [Connect a coding agent](../mcp/connect-a-client.md) and [Tool reference](../mcp/tools.md).
- [Remote MCP over HTTP](../mcp/remote-mcp.md): the `/mcp` endpoint of the web app.
- [CLI reference](./index.md): configuration, data directory, exit codes.
