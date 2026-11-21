# Databases

ContextIndex separates **management data** from **project knowledge**:

```
Management database (SQLite file or PostgreSQL, one per installation)
├── users, roles, project permissions, API keys, OAuth clients and tokens, settings, plugin approvals, audit, usage, monitoring
├── projects, source folders, project links (the catalog of documented inter-project dependencies), indexing runs
├── ci_database_connectors   one connection profile per external connector type (PostgreSQL)
├── ci_project_databases     every project database: provider, location, slot, state, health
├── ci_storage_jobs          migrations and reindexing jobs with estimates and validation reports
└── kn_* (shared knowledge tables)   projects in compatibility mode / created before per-project databases

PostgreSQL connector (exactly ONE profile)          Managed SQLite storage (<data>/projects)
├── project "orders"  → database ci_orders_3f2a9c1b07   ├── project "docs"  → docs-8f4c1c76.db
├── project "billing" → database ci_billing_51d0e2aa93  └── project "tools" → tools-12ab34cd.db
└── …
```

| | SQLite project database | PostgreSQL project database |
|---|---|---|
| Setup | none (managed file in the data directory) | the PostgreSQL connection under *Administration → Database connections* |
| Full-text | FTS5 (BM25), identifier-aware | `tsvector` (`simple`) + GIN |
| Vectors | exact in-process SIMD search (snapshots per open database) | pgvector, HNSW index per embedding model |
| Concurrency | WAL readers, one writer per file (projects index in parallel) | concurrent writers |
| Use case | single machine, small and medium projects | central team servers, large corpora |

Project knowledge is only ever read from and written to the database the project is assigned to: every read and write is routed
to the project's **active** database (`KnowledgeStoreRouter`). User accounts, permissions and other management data exist only once,
in the management database.

## One PostgreSQL connection, many project databases

There is **exactly one connection profile per connector type** (today: PostgreSQL; future connector types follow the same rule). The
UI only offers *edit*, *replace* and *remove*; the API returns `409` for a second profile, and a unique index on the connector type
rejects duplicates even under concurrent requests. The one profile provisions any number of project databases on that server.

Profile fields: host or IP, port (5432), the **provisioning user** (needs `CREATEDB`; owns the project databases and their schema),
an optional **runtime user** (recommended: no `CREATEDB`, used for all reads and writes), passwords, TLS mode (`disable`, `prefer`,
`require`), certificate validation for `require` (`none`, `ca`, `full` = CA and host name), an optional root certificate (a
`.crt`/`.pem`/`.cer` file placed in `<data>/certificates`; otherwise the operating system trust store), connection timeout and the
maintenance database (`postgres`). A profile can only be removed while no project uses a PostgreSQL database.

**Credentials.** Passwords are encrypted with ASP.NET Core Data Protection (the installation key ring, see
[SECURITY.md](SECURITY.md)) and stored in `ci_database_connectors`. They are never returned (responses carry `hasPassword` /
`hasRuntimePassword`), never shown again in the UI (a blank password field keeps the stored one), never written to logs, audit
entries, telemetry or MCP responses; connection strings are built server-side only. Profile changes carry an optimistic `version`,
so two administrators cannot overwrite each other silently.

**Credential separation.** With a runtime user, each new project database is created and owned by the provisioning user, `CONNECT`
is revoked from `PUBLIC` and granted to the runtime user, which gets `SELECT, INSERT, UPDATE, DELETE` on the tables and
`USAGE, SELECT` on the sequences (also as default privileges) — no DDL, no `CREATEDB`. Reads and writes use the runtime user; only
schema work (knowledge schema, per-model HNSW indexes, identity sequences after an import) uses the provisioning user. ContextIndex
never grants `CREATEDB` or superuser rights to anybody.

### Connection test

*Test connection* (unsaved values) and *Re-test saved connection* run these server-side checks, each reported as **Verified**,
**Not permitted**, **Unknown – not tested** or **Failed** with an actionable message:

