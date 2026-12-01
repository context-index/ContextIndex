---
title: "contextindex migrate"
description: "Show and apply schema migrations of the management database and the project databases: status, the pre-upgrade backup, --confirm-backup for PostgreSQL and every message."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex migrate` is the administrator's explicit upgrade command. It brings the **management database** and every active
**project database** to the schema of this ContextIndex version. `contextindex migrate status` only reports, and changes nothing.

```text
contextindex migrate status
contextindex migrate [--confirm-backup] [--skip-backup]
```

| Option | Effect |
|---|---|
| `status` (or `--status`) | Show the schema state; change nothing. |
| `--confirm-backup` | PostgreSQL: you confirm that the management database and every PostgreSQL project database were backed up (`pg_dump -Fc`). Required to upgrade an existing PostgreSQL database. |
| `--skip-backup` | SQLite: upgrade the management database **without** the verified pre-upgrade backup. Not recommended. |

## Who changes the schema {#who-changes-the-schema}

Only two processes ever change a schema: the **web app** (according to `ContextIndex:Database:Migrations:AutomaticUpgrade`) and
**`contextindex migrate`**.

| Process | New, empty database | Existing database, older schema | Database from a newer version |
|---|---|---|---|
| Web app, `AutomaticUpgrade=Safe` (default) | created | SQLite: upgraded after a verified backup. PostgreSQL: refused with instructions | refused |
| Web app, `AutomaticUpgrade=Always` | created | upgraded; PostgreSQL without a backup by ContextIndex (logged) | refused |
| Web app, `AutomaticUpgrade=Never` | refused | refused | refused |
| `contextindex migrate` | created | SQLite: upgraded after a verified backup (`--skip-backup` to opt out). PostgreSQL: requires `--confirm-backup` | refused |
| Other CLI commands | created | refused: run `contextindex migrate` | refused |
| `contextindex mcp` | refused | refused | refused |

Use `migrate` when the web app may not upgrade by itself: PostgreSQL with the default `Safe`, installations with
`AutomaticUpgrade=Never`, and central deployments where the migration runs once, as its own step, before the new web hosts start.

## migrate status {#migrate-status}

```text
ContextIndex 0.9.0
Management database (Sqlite): up to date
  applied migrations: 20, latest known: 20261122170304_UsageBuckets
