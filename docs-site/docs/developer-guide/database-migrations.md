---
title: "Database migrations"
description: "The two schemas (management and knowledge), EF Core migrations for SQLite and PostgreSQL, the recorded migration history, knowledge schema steps, who applies migrations and the rules for a schema change."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

ContextIndex has **two schemas**, and both exist for **two providers** (SQLite and PostgreSQL). This page is for contributors who change
one of them. How operators apply an upgrade is in [Upgrading](../installation/upgrading.md) and [`contextindex migrate`](../cli/migrate.md).

| Schema | Where | Versioned by | Code |
|---|---|---|---|
| **Management schema** | The management database (users, projects, runs, settings, OAuth, audit, …) | EF Core migrations, one set per provider | `src/ContextIndex.Infrastructure/Persistence` (`ContextIndexDbContext`), `src/ContextIndex.Infrastructure.Sqlite/Migrations`, `src/ContextIndex.Infrastructure.PostgreSql/Migrations` |
| **Knowledge schema** | Every project database and the shared `kn_*` tables of the management database | `kn_meta.schema_version` and upgrade steps | `SqliteKnowledgeSchema`, `PostgresKnowledgeSchema`, their `…KnowledgeSchemaManager`, `KnowledgeSchemaVersion` (`src/ContextIndex.Infrastructure/Storage/ProjectStorageProvisioner.cs`) |

The current knowledge schema is version 5. Version 5 adds a nullable target project ID to relations on both providers. Existing relations retain their resolution rules. The step from version 1 to 2 adds PostgreSQL's keyword index with the SQLite store's
tokenization and BM25 (`kn_chunks.search_vector`); SQLite databases only record the new version, without a backup, because nothing else
changes. The step from version 2 to 3 adds two covering indexes for the project statistics on both providers; a step that adds only
indexes declares `RequiresBackup: false`, so SQLite makes no backup copy and PostgreSQL needs no confirmed backup for it. The step from version 3 to 4 adds indexes for searches on large projects: the ranked entity name index on both providers, SQLite's chunk-hash index of filtered semantic searches and, where the `pg_trgm` extension can be created, PostgreSQL's trigram index of entity names (without it the step still succeeds). The mechanism is also exercised by tests with a test step (`KnowledgeSchemaUpgradeTests`).

## Who applies migrations {#who-applies-migrations}

`SchemaMigrator` (`src/ContextIndex.Infrastructure/Persistence/SchemaMigrator.cs`) owns the management schema. Exactly two owners
change a schema:

| Process | New, empty database | Older schema | Schema of a **newer** version |
|---|---|---|---|
| Web host (`AutomaticUpgrade=Safe`, the default) | created | SQLite: upgraded after a verified backup; PostgreSQL: refused with instructions | refused |
| Web host (`AutomaticUpgrade=Always`) | created | upgraded (PostgreSQL without a ContextIndex backup, logged) | refused |
| Web host (`AutomaticUpgrade=Never`) | refused | refused | refused |
| `contextindex migrate` | created | SQLite: after a verified backup (`--skip-backup` opts out); PostgreSQL: needs `--confirm-backup` | refused |
| Other CLI commands | created | refused ("run `contextindex migrate`") | refused |
| `contextindex mcp` (stdio) | refused | refused | refused |

How an upgrade runs:

1. The schema state is read: applied, pending and **unknown** migrations. Unknown migrations (written by a newer ContextIndex) stop
   every process with an actionable message; a downgrade is never attempted.
2. A cross-process lock is taken: on SQLite an exclusive lock file `<database file>.schema.lock`, on PostgreSQL a session advisory lock.
   Other processes wait (`LockTimeoutSeconds`, default 120) and then find the schema current. The operating system or the server
   releases the lock when a process dies.
3. SQLite: a consistent copy is written with `VACUUM INTO`, together with `keys/` and `database.json`, into
   `<backups>/<timestamp>-pre-upgrade-<version>/` (first as `.partial`, renamed after verification with `PRAGMA integrity_check` and a
   comparison of the migration history). **Without a verified backup the upgrade does not run.**
4. An EF Core migration lock left behind by a killed migration (`__EFMigrationsLock`) is removed; this is safe because step 2 proves that
   no other migration runs.
5. The EF Core migrations are applied, each in its own transaction, and the result is checked.

