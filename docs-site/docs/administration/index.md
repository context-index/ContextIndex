---
title: Administration & configuration
description: Who administers ContextIndex, what is set in the application and what in the configuration, and every administration page.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

This section is for the people who run ContextIndex: on a laptop that is the user themselves, on a team server the administrators.

## Who may administer {#who-may-administer}

Only users with the **Administrator** role see the pages of this section and the administrative pages of the user guide (the
dashboards, the models, the plugins, the OAuth clients). The first administrator is created in the
[first-run setup](./getting-started/first-run-setup); further administrators are made under [Users & Access](./administration/users-and-access) or by
a group of the identity provider ([Single sign-on](./administration/single-sign-on)). The administration pages need a signed-in session in the browser. Over the
HTTP API, only an API key with the `admin` scope whose owner is an administrator can administer ([key scopes](./http-api/authentication#key-scopes));
other API keys and OAuth tokens never can.

## In the application or in the configuration? {#application-or-configuration}

| | Set in the application | Set in the configuration |
|---|---|---|
| Where | The pages of this section, stored in the management database | `appsettings.json`, environment variables `ContextIndex__…`, command line |
| Who | Administrators, while ContextIndex runs; changes are audited | The operator, before the server starts |
| What | Indexing and search defaults, retention, users and permissions, notification channels, monitoring thresholds, database connections, plugin approvals, the update check, the usage statistics switch, the AI chat | Deployment mode, data directory, database, public address, proxies, single sign-on, what may be downloaded or exposed, rate limits |
| Reference | The page of each screen | [Configuration reference](./administration/configuration-reference) |

Where both exist, the configuration is the policy and the application the choice within it: `ContextIndex:Chat:Allowed=false` disables
the chat switch, `ContextIndex:Updates:Allowed=false` the update check, a configured `ContextIndex:Database:Provider` the database
choice of the [Database](./administration/database) page.

## The pages {#the-pages}

{/* ContextIndex Cloud (administration/contextindex-cloud) is not listed here on purpose; see docs-site/sidebars.ts. */}

| Page | What it is for |
|---|---|
| [Local and Central mode](./administration/deployment-modes) | One machine or a team server. |
| [Running as a service](./administration/running-as-a-service) | Start ContextIndex with the computer (Windows service, systemd, launchd). |
| [Users & Access](./administration/users-and-access) | Accounts, roles and project permissions. |
| [Sign-in methods](./administration/sign-in-methods) | Second factors, passkeys, sign-in links and SMS, and who must use them. |
| [Password recovery](./administration/password-recovery) | Recovery codes, reset links by e-mail and resets by an administrator. |
| [Single sign-on](./administration/single-sign-on) | Sign-in with the company identity provider (OpenID Connect). |
| [OAuth clients](./administration/oauth-clients) | MCP clients that sign in with OAuth. |
| [Security & Audit](./administration/security-and-audit) | The audit log. |
| [Diagnostics](./administration/diagnostics) | Health, configuration and the diagnostics package. |
| [Monitoring settings](./administration/monitoring) | Collection, retention, alert thresholds and budgets of the monitoring. |
| [Observability](./administration/observability) | Metrics, traces and logs for OpenTelemetry and Prometheus. |
| [Logs](./administration/logs) | The server log: filters, entries, export and deletion. |
| [Notifications](./administration/notifications) | E-mail, Telegram and webhook channels and which events they carry. |
| [Database](./administration/database) | The management database. |
| [Database connections](./administration/database-connections) | The PostgreSQL server for project databases. |
| [Vector search](./administration/vector-search) | The built-in vector search and how to choose the backend per project. |
| [Settings](./administration/settings) | Defaults for indexing, search, file types, attachments, graphs and retention. |
| [Indexing performance](./administration/indexing-performance) | Workers, batches and the embedding scheduler of indexing runs. |
| [Resource limits](./administration/resource-limits) | How much of the processor, the GPUs and the NPUs ContextIndex may use. |
| [Plugins](./administration/plugins) | Approved plugins, publishers, packages, extension points and GPU acceleration. |
| [Plugins section](./plugins) | The first-party plugins, one page each: acceleration packs and Dark Mode. |
| [Updates](./administration/updates) | The optional update check. |
| [Anonymous usage statistics](./administration/usage-statistics) | What is sent, the preview and the switch. |
| [Configuration reference](./administration/configuration-reference) | Every configuration key. |
| [The data directory](./administration/data-directory) | Where the data lives, the key ring, backups. |
| [Security hardening](./administration/security-hardening) | The checklist for a team server. |
