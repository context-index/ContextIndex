---
title: "Backup and restore"
description: "What to back up, contextindex backup and backup verify, PostgreSQL dumps, Docker volumes, scheduled backups, and restoring on the same or on another machine."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex's knowledge can always be rebuilt from the sources by indexing again. What cannot be rebuilt are the **users, permissions,
API keys, settings, project definitions, audit log** and the **keys** that encrypt passwords. Back them up.

## What to back up {#what-to-back-up}

| Part | Where | In `contextindex backup` |
|---|---|---|
| Management database (users, permissions, projects, settings, audit, …) | SQLite `<data>/contextindex.db`, or a PostgreSQL database | SQLite: **yes**. PostgreSQL: **no**, use `pg_dump` |
| Project knowledge databases | SQLite `<data>/projects/*.db`, or PostgreSQL databases `ci_<project>_<hash>` | SQLite: **yes**. PostgreSQL: **no** |
| Key ring | `<data>/keys/` | **yes**. It decrypts `database.json`, the saved database passwords, the OAuth signing keys and the sign-in cookies. |
| Database selection | `<data>/database.json` (encrypted connection string) | **yes** |
| Embedding and chat models | `<data>/models`, `<data>/chat-models` | no: they can be downloaded again |
| Chat attachments | `<data>/chat-attachments` | no: copy the folder yourself if you must keep them |
| Plugins, Git mirrors, reports | `<data>/plugins`, `git-mirrors`, `reports` | no: reproducible |
| Plugin data (license clock and other plugin values; a second copy is in the management database) | `<data>/plugin-data` | no |
| Logs ([log store](../administration/observability#local-log-store)) | `<data>/logs`, or the folder chosen on Observability | no: copy them yourself if you must keep them |
| The PFX certificate of the key ring, if you configured one (Linux, macOS) | Wherever `ContextIndex:DataProtection:CertificatePath` points | no: keep it with the backups |
| Your configuration (environment variables, `appsettings.json`, `.env`) | Outside the data directory | no |

:::danger[Keep the key ring with the databases]

A backup without the matching `keys/` folder cannot decrypt `database.json`, the saved database passwords or the OAuth keys. A backup
**with** the key ring is as sensitive as the data directory itself: store it encrypted and with restricted access. Backups are never
part of diagnostics packages.

:::

## `contextindex backup` {#contextindex-backup}

```bash
contextindex backup [--output <folder>] [--management-only]
```

It makes a **consistent online copy**: the web host may keep running. SQLite databases are copied with `VACUUM INTO` (a clean copy of a
database in use), the key ring and `database.json` are copied, and every file is recorded with its SHA-256 and size in `manifest.json`,
together with the product version, the applied migrations and notes such as *PostgreSQL databases are NOT included*. The backup is
written as `<name>.partial` and renamed only after it has been verified.

```text
$ contextindex backup
Backup created and verified: /home/me/.local/share/contextindex/backups/20261122T081500Z-manual
  14 file(s); management database included: yes; SQLite project databases: 6
The backup contains the Data Protection key ring (secrets): store it as securely as the data directory.
```

| Option | Effect |
|---|---|
| `--output <folder>` | Where the backup folder is created. Default: `<data>/backups` (or `ContextIndex:Database:Migrations:BackupDirectory`). |
| `--management-only` | Only the management database, the key ring and `database.json`, no project databases. With PostgreSQL: the key ring and `database.json`, with the note that the PostgreSQL data is not included. |

A backup folder looks like this:

```text
20261122T081500Z-manual/
├── management/contextindex.db
├── projects/<project-id>-<hash>.db   (one per SQLite project database)
├── keys/
├── database.json                      (if present)
└── manifest.json
```

Backups before an upgrade are made automatically and are called `<timestamp>-pre-upgrade-<version>`. Backups are **never deleted
automatically**: remove old ones in `<data>/backups` and `<data>/projects/backups` yourself.

Run the CLI with the **same data directory and the same account** as the web host (see [Linux](./linux#3-install-as-a-server-systemd-system-service)
and [Windows](./windows#run-as-a-windows-service)); otherwise it backs up another, perhaps empty, data directory.

### Verify a backup {#verify-a-backup}

```bash
contextindex backup verify <backup-folder>
# Backup verified: 14 file(s), created 2026-11-22 08:15:00Z by ContextIndex <version> (manual).
```

It checks every hash, the integrity of the SQLite files and the recorded migration history. Verify copies after you moved them to
another storage.

### Scheduled backups {#scheduled-backups}

**Linux (cron, as the service user):**

```bash
# /etc/cron.d/contextindex-backup: every night at 02:30
30 2 * * * contextindex env ContextIndex__DataDirectory=/var/lib/contextindex /opt/contextindex/current/cli/contextindex backup --output /srv/backups/contextindex
```

**Windows (Task Scheduler, as the user that runs ContextIndex):**

```powershell
$cli = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\cli\contextindex.exe"
$action  = New-ScheduledTaskAction -Execute $cli -Argument 'backup --output C:\Backups\ContextIndex'
$trigger = New-ScheduledTaskTrigger -Daily -At 2:30am
Register-ScheduledTask -TaskName 'ContextIndex backup' -Action $action -Trigger $trigger
```

Delete old backup folders with your usual retention policy, and copy them to another machine or medium.

## PostgreSQL {#postgresql}

ContextIndex does not back up PostgreSQL databases. Back up the management database **and every project database** with `pg_dump`, or
use your platform's backups or point-in-time recovery:

```bash
# the databases of this installation
psql -U contextindex -d postgres -Atc "select datname from pg_database where datname = 'contextindex' or datname like 'ci_%'"
# one dump per database (custom format)
for db in $(psql -U contextindex -d postgres -Atc "select datname from pg_database where datname = 'contextindex' or datname like 'ci_%'"); do
  pg_dump -U contextindex -Fc -f "$db.dump" "$db"
done
# and the key ring and database.json of the data directory
contextindex backup --management-only
```

The names of the project databases are also listed under Administration → Database connections → Project databases.

## Docker {#docker}

**SQLite** (`compose.release.yaml`): the backup is written into the data volume; copy it out:

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup
docker compose -f compose.release.yaml cp contextindex:/data/backups ./contextindex-backups
```

**PostgreSQL overlay:** dump the databases from the `postgres` container (the superuser is `postgres` on volumes created with the
current files, `contextindex` on older ones), and back up the key ring of the data volume:

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F exec -T postgres pg_dump -U postgres -Fc contextindex > contextindex.dump    # and every ci_* database
docker compose $F exec contextindex contextindex backup --management-only
docker compose $F cp contextindex:/data/backups ./contextindex-backups
```

**Whole volumes** (for example before a risky change), with the containers stopped:

```bash
docker compose -f compose.release.yaml stop
docker run --rm -v <project>_contextindex-data:/data -v "$PWD":/backup alpine tar -czf /backup/contextindex-data.tgz -C /data .
docker compose -f compose.release.yaml start
```

`docker volume ls` shows the exact volume names (Compose prefixes them with the project name, usually the folder name).

## Restore {#restore}

### On the same machine (SQLite) {#on-the-same-machine-sqlite}

1. Stop every ContextIndex process (web host, CLI, the MCP servers of your coding agents).
2. Verify the backup: `contextindex backup verify <backup-folder>`.
3. Copy the files back and remove the old WAL files:

   ```bash
   cp <backup-folder>/management/contextindex.db <data>/contextindex.db
   rm -f <data>/contextindex.db-wal <data>/contextindex.db-shm
   cp <backup-folder>/projects/*.db <data>/projects/          # remove their -wal and -shm files in <data>/projects as well
   cp -r <backup-folder>/keys/. <data>/keys/
   cp <backup-folder>/database.json <data>/                    # if present
   ```

4. Start the **same version** that made the backup (or a newer one; an older version refuses a newer database).

Changes made after the backup are lost. Projects that changed since then are brought up to date by their next indexing run.

### PostgreSQL {#postgresql-restore}

Stop every process, then restore each dump, for example:

```bash
pg_restore -U contextindex --clean --if-exists -d contextindex contextindex.dump
pg_restore -U contextindex --clean --if-exists -d ci_orders_3f2a9c1b07 ci_orders_3f2a9c1b07.dump
```

For a database that no longer exists, create it first, owned by the provisioning user:
`createdb -U contextindex ci_orders_3f2a9c1b07` (pgvector comes from `template1`). Restore `keys/` and `database.json` from the
`--management-only` backup if needed, then start ContextIndex.

### On another machine {#restore-on-another-machine}

1. Install the same version of ContextIndex (or a newer one).
2. Restore the data directory as above, into the new machine's data directory (or set `ContextIndex__DataDirectory` to the restored
   folder).
3. Restore your configuration (environment variables, `.env`) and, on Linux and macOS, the PFX certificate of the key ring.
4. Check the **source folders**: their paths are stored as they were on the old machine. If the sources are elsewhere now, change the
   folder paths in the projects (administrators only), then index.

:::warning[Windows: the key ring belongs to the account]

On Windows the key ring is protected with DPAPI for the user account that runs ContextIndex. On another machine or under another
account it cannot be decrypted: everybody has to sign in again, and the saved database passwords and an encrypted `database.json` (a
PostgreSQL management database chosen in the setup) cannot be read. Then enter the PostgreSQL connection again (or set it by
configuration) and save the password under Database connections again. On Linux and macOS, use a PFX certificate
(`ContextIndex:DataProtection:CertificatePath`) to make the key ring portable and encrypted.

:::

## Test your backups {#test-your-backups}

Restore a backup on a test machine (or into a temporary data directory with `--data`) from time to time and sign in. A backup that has
never been restored is a hope, not a backup.

```bash
contextindex info --data /tmp/ci-restore-test     # after copying a backup into /tmp/ci-restore-test
```

## Related pages {#related-pages}

- [Upgrading](./upgrading)
- [contextindex backup](../cli/backup)
- [The data directory](../administration/data-directory)
- [Uninstall](./uninstall)
