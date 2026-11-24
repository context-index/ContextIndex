# Upgrading, rollback, backup and recovery

An installation consists of:

| Part | Where | Backed up by ContextIndex |
|---|---|---|
| Management database (users, permissions, projects, settings, audit, plugin approvals, shared knowledge tables) | SQLite `<data>/contextindex.db`, or a PostgreSQL database | SQLite: yes. PostgreSQL: **no** (use `pg_dump`) |
| Project knowledge databases | SQLite files `<data>/projects/*.db`, or PostgreSQL databases `ci_<project>_<hash>` | SQLite: yes (`contextindex backup`, and each file before its own upgrade). PostgreSQL: **no** |
| Data Protection key ring | `<data>/keys/` | yes - it decrypts `database.json`, connector passwords, OAuth signing keys and cookies |
| Database selection | `<data>/database.json` (encrypted connection string) | yes |
| Models, plugins, Git mirrors, reports | `<data>/models`, `plugins`, `git-mirrors`, `reports` | no (re-downloadable / reproducible) |
| Plugin protected data (license clock and other plugin values; a second copy is in the management database) | `<data>/plugin-data` | no |

A backup without the matching `keys/` folder cannot decrypt `database.json`, connector passwords or OAuth keys: always keep them together.
Backups contain the key ring and are therefore as sensitive as the data directory. They are never part of diagnostics packages.

## Migration policy

Schema changes are applied by exactly two owners:

