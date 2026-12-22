---
title: "Upgrading"
description: "Upgrade ContextIndex to a new version: from the application or by hand, the migration policy, backups, the procedure for each installation type, the PostgreSQL role transfer in Docker, rolling back, interrupted upgrades and every refusal message."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

An upgrade replaces the **program** and keeps the **data**. The new version upgrades the schema of the databases when it needs to,
but never without a backup: SQLite databases are backed up and verified automatically, PostgreSQL databases have to be backed up by you
first. A downgrade is never attempted: an older version refuses a database that a newer version has upgraded.

## Before every upgrade {#before-every-upgrade}

1. **Read the release notes** (`CHANGELOG.md` in the archive, or **Release notes** in the navigation of the interface) for manual steps.
2. **See what will change:** with the **new** version's CLI,

   ```bash
   contextindex migrate status
   ```

   ```text
   ContextIndex <version>
   Management database (Sqlite): upgrade required
     applied migrations: <n>, latest known: <migration>
     pending: <migration>, <migration>
   ```

   The state is one of `up to date`, `upgrade required`, `new (not initialized)` or `NEWER than this version` (then the exit code is
   2: the database belongs to a newer version). When the management database is up to date, the command also lists the project
   databases with an old knowledge schema version.
3. **Back up**: `contextindex backup` for SQLite; `pg_dump` for PostgreSQL. See [Backup and restore](./backup-and-restore).

## The migration policy {#the-migration-policy}

Only two processes change a schema: the **web host** at its start, and `contextindex migrate`. Every other command, and the local MCP
server, refuses to work on a database with an old schema.

| Process | New, empty database | Existing database, older schema | Database of a newer version |
|---|---|---|---|
| Web host, `AutomaticUpgrade=Safe` (default) | created | SQLite: upgraded after a verified backup. PostgreSQL: **refused** with instructions | refused |
| Web host, `AutomaticUpgrade=Always` | created | upgraded; PostgreSQL without a backup by ContextIndex (your responsibility, logged) | refused |
| Web host, `AutomaticUpgrade=Never` | refused (run `migrate`) | refused (run `migrate`) | refused |
| `contextindex migrate` | created | SQLite: upgraded after a verified backup (`--skip-backup` to opt out). PostgreSQL: requires `--confirm-backup` | refused |
| Other CLI commands (`index`, `search`, `projects`, `setup-admin`, `models`, `info`, …) | created | **refused** | refused |
| Local MCP server (`contextindex mcp`) | **refused** | **refused** | refused |

The key is `ContextIndex:Database:Migrations:AutomaticUpgrade` (environment variable
`ContextIndex__Database__Migrations__AutomaticUpgrade`). Two more keys of the same section: `BackupDirectory` (default
`<data>/backups`) and `LockTimeoutSeconds` (default `120`, how long a process waits while another one changes the schema).

**How an upgrade runs:**

1. The schema state is read. Migrations unknown to this version (written by a newer one) stop every process.
2. A lock is taken (SQLite: a lock file `<database>.schema.lock`; PostgreSQL: an advisory lock). Other processes wait.
3. SQLite: a consistent copy of the database, the key ring and `database.json` is written to
   `<backups>/<timestamp>-pre-upgrade-<version>/`, first as `.partial`, renamed after it was verified (integrity check and migration
   history). **Without a verified backup the upgrade does not run**, also when the disk is too full; the error says how much space
   is needed.
4. A migration lock left by a killed earlier upgrade is removed.
5. The migrations are applied, each in its own transaction, and the result is checked.

**Project databases** follow the same rules when they are opened: an older knowledge schema is upgraded only by the web host or
`contextindex migrate` (SQLite files after a copy to `<data>/projects/backups/`, PostgreSQL databases only with `--confirm-backup` or
`AutomaticUpgrade=Always`), each in one transaction. A project database of a newer version makes only that project unavailable; it is
never modified.

### Knowledge schema version 5: relations to linked projects {#knowledge-schema-version-5}

