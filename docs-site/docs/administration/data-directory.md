---
title: The data directory
description: Where ContextIndex keeps its databases, models, keys, plugins and logs, what each file and folder is, how to move it, its permissions and what to back up.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

The **data directory** holds everything ContextIndex stores on disk: the management database (with SQLite), the project databases,
the downloaded models, the key ring that encrypts stored secrets, plugins, Git mirrors and backups. The program folder holds only the
program; you can replace it on an upgrade without touching your data.

Administrators see the path on [Diagnostics](./diagnostics) and on [Database](./database).

## Where it is {#where-it-is}

ContextIndex uses the first of these that is set:

1. the configuration key `ContextIndex:DataDirectory` (environment variable `ContextIndex__DataDirectory`; the CLI also takes
   `--data <folder>`);
2. the environment variable `CONTEXTINDEX_DATA`;
3. the default of the operating system:

| System | Default |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` (for example `C:\Users\<you>\AppData\Local\ContextIndex`) |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex`, or `~/.local/share/contextindex` when `XDG_DATA_HOME` is not set |
| Docker image | `/data` (`ContextIndex__DataDirectory=/data`, a volume) |

Environment variables in a configured path are expanded (`%ProgramData%\ContextIndex`). The folder is created when it does not exist.

:::warning[A service has its own data directory]