| Process | New (empty) database | Existing database with an older schema | Database from a **newer** version |
|---|---|---|---|
| Web host, `AutomaticUpgrade=Safe` (default) | created | SQLite: upgraded after a verified backup. PostgreSQL: **refused** with instructions | refused |
| Web host, `AutomaticUpgrade=Always` | created | upgraded; PostgreSQL without a ContextIndex backup (operator's responsibility, logged) | refused |
| Web host, `AutomaticUpgrade=Never` | refused (run `migrate`) | refused (run `migrate`) | refused |
| `contextindex migrate` | created | SQLite: upgraded after a verified backup (`--skip-backup` to opt out). PostgreSQL: requires `--confirm-backup` | refused |
| Other CLI commands (`index`, `search`, `projects`, `setup-admin`, `models`, `info`, ...) | created (nothing to lose) | **refused**: "run `contextindex migrate`" | refused |
| Stdio MCP server (`contextindex mcp`) | **refused** (read-only) | **refused** | refused |

`ContextIndex:Database:Migrations` (environment `ContextIndex__Database__Migrations__*`):

| Key | Default | Meaning |
|---|---|---|
| `AutomaticUpgrade` | `Safe` | see the table above |
| `BackupDirectory` | `<data>/backups` | where pre-upgrade and manual backups go |
| `LockTimeoutSeconds` | `120` | how long a process waits for another one that is changing the schema |

How an upgrade runs (`SchemaMigrator`):

1. The schema state is read: applied, pending and **unknown** migrations. Unknown migrations (written by a newer ContextIndex) stop every
   process with an actionable message - downgrades are never attempted.
2. A cross-process lock is taken: SQLite - an exclusive lock file `<database file>.schema.lock`; PostgreSQL - a session advisory lock in
   the database. Other processes wait (`LockTimeoutSeconds`) and then find the schema current. The operating system/server releases the
   lock when a process dies.
3. SQLite: a consistent copy is written with `VACUUM INTO`, together with `keys/` and `database.json`, into
   `<backups>/<timestamp>-pre-upgrade-<version>/` (first as `.partial`, renamed after verification). Verification: `PRAGMA integrity_check`
   and the copy's migration history equals the database's. **Without a verified backup the upgrade does not run** (also when the disk is
   too full - the error says how much space is needed).
4. A migration lock left behind by a killed EF Core migration (`__EFMigrationsLock`) is removed - safe because step 2 proves no other
   migration runs.
5. The EF Core migrations are applied (each migration in its own transaction) and the result is checked.

Knowledge databases (`kn_meta.schema_version`) follow the same rules when they are opened: a newer or invalid version makes only that
project unavailable (searches list it under `failedProjects`, the database is never modified); an older version is upgraded only by the
web host or `contextindex migrate`, SQLite files after a verified `VACUUM INTO` copy in `<data>/projects/backups/`, PostgreSQL databases
only after `--confirm-backup` (or `AutomaticUpgrade=Always`); each upgrade runs in one transaction under a lock, so an interrupted upgrade
leaves the previous version intact. `contextindex migrate` checks and upgrades every active project database and reports the ones that
fail.

> Version 2 of the knowledge schema is current. It changes only PostgreSQL databases (the keyword index with SQLite's tokenization and
> BM25, filled in the background after the upgrade, see [DATABASE.md](DATABASE.md#keyword-search-on-postgresql)); SQLite databases
> record the new version without a change and without a backup copy.

### Default local experience

`dotnet run --project src/ContextIndex.Web` (or the published web host) on a fresh data directory creates the database on first start
without any manual step. Upgrading a local SQLite installation is "install the new version and start it": the web host backs up, verifies
and upgrades on start.

### Language support

Versions with the structural code analyzer ([ANALYZERS.md](ANALYZERS.md)) upgrade the stored runtime settings once, when they are
first read: the new code extensions (`.ts`, `.py`, `.java`, `.go`, `.rs`, `.yaml`, `.json`, ... ) and exclusion patterns
(`vendor/`, `.venv/`, `__pycache__/`, `*.pb.go`, ...) are added to the saved lists; nothing an administrator configured is removed
(`defaultsRevision` in the settings records the upgrade, so extensions removed afterwards stay removed). The next indexing run of a
project adds the files of the new languages and re-analyzes files that were indexed before without a language analyzer (for example
`.py` files of a folder whose extension list included them); C#, SQL, Dart and documentation files keep their analyzer fingerprint
and are not re-analyzed. `.env` files, keys and credential files are no longer indexed even when a folder lists their extension;
already indexed copies are removed by the next run. To keep the previous behaviour, remove the new extensions under
*Settings → Code extensions* or give the folder its own extension list.

Defaults revision 3 narrows the exclusion `packages/` (meant for the legacy NuGet folder, it also hid npm, pnpm, Yarn, Lerna, Turborepo
and Melos workspaces in `packages/*`) to `**/packages/*.[0-9]*.[0-9]*/`, the NuGet package folders named `<Id>.<Version>`. The stored
exclusion list is changed only when it is still exactly the previous default (order and repeated entries aside); a list an
administrator changed in any way is kept as it is — remove `packages/` there yourself to index such workspaces. The next indexing
run of a project adds the files of its `packages/*` workspaces.

Versions with the build manifest analyzer (defaults revision 2) add the manifest extensions (`.csproj`, `.fsproj`, `.vbproj`, `.props`,
`.targets`, `.sln`, `.slnx`) to the stored code extensions once; `go.mod`, `go.work` and `pom.xml` are indexed as well-known file names in
code and mixed folders. The next run of a project adds these files and analyzes the existing `package.json`, `Cargo.toml`,
`pyproject.toml`, `pubspec.yaml` and Gradle files once more (their fingerprint includes the new analyzer); no other file is re-analyzed.
`nuget.config` and other package-manager credential files are no longer indexed. Run *Index now* to see the sub-projects of an existing
project right away ([ANALYZERS.md](ANALYZERS.md#build-manifests-and-project-structure)).

Versions with the Tree-sitter analyzer analyze TypeScript, JavaScript, Python, Java and Go files with syntax trees and add their calls to
the graph ([ANALYZERS.md](ANALYZERS.md#tree-sitter)). The next run of a project analyzes these files once more (their analyzer fingerprint
changed) and builds the call graph of each source folder; entity keys stay the same, so links, saved searches and MCP clients keep
working, and local functions that were wrongly reported at file level disappear. Nothing else is re-analyzed. To keep the previous
analysis, set `CONTEXTINDEX_TREE_SITTER=0` for the web host and the CLI (the next run then re-analyzes these files once more).

Versions with Tree-sitter for all languages (analyzers `tree-sitter` and `tree-sitter-calls` 1.1.0, structural analyzer `code` 1.1.0) also
analyze Rust, PHP, Ruby, C, C++, Scala, shell scripts and the scripts of Vue and Svelte components with syntax trees, and add Haskell
(`.hs`) and Julia (`.jl`) as languages. The next run of a project analyzes every code file once more (the analyzer versions changed),
also those of the languages that stay structural (Kotlin, Swift, PowerShell, Lua, ...: nested generics and annotation fixes); configuration
files, documentation, C#, SQL and Dart keep their fingerprint. Entity keys stay the same; declarations that were found only because of
line-pattern errors (inside strings, local functions) disappear, and methods the patterns missed appear. Defaults revision 5 adds `.hs`
and `.jl` to the stored code extensions once (a list an administrator saved with this version is not changed again), so the next run
of a code folder also indexes its Haskell and Julia files. Release archives grow by about 4 to 5 MB packed per platform for the nine new
grammars (see [ANALYZERS.md](ANALYZERS.md#tree-sitter)).

## Upgrade procedures

Check first: `contextindex migrate status` shows applied, pending and unknown migrations and project databases with an old schema version
(exit code 2 for a database from a newer version). Read the release notes ([CHANGELOG.md](../CHANGELOG.md)) for manual steps.

### Runtime: .NET 10 to .NET 11

ContextIndex runs on **.NET 11** (it ran on .NET 10 before). What this means for operators:

- **Release archives** are self-contained: they include the .NET 11 runtime, nothing has to be installed or updated on the machine.
  Switch folders as usual (below).
- **Builds from source** (`dotnet publish`, framework-dependent) need the ASP.NET Core 11 runtime; building needs the .NET 11 SDK.
- **Container image:** the base image changes from `mcr.microsoft.com/dotnet/aspnet:10.0` (Ubuntu 24.04) to
  `mcr.microsoft.com/dotnet/aspnet:11.0` (Ubuntu 26.04), pinned by digest. The image still runs as the non-root `app` user (UID 1654),
  listens on port 8080 and keeps its data in `/data`; volumes and `.env` files need no change. Images that extend ours with their own
  `apt-get install` lines now get Ubuntu 26.04 packages.
- **Databases:** the runtime change itself changes no schema. EF Core 11 generates the same SQL for every released migration
  (`MigrationHistoryTests`) and the model has no pending changes for either provider; the normal upgrade rules above apply. New
  history rows record EF Core version `11.0.0`; on a new PostgreSQL database the history table is created by a guarded `DO` block
  (Npgsql 11) - existing databases already have the table.
- **Plugins** built for .NET 10 (`net10.0`) keep loading ([PLUGIN-SDK.md](PLUGIN-SDK.md#target-frameworks)).
- **Support lifecycle:** .NET 11 is a Standard Term Support (STS) release, .NET 10 a Long Term Support (LTS) release. Microsoft supports
  STS releases for two years and LTS releases for three, so both end on the same day, **November 14, 2028**
  ([.NET support policy](https://dotnet.microsoft.com/platform/support/policy/dotnet-core)). The archives of a release are built with the
  newest .NET 11 servicing SDK of that day, and the image's pinned base digest follows reviewed Dependabot updates; update ContextIndex
  to receive later runtime security fixes.

### Direct installation (SQLite)

1. Stop the service (web host and any `contextindex mcp` / CLI processes on the same data directory).
2. Optional but recommended: `contextindex backup` (verified copy of the management database, the SQLite project databases, `keys/` and
   `database.json`).
3. Install the new version next to the old one (new folder; never overwrite the running binaries).
4. Start the new web host - it upgrades after its own verified backup - or run `contextindex migrate` first.

### Direct installation or central server (PostgreSQL)

1. Stop all ContextIndex processes that use the database.
2. Back up the management database **and** every PostgreSQL project database (names: *Administration → Database connections → Project
   databases*), e.g. `pg_dump -Fc -f contextindex.dump contextindex` and `pg_dump -Fc -f ci_orders_3f2a9c1b07.dump ci_orders_3f2a9c1b07`.
   Also back up `<data>/keys` and `<data>/database.json` (`contextindex backup --management-only` copies both and records that the
   PostgreSQL data is not included).
3. Run the new version's `contextindex migrate --confirm-backup`.
4. Start the new web host. Without step 3 the default web host refuses to start and prints these instructions; the previous version
   keeps working with the unchanged database.

Managed databases with point-in-time recovery may set `ContextIndex__Database__Migrations__AutomaticUpgrade=Always` instead of step 3.

### Docker with SQLite (`compose.release.yaml`)

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup     # optional manual backup into the data volume
# set CONTEXTINDEX_VERSION in .env to the new version (explicit version, never "latest")
docker compose -f compose.release.yaml pull
docker compose -f compose.release.yaml up -d                                     # recreates the container; the volumes are kept
docker compose -f compose.release.yaml logs contextindex                         # shows the backup and the applied migrations
```

### Docker with PostgreSQL (`compose.release.yaml` + `compose.release.postgres.yaml`)

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F stop contextindex
docker compose $F exec -T postgres pg_dump -U contextindex -Fc contextindex > contextindex-pre-upgrade.dump   # repeat for every ci_* database
# set CONTEXTINDEX_VERSION in .env to the new version
docker compose $F pull
docker compose $F run --rm --entrypoint contextindex contextindex migrate --confirm-backup
docker compose $F up -d
```

List the project databases with `docker compose $F exec -T postgres psql -U contextindex -Atc "select datname from pg_database where datname like 'ci_%'"` and store the dumps safely.

#### PostgreSQL in Docker: dedicated application role

The Compose overlays (`compose.postgres.yaml`, `compose.release.postgres.yaml`) create a **dedicated application role** for
ContextIndex: `docker/postgres/initdb/10-contextindex.sh` runs once, as the superuser `postgres`, when the PostgreSQL volume is
empty. It creates the role `contextindex` (`LOGIN CREATEDB`, no superuser) with `CONTEXTINDEX_DB_PASSWORD`, the management database
owned by it, and pgvector in `template1` and in the management database. The superuser gets its own password,
`CONTEXTINDEX_DB_SUPERUSER_PASSWORD` (required in `.env`, never used by ContextIndex).

Volumes created **before** this change keep working, but there ContextIndex still connects as the superuser `contextindex` (the
image's bootstrap superuser: PostgreSQL cannot take its superuser right away, and init scripts never run on an existing volume).
To switch such a volume to a separate application role, for example `contextindex_app`:

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"     # from source: F="-f compose.yaml -f compose.postgres.yaml"
docker compose $F stop contextindex
# 1. Back up every database first (pg_dump as above).
# 2. The application role (a new, different password) and pgvector in template1, as the existing superuser:
docker compose $F exec -T -e APP_PASSWORD='<new application password>' postgres psql -U contextindex -d postgres -v ON_ERROR_STOP=1 <<'SQL'
\getenv app_password APP_PASSWORD
CREATE ROLE contextindex_app LOGIN CREATEDB NOSUPERUSER NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD :'app_password';
\connect template1
CREATE EXTENSION IF NOT EXISTS vector;
SQL
# 3. Hand the management database and every project database (ci_*) to it, with everything ContextIndex created in them.
#    With a runtime role in the saved PostgreSQL connection add: -v runtime_user=<runtime role>
for db in $(docker compose $F exec -T postgres psql -U contextindex -d postgres -Atc "SELECT datname FROM pg_database WHERE datname = 'contextindex' OR datname LIKE 'ci\_%'"); do
  docker compose $F exec -T postgres psql -U contextindex -d "$db" -v ON_ERROR_STOP=1 -v new_owner=contextindex_app < docker/postgres/transfer-ownership.sql
done
```

Then set in `.env`: `CONTEXTINDEX_DB_USER=contextindex_app`, `CONTEXTINDEX_DB_PASSWORD=<new application password>` and
`CONTEXTINDEX_DB_SUPERUSER_PASSWORD=<the previous CONTEXTINDEX_DB_PASSWORD>` (the superuser `contextindex` keeps its password; the
variable is only read when a volume is initialized), and start again with `docker compose $F up -d`. Finally edit the saved PostgreSQL
connection (*Administration → Database connections*): user `contextindex_app` with the new password, then *Re-test saved connection*;
all checks pass, and the superuser warning is gone. Optionally change the superuser's password afterwards
(`ALTER ROLE contextindex PASSWORD '…'`), since ContextIndex knew it until now. `docker/postgres/transfer-ownership.sql` can be run
again safely; `DockerInitScriptTests` checks both scripts against PostgreSQL.

### Central deployments (several instances, orchestrators)

- Run the migration **once**, as a separate step (`contextindex migrate --confirm-backup`, e.g. a Kubernetes Job or a CI deployment
  step with the new image) before rolling out the new web hosts; set `AutomaticUpgrade=Never` on the web hosts so that no instance
  changes the schema during a rolling update. The advisory/file lock prevents concurrent migrations if two run anyway.
- During a rolling update old and new instances briefly share one database. A release whose migration is not backward compatible says
  so in the release notes; then stop all old instances before migrating.
- **Rolling back an image does not roll back migrations.** The old version refuses the migrated database (downgrade protection). Roll
  back by restoring the backup (below), then starting the old image.

## Rollback

A rollback restores the pre-upgrade state; changes made after the upgrade are lost.

**SQLite (direct or Docker):** stop every process, then restore from the backup directory (`<data>/backups/<timestamp>-pre-upgrade-*`):

```bash
contextindex backup verify <backup-dir>        # with the NEW or the OLD version: hashes + SQLite integrity
cp <backup-dir>/management/contextindex.db <data>/contextindex.db
rm -f <data>/contextindex.db-wal <data>/contextindex.db-shm
cp -r <backup-dir>/keys/. <data>/keys/          # only if the key ring changed or was lost
cp <backup-dir>/database.json <data>/           # if present
# project databases from a manual backup: cp <backup-dir>/projects/*.db <data>/projects/  (remove their -wal/-shm files)
```

Project databases upgraded later have their own pre-upgrade copies in `<data>/projects/backups/<name>.v<version>.<timestamp>.db`.
Then install/start the old version (Docker: set `CONTEXTINDEX_VERSION` back and `docker compose up -d`; with the volume restored, e.g.
`docker run --rm -v contextindex-data:/data -v $PWD:/backup alpine cp ...`).

**PostgreSQL:** stop every process, restore the dumps (`pg_restore --clean --if-exists -d contextindex contextindex.dump`, likewise for each
project database), restore `keys/` and `database.json` if needed, then start the old version.

## Backup and recovery

- `contextindex backup [--output <dir>] [--management-only]` - consistent online copy (the web host may keep running): SQLite management and
  project databases via `VACUUM INTO`, `keys/`, `database.json`, plus `manifest.json` (SHA-256 and size of every file, product version, applied
  migrations, and notes such as "PostgreSQL databases are NOT included"). Written as `.partial` and renamed after verification.
- `contextindex backup verify <dir>` - re-checks hashes, SQLite integrity and the recorded migration history.
- Backups are never deleted automatically. Remove old ones yourself (`<data>/backups`, `<data>/projects/backups`).
- PostgreSQL: schedule `pg_dump` (or use your platform's backups/PITR) for the management database and every project database.
- Test restores regularly (the integration tests `ManagementSchemaUpgradeTests` restore a backup including key ring and `database.json`).

## Interrupted upgrades

| Interruption | State | Recovery |
|---|---|---|
| During the backup | `<name>.partial` left in the backup directory; database untouched | start again; delete the `.partial` folder |
| After the backup, before/while migrating | each EF Core migration is transactional: the database is at the last completed migration | start again (the stale EF lock is removed automatically); a new backup is made |
| Knowledge database upgrade | transaction rolled back: previous version intact | start again |
| Process killed while holding the schema lock | the OS/server releases it | start again |

## Adding a schema change (for contributors)

- **Management database:** add an EF Core migration for **both** providers (`dotnet ef migrations add <Name>` with the design-time factories
  in `ContextIndex.Infrastructure.Sqlite` and `ContextIndex.Infrastructure.PostgreSql`). Never edit, rename, reorder or delete a released
  migration: `MigrationHistoryTests` compares every migration's SQL with `tests/ContextIndex.IntegrationTests/TestData/migration-history.json`.
  Record the new migration once with `CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1` and commit the file. EF Core's own bookkeeping is not
  part of the comparison - the script that creates `__EFMigrationsHistory` and the EF Core version in the history row are normalized to
  the form the entries were recorded with (EF Core 10.0.15) - so an EF Core update leaves the entries valid while any change to a
  migration's SQL still fails the test. Migrations must not reference code
  that can change later (copy SQL into the migration, as `KnowledgeSchemaV1` does).
- Prefer additive, backward-compatible changes (new tables/nullable columns) so a rolling update and a quick rollback by backup stay possible;
  data migrations must be idempotent and must not depend on the current EF model.
- `ManagementSchemaUpgradeTests` automatically upgrades a populated database from **every** earlier migration: extend
  `UpgradeTestHost.PopulateAsync` when new tables should carry data through upgrades.
- **Knowledge databases:** never change `SqliteKnowledgeSchema.V1` / `PostgresKnowledgeSchema.V1` (frozen, hash-tested). Add a
  `KnowledgeSchemaStep(FromVersion, Sql)` to `SqliteKnowledgeSchema.Steps` **and** `PostgresKnowledgeSchema.Steps` and raise
  `KnowledgeSchemaVersion.Current`; the steps run in one transaction per database. The shared knowledge tables in the management database
  are upgraded by the same steps.
