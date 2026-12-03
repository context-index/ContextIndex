---
title: "PostgreSQL with pgvector"
description: "Use a PostgreSQL server for the management database and the project databases: server requirements, the provisioning role with CREATEDB, the optional runtime role, pgvector in template1, TLS, the connection budget and how to connect ContextIndex."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

ContextIndex can keep its data on a PostgreSQL server instead of SQLite files. This is the recommended setup for team servers, for many
concurrent users and for very large projects: the vectors stay in the database with an HNSW index (pgvector) instead of being loaded
into memory. Keyword search finds and ranks exactly like on SQLite ([Keyword search on
PostgreSQL](../administration/database#keyword-search-on-postgresql)), so a project gives the same results on both.

PostgreSQL is used in two independent places:

| What | Chosen where | Notes |
|---|---|---|
| **Management database** (users, settings, projects, runs) | In the [first-run setup](../getting-started/first-run-setup#postgresql), by configuration, or later under Administration → Database | One database, `contextindex` by default. Changing it later starts with an empty database. |
| **Project databases** (one per project) | The saved server under **Administration → Database connections**; per project in the project wizard or with *Change database* | Each project gets its own database `ci_<project-id>_<hash>` on that server. |

You can combine them: a SQLite management database with PostgreSQL project databases, or the other way round. The first-run setup
saves the server it was given under Database connections as well, so new projects can use it at once.

## Server requirements {#server-requirements}

| Requirement | Why | Checked by |
|---|---|---|
| PostgreSQL **13 or later** | Required features of the schema | <span class="ci-ui" data-key="CheckServerVersion">PostgreSQL version</span> |
| The **pgvector** extension installed on the server | Vectors and their HNSW index | <span class="ci-ui" data-key="CheckPgvectorAvailable">pgvector available</span> |
| pgvector enabled in `template1` (or a superuser, or pgvector marked trusted) | A new project database must be able to enable pgvector; pgvector is not a trusted extension | <span class="ci-ui" data-key="CheckPgvectorInstallable">pgvector in new databases</span> |
| A role with **CREATEDB** (the provisioning user) | Every project gets its own database, created and owned by this role | <span class="ci-ui" data-key="CheckCreateDatabase">Database creation privilege</span> |
| Enough connections (`max_connections`) | Each ContextIndex process keeps connection pools | The *Connections* section of Database connections |

Installing pgvector on Windows, Debian/Ubuntu, Red Hat, macOS, Docker and managed cloud services is described step by step on
[pgvector is not available](../troubleshooting/pgvector-not-available#install-pgvector).

## 1. Install PostgreSQL and pgvector {#1-install-postgresql-and-pgvector}

| Platform | PostgreSQL | pgvector |
|---|---|---|
| Debian, Ubuntu | `sudo apt install postgresql-17` from the [PostgreSQL APT repository](https://wiki.postgresql.org/wiki/Apt) | `sudo apt install postgresql-17-pgvector` |
| Red Hat, Rocky, Alma, Fedora | the [PostgreSQL Yum repository](https://www.postgresql.org/download/linux/redhat/) | `sudo dnf install pgvector_17` |
| Windows | the EDB installer | build it with the Visual Studio C++ tools ([steps](../troubleshooting/pgvector-not-available#windows-edb-installer)) |
| macOS | Homebrew or Postgres.app | `brew install pgvector`; Postgres.app includes it |
| Docker | the image `pgvector/pgvector:pg17` (or another major version) | included; ContextIndex's Compose overlay prepares everything ([Docker](./docker#postgresql-composereleasepostgresyaml)) |
| Managed cloud service | the provider's PostgreSQL 13+ | enable the extension `vector` in the provider's settings |

Replace `17` with your major version. Any version from 13 on works; use a current one.

## 2. Create the roles {#2-create-the-roles}

Connect as a superuser (for example `sudo -u postgres psql`) and run:

```sql
-- The provisioning user: creates and owns the project databases and their schema. Not a superuser.
CREATE ROLE contextindex LOGIN CREATEDB PASSWORD 'choose-a-long-password';

-- Optional, recommended: the runtime user for all reads and writes. No CREATEDB.
CREATE ROLE contextindex_runtime LOGIN PASSWORD 'choose-another-long-password';

-- pgvector for every database created from now on (new databases are copies of template1).
\c template1
CREATE EXTENSION IF NOT EXISTS vector;
```

| Role | Privileges | Used for |
|---|---|---|
| Provisioning user (`contextindex`) | `LOGIN CREATEDB` | Creating project databases, owning them, migrating their schema (knowledge schema, the HNSW index per embedding model). With PostgreSQL as management database it also owns that database. |
| Runtime user (`contextindex_runtime`, optional) | `LOGIN` only | All reads and writes of the project databases. ContextIndex grants it, for each new project database, `CONNECT` (revoked from `PUBLIC`), `SELECT, INSERT, UPDATE, DELETE` on the tables and `USAGE, SELECT` on the sequences, also as default privileges. No DDL. |

Without a runtime user, the provisioning user does everything. A superuser works as provisioning user too, but the check then reads
<span class="ci-ui">'postgres' is a superuser (a role with only CREATEDB is sufficient and safer).</span> ContextIndex never grants
`CREATEDB` or superuser rights to anybody.

## 3. Allow the connection {#3-allow-the-connection}

When ContextIndex runs on another machine than PostgreSQL:

```ini title="postgresql.conf"
listen_addresses = '*'          # or the server's address
ssl = on                        # with ssl_cert_file and ssl_key_file
```

```text title="pg_hba.conf"
# TYPE   DATABASE  USER                               ADDRESS          METHOD
hostssl  all       contextindex,contextindex_runtime  10.0.0.20/32     scram-sha-256
```

`all` is needed because every project creates a new database (`ci_…`), and the checks also connect to the maintenance database
`postgres` and to `template1`. Reload PostgreSQL afterwards (`SELECT pg_reload_conf();`).

## 4. TLS {#4-tls}

| Mode | Meaning |
|---|---|
| <span class="ci-ui" data-key="TlsRequire">Require</span> | Encrypted. With certificate validation <span class="ci-ui" data-key="ValidateFull">Certificate authority and host name</span> (the default), <span class="ci-ui" data-key="ValidateCa">Certificate authority</span> or <span class="ci-ui" data-key="ValidateNone">None (encrypt only)</span>. |
| <span class="ci-ui" data-key="TlsPrefer">Prefer (TLS when offered)</span> | Encrypted when the server offers TLS; the certificate is not validated. |
| <span class="ci-ui" data-key="TlsDisable">Disable (unencrypted)</span> | No TLS. Only on the same machine or inside a Docker network. |

For a server certificate from your own certificate authority, put the root certificate (`.crt`, `.pem` or `.cer`) into the
`certificates` folder of the [data directory](../administration/data-directory) and choose it as <span class="ci-ui" data-key="RootCertificate">Root
certificate</span>. Otherwise the operating system trust store is used. The first-run setup offers the three modes with full validation
against the operating system trust store; a root certificate can be chosen later under Database connections.

## 5. Connect ContextIndex {#5-connect-contextindex}

### In the first-run setup {#in-the-first-run-setup}

Choose <span class="ci-ui" data-key="SetupUsePostgres">Use PostgreSQL instead</span>, enter host, port, the provisioning user, its password, the management
database name and the TLS mode, and select <span class="ci-ui" data-key="SetupUsePostgresSubmit">Test and use PostgreSQL</span>. Every field and check is explained on
[First-run setup](../getting-started/first-run-setup#postgresql).

### By configuration {#by-configuration}

For automated or container deployments, set the management database in the environment:

```bash
ContextIndex__Database__Provider=PostgreSql
ContextIndex__Database__ConnectionString="Host=db.example.org;Port=5432;Database=contextindex;Username=contextindex;Password=<password>;SSL Mode=VerifyFull;Maximum Pool Size=20"
```

The connection string uses the Npgsql format. The database is created by the migrations at the first start when it does not exist.
The configuration then wins over the setup page and over Administration → Database. Keep the password in environment variables or a
secret store, not in a file in the repository. The CLI reads the same environment variables.

### Project databases: Database connections {#project-databases-database-connections}

Under **Administration → Database connections**, the one PostgreSQL connection of the installation has these fields:

| Field | Default | Meaning |
|---|---|---|
| <span class="ci-ui" data-key="HostOrIp">Host name or IP address</span> | – | The server |
| <span class="ci-ui" data-key="Port">Port</span> | 5432 | 1 to 65535 |
| <span class="ci-ui" data-key="ProvisioningUser">Provisioning user</span> | – | <span class="ci-ui" data-key="ProvisioningUserHint">Needs CREATEDB; owns the project databases and their schema.</span> |
| <span class="ci-ui" data-key="Password">Password</span> | – | <span class="ci-ui" data-key="PasswordRequiredHint">Stored encrypted; never shown again.</span> Empty when editing: the stored password is kept. |
| <span class="ci-ui" data-key="RuntimeUser">Runtime user (recommended)</span> | empty | <span class="ci-ui" data-key="RuntimeUserHint">A restricted role without CREATEDB for all reads and writes; empty = the provisioning user.</span> |
| <span class="ci-ui" data-key="RuntimePassword">Runtime password</span> | – | Enabled when a runtime user is entered |
| <span class="ci-ui" data-key="TlsMode">SSL/TLS mode</span> | Require | <span class="ci-ui" data-key="TlsModeHint">Require TLS for servers reached over a network.</span> |
| <span class="ci-ui" data-key="CertificateValidation">Certificate validation</span> | Certificate authority and host name | Only with Require |
| <span class="ci-ui" data-key="RootCertificate">Root certificate</span> | Operating system trust store | Files of the `certificates` folder |
| <span class="ci-ui" data-key="ConnectionTimeout">Connection timeout</span> | 15 s | 1 to 300 s |
| <span class="ci-ui" data-key="MaintenanceDatabase">Maintenance database</span> | `postgres` | <span class="ci-ui" data-key="MaintenanceDatabaseHint">Used for server-level checks and CREATE DATABASE (usually postgres).</span> |

<span class="ci-ui" data-key="TestConnection">Test connection</span> runs eleven checks and changes nothing on the server. <span class="ci-ui" data-key="AllowProvisioningProbe">Authorize a
provisioning test</span> additionally creates a temporary database `ci_probe_…`, enables pgvector, uses a table (as the runtime user)
and removes it again. <span class="ci-ui" data-key="SaveChanges">Save changes</span> (in the save bar that appears after a change) tests first and refuses to save a provisioning user without CREATEDB.
Every check and message with its solution: [PostgreSQL connection checks fail](../troubleshooting/postgresql-connection). The page
itself: [Database connections](../administration/database-connections).

Then choose PostgreSQL as the default for new projects in the section *New projects* of the same page, or per project in the project
wizard (<span class="ci-ui" data-key="KnowledgeDatabase">Knowledge database</span>).

## The connection budget {#the-connection-budget}

Every ContextIndex process (the web host, every CLI command and every local MCP server) has its own connection pools:

| Pool | Default size |
|---|---|
| Management database | Npgsql's default **Maximum Pool Size of 100**, unless the connection string sets one |
| Project databases | `PostgresMaxOpenDatabases` (14) × (`PostgresMaxPoolSizePerDatabase` (5) + 1 for the schema owner with a runtime user) = **84** per process (70 without a runtime user) |

PostgreSQL accepts 100 connections by default (`max_connections`), 3 of them reserved for superusers. Several processes can exceed
this; new connections then fail with `sorry, too many clients already`. Database connections shows the worst case of your setup in the
section *Connections* (<span class="ci-ui" data-key="DbConnBudgetExceeded">The server can run out of connections</span>) with what to change:

- set `Maximum Pool Size=20` (or similar) in the connection string of the management database;
- lower `ContextIndex:Storage:PostgresMaxPoolSizePerDatabase` or `ContextIndex:Storage:PostgresMaxOpenDatabases`;
- raise `max_connections` on the server (the Docker Compose overlay sets 200), or put a pooler such as PgBouncer in front;
- run fewer ContextIndex processes against the server at the same time.

## Upgrades and backups {#upgrades-and-backups}

- ContextIndex **does not back up PostgreSQL databases**. Back them up with `pg_dump` (or your platform's backups or point-in-time
  recovery): the management database and every project database (`ci_…`).
- By default the web host **refuses** to upgrade the schema of a PostgreSQL database. Back up, then run
  `contextindex migrate --confirm-backup` with the new version. See [Upgrading](./upgrading#postgresql-direct-installation-or-server).
- **Knowledge schema version 2** (keyword search that finds and ranks exactly like SQLite) needs this confirmed upgrade too:
  `contextindex migrate --confirm-backup`. The step only adds two columns; the existing chunks are filled in the background, and
  search works throughout. See [Keyword search on PostgreSQL](../administration/database#keyword-search-on-postgresql).
- The key ring in the data directory decrypts the saved passwords: back it up with the dumps. See
  [Backup and restore](./backup-and-restore#postgresql).

## Related pages {#related-pages}

- [pgvector is not available](../troubleshooting/pgvector-not-available)
- [PostgreSQL connection checks fail](../troubleshooting/postgresql-connection)
- [Docker and Docker Compose](./docker)
- [Database connections](../administration/database-connections) and [Database](../administration/database)
