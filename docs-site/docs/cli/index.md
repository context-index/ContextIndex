---
title: "CLI reference"
description: "The contextindex command: where it comes from, how it finds the data directory and the database, its options, its output and its exit codes."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

`contextindex` is the command-line tool of ContextIndex. Everything an administrator or user can do in the web UI can also be done
with it: projects and their folders, indexing runs, search and the knowledge views, users, permissions and API keys, embedding and
chat models with their hardware, monitoring, logs, the audit log, settings, notifications, updates and plugins. It also runs the local
MCP server for coding agents, creates the first administrator, recovers accounts, migrates the databases and makes verified backups.

It works in two modes:

- **Local mode** (the default): in-process, **directly on the data directory and the database**. It needs no server, no API key and
  no sign-in: whoever can run it with access to the data directory acts as a local administrator. A web app that runs at the same time
  on the same data directory sees the changes (see [Running next to the web app](#running-next-to-the-web-app)).
- **Remote mode**: with `--server <url>` (or `CONTEXTINDEX_SERVER`) the command calls a running server's HTTP API with an API key
  ([Remote mode](./remote-mode.md)). Commands that change what a running server holds in memory (devices, loaded models, indexing runs,
  logs, the sign-in policy, notification channels, monitoring) work only this way.

Every command is listed with its options, mode, endpoint and audit entries in the [command reference](./reference.mdx), generated from
the tool itself.

## Commands {#commands}

Commands are `contextindex <noun> <verb> [arguments] [options]`. The groups (every command: [command reference](./reference.mdx)):

| Group | What it covers | Mode | Page |
|---|---|---|---|
| `mcp` | The local, read-only MCP server on stdin/stdout for coding agents | local | [contextindex mcp](./mcp.md) |
| `index`, `indexing status`, `runs …` | Index projects (in this process, or queue runs on the server); run status with live progress, log, diagnostics, cancel, retry | both / remote | [contextindex index](./index-command.md) |
| `search`, `documents …`, `entities …`, `tables show`, `graph …`, `reports …` | Search and the knowledge views | both / remote | [contextindex search](./search.md) |
| `projects …` | Create, show, update, enable, disable and remove projects; folders, file rules, links, Git, structure, embedding model, database | both / remote | [contextindex projects](./projects.md) |
| `api-keys …` | Create (user, scopes, expiry), list and revoke API keys | both | [Remote mode](./remote-mode.md#api-keys) |
| `users …`, `permissions …`, `sign-in …`, `oauth-clients …` | Users, project permissions, the sign-in policy, OAuth clients; `setup-admin`, `reset-password`, `unlock`, `reset-sign-in-methods` | both / remote | [Users](./users.md) |
| `account …`, `alerts …` | Your own notifications, language and usage; the notification bell | remote | [command reference](./reference.mdx#account) |
| `models …`, `embedding …` | Embedding models (catalog and Hugging Face), profiles, hardware (devices, pinning, idle unload, load and unload), DirectML | both / remote | [contextindex models](./models.md) |
| `chat …` | Conversations, and the chat models (download, load, eject, devices, settings, secrets) | remote | [command reference](./reference.mdx#chat) |
| `monitoring …`, `logs …`, `observability …`, `audit …` | Monitoring, the log store, telemetry export, the audit log | remote (audit: both) | [command reference](./reference.mdx#monitoring) |
| `settings …`, `notifications …`, `updates …`, `usage-statistics …`, `database …`, `connectors …`, `storage …`, `source-policy …`, `support` | Administration | both / remote | [command reference](./reference.mdx#settings) |
| `plugins …` | Plugin packages, approvals, licenses, publisher keys | both / remote | [contextindex plugins](./plugins.md) |
| `token-analytics …`, `diagnostics`, `extensions …`, `top-bar …`, `ui-contributions …`, `cloud …` | Token analytics, diagnostics, extension points and acceleration, the top bar, plugin pages and actions, ContextIndex Cloud | see the reference | [command reference](./reference.mdx#token-analytics) |
| `setup-token`, `migrate`, `backup`, `info`, `version`, `service …` | Setup, schema migrations, backups, installation details, the service | local | [contextindex migrate](./migrate.md), [backup](./backup.md), [info](./info.md), [service](./service.md) |
| `help`, `--help`, `-h` | Print the usage text | – | [below](#usage-text) |

## Where to get it {#where-to-get-it}

| Installation | The CLI | Run it as |
|---|---|---|
| Release archive (Windows, Linux, macOS) | The folder `cli/` of the archive, next to `web/`. Self-contained: no .NET installation needed. | `cli/contextindex` (Windows: `cli\contextindex.exe`) |
| .NET tool (`win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-arm64`) | The release's `ContextIndex.Cli*.nupkg` packages, installed with `dotnet tool install` ([below](#net-tool)). Framework-dependent: needs the .NET 11 SDK. | `contextindex` (on the `PATH` after a global install) |
| Docker image | Included in `/app/cli`, with a `contextindex` wrapper on the `PATH` of the container | `docker compose exec contextindex contextindex <command>` |
| From source | The project `src/ContextIndex.Cli` (assembly name `contextindex`) | `dotnet run --project src/ContextIndex.Cli -- <command>` |
| Own build | `dotnet publish src/ContextIndex.Cli -c Release -o <dir>` (framework-dependent: needs the ASP.NET Core 11 runtime) | `<dir>/contextindex` |

### As a .NET tool {#net-tool}

Where the .NET 11 SDK is installed (developer machines), the CLI can be installed as a .NET tool, command `contextindex`. It is the
same program as `cli/` of the archives, but framework-dependent: it runs on the .NET 11 and ASP.NET Core 11 runtimes of the SDK, and
`dotnet tool update` replaces it.

Each release carries six packages: `ContextIndex.Cli.<version>.nupkg` (the package you name when installing) and one package per
platform, `ContextIndex.Cli.<rid>.<version>.nupkg` for `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64` and `osx-arm64`, with only that
platform's native libraries (ONNX Runtime, SQLite). `dotnet tool install` picks the right one, so download all six (or at least the
first and the one of your platform) into one folder and verify them (`sha256sum -c SHA256SUMS.txt --ignore-missing` and the signature of `SHA256SUMS.txt`,
[Verify a download](../installation/verify-download.md#net-tool)).

| Task | Command |
|---|---|
| Install | `dotnet tool install -g ContextIndex.Cli --version 0.9.0-beta.1 --source <folder>` (prereleases need the exact `--version`) |
| Update | `dotnet tool update -g ContextIndex.Cli --version 0.9.0-beta.2 --source <folder of the new release>` |
| Check | `contextindex --version` |
| Uninstall | `dotnet tool uninstall -g ContextIndex.Cli` |

Use **`--source <folder>`**: it installs only from the downloaded packages, works offline and cannot pick up a package of the same
name from another feed. `--add-source <folder>` works as well, but also queries the configured feeds such as nuget.org; the packages
are not published there. `--tool-path <dir>` instead of `-g` installs into a folder of your choice.

The tool uses the same data directory as the web host and the archive CLI (`--data`, `ContextIndex__DataDirectory` or the platform
default). Keep the tool and the web host on the **same version**: ordinary commands and the stdio MCP server never upgrade an
existing database schema and refuse a newer one ([Schema rules](#schema-rules), [Upgrading](../installation/upgrading.md)). Other
platforms (for example `osx-x64` or Alpine/musl) have no tool package; use the archives or build from source.

:::tip[Put it on the PATH]

Coding agents start `contextindex mcp` themselves. Either give them the full path of the executable, or add the `cli` folder of the
installation to the `PATH`, so that the plain command `contextindex` works in every shell. [Installing the CLI](./install.md) shows how
on Windows, Linux, macOS and in Docker, and what to do when the command is *not recognized*.

:::

In the Docker image, the wrapper runs `dotnet /app/cli/contextindex.dll` with the container's environment. The data directory there
is `/data` (`ContextIndex__DataDirectory=/data`), so a command in the container works on the same data as the web app:

```bash
docker compose exec contextindex contextindex info
docker compose exec contextindex contextindex models download
```

## Usage {#usage}

```text
contextindex <command> [arguments] [options]
```

### Arguments and options {#arguments-and-options}

- A command is one to three words (`index`, `projects add`, `embedding hardware pin`); the longest command that matches the first words
  wins. Every further word that does not start with `--` is a positional argument (for example the project ids of `index`, or the
  words of a `search` query).
- `--name value` and `--name=value` set an option. Each command knows which of its options are **flags** (no value), so a flag never
  swallows the next word. `--flag=value` is an error (<span class="ci-msg">error: The option '--json' takes no value.</span>).
- An option given twice keeps its **last** value, except the options marked *repeatable* in the reference (for example `--folder`).
- **Unknown options are errors.** Each command accepts only its own options plus the global ones. Any other option, and an option
  without its value, stops the command before it does anything, with the command's help and exit code `2`:
  <span class="ci-msg">error: Unknown option '--projct' for 'search'. Its options: --project, --mode, --limit, ….</span>,
  <span class="ci-msg">error: Unknown option '--full': 'mcp' has no options.</span> or
  <span class="ci-msg">error: The option '--project' needs a value.</span>
- `contextindex <command> --help` prints the command's usage, mode, endpoint, audit entries and options (exit code `0`);
  `contextindex <noun>` alone runs `<noun> list` where there is one (`projects`, `models`, `plugins`), else lists the noun's commands.
- Options can stand anywhere after the command; `--data`, `--server` and `--api-key-file` also before it.
- Destructive commands ask before they act, like the confirmation dialogs of the web UI. Without a terminal (scripts, redirected
  input) they need `--yes`; typed confirmations of the UI (a project id, `DELETE`, `CHANGE ALL`, a plugin id) are typed at the prompt
  or given by `--yes`.

:::warning[Quote paths and queries]

Quote values that contain spaces, semicolons or shell characters, for example `--folder "docs=C:\My docs;kind=documentation"`. In
PowerShell and bash, an unquoted `;` ends the command.

:::

### Global options {#global-option}

| Option | Effect |
|---|---|
| `--data <dir>` | Local mode: the data directory for this call. It overrides `ContextIndex__DataDirectory` and `CONTEXTINDEX_DATA`. |
| `--server <url>` | Remote mode: the server's address (default `CONTEXTINDEX_SERVER`). Not with `--data`. |
| `--api-key-file <file>` | Remote mode: a file with the API key (default `CONTEXTINDEX_API_KEY`). The key is never an option on the command line. |
| `--json` | Print the result as JSON (in remote mode the API's JSON). Every read command has it. |
| `--yes` | Confirm a destructive action without asking (scripts). |
| `--help` | Show the help of the command. |

### Usage text {#usage-text}

`contextindex help`, `contextindex --help` and `contextindex -h` print the usage text and end with exit code `0`; `contextindex`
without a command prints it too, but ends with exit code `1`. It lists every command with its mode (`L` local, `R` remote, `LR` both)
and summary, generated from the same definitions as the [command reference](./reference.mdx). An unknown command prints
<span class="ci-msg">error: Unknown command '&lt;command&gt;'.</span> followed by the usage text, exit code `2`.

```text
ContextIndex command-line tool

Usage: contextindex <command> [arguments] [options]

Commands (contextindex <command> --help shows the options of a command; L = local, R = remote mode):

  mcp                                          L   Run the local read-only MCP server on stdio (for coding agents).

  index [project ...]                          LR  Index projects: in this process (local), or queue runs on the server (remote; --wait follows them).

  search <query>                               LR  Search the index (hybrid, keyword or semantic).
  …
```

## Configuration {#configuration}

The CLI reads its configuration from **environment variables** and `--data` only. It does **not** read `appsettings.json` (neither
its own nor the web app's) and accepts no `--Section:Key=value` overrides. Settings that an administrator put into the web app's
`appsettings.json` must be repeated as environment variables for the CLI; otherwise the CLI uses its defaults.

Environment variables use the usual .NET form: `ContextIndex__Database__Provider` is the key `ContextIndex:Database:Provider`. Every
key of the [configuration reference](../administration/configuration-reference.mdx) can be set this way. The ones that matter most for
the CLI:

| Variable | Used for |
|---|---|
| `ContextIndex__DataDirectory` | The data directory (overridden by `--data`). `%VARIABLES%` in it are expanded. |
| `CONTEXTINDEX_DATA` | The data directory when neither `--data` nor `ContextIndex__DataDirectory` is set. |
| `ContextIndex__Database__Provider` | `Sqlite` or `PostgreSql`. Setting it (or a connection string) makes the database "set by configuration". |
| `ContextIndex__Database__ConnectionString` | The management database. Required for `PostgreSql`; without it the CLI stops with <span class="ci-msg">A connection string is required for PostgreSQL (ContextIndex__Database__ConnectionString).</span> |
| `ContextIndex__Database__Migrations__BackupDirectory` | Where `backup` and the pre-upgrade backups of `migrate` go (default `<data>/backups`). |
| `ContextIndex__Database__Migrations__LockTimeoutSeconds` | How long `migrate` waits for another process that changes the schema (default `120`). |
| `ContextIndex__DataProtection__CertificatePath`, `ContextIndex__DataProtection__CertificatePassword` | The PFX certificate that encrypts the key ring at rest. Must be the same as the web app's. |
| `ContextIndex__Plugins__Enabled` | Plugin loading, on by default; `plugins install` is refused while it is `false`. |
| `ContextIndex__AllowedSourceRoots__0`, `__1`, … | The allowed source roots that `projects add` checks folders against. |
| `ContextIndex__Models__DownloadBaseUrl` | A mirror for `models download`. |
| `CONTEXTINDEX_ADMIN_PASSWORD` | The password for `setup-admin` and `reset-password`, without a prompt. |
| `CONTEXTINDEX_USER_PASSWORD` | The password of `users create`, without a prompt. |
| `CONTEXTINDEX_SECRET` | The value of `sign-in secret-set`, `chat secrets set` and `notifications set --smtp-password`, without a prompt. |
| `CONTEXTINDEX_DB_CONNECTION_STRING` | The connection string of `database test` and `database select` with `--connection-string`. |
| `CONTEXTINDEX_DB_PASSWORD`, `CONTEXTINDEX_DB_RUNTIME_PASSWORD` | The passwords for `connectors save`, so that they are not in the connector file. |
| `CONTEXTINDEX_SERVER`, `CONTEXTINDEX_API_KEY` | Remote mode: the server and the API key ([Remote mode](./remote-mode.md)). |
| `Logging__LogLevel__ContextIndex` | More log output, for example `Information` or `Debug` (default: warnings and errors only). |

### The data directory {#the-data-directory}

Chosen in this order:

1. `--data <dir>`;
2. `ContextIndex__DataDirectory`;
3. `CONTEXTINDEX_DATA`;
4. the platform default: Windows `%LOCALAPPDATA%\ContextIndex`, macOS `~/Library/Application Support/ContextIndex`, Linux
   `$XDG_DATA_HOME/contextindex`, else `~/.local/share/contextindex`.

The default depends on the **user** who runs the command. When the web app runs as a service under another account, or with a data
directory set in its configuration, give the CLI the same directory with `--data` or `ContextIndex__DataDirectory`. See
[The data directory](../administration/data-directory.md) for what the folder contains.

Every local command writes the directory it uses to standard error (`Local mode, data directory: …`). The CLI also looks for a
ContextIndex service on this computer (Windows service, systemd unit or launchd daemon). When the service uses another directory:

- a command that changes data, without `--data`, `ContextIndex__DataDirectory` or `CONTEXTINDEX_DATA`, is **not run** (exit code `2`);
- a command that only reads, and every command with a directory you chose, runs with a `warning:` that the service does not see that
  directory.

The default is not switched to the service's directory, because its key ring and file permissions belong to the service account. To
reach the running installation, use [remote mode](./remote-mode.md).

### The database {#the-database}

The CLI uses the same database as the web app, chosen in this order:

1. **Configuration**: `ContextIndex__Database__Provider` and/or `ContextIndex__Database__ConnectionString` are set;
2. **`database.json`** in the data directory: the selection saved by the first-run setup or under *Administration → Database*. Its
   connection string is encrypted with the key ring in `<data>/keys`;
3. **Default**: SQLite in `<data>/contextindex.db`.

`contextindex info` shows which of the three applies (`databaseSource`: `configuration`, `database.json` or `default`).

:::warning[Same account, same keys]

The CLI decrypts `database.json` with the installation's key ring. On Windows the keys are protected with DPAPI for the **user
account** that created them (unless a certificate is configured): run the CLI as the account of the web app's service, otherwise
the key ring cannot be read. On Linux and macOS, configure the same `ContextIndex__DataProtection__CertificatePath` as for the web
app.

:::

### Schema rules {#schema-rules}

Most commands may **create** a new, empty database but never **upgrade** an existing one. If the database was written by an older
version, they stop with <span class="ci-msg">The database schema is older than this ContextIndex version (&lt;version&gt;; pending
migrations: &lt;list&gt;). Ordinary commands never upgrade an existing database: run 'contextindex migrate' (or start the web host)
first.</span> A database from a **newer** version is refused by every command. Only `migrate` (and the web app) upgrades;
`migrate status` and `backup` work on old, new and not yet initialized databases. `mcp` never creates or changes a database. Details
on [contextindex migrate](./migrate.md).

## Output {#output}

- Results go to **standard output**: plain text (tables and `name: value` lines), or JSON with `--json` (every read command; in remote
  mode the API's JSON). `info` always prints JSON.
- **Warnings** (lines starting with `warning: `), **errors** (`error: `), notes (`note: `), progress, prompts and all logging go to
  **standard error**. Redirecting standard output therefore captures only the results; `api-keys create` prints only the secret there.
- Log level: warnings and errors by default. More detail: `Logging__LogLevel__ContextIndex=Information`.
- The texts are in English; the CLI does not use the UI languages.

## Exit codes {#exit-codes}

| Code | Meaning |
|---|---|
| `0` | Success. Also: `help`, `--help`, `-h`; a search without results; `index` when every project ended *Succeeded* or *CompletedWithErrors*. |
| `1` | No command given (the usage text is printed). `index`: at least one project failed, was cancelled or was being indexed by another process. `runs show --watch`: the run did not succeed. `models verify`: a file is missing or has the wrong checksum. `models delete`: the model is not installed. `migrate`: a project database could not be checked or upgraded. A confirmation was answered with no. |
| `2` | The command could not run; an `error: …` line explains why (unknown command, unknown option or an option without its value, missing argument, validation error, not found, conflict, refused migration, failed backup, another database error, a missing `--yes` without a terminal, …). `migrate status`: the database is from a newer version. |
| `3` | A **server could not be reached** or did not answer in time: the PostgreSQL database server, the model download host or, in remote mode, the ContextIndex server (also its `5xx` and `429` answers). One `error:` line names what could not be reached and what to check, for example <span class="ci-msg">error: Cannot reach the database server: …. Check that the server is running and reachable and the connection settings (ContextIndex__Database__ConnectionString, or database.json in the data directory), then try again.</span> Retrying later may help. |
| `4` | Remote mode: the server refused the API key (`401`: unknown, expired or revoked key, disabled owner) or its permission (`403`: for example a key without the `write` or `admin` scope). |
| `service status` | `3`: installed but not running; `4`: not installed (see [contextindex service](./service.md#exit-codes)). |

Scripts can rely on `0` for success, retry on `3`, check the key on `4`, and read the output for any other code.

## Running next to the web app {#running-next-to-the-web-app}

- **Indexing** takes the same per-project lock as the web app (a file in `<data>/locks`), so a project is never indexed by two
  processes at once. `contextindex index` skips a project that the web app is indexing and says so; `contextindex index --server …`
  queues the run on the server instead.
- **Projects and settings** changed in local mode are **signalled** to a web app on the same data directory: the CLI writes a small file
  into `<data>/signals`, the web app reads it within two seconds and reacts as if the change had been made in its UI (it refreshes its
  folder watchers, queues a configuration-change run, cancels the runs of a removed project, reloads the system settings). Users,
  permissions and API keys are read from the database at each request (permissions are cached for about 20 seconds).
- **Models and plugins** changed by the CLI are seen by the running web app: a downloaded model is used by its next indexing run, an
  installed plugin package appears under *Administration → Plugins* without a restart.
- What a running server holds **in memory** (devices of loaded models, the chat runtime, running indexing, the log store, the sign-in
  policy, notification channels, monitoring) cannot be changed from another process: those commands are remote only and say so
  without `--server`.
- **Schema changes** are serialized by a lock (SQLite: `<database file>.schema.lock`; PostgreSQL: an advisory lock).
- With **PostgreSQL**, every CLI process has its own connection pools. Leave room for them in the server's `max_connections`.
- Every change in local mode is written to the audit log with the actor `cli:<operating-system user>` on the channel `cli`; in remote
  mode the API key's owner is the actor on the channel `api`.

## Related pages {#related-pages}

- [Run ContextIndex from Visual Studio](developer-guide/visual-studio#contextindexcli-and-the-mcp-stdio-server): running the CLI
  from the solution.
- [Connect a coding agent](../mcp/connect-a-client.md): client configurations for `contextindex mcp`.
- [Configuration reference](../administration/configuration-reference.mdx).
- [Upgrading](../installation/upgrading.md) and [Backup and restore](../installation/backup-and-restore.md).