Knowledge databases follow the same rules when they are opened: a newer or invalid `kn_meta.schema_version` makes only that project
unavailable (searches list it in `failedProjects`; the database is never modified). An older version is upgraded only by the web host or
`contextindex migrate`: SQLite files after a verified `VACUUM INTO` copy in `<data>/projects/backups/`, PostgreSQL databases only after
`--confirm-backup` (or `AutomaticUpgrade=Always`). Each knowledge upgrade runs in one transaction under a lock, so an interrupted upgrade
leaves the previous version intact.

The configuration keys (`ContextIndex:Database:Migrations:AutomaticUpgrade`, `BackupDirectory`, `LockTimeoutSeconds`) are listed in the
[configuration reference](../administration/configuration-reference.mdx).

## Adding a migration to the management schema {#adding-a-migration}

Every change of the EF Core model needs a migration for **both** providers. Each provider project contains its own design-time factory
(`SqliteDesignTimeFactory`, `PostgreSqlDesignTimeFactory`), so the provider project is also the startup project, and no database is
needed to create a migration.

1. Restore the local tools once: `dotnet tool restore` (it installs `dotnet-ef` 11.0.0 from `dotnet-tools.json`).
2. Change the model (`ContextIndexDbContext` and its entity configuration in `ContextIndex.Infrastructure`).
3. Add the migration with **the same name** to both providers:

   ```bash
   dotnet ef migrations add <Name> --project src/ContextIndex.Infrastructure.Sqlite
   dotnet ef migrations add <Name> --project src/ContextIndex.Infrastructure.PostgreSql
   ```

   The files go to the provider project's `Migrations` folder (migration, designer file and the updated model snapshot). The ids differ
   by a few seconds between the providers (for example `20261122170304_UsageBuckets` and `20261122170337_UsageBuckets`); that is
   expected.
4. **Give the generated files the licence header.** `dotnet ef` writes the migration, its designer file and the model snapshot without it, and the licence check (`LicenceHeaderTests` and CI) fails otherwise. Run the header script from the repository root; it adds the header to the new files and updates the year range of the changed snapshot:

   ```bash
   pwsh scripts/licence-headers.ps1
   # or: python3 tools/release/licence_headers.py
   ```

5. Check that both snapshots match the model:

   ```bash
   dotnet ef migrations has-pending-model-changes --project src/ContextIndex.Infrastructure.Sqlite
   dotnet ef migrations has-pending-model-changes --project src/ContextIndex.Infrastructure.PostgreSql
   ```

   `dotnet ef migrations list --no-connect --project <provider project>` lists the migrations of a provider without a database.
