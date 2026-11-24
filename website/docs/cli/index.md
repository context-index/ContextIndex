---
title: "CLI reference"
description: "The contextindex command: where it comes from, how it finds the data directory and the database, its options, its output and its exit codes."
---

`contextindex` is the command-line tool of ContextIndex. It runs the local MCP server for coding agents, indexes and searches
projects, creates the first administrator, recovers accounts, manages embedding models and plugins, migrates the databases and
makes verified backups.

The CLI works **in-process, directly on the data directory and the database**. It does not talk to a running web app over HTTP and
needs no API key or sign-in: whoever can run it with access to the data directory acts as a local administrator. A web app that runs
at the same time on the same data directory sees the changes (projects, models, plugins), and the two never index the same project
at once (see [Running next to the web app](#running-next-to-the-web-app)).

## Commands {#commands}

| Command | What it does | Page |
|---|---|---|
| `mcp` | The local, read-only MCP server on stdin/stdout for coding agents | [contextindex mcp](./mcp.md) |
| `index [project ...] [--full]` | Index projects in this process | [contextindex index](./index-command.md) |
| `search <query> [--project id] [--mode …] [--limit n]` | Search the index | [contextindex search](./search.md) |
| `projects list`, `projects add`, `projects remove` | List, create and remove projects | [contextindex projects](./projects.md) |
| `setup-admin`, `reset-password`, `unlock` | Create the first administrator, reset a password, clear a lockout | [Users](./users.md) |
| `models list`, `download`, `verify`, `delete` | Manage the local embedding models | [contextindex models](./models.md) |
| `plugins list`, `install`, `uninstall` | Manage plugin packages | [contextindex plugins](./plugins.md) |
| `migrate [status]` | Show or apply schema migrations | [contextindex migrate](./migrate.md) |
| `backup`, `backup verify` | Make and check verified backups | [contextindex backup](./backup.md) |
| `info`, `version`, `--version` | Installation details and the version | [info and version](./info.md) |
| `service install`, `uninstall`, `status` | Run the web host as a Windows service or systemd service | [contextindex service](./service.md) |
| `help`, `--help`, `-h` | Print the usage text | [below](#usage-text) |

## Where to get it {#where-to-get-it}

| Installation | The CLI | Run it as |
|---|---|---|
| Release archive (Windows, Linux, macOS) | The folder `cli/` of the archive, next to `web/`. Self-contained: no .NET installation needed. | `cli/contextindex` (Windows: `cli\contextindex.exe`) |
| .NET tool (`win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`) | The release's `ContextIndex.Cli*.nupkg` packages, installed with `dotnet tool install` ([below](#net-tool)). Framework-dependent: needs the .NET 11 SDK. | `contextindex` (on the `PATH` after a global install) |
| Docker image | Included in `/app/cli`, with a `contextindex` wrapper on the `PATH` of the container | `docker compose exec contextindex contextindex <command>` |
| From source | The project `src/ContextIndex.Cli` (assembly name `contextindex`) | `dotnet run --project src/ContextIndex.Cli -- <command>` |
| Own build | `dotnet publish src/ContextIndex.Cli -c Release -o <dir>` (framework-dependent: needs the ASP.NET Core 11 runtime) | `<dir>/contextindex` |

### As a .NET tool {#net-tool}

Where the .NET 11 SDK is installed (developer machines), the CLI can be installed as a .NET tool, command `contextindex`. It is the
same program as `cli/` of the archives, but framework-dependent: it runs on the .NET 11 and ASP.NET Core 11 runtimes of the SDK, and
`dotnet tool update` replaces it.

Each release carries five packages: `ContextIndex.Cli.<version>.nupkg` (the package you name when installing) and one package per
platform, `ContextIndex.Cli.<rid>.<version>.nupkg` for `win-x64`, `linux-x64`, `linux-arm64` and `osx-arm64`, with only that
platform's native libraries (ONNX Runtime, SQLite). `dotnet tool install` picks the right one, so download all five (or at least the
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
platforms (for example `win-arm64` or Alpine/musl) have no tool package; use the archives or build from source.

:::tip[Put it on the PATH]

Coding agents start `contextindex mcp` themselves. Either give them the full path of the executable, or add the `cli` folder of the
installation to the `PATH`, so that the plain command `contextindex` works in every shell.

:::

In the Docker image, the wrapper runs `dotnet /app/cli/contextindex.dll` with the container's environment. The data directory there
is `/data` (`ContextIndex__DataDirectory=/data`), so a command in the container works on the same data as the web app:

```bash
docker compose exec contextindex contextindex info
docker compose exec contextindex contextindex models download
```

## Usage {#usage}

```text
contextindex <command> [arguments] [--data <data-directory>]
```

### Arguments and options {#arguments-and-options}

The parser is deliberately small and has no dependencies:

- The **first** word that does not start with `--` is the command; every further such word is a positional argument (for example the
  project ids of `index`, or the words of a `search` query).
- `--name value` and `--name=value` set an option. An option is a **flag** (no value) only when it is one of `--full`, `--help`,
  `--accept-license`, `--version`, `--status`, `--confirm-backup`, `--skip-backup`, `--management-only`, `--allow-unverified`,
  `--json` and `--no-start`. Every other option takes the next word as its value, unless that word starts with `--`.
- An option given twice keeps its **last** value. `--folder` of `projects add` is the exception: it may be repeated.
- **Unknown options are errors.** Each command accepts only its own options (plus `--data` and `--help`). Any other option, and an
  option without its value (`--project` at the end, `--data` without a directory), stops the command before it does anything, with
  the usage text and exit code `2`:
  <span class="ci-msg">error: Unknown option '--projct' for 'search'. Its options: --project, --mode, --limit.</span>,
  <span class="ci-msg">error: Unknown option '--full': 'mcp' has no options.</span> or
  <span class="ci-msg">error: The option '--project' needs a value.</span> Earlier versions ignored unknown options, so
  `contextindex index --project shop` indexed every project.
- `--help` (or `-h`) after a command prints the usage text too, with exit code `0`.
- Options can stand anywhere, before or after the command and its arguments.

| Command | Its options |
|---|---|
| `mcp`, `reset-password`, `unlock`, `version` | none |
| `index` | `--full` |
| `search` | `--project`, `--mode`, `--limit` |
| `projects` | `--name`, `--schedule`, `--folder` |
| `setup-admin` | `--display-name`, `--email` |
| `models` | `--accept-license` |
| `plugins` | `--allow-unverified` |
| `migrate` | `--status`, `--confirm-backup`, `--skip-backup` |
| `backup` | `--output`, `--management-only` |
| `info` | `--json` |
| `service` | `--web`, `--name`, `--account`, `--user`, `--no-start` |

:::warning[Quote paths and queries]

Quote values that contain spaces, semicolons or shell characters, for example `--folder "docs=C:\My docs;kind=documentation"`. In
PowerShell and bash, an unquoted `;` ends the command.

:::

### Global option {#global-option}

| Option | Effect |
|---|---|
| `--data <dir>` | The data directory for this call. It overrides `ContextIndex__DataDirectory` and `CONTEXTINDEX_DATA`. |

### Usage text {#usage-text}

`contextindex help`, `contextindex --help` and `contextindex -h` print the usage text below and end with exit code `0`.
`contextindex` without a command prints it too, but ends with exit code `1`. An unknown command prints
<span class="ci-msg">error: Unknown command '&lt;command&gt;'.</span> followed by the usage text, exit code `2`.

```text
ContextIndex command-line tool

Usage: contextindex <command> [arguments] [--data <data-directory>]

Commands:
  mcp                                   Run the local read-only MCP server on stdio (for coding agents).
  index [project ...] [--full]          Index projects in-process (all enabled projects by default).
  search <query> [--project id] [--mode hybrid|keyword|semantic] [--limit n]
  projects list
  projects add <id> [--name N] [--schedule Manual|Interval|Watch|Inherit]
               --folder name=path[;kind=documentation|code|mixed][;ref=branch][;remote=url][;scope=local|approved][;git=mode]
                                        Repeat --folder for more folders. After name=path the parts may come in any
                                        order: ref= indexes a branch, tag or commit; remote= (with ref=) a mirror of a
                                        remote repository (path empty: name=); git= sets the Git mode explicitly
                                        (Auto|WorkingTree|Ref|RemoteMirror|None).
  projects remove <id>                  Remove a project and its index data (source files are never touched).
  setup-admin [user] [--display-name N] [--email E]   Create the first administrator (password via prompt
                                        or CONTEXTINDEX_ADMIN_PASSWORD).
  reset-password <user>                 Reset a user's password (also unlocks the account).
  unlock <user>                         Clear a sign-in lockout.
  models list|download|verify|delete [model] [--accept-license]
                                        Manage local embedding models (default: multilingual-e5-small). Models with
                                        license terms (EmbeddingGemma: Gemma Terms of Use) need --accept-license.
  plugins list                          List plugin packages with status and publisher verification.
  plugins install <package.cipkg> [--allow-unverified]
                                        Install or update a plugin package (validated and signature-checked like an
                                        upload in the UI; a running server picks it up without a restart). It runs
                                        only after an administrator approved it (Administration > Plugins).
  plugins uninstall <plugin-id>         Revoke, deactivate and remove an installed plugin package.
  migrate [status] [--confirm-backup] [--skip-backup]
                                        Show or apply pending schema migrations of the management database and the
                                        project databases (SQLite: verified backup first; PostgreSQL: back up with
                                        pg_dump, then confirm with --confirm-backup). See docs/UPGRADING.md.
  backup [--output dir] [--management-only]
                                        Verified backup of the SQLite databases, the key ring and database.json.
  backup verify <dir>                   Check a backup against its manifest (hashes, SQLite integrity).
  info [--json]                         Show version, build, runtime, data directory, database and model status as
                                        JSON (the only format; --json may be given explicitly).
  service install|uninstall|status      Run the web host as a Windows service or systemd service ('contextindex service'
                                        shows the options). See docs/DEPLOYMENT.md, "Running as a service".
  version | --version                   Show the version (--version prints only the version number).

Configuration: --data or ContextIndex__DataDirectory; database: ContextIndex__Database__Provider (Sqlite|PostgreSql)
and ContextIndex__Database__ConnectionString.

Exit codes: 0 success; 1 see the command (e.g. a project failed to index); 2 the command could not run (an "error:" line
says why); 3 a server could not be reached or did not answer in time (database server, model download host).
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
| `ContextIndex__Plugins__Enabled` | Must be `true` for `plugins install`. |
| `ContextIndex__AllowedSourceRoots__0`, `__1`, … | The allowed source roots that `projects add` checks folders against. |
| `ContextIndex__Models__DownloadBaseUrl` | A mirror for `models download`. |
| `CONTEXTINDEX_ADMIN_PASSWORD` | The password for `setup-admin` and `reset-password`, without a prompt. |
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

- Results go to **standard output**: plain text, one item per line, and JSON for `info`.
- **Warnings** (lines starting with `warning: `), **errors** (`error: `), progress (`models download`), prompts and all logging go to
  **standard error**. Redirecting standard output therefore captures only the results.
- Log level: warnings and errors by default. More detail: `Logging__LogLevel__ContextIndex=Information`.
- The texts are in English; the CLI does not use the UI languages.

## Exit codes {#exit-codes}

| Code | Meaning |
|---|---|
| `0` | Success. Also: `help`, `--help`, `-h`; a search without results; `index` when every project ended *Succeeded* or *CompletedWithErrors*. |
| `1` | No command given (the usage text is printed). `index`: at least one project failed, was cancelled or was being indexed by another process. `models verify`: a file is missing or has the wrong checksum. `models delete`: the model is not installed. `migrate`: a project database could not be checked or upgraded. |
| `2` | The command could not run; an `error: …` line explains why (unknown command, unknown option or an option without its value, missing argument, validation error, unknown user or model, refused migration, failed backup, another database error, an HTTP error status of a download host, …). `migrate status`: the database is from a newer version. |
| `3` | A **server could not be reached** or did not answer in time: the PostgreSQL database server or the model download host. One `error:` line names what could not be reached and what to check, for example <span class="ci-msg">error: Cannot reach the database server: …. Check that the server is running and reachable and the connection settings (ContextIndex__Database__ConnectionString, or database.json in the data directory), then try again.</span> or <span class="ci-msg">error: Network error: …. Check the network connection and the proxy settings (HTTPS_PROXY), then try again.</span> Retrying later may help. |
| `service status` | `3`: installed but not running; `4`: not installed (see [contextindex service](./service.md#exit-codes)). |

Network errors no longer end in an unhandled exception with a stack trace. Scripts can rely on `0` for success, retry on `3`, and read
the output for any other code.

## Running next to the web app {#running-next-to-the-web-app}

- **Indexing** takes the same per-project lock as the web app (a file in `<data>/locks`), so a project is never indexed by two
  processes at once. `contextindex index` skips a project that the web app is indexing and says so.
- **Projects, models and plugins** changed by the CLI are seen by the running web app: a downloaded model is used by its next
  indexing run, an installed plugin package appears under *Administration → Plugins* without a restart.
- **Schema changes** are serialized by a lock (SQLite: `<database file>.schema.lock`; PostgreSQL: an advisory lock).
- With **PostgreSQL**, every CLI process has its own connection pools. Leave room for them in the server's `max_connections`.
- Account changes (`unlock`, `reset-password`), model license acceptances and plugin package changes are written to the audit log
  with the actor `cli`.

## Related pages {#related-pages}

- [Run ContextIndex from Visual Studio](developer-guide/visual-studio#contextindexcli-and-the-mcp-stdio-server): running the CLI
  from the solution.
- [Connect a coding agent](../mcp/connect-a-client.md): client configurations for `contextindex mcp`.
- [Configuration reference](../administration/configuration-reference.mdx).
- [Upgrading](../installation/upgrading.md) and [Backup and restore](../installation/backup-and-restore.md).