Version 5 of the knowledge schema is current. It adds the column `target_project_id` to the relations of every project database (and of
the shared knowledge tables of the management database): analyzers can name the linked project that a relation points to (plugin API 1.7,
[analyzers](../developer-guide/analyzers#dropped-relations)). The column is empty for existing relations, which stay as they are.

SQLite project databases are upgraded without a backup copy, PostgreSQL project databases without `--confirm-backup`. The management
database gets a migration (`KnowledgeSchemaV5`) that follows the [usual rules](#the-migration-policy).

### Knowledge schema version 4: faster searches on large projects {#knowledge-schema-version-4}

Version 4 of the knowledge schema adds indexes to every project database (and to the shared knowledge tables of the
management database) that large projects need for fast searches:

- `ix_kn_entities_name_rank` (SQLite and PostgreSQL): entity lookups by name (`find_entities`, the entity search of the API, CLI and
  chat) match and rank their candidates in the index and read only the entities they return. On a project with 900,000 entities a
  lookup no longer reads every entity.
- `ix_kn_chunks_document_hash` (SQLite): a semantic or hybrid search with document filters (kinds, path prefix, branch) finds the chunks
  that pass without reading their text.
- `ix_kn_entities_name_trgm` (PostgreSQL, where the `pg_trgm` extension can be created; it is one of PostgreSQL's standard contrib
  modules): substring searches of entity names use a trigram index. Without the extension, or without the right to create it, the step
  still succeeds and name searches scan the names as before.

The step **only adds indexes** and changes no data: SQLite databases are upgraded without a backup copy, PostgreSQL project databases
without `--confirm-backup` (also with the default `AutomaticUpgrade=Safe`). The indexes are built once, when the new version opens a
project database: seconds on small projects, about a minute on a project with 500,000 chunks. Until a database is upgraded (the
stdio MCP server never upgrades), searches work as before, only slower.

### Knowledge schema version 3: faster project statistics {#knowledge-schema-version-3}

Version 3 of the knowledge schema adds two indexes to every project database (and to the shared knowledge tables of the
management database), and the project statistics (documents per kind with their size, relations per certainty) are read from them instead
of the table rows: on a project with a million relations the *Indexing* page, the Overview and the project lists no longer wait tens of
seconds for these counts.

- The step **only adds indexes** and changes no data: SQLite databases are upgraded without a backup copy, PostgreSQL project databases
  without `--confirm-backup` (also with the default `AutomaticUpgrade=Safe`).
- The indexes are built once, when the new version opens a project database: seconds on small projects, about half a minute on a
  project with a million relations. Searches and statistics of that project wait for it meanwhile.

### Knowledge schema version 2: keyword search on PostgreSQL {#knowledge-schema-version-2}

Version 2 of the knowledge schema changes only **PostgreSQL** project databases (and the shared knowledge tables of a
PostgreSQL management database): keyword search there now tokenizes and ranks exactly like SQLite (FTS5's tokens and BM25), see
[Keyword search on PostgreSQL](../administration/database#keyword-search-on-postgresql).

- **PostgreSQL** needs the usual confirmed upgrade: back up, then `contextindex migrate --confirm-backup` (or
  `AutomaticUpgrade=Always`), as [below](#postgresql-direct-installation-or-server). Until then the web host refuses the older
  databases and the previous version keeps working.
- The step only **adds two columns**, so it is fast and takes no long lock. Afterwards the server fills the existing chunks in the
  background, 1,000 per transaction, and builds the new index concurrently. Search works throughout: keyword search keeps using the
  previous column until the backfill is done. An interrupted backfill resumes with the chunks still empty.
- **SQLite** databases record version 2 without any change and without a backup copy.
- No extension besides pgvector is needed.

### Analyzer changes: Tree-sitter {#tree-sitter-re-analysis}

An upgrade with a new analyzer version re-analyzes the files of that analyzer at the next run of a project (the analyzer version is
part of every document's fingerprint); nothing has to be done by hand, and entity keys stay the same, so links, saved searches and MCP
clients keep working.

- **Tree-sitter (first version):** TypeScript, JavaScript, Python, Java and Go files are analyzed with syntax trees, and their calls are
  added to the graph ([Analyzers: Tree-sitter](../developer-guide/analyzers#tree-sitter)). The next run analyzes these files once more
  and builds the call graph of each source folder; local functions that were wrongly reported at file level disappear. Nothing else is
  re-analyzed.
- **Tree-sitter for all languages** (analyzers `tree-sitter` and `tree-sitter-calls` 1.1.0, structural analyzer `code` 1.1.0): Rust,
  PHP, Ruby, C, C++, Scala, shell scripts and the scripts of Vue and Svelte components are analyzed with syntax trees as well, and
  Haskell (`.hs`) and Julia (`.jl`) are new languages. The next run of a project analyzes every code file once more, also those of the
  languages that stay structural (Kotlin, Swift, PowerShell, Lua, ...: nested generics and annotation fixes); configuration files,
  documentation, C#, SQL and Dart keep their fingerprint. Declarations that were found only because of line-pattern errors (inside
  strings, local functions) disappear, and methods the patterns missed appear. Defaults revision 5 adds `.hs` and `.jl` to the stored
  code extensions once (a list an administrator saved with this version is not changed again), so the next run of a code folder also
  indexes its Haskell and Julia files. Release archives grow by about 4 to 5 MB packed per platform for the nine new grammars.
- **To keep the previous analysis**, set `CONTEXTINDEX_TREE_SITTER=0` for the web host and the CLI (the next run then re-analyzes these
  files once more, structurally). *Administration → Plugins → Supported languages* shows the level that applies
  ([Plugins](../administration/plugins#supported-languages)).

## From the application {#from-the-application}

A direct installation (an extracted release archive, as a Windows service, a systemd service, a launchd daemon or agent, or in a console) can
install a newer release itself: **Administration → Updates**, <span class="ci-ui" data-key="UpdInstButton">Install update</span>, then
<span class="ci-ui" data-key="UpdInstRestart">Restart and install</span> (or `contextindex updates install <version>` and `contextindex updates install-restart`).
It follows the same rules as the manual procedure below, automated:

| Manual step | In-app installation |
|---|---|
| Verify the download | SHA-256 against `SHA256SUMS.txt` and GitHub's digest, then a test start of both new programs on this machine. |
| Install next to the old version, never over it | Extracted to `<folder>.update-<version>` next to the installation (Linux/macOS link layout: `contextindex-<version>-<rid>` and the `current` link). |
| Back up | The new version backs up SQLite (verified) before it upgrades; PostgreSQL needs your `pg_dump` and the confirmation <span class="ci-ui" data-key="UpdInstConfirmBackup">I have backed up every PostgreSQL database (pg_dump)</span>. |
| Stop, point the service at the new folder, start | One restart: the folders are switched while no ContextIndex process runs (Windows: a PowerShell helper after the process ended); the service manager (exit code 75) or ContextIndex starts the new version. |
| Keep the old folder as the way back | Kept as `<folder>.previous-<version>`; **automatic rollback** when the new version does not start, including the SQLite database it upgraded. |

What it needs, and what it never does by itself: the server's account must be able to create and rename folders next to the
installation, and the service manager must restart the process. The default hardened systemd unit keeps `/opt` read-only and a Windows
service under `C:\Program Files` cannot write there, so the page explains what is missing and shows the commands an administrator can run,
or the manual commands below. ContextIndex never changes permissions or services itself. Details, every state and message:
[Updates: Installing an update](../administration/updates#installing-an-update).

Containers are never updated from the application: [Docker](#docker) below.

## Installer packages (MSI, pkg, deb, rpm) {#installer-packages}

The program files of an installation made with an installer package belong to the package manager. The in-app updater does not
replace them: **Administration → Updates** shows the command instead ([Updates](../administration/updates)).

**1. Back up.** The package never changes the data directory of the service, but a backup is your way back
([Backup and restore](./backup-and-restore)).

**2. Download** the package of the new version and check it ([Verify a download](./verify-download)).

**3. Install it** with the same command as the first installation:

```powershell
# Windows (elevated PowerShell)
msiexec /i contextindex-0.9.0-beta.4-win-x64.msi
```

```bash
# macOS
sudo installer -pkg contextindex-0.9.0-beta.4-osx-arm64.pkg -target /
# Debian, Ubuntu
sudo apt install ./contextindex-0.9.0-beta.4-linux-x64.deb
# Fedora, RHEL and compatible
sudo dnf install ./contextindex-0.9.0-beta.4-linux-x64.rpm
```

The installer replaces the program and starts the service again (a service that you stopped stays stopped on Debian, Ubuntu and RPM
systems). In the package version of Debian and RPM systems a pre-release such as `0.9.0-beta.4` is written `0.9.0~beta.4`; the
Windows package maps it to `0.9.201`.

**4. Check.** The new web host upgrades the databases when it starts ([the migration policy](#the-migration-policy)); `contextindex migrate status`
shows the state beforehand.

An older package is a downgrade: the MSI refuses it, and an older version refuses a database that a newer version has upgraded
(restore the backup first, see [Rollback](#rollback)).

## Direct installation with SQLite {#direct-installation-with-sqlite}

This is the default local installation (Windows, Linux, macOS).

1. **Stop** ContextIndex: the web host, and any `contextindex` command or MCP server using the same data directory (close your coding
   agent's session).
2. **Back up** (recommended; the web host also makes its own pre-upgrade backup): `contextindex backup`.
3. **Install the new version next to the old one**: extract the archive into a new folder. Never extract it over the running
   installation.
4. **Point everything at the new folder**: the scheduled task, the Windows service (`sc.exe config ContextIndex binPath= …`, see
   [Running as a service](../administration/running-as-a-service.md#windows-service)), the systemd unit's `current` link or the launch agent; the `PATH` entry or symbolic link of the
   CLI; the command in your MCP client configuration. If you use the CLI as a [.NET tool](../cli/index.md#net-tool), update it to the
   same version from the new release's packages (downloaded into their own folder):
   `dotnet tool update -g ContextIndex.Cli --version <new version> --source <folder>`. Tool and web host must have the same version:
   an older or newer CLI refuses the database.
5. **Start the new web host.** It backs up, verifies and upgrades the databases, and logs it:

   ```text
   info: ContextIndex.Infrastructure.Persistence.SchemaMigrator[0]
         Verified pre-upgrade backup: <data>/backups/<yyyyMMddTHHmmssZ>-pre-upgrade-<version>
   info: ContextIndex.Infrastructure.Persistence.SchemaMigrator[0]
         Applying <n> database migration(s): <migration>, …
   ```

   Or run `contextindex migrate` with the new CLI first, then start.
6. Keep the old folder until you are sure; it is your way back (see [Rollback](#rollback)).

On Linux with the layout of the [server installation](./linux#3-install-as-a-server-systemd-system-service):

```bash
sudo tar -xzf contextindex-<new>-linux-x64.tar.gz -C /opt/contextindex
sudo systemctl stop contextindex
sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex backup
sudo ln -sfn /opt/contextindex/contextindex-<new>-linux-x64 /opt/contextindex/current
sudo systemctl start contextindex
sudo journalctl -u contextindex -f
```

## PostgreSQL: direct installation or server {#postgresql-direct-installation-or-server}

ContextIndex cannot back up PostgreSQL. Therefore the web host does **not** upgrade a PostgreSQL database by default; it refuses to start
and tells you what to do, while the previous version keeps working with the unchanged database.

1. **Stop all ContextIndex processes** that use the database.
2. **Back up** the management database and every project database. Their names are listed under Administration → Database connections
   → Project databases, or:

   ```bash
   psql -U contextindex -d postgres -Atc "select datname from pg_database where datname like 'ci_%'"
   pg_dump -U contextindex -Fc -f contextindex.dump contextindex
   pg_dump -U contextindex -Fc -f ci_orders_3f2a9c1b07.dump ci_orders_3f2a9c1b07     # once per project database
   ```

   Back up the key ring and `database.json` too: `contextindex backup --management-only` copies both and notes that the PostgreSQL data
   is not included.
3. **Upgrade** with the new version's CLI:

   ```bash
   contextindex migrate --confirm-backup
   ```

4. **Start** the new web host.

Managed databases with point-in-time recovery may set `ContextIndex__Database__Migrations__AutomaticUpgrade=Always` instead of step 3.

### Several instances or orchestrators {#several-instances-or-orchestrators}

- Run the migration **once**, as a separate step before the new web hosts roll out (for example a Kubernetes job or a deployment step
  with the new image running `contextindex migrate --confirm-backup`), and set `AutomaticUpgrade=Never` on the web hosts.
- During a rolling update, old and new instances share the database briefly. A release whose migration is not backward compatible says
  so in its release notes; then stop all old instances before migrating.
- **Rolling back an image does not roll back the database.** Restore the backup, then start the old version.

## Docker {#docker}

The image is the version: upgrade by pulling the new tag and recreating the container (the volumes are kept). ContextIndex never changes
the files inside a container: they would be lost when the container is recreated, and the old image would run again unnoticed. The
**Updates** page shows these commands for your version with a copy button. Never recreate the container with an **older** tag after an
upgrade: the older version refuses the upgraded database; restore the backup made before the upgrade first ([Rollback](#rollback)).

### SQLite (`compose.release.yaml`) {#sqlite-composereleaseyaml}

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup   # optional manual backup into the data volume
# set CONTEXTINDEX_VERSION in .env to the new version (an explicit version, never "latest")
docker compose -f compose.release.yaml pull
docker compose -f compose.release.yaml up -d                                   # recreates the container; the volumes are kept
docker compose -f compose.release.yaml logs contextindex                       # shows the backup and the applied migrations
```

### PostgreSQL (`compose.release.yaml` + `compose.release.postgres.yaml`) {#postgresql-composereleaseyaml--composereleasepostgresyaml}

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F stop contextindex
# back up every database (the superuser is postgres on volumes created with the current files, contextindex on older ones)
docker compose $F exec -T postgres psql -U postgres -d postgres -Atc "select datname from pg_database where datname = 'contextindex' or datname like 'ci_%'"
docker compose $F exec -T postgres pg_dump -U postgres -Fc contextindex > contextindex-pre-upgrade.dump   # repeat for every ci_* database
# set CONTEXTINDEX_VERSION in .env to the new version
docker compose $F pull
docker compose $F run --rm --entrypoint contextindex contextindex migrate --confirm-backup
docker compose $F up -d
```

Store the dumps outside the Docker volumes.

### Docker without Compose {#docker-run}

A container started with `docker run` ([Quick start](./docker#quick-start)) is recreated with the new tag and the **same** options as before (ports, volumes, environment); only the tag changes:

```bash
docker pull ghcr.io/context-index/contextindex:<version>
docker exec contextindex contextindex backup                # optional manual backup into the data volume
docker stop contextindex && docker rm contextindex          # the volumes are kept
# start it again with the SAME options as before (ports, volumes, environment), only the tag changes
docker run -d --name contextindex --restart unless-stopped -p 127.0.0.1:5184:8080 \
  -v contextindex-data:/data -v contextindex-models:/data/models --read-only --tmpfs /tmp \
  ghcr.io/context-index/contextindex:<version>
docker logs -f contextindex                                 # shows the backup and the applied migrations
```

### PostgreSQL in Docker: switch to a dedicated application role {#postgresql-in-docker-switch-to-a-dedicated-application-role}

The current Compose overlays create a **dedicated application role** when a PostgreSQL volume is initialized (see
[Docker](./docker#what-the-init-script-creates)): ContextIndex connects as `contextindex` with `CREATEDB` but without superuser rights,
and the superuser `postgres` has its own password (`CONTEXTINDEX_DB_SUPERUSER_PASSWORD`).

Volumes created **before** this change keep working, but there ContextIndex still connects as the superuser `contextindex` (the
image's bootstrap superuser; PostgreSQL cannot take its superuser right away, and init scripts never run on an existing volume). The
check <span class="ci-ui" data-key="CheckCreateDatabase">Database creation privilege</span> of the saved connection then reads
<span class="ci-ui">'contextindex' is a superuser (a role with only CREATEDB is sufficient and safer).</span> To switch such a volume to a
separate application role, for example `contextindex_app`:

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"     # from source: F="-f compose.yaml -f compose.postgres.yaml"
docker compose $F stop contextindex
# 1. Back up every database first (pg_dump as above, with -U contextindex).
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

Then:

1. Set in `.env`: `CONTEXTINDEX_DB_USER=contextindex_app`, `CONTEXTINDEX_DB_PASSWORD=<new application password>` and
   `CONTEXTINDEX_DB_SUPERUSER_PASSWORD=<the previous CONTEXTINDEX_DB_PASSWORD>` (the superuser `contextindex` keeps its password; the
   variable is only read when a volume is initialized).
2. Start again: `docker compose $F up -d`.
3. Edit the saved PostgreSQL connection (**Administration → Database connections**): <span class="ci-ui" data-key="ProvisioningUser">Provisioning user</span>
   `contextindex_app` with the new password, then <span class="ci-ui" data-key="RetestConnection">Re-test saved connection</span>. All checks pass, and the
   superuser note is gone.
4. Optionally change the superuser's password (`ALTER ROLE contextindex PASSWORD '…'`), since ContextIndex knew it until now.

`docker/postgres/transfer-ownership.sql` transfers the database, its tables, views, sequences, functions, types and schemas (not the
objects of extensions such as pgvector) and can be run again safely.

## Rollback {#rollback}

A rollback restores the state before the upgrade; changes made after the upgrade are lost. The old version refuses an upgraded
database (<span class="ci-msg">The management database was upgraded by a newer ContextIndex version: …</span>), so the backup comes
first.

**SQLite (direct or Docker):** stop every process, then restore from the backup folder
(`<data>/backups/<timestamp>-pre-upgrade-<version>`):

```bash
contextindex backup verify <backup-folder>          # hashes and SQLite integrity; works with the new or the old version
cp <backup-folder>/management/contextindex.db <data>/contextindex.db
rm -f <data>/contextindex.db-wal <data>/contextindex.db-shm
cp -r <backup-folder>/keys/. <data>/keys/            # only if the key ring changed or was lost
cp <backup-folder>/database.json <data>/             # if present
# project databases from a manual backup: cp <backup-folder>/projects/*.db <data>/projects/ (and remove their -wal/-shm files)
```

Project databases upgraded later have their own copies in `<data>/projects/backups/<name>.v<version>.<timestamp>.db`. Then start the
old version (Docker: set `CONTEXTINDEX_VERSION` back and `docker compose up -d`).

**PostgreSQL:** stop every process, restore the dumps (`pg_restore --clean --if-exists -d contextindex contextindex.dump`, likewise for
every project database), restore `keys/` and `database.json` if needed, then start the old version.

## Interrupted upgrades {#interrupted-upgrades}

| Interruption | State | What to do |
|---|---|---|
| During the backup | A `<name>.partial` folder in the backup folder; the database is untouched | Start again; delete the `.partial` folder. |
| After the backup, while migrating | Each migration is a transaction: the database is at the last completed migration | Start again; the stale migration lock is removed automatically and a new backup is made. |
| During a project database upgrade | The transaction was rolled back: the previous version is intact | Start again. |
| The process was killed while holding the schema lock | The operating system or the server releases the lock | Start again. |

## Messages {#messages}

| Message | Who shows it | Solution |
|---|---|---|
| <span class="ci-msg">The PostgreSQL management database needs an upgrade to this ContextIndex version (…; pending migrations: …). ContextIndex cannot back up PostgreSQL itself: back up the database (pg_dump -Fc), then run 'contextindex migrate --confirm-backup' (Docker: docker compose run --rm --entrypoint contextindex contextindex migrate --confirm-backup), or set ContextIndex:Database:Migrations:AutomaticUpgrade=Always if backups are guaranteed otherwise. The previous version keeps working with the unchanged database.</span> | Web host at start | [PostgreSQL procedure](#postgresql-direct-installation-or-server) |
| <span class="ci-msg">Pending migrations: …. ContextIndex cannot back up PostgreSQL databases. Back up the management database and the project databases (pg_dump -Fc), then repeat with --confirm-backup.</span> | `contextindex migrate` | Back up, then add `--confirm-backup`. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). Ordinary commands never upgrade an existing database: run 'contextindex migrate' (or start the web host) first.</span> | Other CLI commands | Run `contextindex migrate` or start the web host once. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | Local MCP server | Usually: the agent still starts the **new** CLI while the web host of the old version runs, or the other way round. Start the new web host once. |
| <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | Local MCP server | The MCP server uses another data directory than the web host (set `ContextIndex__DataDirectory` in the MCP configuration), or ContextIndex was never started. |
| <span class="ci-msg">The database schema needs an upgrade (pending migrations: …), and automatic migrations are disabled (ContextIndex:Database:Migrations:AutomaticUpgrade=Never). Run 'contextindex migrate' first.</span> | Web host with `AutomaticUpgrade=Never` | Run `contextindex migrate`. |
| <span class="ci-msg">The management database was upgraded by a newer ContextIndex version: it contains migrations this version (…) does not know (…). Downgrading is not supported. Install the newer version again, or restore the backup made before the upgrade (see docs/UPGRADING.md, 'Rollback').</span> | Every process of an older version | Use the newer version, or [roll back](#rollback). |
| <span class="ci-msg">The configured database contains tables but no ContextIndex migration history. Use an empty database or the database of a ContextIndex installation.</span> | Every process | The connection points at a database of another application. Use an empty database. |
| `error: project '…' (…): …` and `… project database(s) could not be checked or upgraded; the projects stay unavailable until this is fixed.` | `contextindex migrate` | The named project databases failed (unreachable, newer, invalid): see the message of each. |

## Release notes of the runtime change {#release-notes-of-the-runtime-change}

ContextIndex runs on **.NET 11** (it ran on .NET 10 before). The release archives contain the runtime, so nothing changes on your
machine. The container image moved from Ubuntu 24.04 to Ubuntu 26.04 (`mcr.microsoft.com/dotnet/aspnet:11.0`) and still runs as UID
1654 on port 8080 with `/data`; volumes and `.env` files need no change. Builds from source need the .NET 11 SDK.

## Related pages {#related-pages}

- [Backup and restore](./backup-and-restore)
- [contextindex migrate](../cli/migrate) and [contextindex backup](../cli/backup)
- [Updates](../administration/updates): the update check in the interface