| Check | How |
|---|---|
| Server connectivity | TCP + PostgreSQL startup within the timeout (refused, unknown host and timeouts are distinguished) |
| Authentication | sign-in of the provisioning user (wrong password / `pg_hba.conf` rejection) |
| PostgreSQL version | 13 or later |
| TLS | `pg_stat_ssl` of the session: protocol, cipher and whether certificate and host name were validated |
| Database creation privilege | `rolcreatedb`/`rolsuper` of the provisioning user (read-only; the fix is shown: `ALTER ROLE … CREATEDB`) |
| pgvector available | `pg_available_extensions` |
| pgvector in new databases | superuser, a *trusted* pgvector, or pgvector already installed in `template1` (inherited by new databases) |
| Schema and migration privileges | the provisioning user owns new databases (requires `CREATEDB`) |
| Runtime role | sign-in of the runtime user; warns when it has `CREATEDB` or superuser |
| Existing project databases | the runtime connection opens every active project database of the profile |
| Provisioning test | **only with explicit authorization**: creates `ci_probe_<random>`, enables pgvector, creates and uses a table as the runtime user, drops the database |

Without the provisioning test the server is never modified. Every test is audited (`database-connector.tested`,
`database-connector.tested-with-probe`) with the check results but without secrets.

### Preparing a PostgreSQL server (once, by a database administrator)

```sql
CREATE ROLE ci_owner   LOGIN CREATEDB PASSWORD '…';   -- provisioning user
CREATE ROLE ci_runtime LOGIN          PASSWORD '…';   -- runtime user (optional, recommended)
-- pgvector is not a trusted extension in every build: install it into template1 once;
-- every database created afterwards inherits it.
\c template1
CREATE EXTENSION IF NOT EXISTS vector;
```

Then enter the profile in the UI and run the connection test (optionally with the provisioning test). The integration tests
(`PostgresConnectorTests`, `CONTEXTINDEX_TEST_POSTGRES_ADMIN`) run exactly this setup against PostgreSQL 18 with SCRAM
authentication, TLS with full certificate validation and separate roles.

## Project databases

Every new project gets its **own** database:

- **SQLite:** `<data>/projects/<project-id>-<hash>.db` (directory configurable with `ContextIndex:Storage:SqliteDirectory`). The name
  derives from the validated project id plus a hash of installation id, project id and generation — never from unchecked input.
  WAL journaling, `busy_timeout`, memory-mapped reads, one in-process writer per file.
- **PostgreSQL:** a new database `ci_<project-id>_<hash>` (at most 63 characters of `[a-z0-9_]`, collision-resistant across
  installations sharing a server; names that exist are skipped). pgvector is enabled where permitted, the knowledge schema is
  created, runtime privileges are granted and runtime read/write access is verified before the project is created.

The installation default is set under *Database connections → New projects* (`GET/PUT /api/v1/admin/storage/defaults`); the project
wizard and `POST /api/v1/manage/projects?storage=sqlite|postgresql|shared` choose per project. The database is provisioned
**before** the project row is committed; if that fails nothing is created, and a database created for a project that is then not
created is removed again. Every assignment is recorded in `ci_project_databases` (provider, location, slot, state, creation and
activation time, last health check, schema version); at most one row per project is `active` (filtered unique index).

Projects carry the same indicator everywhere — **SQLite**, **PostgreSQL**, **Shared SQLite** or **Shared PostgreSQL** (icon, name,
`Database: …` accessible label): project list, project header, search results and the search project selector. The project page's
*Knowledge database* panel shows provider, health, size, last connection check (*Check connection*), indexing and migration status
and, for administrators, the file or database name and the project's earlier databases. Readers only see the provider.

Deleting a project removes its knowledge and **retires** its database; the empty database is kept until an administrator removes it
(*Remove database*, confirmed with the project name; `DELETE /api/v1/admin/storage/databases/{id}?confirmProjectName=`).

### SQLite fallback

