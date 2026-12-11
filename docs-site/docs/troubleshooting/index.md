---
title: "Troubleshooting"
description: "Find the solution by message, by screen or by symptom, and collect the right information before asking for help."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Every message ContextIndex shows has a cause and a solution in this documentation. Search for the exact text of the message with the
search box at the top of the page, or start from the symptom below.

## By symptom {#by-symptom}

| Symptom | Page |
|---|---|
| ContextIndex exits at start, the page cannot be reached, *400 Bad Request*, an upgrade is refused | [ContextIndex does not start](./troubleshooting/startup-problems) |
| Wrong password, a locked account, *External sign-in failed*, signed out, the setup token | [Sign-in problems](./troubleshooting/sign-in-problems) |
| A PostgreSQL connection test fails (connectivity, authentication, TLS, CREATEDB, runtime role) | [PostgreSQL connection checks fail](./troubleshooting/postgresql-connection) |
| *pgvector available* or *pgvector in new databases* fails | [pgvector is not available](./troubleshooting/pgvector-not-available) |
| An indexing run fails, completes with errors, stays queued, files or folders are missing | [Indexing problems](./troubleshooting/indexing-problems) |
| The local AI chat runs on the CPU although there is a GPU | [The GPU is not used](./troubleshooting/gpu-not-used) |
| A coding agent cannot start or reach ContextIndex, sees no projects, gets 401 | [The coding agent cannot use ContextIndex](./troubleshooting/mcp-connection) |

## By screen {#by-screen}

| Screen | Where problems are explained |
|---|---|
| First-run setup | [First-run setup → Messages and solutions](./getting-started/first-run-setup#messages-and-solutions) |
| Sign in | [Sign-in problems](./troubleshooting/sign-in-problems#the-messages) |
| Monitoring → Indexing Jobs | [Indexing problems](./troubleshooting/indexing-problems) |
| AI → Local AI models | [Local AI models](./user-guide/local-ai-models), [The GPU is not used](./troubleshooting/gpu-not-used) |
| Administration → Database connections | [PostgreSQL connection checks fail](./troubleshooting/postgresql-connection) |
| Administration → Database | [PostgreSQL connection checks fail → Administration → Database](./troubleshooting/postgresql-connection#administration--database-the-management-database) |
| Administration → Diagnostics → Source folder policy | [Indexing problems → The source policy](./troubleshooting/indexing-problems#the-source-policy) |

## Collect information before asking for help {#collect-information-before-asking-for-help}

1. **The exact message**, copied as text (not a screenshot only), and where it appeared.
2. **The version**: `contextindex version` (version, runtime, platform).
3. **The installation**: release archive, Docker or a build from source; the platform; Local or Central mode; SQLite or PostgreSQL.
4. **The log** around the time of the problem: the console, `journalctl -u contextindex`, or `docker compose logs contextindex`.
5. **`contextindex info`**: version, data directory, database and models as JSON (the connection string is redacted).
6. For indexing: the run's diagnostics (Monitoring → Indexing Jobs, select the run). For the GPU: the reason and the technical detail
   of the GPU panel.

Administrators can also download a diagnostics package under **Administration → Diagnostics** (see
[Diagnostics](./administration/diagnostics)).

:::danger[Never share secrets]

Before you post a log, a configuration or a message, remove passwords, connection strings with passwords, API keys (`cix_…`), tokens,
the setup token and private host names. Backups and the `keys` folder contain secrets: never attach them.

:::

## Related pages {#related-pages}

- [Installation](./installation)
- [Administration & configuration](./administration)