The default is a folder of the **account** that runs the process. A Windows service (*LocalService*) or a systemd service (the user
`contextindex`) runs as another account than you, so without configuration it would start a new, empty installation in that
account's folder. `contextindex service install` and the samples therefore set the data directory explicitly:
`%ProgramData%\ContextIndex` on Windows, `/var/lib/contextindex` on Linux. A service without a configured data directory logs a warning
at every start. To serve the installation you created interactively, see
[Running as a service](./running-as-a-service.md#data-directory-of-a-service).

:::

:::warning[One data directory for the web server, the CLI and the MCP server]

The command-line tool and an MCP server started by an AI client (`contextindex mcp`) read environment variables only, not
`appsettings.json`. When you move the data directory, set `ContextIndex__DataDirectory` or `CONTEXTINDEX_DATA` as an environment
variable for the user or service account, so that all of them use the same data. A CLI with another data directory would see an
empty installation.

:::

## What is in it {#what-is-in-it}

| File or folder | Content |
|---|---|
| `contextindex.db` (with `-wal` and `-shm`) | The SQLite management database: users, projects, settings, index runs, audit log, monitoring data, chat conversations. Not used when the management database is PostgreSQL. |
| `contextindex.db.schema.lock` | Held while a process checks or upgrades the schema, so two processes never upgrade at once. |
| `database.json` | The database chosen in the first-run setup or under [Database](./database) (the PostgreSQL connection encrypted with the key ring). Configuration (`ContextIndex:Database:*`) overrides it. |
| `setup-connector.json` | Only between the first-run setup and the restart: the PostgreSQL connection for project databases, encrypted, waiting to be saved. |
| `projects/` | One SQLite database per project (`ContextIndex:Storage:SqliteDirectory` moves it). Projects on PostgreSQL have their database on the server instead. |
| `models/` | The embedding models, one folder per model (`model.onnx`, `tokenizer.json`, …). |
| `chat-models/` | The local chat models (GGUF files), the results of the GPU self-test (`.gpu-selftest.json`) and the CUDA kernels compiled once with the NVIDIA acceleration pack (`.cuda-cache/`); `ContextIndex:Chat:ModelsDirectory` moves it. |
| `chat-attachments/` | Images and files attached to chat questions, one folder per conversation, deleted with the conversation; `ContextIndex:Chat:AttachmentsDirectory` moves it. |
| `keys/` | The Data Protection key ring and the generated OAuth signing and encryption keys. **Secret.** |
| `certificates/` | Root certificates that database connections may reference by file name ([Database connections](./database-connections), TLS). |
| `plugins/` | Installed plugins (`ContextIndex:Plugins:Directory` moves it); `plugin-native/` holds their native libraries. |
| `plugin-data/` | Protected plugin values (for example the license clock), one folder per plugin. |
| `git-mirrors/` | Clones of remote Git repositories that projects read. |
| `locks/` | One lock file per project while it is being indexed, so two processes never index the same project at the same time. The operating system releases it when a process ends. |
| `backups/` | Verified backups (`contextindex backup`, and before every schema upgrade of SQLite). **They contain the key ring.** `ContextIndex:Database:Migrations:BackupDirectory` moves them. |
| `updates/` | Verified downloads of the update check (`ContextIndex:Updates:DownloadDirectory`). |
| `logs/` | The [log store](./logs#the-log-store-on-disk): the application log as `contextindex-yyyyMMdd-NNN.jsonl` (older files compressed to `.jsonl.gz`) and the security log in `logs/security/`. Kept forever unless limits are set; another folder or a share can be chosen on [Observability](./observability#local-log-store). |
| `setup-token.json` | Only until the first administrator exists: the hash and validity of the one-time setup token of the [first-run setup](../getting-started/first-run-setup) (never the token itself; readable by the owner only). Deleted when the setup is done. |
| `contextindex.running` | Exists while the web server runs. Still present at the next start, it means the previous run did not end cleanly (crash, power loss, killed process), and administrators are notified. |

## The key ring {#the-key-ring}

Stored secrets (the PostgreSQL passwords of `database.json` and of Database connections, notification channel secrets, plugin
secrets, the OAuth keys) are encrypted with ASP.NET Core Data Protection. Its keys live in `keys/`:

- **Windows**: the keys are themselves encrypted with DPAPI for the account that runs ContextIndex. Only that Windows account can
  read them, so run the CLI (`contextindex backup`, `migrate`, `index`) as the same account as the service.
- **Linux and macOS**: without a certificate the keys are stored unencrypted, protected by the folder's permissions. Configure a PFX
  certificate with `ContextIndex:DataProtection:CertificatePath` and `…:CertificatePassword` to encrypt them.
- **With a certificate** (any system): the keys are encrypted with it; keep the certificate and its password outside the data
  directory.

Without the key ring the encrypted secrets cannot be read: a restored database would need every PostgreSQL password and channel
secret entered again. Back up `keys/` together with the databases, and never copy it to a place others can read.

## Permissions {#permissions}

Outside Windows, ContextIndex makes the data directory and `keys/` accessible to their owner only (mode `0700`) when it creates or
opens them; a folder the process does not own (a mounted volume) keeps the permissions the operator gave it. On Windows the default
folder inherits the permissions of `%LOCALAPPDATA%` (the user only); a service account needs a data directory with full control for
that account. `contextindex service install` creates `%ProgramData%\ContextIndex` with access for SYSTEM, Administrators and the
service account only.

Source folders of projects may never lie inside the data directory: such a folder is refused.

## Moving the data directory {#moving-the-data-directory}

1. Stop ContextIndex (the web server and any MCP server an AI client started).
2. Make a backup: `contextindex backup` (or copy the folder while everything is stopped).
3. Move the whole folder, including `keys/`, to the new place.
4. Set `ContextIndex__DataDirectory` (or `CONTEXTINDEX_DATA`) to the new path for the account that runs ContextIndex and for the users
   who run the CLI.
5. Start ContextIndex and check the path on [Diagnostics](./diagnostics).

On Windows the DPAPI-protected key ring can only be read by the same Windows account: move it within that account, or configure a
certificate first.

## Backups {#backups}

`contextindex backup` writes a consistent, verified copy of the SQLite management database, optionally the SQLite project databases
(without `--management-only`), the key ring and `database.json` into `backups/` (or `--output <dir>`); `contextindex backup verify
<dir>` checks one again. A backup is written as `<name>.partial` and renamed only after verification, so an interrupted backup is never
mistaken for a complete one. PostgreSQL databases are never copied by ContextIndex (the backup's `manifest.json` says so): back them up
with `pg_dump` or the backups of your database service. Models and Git mirrors need no backup: they are downloaded and cloned again.
The log files (`logs/`, or the folder set on [Observability](./observability#local-log-store)) are not part of `contextindex backup`:
include that folder in your file backups when logs must be kept, for example for the security log.
See [Backup and restore](../installation/backup-and-restore).

## Disk space {#disk-space}

The large parts are the project databases (index and vectors grow with the indexed sources), `chat-models/` (0.5 GB to tens of GB per
model) and `models/` (about 0.1 to 2.3 GB per embedding model). `logs/` grows with the log volume and is never trimmed by default:
watch it on [Observability](./observability#the-status-cards), which also warns when its volume runs low on space. [Monitoring settings](./monitoring) estimates the growth of the
monitoring and audit data, and an alert warns when the volume of the data directory runs out of free space.

## Related pages {#related-pages}

- [Configuration reference](./configuration-reference): every key that moves a part of the data directory.
- [Running as a service](./running-as-a-service.md): the data directory of a Windows or systemd service.
- [Security hardening](./security-hardening).
- [Backup and restore](../installation/backup-and-restore).
