---
title: "Developer guide"
description: "Build, run, test and extend ContextIndex: where to start as a new developer, the pages of this guide and where the former developer notes in docs/ went."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

The developer guide is for people who build, change, test or release ContextIndex. Users and
administrators find their topics in the [user guide](../user-guide/index.md) and in [Administration](../administration/index.md); the reference sections
([CLI](../cli/index.md), [MCP](../mcp/index.md), [HTTP API](../http-api/index.md)) serve both.

## Where to start {#where-to-start}

1. **[Run from Visual Studio](developer-guide/visual-studio)**: from a fresh clone to a running ContextIndex, the startable projects, ports, the data
   directory, Debug and Release.
2. **[Architecture](./architecture.md)**: the projects and their dependencies, storage routing, the indexing pipeline, the chat runtime,
   MCP, the API and the plugin host.
3. **[Tests](./testing.md)**: the four suites, the opt-in variables and the flaky-test policy.
4. **[Contributing and releases](./contributing.md)**: the license and the contributor agreement, the workflow, versioning and the Release
   pipeline.

## The pages of this guide {#pages}

| Page | Read it when you … |
|---|---|
| [Run from Visual Studio](developer-guide/visual-studio) | set up the solution, start the web app, the Aspire AppHost, the CLI or the test identity provider. |
| [Architecture](./architecture.md) | need the map of the code: modules, hosts, background services, storage, pipeline, search and graph, chat, MCP, plugins, notifications. |
| [Analyzers and languages](./analyzers.md) | work on an analyzer or need to know what ContextIndex extracts from a language. |
| [Tests](./testing.md) | run, write or debug tests, or set up PostgreSQL, models or the GPU for the optional suites. |
| [Database migrations](./database-migrations.md) | change the management schema (EF Core, both providers) or the knowledge schema. |
| [Client agent sync protocol](./client-agent-protocol.md) | work on the client agent or its server side: sessions, manifests, packs, resumable uploads, takeover, quotas, cleanup. |
| [Localization](./localization.md) | add or change a UI text, a language, or right-to-left behaviour. |
| [Design system](./design-system.md) | build or change UI components: tokens, components, themes, the Content Security Policy. |
| [Documentation and screenshots](./documentation.md) | write pages of this site or regenerate its screenshots and the README images. |
| [Contributing and releases](./contributing.md) | open a pull request, sign the contributor agreement, or cut a beta or a stable release. |

## Where the former notes in `docs/` went {#former-notes}

The Markdown notes that used to live in `docs/` at the repository root have moved into this site. Files that code, scripts, tests or
product texts still name are kept as one-line pointers; the others were removed.

| Former file | Now |
|---|---|
| `ARCHITECTURE.md`, `GRAPH.md` (internals) | [Architecture](./architecture.md) |
| `ANALYZERS.md` | [Analyzers and languages](./analyzers.md) |
| `LOCALIZATION.md` | [Localization](./localization.md) |
| `design-system.md` | [Design system](./design-system.md) |
| `RELEASING.md`, `VERSIONING.md` | [Contributing and releases](./contributing.md) |
| "Adding a schema change" of `UPGRADING.md`, the migration parts of `DATABASE.md` | [Database migrations](./database-migrations.md) |
| Security test coverage of `SECURITY.md` | [Tests](./testing.md#security-regression-tests) |
| "For developers" of `NOTIFICATIONS.md` | [Architecture: notifications for developers](./architecture.md#notifications-for-developers) |
| `MCP.md` | [MCP](../mcp/index.md), [Tool reference](../mcp/tools.md), [Remote MCP](../mcp/remote-mcp.md), [`contextindex mcp`](../cli/mcp.md) |
| `API.md` | [HTTP API](../http-api/index.md) and the reference at `/api/docs` of an instance |
| `UPGRADING.md`, `DEPLOYMENT.md` | [Installation](../installation/index.md) and [Upgrading](../installation/upgrading.md); the commands in [`migrate`](../cli/migrate.md) and [`backup`](../cli/backup.md) |
| `CONFIGURATION.md`, `DATABASE.md`, `SECURITY.md`, `OBSERVABILITY.md`, `NOTIFICATIONS.md`, `UPDATES.md`, the administrator parts of `PLUGINS.md` | [Administration](../administration/index.md) |
| `CHAT.md`, `EMBEDDINGS.md`, the user interface of `GRAPH.md` | [User guide](../user-guide/index.md): [AI chat](../user-guide/ai-chat.mdx), [Local AI models](user-guide/local-ai-models), [Models and embeddings](../user-guide/models-and-embeddings.mdx), [Graph explorer](../user-guide/graph-explorer.mdx) |

`docs/brand` (logos) and `docs/images/showcase` (the README images) stay where they are.

## Related pages {#related-pages}

- [Getting started](../getting-started/index.md)
- [CLI reference](../cli/index.md)
- [Troubleshooting](../troubleshooting/index.md)