6. **Record the migration history** (next section) and commit the `migration-history.json` file together with the migrations.
7. Run the upgrade tests (below), on PostgreSQL too (`CONTEXTINDEX_TEST_POSTGRES`, see [Tests](./testing.md#postgresql-tests)).

### The recorded migration history {#the-recorded-migration-history}

Existing databases were created by exactly the SQL of the released migrations, so that SQL must never change. `MigrationHistoryTests`
(`tests/ContextIndex.IntegrationTests/Upgrades`) generates the SQL script of every migration of both providers, hashes it (SHA-256,
line endings normalized) and compares it with `tests/ContextIndex.IntegrationTests/TestData/migration-history.json` (keys such as
`sqlite/20261118075619_InitialCreate` and `postgresql/20261118085251_InitialCreate`).

A new migration fails the test until it is recorded:

```bash
# PowerShell: $env:CONTEXTINDEX_RECORD_MIGRATION_HISTORY = "1"
CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1 dotnet test --project tests/ContextIndex.IntegrationTests -- --filter-class "*MigrationHistoryTests"
```

With the variable set, the test writes the hashes of all migrations into the source file
`tests/ContextIndex.IntegrationTests/TestData/migration-history.json` and is reported as skipped with
<span class="ci-msg">Recorded N migration hashes in …</span>. Run it again without the variable: it must pass. Review the diff of the
JSON file: only the new entries may appear.

The messages of the test and what they mean:

| Message | Cause | Solution |
|---|---|---|
| <span class="ci-msg">New migrations must be recorded (run the test once with CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1 and commit TestData/migration-history.json): …</span> | A migration has no recorded hash yet. | Record as above and commit the file. |
| <span class="ci-msg">The SQL of the released migration … changed. Released migrations must never change; add a new migration instead (an EF Core update that changes SQL generation needs a review, then re-record with CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1).</span> | A released migration was edited, or an EF Core update generates different SQL. | Revert the edit and add a new migration. After an EF Core update, review the SQL difference before re-recording. |
| <span class="ci-msg">The released migration … no longer exists. Released migrations must never be removed.</span> | A released migration was deleted or renamed. | Restore it. |

EF Core's own bookkeeping is not part of the comparison: the script that creates `__EFMigrationsHistory` and the EF Core version written
into the history row are normalized to the form the entries were recorded with (EF Core 10.0.15), so an EF Core update leaves the
entries valid while any change to a migration's own SQL still fails. (Npgsql 11 guards the history table statement with a `DO` block;
existing databases already have the table.)

The same test class checks that the frozen version-1 knowledge DDL (`SqliteKnowledgeSchema.V1`, `PostgresKnowledgeSchema.V1`,
`PostgresKnowledgeSchema.DropV1`) is byte-identical to the released text, that the `KnowledgeSchemaV1` migrations carry the same frozen
copy, and that both providers agree on `KnowledgeSchemaVersion.Current` and the number of steps.

## Changing the knowledge schema {#changing-the-knowledge-schema}

The knowledge schema is plain provider-specific SQL, not an EF Core model:

1. Never change `SqliteKnowledgeSchema.V1` or `PostgresKnowledgeSchema.V1` (frozen, hash-tested).
2. Add a `KnowledgeSchemaStep(FromVersion, Sql)` to `SqliteKnowledgeSchema.Steps` **and** to `PostgresKnowledgeSchema.Steps` (the step at
   index *i* upgrades version *i*+1 to *i*+2).
3. Raise `KnowledgeSchemaVersion.Current`.

The steps run in one transaction per database, after the verified backup described above. The shared knowledge tables of the management
database are upgraded by the same steps. Test the upgrade with `KnowledgeSchemaUpgradeTests` (it already exercises the mechanism with a
test step: refusal of newer and invalid versions, the owners, the backup, concurrency, atomicity).

## The policy for schema changes {#policy}

- **Never edit, rename, reorder or delete a released migration.** Add a new one.
- **Migrations must not reference code that can change later.** Copy SQL into the migration, as `KnowledgeSchemaV1` does with its
  `FrozenV1` constant; do not call the current schema classes or the current EF model from a migration.
- **Prefer additive, backward-compatible changes** (new tables, nullable columns), so that a rolling update (old and new instances on one
  database for a moment) and a quick rollback by backup stay possible. A release whose migration is not backward compatible says so in
  the release notes ([CHANGELOG](https://github.com/context-index/ContextIndex/blob/main/CHANGELOG.md)).
- **Data migrations must be idempotent** and must not depend on the current EF model.
- **Both providers, always.** A change for one provider only is a bug; the PostgreSQL tests run in CI.
- **Version rules.** New migrations are allowed in a MINOR release; a PATCH release may contain a migration only when it fixes data or
  schema problems ([Contributing and releases](./contributing.md#versioning)).
- **No downgrades.** Every host refuses a database with migrations or a knowledge schema version it does not know. Rolling back means
  restoring the backup taken before the upgrade ([Upgrading](../installation/upgrading.md)).

## Testing upgrades {#testing-upgrades}

| Test class | What it proves |
|---|---|
| `MigrationHistoryTests` | Released migration SQL and the frozen knowledge DDL never change; new migrations are recorded. |
| `ManagementSchemaUpgradeTests` | A populated SQLite database upgrades from **every** earlier migration; upgrading twice changes nothing; the owners of the policy (web host, `migrate`, other commands, stdio MCP); `AutomaticUpgrade=Never`; refusal of a newer database; concurrent processes apply the migrations exactly once; a held lock makes others wait and give up; an interrupted upgrade recovers; no upgrade without a writable backup; a backup restores database, key ring and `database.json` and detects tampering. |
| `PostgresManagementUpgradeTests` | The upgrade rules on PostgreSQL (needs `CONTEXTINDEX_TEST_POSTGRES`). |
| `KnowledgeSchemaUpgradeTests` | Knowledge schema versions of project databases and the shared tables (with a test step). |

When a new table should carry data through upgrades, extend `UpgradeTestHost.PopulateAsync`
(`tests/ContextIndex.IntegrationTests/Upgrades/UpgradeTestHost.cs`): the upgrade tests then fill it at every earlier migration and check
it afterwards.

## Related pages {#related-pages}

- [`contextindex migrate`](../cli/migrate.md) and [`contextindex backup`](../cli/backup.md)
- [Upgrading](../installation/upgrading.md)
- [Architecture: storage](./architecture.md#storage)
- [Tests](./testing.md)
