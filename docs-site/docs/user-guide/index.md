---
title: "User guide"
description: "Every screen of ContextIndex, component by component."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

The user guide explains every screen of ContextIndex, one page per screen, in the order of the navigation. Each page shows the real screen
with numbered marks and explains every part, its states and messages, and what the same action looks like in the HTTP API and the CLI.

## Who sees what {#roles}

What you see depends on your role. **Readers** search, explore and chat in the projects they may read; **maintainers** also add and change
projects and start indexing; **administrators** see everything, including the dashboards, the models, the plugins and the
[administration pages](../administration/index.md). A page or section a role may not open is not shown in the navigation.

## The pages {#the-pages}

| Page | What it is for |
|---|---|
| [The interface](./interface.mdx) | The sidebar, the top bar, the global search (Ctrl K), notifications, language, theme and the user menu. |
| [Signing in and account security](./signing-in.mdx) | The sign-in page, forgotten passwords, recovery codes, two-step verification, sign-in links and your profile. |
| [Overview](./overview.mdx) | The dashboard after signing in. |
| [Projects](./projects.mdx) | The project list, the Add a project wizard and the project page. |
| [Large files](./large-files.md) | Files of hundreds of megabytes: limits, streaming, JSON Pointer and skipped files. |
| [Attachments](./attachments.md) | PDF, Word, PowerPoint and Excel files and images: search, previews and download links. |
| [Search](./search.mdx) | The search page: modes, filters, results and citations. |
| [Knowledge Explorer](./knowledge-explorer.mdx) | Entities with their relationships, definitions and usages. |
| [Impact Analysis](./impact-analysis.mdx) | What breaks if a table, class or feature changes. |
| [Architecture & graph explorer](./graph-explorer.mdx) | The architecture map, the file graph, the knowledge graph and the cross-project map. |
| [AI chat](./ai-chat.mdx) | Questions about your projects or anything else, answered by a local model with citations. |
| [Support ContextIndex](./support.mdx) | The ways to support the project. |
| [Release notes](./release-notes.mdx) | What's new, version by version. |
| [Indexing jobs](./indexing-jobs.mdx) | Running jobs, the queue, the run history and the log of a run. |
| [Reports](./reports.mdx) | Knowledge, indexing and usage statistics, and the HTML and PDF report. |
| [Integrations & MCP](./integrations.mdx) | Connect coding agents (local and remote MCP). |
| [API docs](./api-docs.mdx) | The interactive reference of the HTTP API. |
| [API Access](./api-access.mdx) | Personal API keys. |
| [My usage](./my-usage.mdx) | Your own chat usage and MCP calls. |
| [My notifications](./my-notifications.mdx) | Which events reach you on which channel. |
| [Local AI models](./local-ai-models.mdx) | Load, watch and tune the local chat models; cancel a load. |
| [Models & Embeddings](./models-and-embeddings.mdx) | The embedding models of semantic search, their hardware and live usage. |
| [Model performance](./model-performance.mdx) | Coverage, throughput and latency of every embedding profile. |

### Monitoring {#monitoring}

| Page | What it is for |
|---|---|
| [Operations dashboard](./operations-dashboard.mdx) | Projects, index health, activity, resources, service health and alerts of the installation. |
| [System monitor](./system-monitor.mdx) | CPU, memory, disks, network, GPUs, NPUs and temperatures of the computer. |
| [MCP analytics](./mcp-analytics.mdx) | The MCP tool calls of coding agents. |
| [AI chat analytics](./chat-analytics.mdx) | How the AI chat is used by everybody. |
| [API analytics](./api-analytics.mdx) | Every request to the HTTP API, the MCP endpoint and the OAuth server. |
| [Search quality](./search-quality.mdx) | How well searches find what users look for. |
