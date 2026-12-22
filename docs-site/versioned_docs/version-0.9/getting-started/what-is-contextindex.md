---
title: "What is ContextIndex?"
description: "An offline-first knowledge engine that indexes your code and documentation and answers your coding agents with source-backed evidence."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

import ThemedImage from '@theme/ThemedImage';
import useBaseUrl from '@docusaurus/useBaseUrl';

ContextIndex is a **knowledge and context engine for software projects**. It reads your source code, documentation and configuration
from folders and Git repositories, builds a searchable index and a knowledge graph from them, and answers questions about them: in
the web interface, over an HTTP API, on the command line and through the **Model Context Protocol (MCP)**, the interface that coding
agents such as Claude Code, VS Code or Cursor use to call tools.

Instead of reading thousands of files, an agent can ask *"Which applications, services, tables and triggers may be affected if I
change the Orders table?"* and get a grouped answer with dependency paths, a certainty for every relationship and the exact file and
line it comes from.

Everything runs on your own machine or your own server. No cloud service and no account are needed. The network is used only when you
download a model, use the optional web search of the AI chat, or send the anonymous usage statistics, and for the update check (on by
default, one request per day to GitHub without installation data; administrators can turn it off).

## What it does {#what-it-does}

| Area | What you get | More |
|---|---|---|
| **Indexing** | Any number of read-only folders and Git repositories per project: documentation (Markdown, text, HTML and SVG diagrams, Mermaid), code (C#, SQL and Dart/Flutter with semantic analyzers; TypeScript, JavaScript, Python, Java, Kotlin, Go, Rust, PHP, Ruby, Swift, C/C++, shell, PowerShell and more with a structural analyzer) and configuration (YAML, JSON, TOML, INI, Dockerfiles, Makefiles, build manifests). Incremental: only changed files are read again. | [Projects](../user-guide/projects), [Indexing jobs](../user-guide/indexing-jobs) |
| **Search** | Hybrid search: keyword search (BM25) and semantic search on local embeddings, merged into one ranking, with filters for project, kind, branch and path, and excerpts with line numbers. | [Search](../user-guide/search) |
| **Knowledge graph** | Applications, services, classes, methods, endpoints, tables, columns, keys, triggers, procedures and their relationships, each with a certainty: *verified*, *documented*, *inferred* or *unknown*. | [Knowledge explorer](../user-guide/knowledge-explorer), [Graph explorer](../user-guide/graph-explorer) |
| **Impact analysis** | What may be affected by changing an entity, upstream and downstream, also across projects, with paths, cycles and a Mermaid diagram. | [Impact analysis](../user-guide/impact-analysis) |
| **AI chat** (optional, on by default; needs a downloaded model) | Answers from a local language model (llama.cpp, on the CPU or on a GPU through Vulkan), grounded in the indexed evidence, with validated citations. | [AI chat](../user-guide/ai-chat), [Local AI models](../user-guide/local-ai-models) |
| **MCP server** | Read-only tools for coding agents: search, documents, tables, entities, relationships, dependencies, impact, architecture, project structure, indexing status, token usage and plugin data, with numbered, clickable citations. Locally over stdio, remotely over HTTP with an API key or OAuth. | [MCP](../mcp/), [Connect a client](../mcp/connect-a-client) |
| **HTTP API and CLI** | A versioned REST API with interactive documentation at `/api/docs`, and the `contextindex` command-line tool for indexing, search, users, models, backups and migrations. | [HTTP API](../http-api/), [CLI reference](../cli/) |
| **Team server** | Central mode behind HTTPS, PostgreSQL with pgvector, company sign-in (OpenID Connect), roles and project permissions, API keys, an audit log, monitoring and notifications. | [Deployment modes](../administration/deployment-modes) |

The web interface is available in nine languages (English, German, French, Spanish, Italian, Portuguese, Turkish, Greek and Arabic)
with a light theme; the dark theme is the plugin [Dark Mode](../plugins/dark-mode.mdx), free from the plugin catalog.

## What it does not do {#what-it-does-not-do}

- **It never changes your sources.** Folders and repositories are only read. ContextIndex writes only to its own databases and its
  [data directory](../administration/data-directory).
- **It does not guess silently.** A relationship found by a parser or compiler is *verified*; one stated in documentation is
  *documented*; a name-based guess is *inferred* and is shown only when you ask for it. References that cannot be resolved are
  reported as unresolved.
- **It does not index secrets.** `.env` files, private keys, certificates, credential files and similar files are never indexed,
  whatever a folder's settings say.
- **It does not need the cloud.** Embedding models and chat models run locally. Every outgoing connection is one you start or can
  switch off: model downloads, the update check (on by default; administrators turn it off under **Administration → Updates**), the web
  search of the AI chat, and the
  anonymous usage statistics (an option of the first-run setup, later under **Administration → Usage statistics**).

## How the parts fit together {#how-the-parts-fit-together}

<ThemedImage
  alt="How ContextIndex works: your code, documentation and database schemas are analyzed, embedded and indexed into a knowledge graph on your machine; you and AI coding agents (through MCP and the HTTP API) get answers with sources cited to file and line."
  sources={{
    light: useBaseUrl('/img/diagrams/how-it-works-light.svg'),
    dark: useBaseUrl('/img/diagrams/how-it-works-dark.svg'),
  }}
/>

ContextIndex consists of two programs:

- **The web host** (`ContextIndex.Web`): the web interface, the HTTP API, the remote MCP endpoint (`/mcp`) and the background
  indexing. By default it listens on `http://127.0.0.1:5184`, reachable only from the same machine.
- **The command-line tool** (`contextindex`): indexing, search and administration in a terminal, and the **local MCP server**
  (`contextindex mcp`) that a coding agent starts by itself over stdio.

Both use the same data directory and the same databases. The terms used in this documentation are explained in
[Concepts and glossary](./concepts).

## Who it is for {#who-it-is-for}

| You are | Typical setup |
|---|---|
| A developer on your own machine | The release archive, SQLite, Local mode. Your coding agent starts `contextindex mcp`. |
| A team | A central server in Central mode behind HTTPS, PostgreSQL with pgvector, company sign-in, remote MCP with API keys. |
| Evaluating | The release archive or Docker Compose with SQLite and one or two of your repositories. |

## Next steps {#next-steps}

- [System requirements](./system-requirements): what your machine needs.
- [Quick start](./quick-start): from the download to the first search and the first connected coding agent.
- [Installation](../installation/): every platform in detail.