When PostgreSQL cannot provision a database — no connection configured, server unreachable, authentication failed, no `CREATEDB`,
pgvector unavailable or not installable, insufficient privileges, provisioning error — **nothing is created and nothing switches
silently**. The UI explains the reasons and offers *Use SQLite instead*; the API returns (real response):

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Project database unavailable",
  "status": 409,
  "detail": "PostgreSQL cannot provision a database for this project. The project was not created. You can use SQLite instead (explicit confirmation required) and move the project to PostgreSQL later.",
  "code": "storage-unavailable",
  "reasons": ["No PostgreSQL connection is configured (Administration → Database connections)."],
  "fallbackProvider": "sqlite"
}
```

Only an explicit second request (`storage=sqlite&fallbackConfirmed=true&fallbackReason=…`, or the confirmation dialog) creates the
project on SQLite. The decision is audited (`project.storage.fallback-confirmed`) and the reason is shown on the project; the project
can be moved to PostgreSQL later. An **existing** PostgreSQL project never falls back: during an outage its searches report it as a
failed project (`503 project-database-unavailable` for single-project calls) and its indexing runs fail with a clear message, so there
is never a second, conflicting copy of a project's knowledge.

## Knowledge ids

Document, chunk, section, entity and relation ids are unique per database. Across databases they carry the database's **slot** in
the high bits: `id = slot × 2^40 + local id`. The shared knowledge tables are slot 0, so ids of existing installations do not change;
dedicated databases use slots 1–8191, and ids stay below 2^53 (exact in JavaScript/JSON). Ids are routed to the database that owns
the slot; an id whose project now lives in another database (or an unknown slot) resolves to nothing. After a migration the ids of
the project change (paths and entity keys do not) — clients should cite `project/source/path:lines` or entity keys.

## Changing a project's database (migration and reindexing)

Administrators can move a project from SQLite to PostgreSQL, PostgreSQL to SQLite, out of the shared tables into its own database, or
rebuild it into a fresh database of the same provider (*Change database* on the project page, or the API):

- **Method A — Reindex from source:** rebuilds documents, chunks, embeddings and relationships from the source folders into the new
  database (the indexing pipeline runs with the project routed to the new database for this job only). Knowledge that the current
  sources cannot reproduce (files deleted since the last run, analyzer state, history) is not carried over — the plan says so.
- **Method B — Migrate existing data:** copies documents (with content), chunks, sections, entities, relations with their
  resolutions, analyzer state and the project's vectors. Rows keep their ids inside the new database, so relationships stay
  consistent; vectors keep model key and dimensions (semantic search works immediately; vectors of models no longer in use are
  pruned later); PostgreSQL targets get their HNSW indexes and identity sequences moved past the imported ids. PostgreSQL imports
  use binary `COPY`.

Safety:

1. **Plan** (`POST …/storage/plan`): target availability and permissions (the connector checks for PostgreSQL, free disk space for
   SQLite), estimated size and duration, record counts, embedding models, blockers and warnings.
2. **First confirmation**: the warning was read (`confirmed: true`).
3. **Second confirmation**: the exact project name (`confirmProjectName`).
4. Administrator sessions only (API keys and OAuth tokens never; the administrator role is re-checked in the database).
5. The new database is created **next to** the current one (state `preparing`, used by nothing else).
6. A background job (`StorageJobRunner`) holds the project's indexing lease: indexing of the project waits, searches keep using the
   current database. One open change per project (filtered unique index; a second request is refused).
7. Progress (`progress`, `phase`, `message`) is shown on the project page and by `GET /api/v1/admin/storage/jobs/{id}`.
8. **Validation**: Method B compares documents, chunks, sections, entities, relations, resolved relations, vectors per model and a
   SHA-256 fingerprint over all document paths and content hashes; Method A requires a successful indexing run with results; both
   run a keyword search on the new database for a word of an indexed chunk and expect its document.
9. **Atomic switch** in one transaction: the old database becomes `retired`, the new one `active`.
10. **Rollback** on any failure, restart or cancellation: the new database is removed and marked `failed`, the job is `rolled-back`,
    the project keeps its database untouched.
11. The original database is **never deleted automatically**. *Reactivate* (`POST …/storage/revert`) switches back to a retired
    database (or to the shared tables) and queues an indexing run; *Remove database* and *Remove shared copy*
    (`POST …/storage/purge-shared-copy`) delete only on explicit, name-confirmed request.
12. Everything is audited: `project.storage.change-started`, `…changed`, `…change-failed`, `…reverted`, `…database-deleted`,
    `…shared-copy-removed`. Source folders are only read, never modified.

## Upgrading existing installations

Nothing moves on upgrade. Existing projects keep using the knowledge tables of the management database and are shown as **Shared
SQLite** / **Shared PostgreSQL** with a hint on the project page; their ids are unchanged (slot 0). An administrator moves them one
by one with *Change database* (Method B keeps all knowledge without re-reading the sources). Existing PostgreSQL-managed
installations keep working unchanged; their new projects get dedicated SQLite databases until a PostgreSQL connection is set up and
chosen as the default.

**Compatibility mode.** Deployments that cannot create additional databases set `ContextIndex:Storage:AllowSharedStorage=true`; new
projects may then be created in the shared tables (`storage=shared`, or as the default). Shared projects still search, link and
analyze impact together with dedicated ones.

## Federated (cross-project) search

`SearchService` is the federated project search coordinator. For a search over several projects (current, selected or all readable
ones — UI *Search in*, API `project=a&project=b`, MCP `projectIds`):

1. Every requested project is authorized individually (unknown or unreadable projects are `404` without revealing existence; no
   projects = all readable projects). Results whose project is not in the authorized set are discarded before the response is built.
2. Projects are grouped by database (shared tables, each project database); the databases are queried with bounded concurrency
   (`FederatedQueryConcurrency`, 32) and a time limit per database (`ProjectQueryTimeoutSeconds`, 30 s).
3. Keyword lists of the same engine are merged by their BM25 score; lists of **different engines (SQLite FTS5 and PostgreSQL
   `ts_rank_cd`) are never compared by score** but fused by rank (reciprocal-rank fusion, k = 60). Semantic search embeds the query
   once per embedding model and compares cosine similarities only within that model's vector space (SQLite and pgvector both return
   cosine similarity of the same vectors); projects with different models are fused by rank. Hybrid mode fuses the keyword and
   semantic rankings by RRF as before.
4. Results are grouped per document, paged (`page`, `pageSize` ≤ 50, at most 1000 results deep, at most 600 candidates per
   retriever) and carry `projectId`, `projectName`, `storage`, `source`, `path`, lines and `citation`.
5. `collapseDuplicates=true` merges passages that occur identically in several projects into the best-ranked result (`alsoFoundIn`
   lists the other locations); it is off by default so existing clients see unchanged results.
6. Databases that fail or time out do not fail the search: `failedProjects` lists them with a safe reason, `partial` is `true`,
   `projects` shows each project's database and status, and a warning is added (UI: a callout naming the projects).
7. Cancelling the request cancels all database queries.

BM25 statistics are per database, so the relative order of hits from different projects can differ slightly from a single shared
database; within one project the ranking is unchanged.

**Cross-project relationships and impact.** Entity identity is `(project, entity key)`; entities are never merged because they share
a name. Relations are resolved across projects only along documented project links (`ci_project_links`, the central catalog of
inter-project dependencies) and stored with the resolved project. Graph traversal and impact analysis read entities and relations of
all authorized projects through the same router, so they work across SQLite and PostgreSQL project databases.

## Resource management

- Project databases are opened lazily on first use and kept in a pool (`KnowledgeStorePool`): at most `MaxOpenDatabases` (64) are
  open, the least recently used ones are closed first, and databases unused for `IdleCloseMinutes` (10) are closed — releasing pooled
  connections, caches and the SQLite in-memory vector snapshots. A database is never closed while a request uses it.
- PostgreSQL project databases use small, bounded connection pools (`PostgresMaxPoolSizePerDatabase`, 2; idle connections are closed
  after 15 s). At most `PostgresMaxOpenDatabases` (24) are in use at once; beyond that the idle pooled connections of other idle
  databases are closed — the most recently used ones first, so that a search walking more project databases than the budget keeps a
  stable set connected instead of reconnecting to every database (cyclic access defeats LRU). The data sources and their one-time
  schema check stay, so using a database again only opens a connection. This bounds the server connections also when a search
  spans many PostgreSQL projects — the first benchmark without this limit exhausted `max_connections = 100` with 50 PostgreSQL
  projects. Every PostgreSQL project database needs its own server connection when it is searched: for many PostgreSQL projects,
  raise `max_connections` and `PostgresMaxOpenDatabases` together or use a connection pooler.
- Different projects index in parallel (two runs by default, `Monitoring:Budgets:MaxConcurrentIndexingRuns`); a project never indexes
  twice at the same time (cross-process lease), and a database change holds the same lease.
- Inactive projects cost nothing beyond their files or databases: no open connections, no memory.
- Total size and number of project databases appear in the system monitor and diagnostics.

## Configuration

| Key (`ContextIndex:Storage:*`) | Default | Meaning |
|---|---|---|
| `AllowSharedStorage` | `false` | Compatibility mode: new projects may use the shared tables of the management database. |
| `SqliteDirectory` | `<data>/projects` | Directory of managed SQLite project databases. |
| `MaxOpenDatabases` | `64` | Project databases open at the same time. |
| `IdleCloseMinutes` | `10` | Close project databases unused for this long. |
| `VectorCacheIdleMinutes` | `15` | SQLite: the in-memory vectors of a project (int8, loaded on its first semantic search) are dropped after this many minutes without a semantic search, and after one minute under memory pressure. `0`: kept while the database is open. |
| `LargeSqliteProjectChunks` / `LargeSqliteProjectSizeMb` | `50000` / `1024` | A SQLite project above either value is shown as large on its database panel (PostgreSQL + pgvector recommended, with a *Change database* button); administrators get one notification per project when it crosses the value and again at four times it. `0`: off. |
| `PostgresMaxPoolSizePerDatabase` | `2` | Connection pool limit per PostgreSQL project database. |
| `PostgresMaxOpenDatabases` | `24` | PostgreSQL project databases connected at the same time (in use, or with idle pooled connections); idle connections of further databases are closed. ContextIndex uses at most this × (pool size + 1) server connections (72 by default, usually far fewer) — keep it below `max_connections` minus the management database's connections, or put PgBouncer in front and raise it for many projects. |
| `FederatedQueryConcurrency` | `32` | Databases queried in parallel by one cross-project search. |
| `ProjectQueryTimeoutSeconds` | `30` | Time limit per database in a cross-project search (slower ones are reported as failed). |
| `CatalogRefreshSeconds` | `15` | How long other processes (CLI, stdio MCP) cache project database assignments. |

## Management database

The management database is selected as before: *Administration → Database* (provider and connection string, encrypted at rest,
restart required) or `ContextIndex__Database__Provider=PostgreSql` and `ContextIndex__Database__ConnectionString=…` (takes
precedence). Switching the management database does **not** migrate data; the new database starts empty. Schema versioning uses EF
Core migrations per provider (`src/ContextIndex.Infrastructure.*/Migrations`). Who applies them, with which lock and backup, is the
migration policy in [UPGRADING.md](UPGRADING.md#migration-policy): the web host creates new databases and upgrades SQLite after a
verified backup; PostgreSQL upgrades need `contextindex migrate --confirm-backup`; other CLI commands and the stdio MCP server never
upgrade; databases from a newer version are refused. Project databases carry their own knowledge schema version
(`kn_meta.schema_version`), checked when they are opened (newer or invalid versions make only that project unavailable).

**Connection source.** With PostgreSQL selected, *Administration → Database* offers two sources:

* **Use saved connection: host:port** — the PostgreSQL connection saved under *Administration → Database connections* (one per
  connector type). Enter only the **management database name** (default `contextindex`; created by the migrations if it does not
  exist). The server builds the connection string from the saved profile (provisioning role, TLS settings, stored password) for
  **Test connection** and **Save selection**; the password is never sent to the browser. `database.json` stores an encrypted copy
  of that connection string, because the management database must be reachable before the connection profiles (which live in the
  management database) can be read — after changing the saved connection's password, save the selection again.
* **Enter connection string manually** — any PostgreSQL server with pgvector and other credentials, as before.

Without a saved connection the page shows a short note with **Create a saved connection** (a link to *Database connections*) and
the manual connection string. Switching remains a migration (restart, the new database starts empty, re-index all projects); the
audit entry `database.selection-saved` names the saved server and database without secrets.

PostgreSQL as management database:

```sql
CREATE DATABASE contextindex;
CREATE USER contextindex WITH PASSWORD '...';
GRANT ALL ON DATABASE contextindex TO contextindex;
\c contextindex
CREATE EXTENSION IF NOT EXISTS vector;   -- requires superuser once, or a pre-installed extension
GRANT ALL ON SCHEMA public TO contextindex;
```

The Docker overlay `compose.postgres.yaml` uses the `pgvector/pgvector:pg17` image.

## Backup and cleanup

- **SQLite project databases** are files in `<data>/projects`: back them up together with the management database and the key ring with
  `contextindex backup` (consistent online copies via `VACUUM INTO`, verified, with a manifest; see [UPGRADING.md](UPGRADING.md#backup-and-recovery)).
- **PostgreSQL project databases** are regular databases: `pg_dump -Fc ci_<project>_<hash>` per project; the names are shown to
  administrators on the project page and under *Database connections → Project databases*.
- Retired and failed databases stay until an administrator removes them; rows a project left in the shared tables after moving are
  removed with *Remove shared copy*.

## Performance

Measured with `tests/ContextIndex.IntegrationTests/Performance/MultiProjectBenchmark.cs` (`CONTEXTINDEX_BENCHMARK=1,10,30,50`; see the
class for the layout variables). Each project has 24 Markdown files, 10 C# files and a SQL schema; embeddings use the deterministic
hash provider, so the numbers measure storage and retrieval, not model inference. Windows 11, .NET 10 Release, PostgreSQL 18 with
pgvector on the same machine.

Median latencies (ms) and indexing time (s) at 50 projects (the full tables for 1, 10, 30 and 50 projects are produced by the
benchmark; numbers vary by ±30 % between runs on a busy workstation):

| Layout | Index 50 projects | Search one project | Search all projects | Impact (table in every project) | Impact (one project's class) |
|---|---:|---:|---:|---:|---:|
| Before: shared SQLite (one database for all projects) | 18.0 s | 22.1 | 28.6 | 77.3 | – |
| Dedicated SQLite per project (new default) | 8.3 s | 2.5 | 35.7 | 111.9 | 47.5 |
| Shared SQLite (compatibility mode, same code) | 16.8 s | 21.6 | 30.4 | 57.6 | 27.5 |
| Before: shared PostgreSQL | 38.6 s | 13.4 | 86.7 | 75.1 | – |
| Dedicated PostgreSQL per project (`max_connections = 300`, `PostgresMaxOpenDatabases = 60`) | 36.3 s | 4.4 | 26.3 | 45.3 | 15.3 |
| Dedicated PostgreSQL per project (`max_connections = 100`, default budget 24) | 68.0 s | 64.9 | 2435 | 6425 | 867 |

- Single-project search no longer slows down as projects are added (each project's full-text and vector index only holds its
  own data), and indexing of different projects runs in parallel.
- Searches and graph traversals across *all* projects query every project database. With SQLite this costs about 25 % (search) to
  45 % (impact over a table that every project contains) more than one shared database at 50 projects; mitigations in place:
  per-connection SQLite settings applied once, key/name digests that skip databases without the requested keys (graph lookups),
  bounded parallelism of 32 databases. Installations dominated by impact analyses across dozens of projects can keep or create
  projects in compatibility mode (`AllowSharedStorage`).
- With PostgreSQL every searched project database needs a server connection. Within the connection budget, cross-project search and
  impact analysis are faster than with the shared PostgreSQL database; beyond it, connections are re-established on every pass and
  latency grows by orders of magnitude — size `max_connections` and `PostgresMaxOpenDatabases` (or a pooler) for the number of
  PostgreSQL projects.
- Memory: the working set stays in the same range (≈ 500 MB at 50 projects, mostly the runtime and ONNX/analyzer code); idle project
  databases are closed after `IdleCloseMinutes`.
