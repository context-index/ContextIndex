---
title: "contextindex info and version"
description: "What contextindex info prints about an installation, and the two forms of the version command."
---

## info {#info}

`contextindex info` prints the facts of the installation that this CLI call sees, as JSON on stdout. It is the first command to run
when the CLI, the MCP server and the web app seem to disagree: it shows which data directory and which database the CLI actually
uses.

```text
contextindex info [--data <data-directory>]
```

```json
{
  "version": "0.9.0-dev+4be403cf29bb",
  "channel": "dev",
  "commit": "4be403cf29bb1f767a1f6c7edcdb452a9f5295aa",
  "dataDirectory": "/home/ada/.local/share/contextindex",
  "database": "Sqlite",
  "databaseSource": "default",
  "connection": "Data Source=/home/ada/.local/share/contextindex/contextindex.db;Foreign Keys=True",
  "projects": 1,
  "models": [
    { "Id": "multilingual-e5-small", "installed": true },
    { "Id": "multilingual-e5-small-fp16", "installed": false }
  ]
}
```

| Field | Meaning |
|---|---|
| `version` | The product version. The JSON encoder writes `+` as `+`; JSON readers turn it back into `+` (`0.9.0-dev+4be403cf29bb`). |
| `channel` | `stable`, `prerelease` or `dev` (a development build). |
| `commit` | The Git commit the build was made from. |
| `dataDirectory` | The data directory in use (see [the data directory](./index.md#the-data-directory)). |
| `database` | `Sqlite` or `PostgreSql`. |
| `databaseSource` | Where the choice comes from: `configuration` (environment variables), `database.json` (saved by the first-run setup or *Administration → Database*) or `default` (SQLite in the data directory). |
| `connection` | The management database connection string, with the password **redacted**. |
| `projects` | Number of projects. |
| `models` | Every catalog embedding model and whether it is installed in this data directory. |

`info` needs a database it may open: on an outdated schema it stops with the [schema message](./index.md#schema-rules); use
`contextindex migrate status` then.

:::tip[Compare with the web app]

Run `info` in the same environment as the process you are checking, for example with the variables of the MCP client's
configuration, or inside the container (`docker compose exec contextindex contextindex info`). If `dataDirectory` or `connection`
differ from *Administration → Database* in the web app, the CLI or the MCP server works on other data.

:::

## version {#version}

```text
contextindex version
contextindex --version
```

`contextindex version` prints three lines:

```text
ContextIndex 0.9.0-dev+4be403cf29bb (dev, commit 4be403cf29bb, built 2026-11-22T20:41:12Z (file time))
Runtime: .NET 11.0.0 (win-x64)
Plugin API: 1
```

- Line 1: version, channel, short commit and build time. `(file time)` means the build time is the file time of the assembly,
  because the build did not record one (development builds).
- `Runtime`: the .NET runtime and the runtime identifier of the build.
- `Plugin API`: the version of the plugin API that plugins are checked against.

`contextindex --version` (without a command) prints **only the version number**, for scripts:

```text
0.9.0-dev+4be403cf29bb
```

Neither needs a data directory or a database; both end with exit code `0`. The version is the same in every part of an installation:
the web app, the HTTP API, both MCP transports and the CLI report the same value.

## Related pages {#related-pages}

- [CLI reference](./index.md): configuration, data directory and database.
- [contextindex migrate](./migrate.md): the schema state.
- [Updates](../administration/updates.mdx): new versions.