Project databases: 1 active, knowledge schema version of this build: 2
```

| Line | Meaning |
|---|---|
| `Management database (<provider>): …` | `up to date`, `upgrade required`, `new (not initialized)` or `NEWER than this version`. |
| `applied migrations: n, latest known: <id>` | How many migrations the database has, and the newest migration this version knows. |
| `pending: …` | Migrations this version would apply. |
| `unknown (from a newer version): …` | Migrations that a newer ContextIndex applied. This version refuses the database. |
| `Project databases: n active, knowledge schema version of this build: v` | Shown when the management database is up to date. Below it, every project database whose recorded knowledge schema version differs: `<project> (<provider>): recorded schema version <v>`. |

Exit code: `0`, or **`2`** when the database is from a newer version, so a deployment script can stop before it starts an old
version on a new database.

## migrate {#migrate}

What a run does:

1. **Checks** the schema: applied, pending and unknown migrations. Unknown migrations stop the run: a downgrade is never attempted.
2. Takes the **schema lock**: SQLite an exclusive lock file `<database file>.schema.lock`, PostgreSQL a session advisory lock. Another
   process that changes the schema at the same time is waited for, up to `ContextIndex:Database:Migrations:LockTimeoutSeconds`
   (default `120`); afterwards the schema is usually current and nothing is left to do.
3. **SQLite: makes a verified backup** of the management database, `keys/` and `database.json` in
   `<backups>/<timestamp>-pre-upgrade-<version>/`, unless `--skip-backup`. Without a verified backup the upgrade does not run (also
   when the disk is too full; the message says how much space is needed). **PostgreSQL** requires `--confirm-backup` instead.
4. Removes a **stale EF Core migration lock** that an interrupted upgrade left behind (safe, because step 2 proves that no other
   migration runs).
5. **Applies the migrations**, each in its own transaction, and checks the result.
6. **Project databases**: checks every active project database and upgrades the ones with an older knowledge schema (SQLite files
   after a verified copy in `<data>/projects/backups/`, PostgreSQL databases only with `--confirm-backup`). Each upgrade runs in one
   transaction under a lock.

Output:

```text
Verified backup: /srv/contextindex/backups/20261122T211956Z-pre-upgrade-0.9.0
Applied 2 migration(s): 20261122005153_SearchQualityDays, 20261122170304_UsageBuckets
All project databases are at knowledge schema version 4.
```

or, when nothing is pending, <span class="ci-msg">The management database is up to date.</span> Warnings are printed to stderr as
`warning: …`, for example <span class="ci-msg">warning: The pre-upgrade backup was skipped (--skip-backup).</span>,
<span class="ci-msg">warning: ContextIndex did not back up the PostgreSQL database before upgrading it (backup confirmed by the
operator).</span> and <span class="ci-msg">warning: Removed a stale EF Core migration lock left behind by an interrupted
upgrade.</span>

Exit codes: `0` when everything is current; `1` when a project database could not be checked or upgraded; `2` when the management
database was refused or could not be upgraded.

## Messages {#messages}

| Message | Cause | Solution |
|---|---|---|
| <span class="ci-msg">error: Pending migrations: &lt;list&gt;. ContextIndex cannot back up PostgreSQL databases. Back up the management database and the project databases (pg_dump -Fc), then repeat with --confirm-backup.</span> | PostgreSQL upgrade without `--confirm-backup`. | Back up every database, then run `contextindex migrate --confirm-backup`. |
| <span class="ci-msg">error: The management database was upgraded by a newer ContextIndex version: it contains migrations this version (&lt;version&gt;) does not know (&lt;list&gt;). Downgrading is not supported. Install the newer version again, or restore the backup made before the upgrade (see docs/UPGRADING.md, 'Rollback').</span> | An older version runs against a migrated database. | Use the newer version, or restore the pre-upgrade backup ([Backup and restore](../installation/backup-and-restore.md)). |
| <span class="ci-msg">error: The configured database contains tables but no ContextIndex migration history. Use an empty database or the database of a ContextIndex installation.</span> | The connection points at another application's database. | Check `ContextIndex__Database__ConnectionString`. |
| <span class="ci-msg">error: Not enough free disk space for the backup in &lt;dir&gt;: &lt;n&gt; MB needed, &lt;m&gt; MB available. Free space or set ContextIndex:Database:Migrations:BackupDirectory.</span> | The SQLite backup does not fit. | Free space, or point `ContextIndex__Database__Migrations__BackupDirectory` at another disk. |
| <span class="ci-msg">error: project '&lt;id&gt;' (&lt;provider&gt;): &lt;reason&gt;</span> and <span class="ci-msg">&lt;n&gt; project database(s) could not be checked or upgraded; the projects stay unavailable until this is fixed.</span> | A project database is unreachable, newer, damaged, or PostgreSQL without `--confirm-backup`. | Fix the cause (connection, backup confirmation) and run `migrate` again. The other projects work. |

## Typical procedures {#typical-procedures}

**SQLite, direct installation.** The web app upgrades by itself when it starts. To do it beforehand, stop the web app, then:

```bash
contextindex migrate status
contextindex migrate
```

**PostgreSQL.** Stop every ContextIndex process, back up the management database and each project database, then run the new
version's migrate:

```bash
pg_dump -Fc -f contextindex.dump contextindex
pg_dump -Fc -f ci_orders_3f2a9c1b07.dump ci_orders_3f2a9c1b07      # every project database
contextindex backup --management-only                               # keys/ and database.json
contextindex migrate --confirm-backup
```

**Docker with PostgreSQL** (the image's CLI, with the new image):

```bash
docker compose -f compose.release.yaml -f compose.release.postgres.yaml run --rm --entrypoint contextindex contextindex migrate --confirm-backup
```

**Central deployments**: run `contextindex migrate --confirm-backup` once, as a separate step (a Kubernetes Job, a deployment step
with the new image), and set `ContextIndex__Database__Migrations__AutomaticUpgrade=Never` on the web hosts, so that no instance
changes the schema during a rolling update.

The full procedures, rollback and the rules for interrupted upgrades are on [Upgrading](../installation/upgrading.md).

:::warning[Rolling back does not roll back migrations]

An older version refuses a migrated database. Going back means restoring the backup made before the upgrade, then starting the old
version.

:::

## Related pages {#related-pages}

- [Upgrading](../installation/upgrading.md) and [Backup and restore](../installation/backup-and-restore.md).
- [contextindex backup](./backup.md).
- [Database migrations](../developer-guide/database-migrations.md): adding a migration (for contributors).
- [CLI reference](./index.md#schema-rules): the schema rules of the other commands.
