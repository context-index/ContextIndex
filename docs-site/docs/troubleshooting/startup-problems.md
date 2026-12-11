---
title: "ContextIndex does not start"
description: "The web host exits at start or the page cannot be reached: ports, host names, database upgrades, configuration errors, the data directory and missing system libraries."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

When ContextIndex does not start, the reason is in the **log** of the web host: the console window (start it from a terminal so it does
not close), the systemd journal (`journalctl -u contextindex`), the launch agent's log file, or `docker compose logs contextindex`.
A running ContextIndex also stores its log in `<data>/logs` ([local log store](../administration/observability#local-log-store)), but a start that fails
early may leave nothing there, so look at the output above first.

## The first lines of a healthy start {#the-first-lines-of-a-healthy-start}

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: <folder>; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
info: Microsoft.Hosting.Lifetime[0]
      Application started. Press Ctrl+C to shut down.
```

Check the data directory and the database in the first line: many "lost data" reports are a process that runs with another account or
another `ContextIndex__DataDirectory` and therefore sees another (empty) installation. `database:` names the provider and where the
choice comes from: `default`, `database.json` (chosen in the setup) or `configuration`.

## Messages at start {#messages-at-start}

| Message in the log | Cause | Solution |
|---|---|---|
| *Failed to bind to address http://127.0.0.1:5184: address already in use.* | Another program, or a second ContextIndex, uses the port. | Stop it, or start with `--urls http://127.0.0.1:<port>` (or `ASPNETCORE_URLS`). |
| `The PostgreSQL management database needs an upgrade to this ContextIndex version (…)` | A new version on a PostgreSQL database: the web host does not upgrade PostgreSQL without a backup. | [Back up and migrate](../installation/upgrading#postgresql-direct-installation-or-server). |
| `The management database was upgraded by a newer ContextIndex version: …` | An older version was started on a newer database. | Start the newer version, or [roll back](../installation/upgrading#rollback). |
| `The database schema needs an upgrade (…), and automatic migrations are disabled (ContextIndex:Database:Migrations:AutomaticUpgrade=Never). Run 'contextindex migrate' first.` | `AutomaticUpgrade=Never`. | `contextindex migrate`. |
| `The configured database contains tables but no ContextIndex migration history. …` | The connection string points at another application's database. | Use an empty database. |
| An upgrade error that names the missing space | A SQLite upgrade needs a verified backup and the disk is too full. | Free space on the drive of the data directory (or the backup folder), then start again. |
| `ContextIndex:Oidc requires Authority and ClientId when enabled.` | Single sign-on is switched on but incomplete. | Complete `ContextIndex:Oidc` or switch it off. |
| `ContextIndex:TrustedProxies: '…' is not an IP address.` / `ContextIndex:TrustedNetworks: '…' is not a CIDR network (e.g. 10.0.0.0/8).` | An invalid proxy entry. | Correct it. |
| `Couldn't find a valid ICU package installed on the system.` | Linux without ICU. | Install the ICU package of the distribution. |
| *Central mode is serving plain HTTP on a non-loopback address. Use HTTPS or a TLS-terminating reverse proxy (and set ContextIndex:AllowInsecureHttp=true only behind such a proxy).* (critical, the start continues) | Central mode listens on a network address over HTTP. | Put a TLS reverse proxy in front; sign-in does not work over plain HTTP in Central mode. |
| A warning that the OAuth issuer would come from the request's host header (Central mode) | Neither `PublicBaseUrl` nor explicit `AllowedHosts` is set. Remote MCP sign-in (OAuth) then answers *503*. | Set `ContextIndex:PublicBaseUrl` (or `AllowedHosts`) and restart. |

Permission errors for the data directory (*Access to the path … is denied*) mean that the account running ContextIndex cannot write
its data directory: fix the owner and permissions, or point `ContextIndex__DataDirectory` to a folder the account owns.

## It runs, but the page does not open {#it-runs-but-the-page-does-not-open}

| Symptom | Cause | Solution |
|---|---|---|
| *This site can't be reached* from another computer | Local mode listens only on `127.0.0.1`. | Use the machine itself, an SSH tunnel (`ssh -L 5184:127.0.0.1:5184 server`), or set up a server ([Deployment modes](../administration/deployment-modes)). |
| *400 Bad Request* | Local mode accepts only `localhost`, `127.0.0.1` and `[::1]` as host names. | Use `http://127.0.0.1:5184` or set `AllowedHosts`. |
| Docker: the page cannot be reached | The port is published on `127.0.0.1` of the **host**; from another computer it is not reachable by design. Or the container is not healthy yet. | `docker compose ps` (health), `docker compose logs contextindex`. |
| The page loads, but stays without interaction behind a proxy | The proxy does not pass WebSocket connections. | Configure WebSocket upgrades (`Upgrade` and `Connection` headers). See [Linux](../installation/linux#a-team-server-central-mode-behind-a-reverse-proxy). |
| Every page shows the setup | No user exists in **this** data directory and database. | Check the first log line; see [Sign-in problems → The first-run setup](./sign-in-problems#the-first-run-setup). |

`/health` answers without sign-in and is the right address for monitoring and container health checks.

## Related pages {#related-pages}

- [Upgrading](../installation/upgrading)
- [Install on Windows](../installation/windows), [Linux](../installation/linux), [macOS](../installation/macos), [Docker](../installation/docker)
- [The data directory](../administration/data-directory)
