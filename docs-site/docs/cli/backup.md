---
title: "contextindex backup"
description: "Verified online backups of the SQLite databases, the key ring and database.json, the manifest, and checking a backup with backup verify."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

`contextindex backup` makes a **verified, consistent copy** of what ContextIndex needs to recover an installation: the SQLite
management database, the SQLite project databases, the Data Protection key ring and `database.json`. `contextindex backup verify`
checks such a backup later.

```text
contextindex backup [--output <dir>] [--management-only]
contextindex backup verify <backup-directory>
```

| Option | Default | Effect |
|---|---|---|
| `--output <dir>` | `ContextIndex:Database:Migrations:BackupDirectory`, else `<data>/backups` | The folder in which the backup folder is created. |
| `--management-only` | off | Leave out the SQLite project databases (`<data>/projects/*.db`). The management database, `keys/` and `database.json` are still copied. |

The web app may keep running: the databases are copied online with SQLite's `VACUUM INTO`, which writes a consistent snapshot.

## What is in a backup {#what-is-in-a-backup}

A folder `<timestamp>-manual` (for example `20261122T211956Z-manual`; a second backup in the same second gets `-2`) with:

| Path | Content |
|---|---|
| `management/contextindex.db` | The SQLite management database (users, permissions, projects, settings, audit, …). Not with PostgreSQL. |
| `projects/*.db` | The SQLite project databases (not with `--management-only`). |
| `keys/` | The Data Protection key ring. It decrypts `database.json`, connector passwords and OAuth signing keys. |
| `database.json` | The saved database selection, if there is one. |
| `manifest.json` | Format version, time, product version, reason (`manual`), provider, whether the management database is included, the applied migrations, and every file with its SHA-256 and size. Also the notes. |

Not included: models, plugins, Git mirrors and reports (re-downloadable or reproducible), the logs (`<data>/logs`), and **PostgreSQL databases**.

How it is made: the backup is written to `<name>.partial`, restricted to the current user, and renamed only after every copy was
verified (`PRAGMA integrity_check`, and the copy's migration history equals the database's). An interrupted backup is therefore
never mistaken for a complete one. Before it starts, the free space is checked.

Output:

```text
Backup created and verified: /srv/contextindex/backups/20261122T211956Z-manual
  3 file(s); management database included: yes; SQLite project databases: 1
The backup contains the Data Protection key ring (secrets): store it as securely as the data directory.
```

Notes from the manifest follow as `note: …` lines:

| Note | When |
|---|---|
| <span class="ci-msg">note: The PostgreSQL management database and PostgreSQL project databases are NOT included. Back them up with pg_dump.</span> | The management database is PostgreSQL. |
| <span class="ci-msg">note: No key ring (keys/) existed.</span> | There was no `keys/` folder yet. |

:::danger[A backup is as sensitive as the data directory]

The key ring decrypts stored secrets. Keep backups as protected as the data directory itself, and always together with the database
copies: a database without its matching `keys/` cannot decrypt `database.json`, connector passwords or OAuth keys. Backups are
never deleted automatically; remove old ones yourself (`<data>/backups`, `<data>/projects/backups`).

:::

### With PostgreSQL {#with-postgresql}

ContextIndex cannot back up PostgreSQL itself. Use `pg_dump` (or your platform's backups and point-in-time recovery) for the
management database and every project database, and run `contextindex backup --management-only` for `keys/` and `database.json`:

```bash
pg_dump -Fc -f contextindex.dump contextindex
contextindex backup --management-only
```

## backup verify {#backup-verify}

Checks a backup against its manifest: every file is present and has its recorded SHA-256, each SQLite copy passes the integrity
check, and the management database copy has the migration history recorded in the manifest. It works with the version that made the
backup and with newer ones, so you can check a backup before restoring it.

```text
Backup verified: 3 file(s), created 2026-11-22 21:19:56Z by ContextIndex 0.9.0 (manual).
```

| Message | Exit code | Cause |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex backup verify &lt;backup-directory&gt;</span> | `2` | No folder given. |
| <span class="ci-msg">error: &lt;dir&gt; is not a ContextIndex backup (no manifest.json).</span> | `2` | Wrong folder (point at the backup folder itself, not at `backups/`), or an unfinished `.partial` folder. |
| <span class="ci-msg">error: The backup manifest is empty.</span> | `2` | Damaged manifest. |
| <span class="ci-msg">error: The backup is incomplete: &lt;file&gt; is missing.</span> | `2` | A file was deleted. |
| <span class="ci-msg">error: &lt;file&gt; was modified after the backup was made.</span> | `2` | The hash differs. |
| <span class="ci-msg">error: The management database copy does not match the migration history recorded in the manifest.</span> | `2` | The database copy was replaced or damaged. |

## Backup errors {#backup-errors}

| Message | Solution |
|---|---|
| <span class="ci-msg">error: Not enough free disk space for the backup in &lt;dir&gt;: &lt;n&gt; MB needed, &lt;m&gt; MB available. Free space or set ContextIndex:Database:Migrations:BackupDirectory.</span> | Free space, or use `--output` on another disk. |
| <span class="ci-msg">error: The backup copy does not contain the same migration history as the database.</span> | The copy could not be verified; nothing was kept. Run it again; check the disk. |

## Examples {#examples}

```bash
contextindex backup
contextindex backup --output /mnt/backup/contextindex
contextindex backup verify /mnt/backup/contextindex/20261122T211956Z-manual
```

PowerShell:

```powershell
contextindex backup --output E:\Backups\ContextIndex
contextindex backup verify E:\Backups\ContextIndex\20261122T211956Z-manual
```

Docker (the backup lands in the data volume):

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup
```

Restoring is a file copy with every process stopped; the steps are on [Backup and restore](../installation/backup-and-restore.md).

## Related pages {#related-pages}

- [Backup and restore](../installation/backup-and-restore.md) and [Upgrading](../installation/upgrading.md).
- [contextindex migrate](./migrate.md): the automatic pre-upgrade backup.
- [The data directory](../administration/data-directory.md).
