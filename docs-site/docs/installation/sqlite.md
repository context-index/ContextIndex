---
title: "SQLite (default database)"
description: "The built-in database: where the files are, how large they grow, how they are backed up while ContextIndex runs, and when to move a project or the whole installation to PostgreSQL."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

SQLite is ContextIndex's default database. It is built in: nothing to install, nothing to configure, no password. Every installation
starts with it unless you choose PostgreSQL in the [first-run setup](../getting-started/first-run-setup).

## The files {#the-files}

All SQLite files are in the [data directory](../administration/data-directory):

| File | Content |
|---|---|
| `contextindex.db` | The **management database**: users, roles, permissions, API keys, settings, projects and folders, indexing runs, notifications, monitoring, audit log |
| `contextindex.db-wal`, `contextindex.db-shm` | SQLite's write-ahead log and its index. They belong to the database: never delete them while ContextIndex runs. |
| `projects/<project-id>-<hash>.db` | One **knowledge database per project**: documents, chunks, vectors, entities and relationships (each with its own `-wal` and `-shm`) |
| `projects/backups/` | A copy of a project database before its own schema upgrade |
| `backups/` | Backups of `contextindex backup` and before every upgrade of the management database |
| `contextindex.db.schema.lock` | Exists while a process upgrades the schema |

The folder of the project databases can be moved with `ContextIndex:Storage:SqliteDirectory` (environment variable
`ContextIndex__Storage__SqliteDirectory`), for example to a faster or larger drive.

## How SQLite is used {#how-sqlite-is-used}

| Feature | On SQLite |
|---|---|
| Keyword search | FTS5 full-text index (BM25), aware of identifiers |
| Semantic search | Exact search over all vectors of the project, in memory, with SIMD instructions |
| Concurrency | WAL mode: many readers, one writer per file. Different projects are indexed in parallel because each has its own file. |
| Vectors in memory | Loaded at the first semantic search of a project or by the startup warm-up (`ContextIndex:Search:WarmUp`), as int8 (about a quarter of their float size: ≈ 90 MB for 117,000 vectors of 768 dimensions). Released after 15 minutes without semantic searches (`ContextIndex:Storage:VectorCacheIdleMinutes`), or after one minute under memory pressure. |

The first semantic search after a start loads the embedding model and the project's vectors: a few seconds for a large project; the
search page appears at once and shows that the search is running. The web host prepares both in the background right after it started,
when the machine has enough free memory (`ContextIndex:Search:WarmUp`, default `Auto`; `Keyword` keeps them out of memory until the
first semantic search, `Off` switches the warm-up off; see the [configuration reference](../administration/configuration-reference#search)). The first semantic search after an indexing run rebuilds a filter
cache (about 0.1 s on a large index).

## How large it grows {#how-large-it-grows}

The size depends on the sources and on the embedding model (more dimensions, more bytes per chunk). Measured:

| Project | Documents | Chunks | Vectors | Database |
|---|---|---|---|---|
| dotnet/efcore | 5,530 | 72,340 | 384 dimensions (multilingual-e5-small) | 853 MB |
| A large mixed repository | 16,000 | 117,000 | 768 dimensions (EmbeddingGemma) | 1.4 GB |

Plan free space for at least one more copy of the databases: the upgrade of a SQLite database runs only after a verified backup, and
it is refused when the disk is too full (the message says how much space is needed).

## When to use PostgreSQL instead {#when-to-use-postgresql-instead}

SQLite is the right choice for one machine and for small and medium projects. ContextIndex recommends PostgreSQL with pgvector when a
project grows past **50,000 chunks** or a **1 GB** database file:

- the project page shows <span class="ci-ui" data-key="LargeSqliteHintTitle">Large project on SQLite</span>: <span class="ci-ui">This project has … chunks in a …
  SQLite database. For projects of this size PostgreSQL with pgvector is recommended: the vectors stay in the database with an HNSW
  index instead of being loaded into memory for semantic search.</span>
- administrators get one notification, <span class="ci-ui">Project … is large for SQLite</span>.

The limits are `ContextIndex:Storage:LargeSqliteProjectChunks` (default `50000`) and `LargeSqliteProjectSizeMb` (default `1024`; `0`
switches the recommendation off).

Other reasons for PostgreSQL: a team server with many concurrent users, several web hosts, central backups of a database server.
Throughput on SQLite is limited by the CPU: exact vector scoring touches every vector of the model (≈ 5 ms per query for 72,000
vectors), and FTS5 ranks every chunk that matches a common term. Measured on the efcore index: about 446 requests per second with
20 concurrent users (95th percentile 103 ms).

### Move one project {#move-one-project}

On the project page, the panel <span class="ci-ui" data-key="KnowledgeDatabase">Knowledge database</span> has <span class="ci-ui" data-key="ChangeDatabase">Change database</span>:
<span class="ci-ui" data-key="ChangeDatabaseHint">Moves the project's knowledge into a new database. The current database stays in use until the new one is
validated and is kept afterwards.</span> Two methods:

| Method | What it does |
|---|---|
| <span class="ci-ui" data-key="MethodCopy">Migrate existing data</span> | Copies documents, chunks, facts, relationships, analyzer state and vectors; identifiers are kept inside the new database. |
| <span class="ci-ui" data-key="MethodReindex">Reindex from source</span> | Rebuilds everything from the source folders. Knowledge that the current sources cannot reproduce is not carried over. |

A PostgreSQL server must be saved under Administration → Database connections first ([PostgreSQL with pgvector](./postgresql)).

### Move the management database {#move-the-management-database}

The management database is chosen once, in the first-run setup. It can be changed later under Administration → Database, but this
is **not a migration**: ContextIndex then starts with an **empty** management database (users, settings and projects are not copied),
and all projects have to be added and indexed again. Decide early.

## Backups while ContextIndex runs {#backups-while-contextindex-runs}

Do not copy `.db` files while ContextIndex runs: without the WAL file the copy may be incomplete or damaged. Use the built-in backup,
which makes a consistent copy of a running database (`VACUUM INTO`) and verifies it:

```bash
contextindex backup
```

It copies the management database, every SQLite project database, the key ring and `database.json`. See
[Backup and restore](./backup-and-restore).

## Problems {#problems}

| Message or symptom | Cause | Solution |
|---|---|---|
| `SQLite Error 13: 'database or disk is full'` in an indexing diagnostic | The drive of the data directory is full. | Free space, or move the project databases (`Storage:SqliteDirectory`). Remove old backups in `backups/` and `projects/backups/` (they are never deleted automatically). |
| `SQLite Error 5: 'database is locked'` | Another program holds the file, for example a backup tool, a virus scanner or a sync client (OneDrive, Dropbox) on the data directory. | Exclude the data directory from sync clients and real-time scans; do not open the files with other tools while ContextIndex runs. |
| Slow searches on a network drive | SQLite on network file systems is slow and its locking is unreliable. | Keep the data directory on a local drive. |
| The first semantic search takes seconds | Model and vectors are loaded on demand. | Expected once per start (and after the idle time). For very large projects use PostgreSQL. |

## Related pages {#related-pages}

- [PostgreSQL with pgvector](./postgresql)
- [Backup and restore](./backup-and-restore)
- [The data directory](../administration/data-directory)
- [Database](../administration/database) and [Database connections](../administration/database-connections)
