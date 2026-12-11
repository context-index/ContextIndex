<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 -->
# ContextIndex.Cli

The ContextIndex command-line tool as a .NET tool (command `contextindex`): the local read-only MCP server on stdio for coding
agents, in-process indexing, search and administration (projects, users, embedding models, plugins, schema migrations, backups).

- Requires the **.NET 11 SDK** (the tool runs on the .NET 11 and ASP.NET Core 11 runtimes it includes).
- Platforms: `win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`. `dotnet tool install` picks the package of the current platform
  (`ContextIndex.Cli.<rid>`); all of them must be in the same package source.
- The release archives (`contextindex-<version>-<rid>.zip` / `.tar.gz`) contain the same CLI self-contained in `cli/`.

The packages are attached to the GitHub release; they are not on nuget.org. Download the `ContextIndex.Cli.*.nupkg` files of a release
into one folder, then:

```bash
dotnet tool install -g ContextIndex.Cli --version <version> --source <folder>
dotnet tool update -g ContextIndex.Cli --version <new-version> --source <folder>
contextindex --help
contextindex mcp            # stdio MCP server for coding agents
```

Use `--source`, not `--add-source`: `--add-source` also queries nuget.org, where these packages are not published and the name
could be registered by someone else.

Data (database, models, keys) is stored in `%LOCALAPPDATA%\ContextIndex` (Windows), `~/Library/Application Support/ContextIndex`
(macOS) or `~/.local/share/contextindex` (Linux); override with `--data <dir>` or `ContextIndex__DataDirectory`. The web host and the
CLI share the data directory.

ContextIndex is source-available under the ContextIndex Source Available License (CISAL 1.0, `LICENSE.md`); third-party notices are in
`THIRD-PARTY-NOTICES.md`.
