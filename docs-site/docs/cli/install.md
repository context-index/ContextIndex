---
title: "Installing the CLI"
description: "Put the contextindex command on the PATH on Windows, Linux and macOS, run it in the Docker container, install it from source as a .NET tool, and fix \"not recognized\" and \"command not found\"."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Every installation of ContextIndex contains the command-line tool `contextindex`, but a terminal finds the plain command only when
its folder is on the **`PATH`**. The release archives do not change the `PATH`: until you add the CLI, `contextindex --help` fails with one of these messages:

- Windows PowerShell: <span class="ci-msg">The term 'contextindex' is not recognized as the name of a cmdlet, function, script file, or operable program.</span>
- Windows Command Prompt: <span class="ci-msg">'contextindex' is not recognized as an internal or external command, operable program or batch file.</span>
- Linux and macOS: <span class="ci-msg">contextindex: command not found</span> (bash) or <span class="ci-msg">zsh: command not found: contextindex</span>

The `PATH` matters for coding agents too: the MCP configurations on **Integrations & MCP** and in these docs start
`contextindex mcp`, so the agent's own process must find `contextindex` (or get its full path).

## Where the CLI is {#where-the-cli-is}

| Installation | The CLI | On the `PATH`? |
|---|---|---|
| Release archive for Windows (`contextindex-<version>-win-x64.zip`) | `cli\contextindex.exe`, next to `web\` | No: [add the folder](#windows) |
| Release archive for Linux (`contextindex-<version>-linux-x64.tar.gz`, `linux-arm64`) | `cli/contextindex`, next to `web/` | No: [link it](#linux) |
| Release archive for macOS (`contextindex-<version>-osx-arm64.tar.gz`) | `cli/contextindex`, next to `web/` | No: [link it](#macos) |
| Docker image | `/usr/local/bin/contextindex` inside the container | Inside the container: yes ([Docker](#docker)) |
| .NET tool (`dotnet tool install -g`) | `~/.dotnet/tools` (Windows `%USERPROFILE%\.dotnet\tools`) | Yes, where the .NET SDK put that folder on the `PATH` ([.NET tool](#net-tool)) |
| Source checkout | The project `src/ContextIndex.Cli` | No: [install it as a .NET tool](#from-source) or use `dotnet run` |

The `cli` folder of an archive is **self-contained**: it brings its own .NET runtime, so no .NET installation is needed. It is not a
single file: the runtime, the database drivers and the native libraries (ONNX Runtime, SQLite) lie beside the executable. Put the
**folder** on the `PATH` or link to the executable; do not copy the executable alone to another place.

After any change to the `PATH`, open a **new** terminal. Terminals, editors and coding agents that were already running keep the old
`PATH` until you restart them. Then check:

```bash
contextindex --version   # the version, for example 0.9.0
contextindex --help      # the usage text with every command
contextindex info        # the version, the data directory and the database as JSON
```

## Windows {#windows}

The [Windows installation](../installation/windows.md) extracts the archive to
`%LOCALAPPDATA%\Programs\ContextIndex\contextindex-<version>-win-x64`; the CLI is in its `cli` folder. Add that folder to your
**user** `PATH` (no administrator rights needed).

**In the settings:**

1. Open *Start*, type *environment variables* and choose **Edit environment variables for your account**. (The same dialog:
   *Settings → System → About → Advanced system settings → Environment Variables…*, which may ask for administrator rights.)
2. Under *User variables*, select **Path** and choose **Edit…** (no `Path` yet: **New…** with the name `Path`).
3. Choose **New**, paste the full path of the `cli` folder, for example
   `C:\Users\<you>\AppData\Local\Programs\ContextIndex\contextindex-<version>-win-x64\cli`, and confirm every dialog with **OK**.
4. Open a new terminal and run `contextindex --help`.

**In PowerShell** (the same change, without a dialog; an existing entry of the same folder is not added twice):

```powershell
$cli = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\cli"
$path = [Environment]::GetEnvironmentVariable('Path', 'User')
$entries = @("$path".Split(';') | Where-Object { $_ -and $_ -ne $cli }) + $cli
[Environment]::SetEnvironmentVariable('Path', ($entries -join ';'), 'User')
$env:Path += ";$cli"   # this terminal too; every new terminal reads the user PATH
contextindex --help
```

`Get-Command contextindex` (PowerShell) or `where.exe contextindex` (Command Prompt) shows which file runs. Notes:

- **Upgrades:** the folder name contains the version. After an [upgrade](../installation/upgrading.md), change the entry to the new
  folder, otherwise the old CLI keeps running (`contextindex --version` tells).
- **Blocked files:** remove the download mark from the archive **before** extracting it (`Unblock-File .\contextindex-<version>-win-x64.zip`),
  otherwise SmartScreen may block `contextindex.exe` as well ([SmartScreen](../installation/windows.md#smartscreen)).
- **winget, Scoop, Chocolatey:** ContextIndex has no package there. Use the release archive, or the [.NET tool](#net-tool) where the
  .NET 11 SDK is installed.
- **Windows service:** the service does not need the `PATH` (it starts `web\ContextIndex.Web.exe` by its full path). Its data
  directory is `C:\ProgramData\ContextIndex`, not yours: run the CLI for it in an elevated terminal with
  `contextindex --data C:\ProgramData\ContextIndex info` ([contextindex service](./service.md)).

## Linux {#linux}

For your own account (the [Linux installation](../installation/linux.md) extracts to `~/.local/opt`), link the executable into
`~/.local/bin`:

```bash
mkdir -p ~/.local/bin
ln -sf ~/.local/opt/contextindex-<version>-linux-x64/cli/contextindex ~/.local/bin/contextindex
contextindex --help
```

Most distributions put `~/.local/bin` on the `PATH` at sign-in when the folder exists (Debian and Ubuntu through `~/.profile`). If
`contextindex` is still not found, add it yourself and reload the file (zsh: `~/.zprofile`):

```bash
echo 'export PATH="$HOME/.local/bin:$PATH"' >> ~/.profile
. ~/.profile
```

For every account, and for a server installed as a [systemd service](../installation/linux.md#3-install-as-a-server-systemd-system-service),
link into `/usr/local/bin`. With the `current` link of that layout the command follows every upgrade:

```bash
sudo ln -sf /opt/contextindex/current/cli/contextindex /usr/local/bin/contextindex
sudo -u contextindex contextindex --data /var/lib/contextindex info
```

Notes:

- **Make it executable:** the archive keeps the executable bit. If the file lost it (for example after copying it through Windows),
  the shell says <span class="ci-msg">Permission denied</span>: `chmod +x <folder>/cli/contextindex`.
- **Link, do not copy** the executable: it loads the runtime and the libraries from its own folder.
- **The service user:** the systemd service runs as the user `contextindex` with the data directory `/var/lib/contextindex`. The unit
  starts the web host by its full path and needs no `PATH`. The CLI reads only environment variables and `--data`: run it as the
  service user with `--data /var/lib/contextindex`, as above ([Run the CLI as the service user](../installation/linux.md#3-install-as-a-server-systemd-system-service)).
- `ls -l "$(command -v contextindex)"` shows where the link points; after an upgrade without the `current` link, link the new folder.

## macOS {#macos}

The macOS archive is for **Apple silicon** (`osx-arm64`, M1 and later; `uname -m` prints `arm64`). There is no archive and no .NET
tool package for Intel Macs: ONNX Runtime has no Intel Mac build after 1.23.2, so the server and its CLI are not built for them. An Intel
Mac can use the [client agent](../installation/client-agent.md) with a server on another computer
([System requirements](../getting-started/system-requirements.md#windows-arm64-and-intel-macs)).

1. **Remove the quarantine.** A browser marks downloaded files, and Gatekeeper then refuses to run the CLI and its native libraries
   (the binaries are signed ad hoc, not notarized). After [verifying the download](../installation/verify-download.md), remove the mark
   from the whole folder:

   ```bash
   xattr -dr com.apple.quarantine ~/Applications/ContextIndex/contextindex-<version>-osx-arm64
   ```

   Archives downloaded with `curl` or `gh release download` carry no mark ([Gatekeeper and quarantine](../installation/macos.md#gatekeeper-and-quarantine)).
2. **Link the executable** into a folder on the `PATH`:

   ```bash
   mkdir -p ~/.local/bin
   ln -sf ~/Applications/ContextIndex/contextindex-<version>-osx-arm64/cli/contextindex ~/.local/bin/contextindex
   ```

3. **Put `~/.local/bin` on the `PATH`** if it is not there yet (zsh is the default shell of macOS), open a new terminal and check:

   ```bash
   echo 'export PATH="$HOME/.local/bin:$PATH"' >> ~/.zprofile
   contextindex --help
   ```

   For every account, link into `/usr/local/bin` instead (`sudo mkdir -p /usr/local/bin`, then `sudo ln -sf … /usr/local/bin/contextindex`);
   it is on the `PATH` of every terminal.

Apps started from the Dock or the Finder (Claude Desktop, editors) do not read `~/.zprofile`. If such an app does not find
`contextindex`, give its MCP configuration the full path of the executable.

## Docker {#docker}

The container image has the CLI on its `PATH`: `/usr/local/bin/contextindex` runs `dotnet /app/cli/contextindex.dll` with the
container's environment, so it uses the same data directory (`/data`) and the same database as the web app. Run it inside the
container, not on the host:

```bash
# in the folder of the Compose file (service name contextindex)
docker compose exec contextindex contextindex --help
docker compose exec contextindex contextindex info

# any container (docker ps shows its name)
docker exec -it <container> contextindex info
```

With `compose.release.yaml`, add `-f compose.release.yaml` after `docker compose`. For the stdio MCP server of a coding agent on the
host, turn the terminal off with `-T` (`docker compose exec -T contextindex contextindex mcp`), or connect the agent remotely
([ContextIndex in Docker](../mcp/connect-a-client.md#docker)). For a short command on the host, define an alias:

```bash
alias contextindex='docker compose -f /path/to/compose.yaml exec contextindex contextindex'
```

## As a .NET tool {#net-tool}

Where the .NET 11 SDK is installed, the CLI can be installed as a .NET tool from the release's `ContextIndex.Cli*.nupkg` packages
([CLI reference: As a .NET tool](./index.md#net-tool)):

```bash
dotnet tool install -g ContextIndex.Cli --version <version> --source <folder with the packages>
```

The global tools live in `~/.dotnet/tools` (Windows `%USERPROFILE%\.dotnet\tools`). The .NET SDK installer for Windows puts that folder
on the `PATH`; on Linux and macOS, `dotnet tool install -g` prints how to add it when it is missing. Add it if needed
(`export PATH="$PATH:$HOME/.dotnet/tools"` in `~/.profile` or `~/.zprofile`) and open a new terminal.

## Developers: building from source {#from-source}

From a source checkout, `dotnet run --project src/ContextIndex.Cli -- <command>` runs the CLI without installing it. For the plain
command `contextindex` (and for coding agents, which give up when `dotnet run` builds first), pack the project and install it as a
global .NET tool. A build from source has the development version `<next version>-dev` (for example `0.9.0-dev`; `contextindex
--version` adds the commit: `0.9.0-dev+<commit>`).

**Windows:**

```powershell
dotnet pack src/ContextIndex.Cli -c Release -o artifacts/cli-tool
dotnet tool install -g ContextIndex.Cli.win-x64 --source artifacts/cli-tool --version 0.9.0-dev
contextindex --help
```

On Windows the build uses the DirectML build of ONNX Runtime (GPU embeddings), which exists only for Windows. `dotnet pack` therefore
writes only `ContextIndex.Cli.win-x64.<version>.nupkg` and reports errors for the other platforms (`win-arm64`, `linux-x64`,
`linux-arm64`, `osx-arm64`); the package is usable all the same. Install it by its own name, `ContextIndex.Cli.win-x64`. With
`-p:ContextIndexDirectML=false`, the pack writes all six packages (with the CPU build of ONNX Runtime), and
`dotnet tool install -g ContextIndex.Cli …` works as with a release.

**Linux and macOS:**

```bash
dotnet pack src/ContextIndex.Cli -c Release -o artifacts/cli-tool
dotnet tool install -g ContextIndex.Cli --source artifacts/cli-tool --version 0.9.0-dev
contextindex --help
```

Here the build uses the CPU build of ONNX Runtime, and the pack writes the pointer package `ContextIndex.Cli.<version>.nupkg` plus one
package per platform; `dotnet tool install` picks the one of this computer.

**After rebuilding:** `dotnet tool update` installs only a different version; with the same `-dev` version it answers
<span class="ci-msg">Tool 'contextindex.cli.win-x64' (version '0.9.0-dev') is already installed.</span> Uninstall and install again:

```bash
dotnet tool uninstall -g ContextIndex.Cli.win-x64     # Linux and macOS: ContextIndex.Cli
dotnet tool install -g ContextIndex.Cli.win-x64 --source artifacts/cli-tool --version 0.9.0-dev
```

When the version changes (a release, or a new version prefix), `dotnet tool update -g <package> --source <folder> --version <version>`
replaces the tool. Only one package can provide the command: installing `ContextIndex.Cli` while `ContextIndex.Cli.win-x64` is
installed fails with <span class="ci-msg">Command 'contextindex' conflicts with an existing command from another tool.</span>
`dotnet tool list -g` shows what is installed. Keep the tool on the version of the web host you use it with
([Schema rules](./index.md#schema-rules)).

## Troubleshooting {#troubleshooting}

| Problem | Cause | Solution |
|---|---|---|
| <span class="ci-msg">'contextindex' is not recognized …</span> or <span class="ci-msg">command not found</span> | The CLI is not on the `PATH`, or the terminal was opened before the change. | Add it ([Windows](#windows), [Linux](#linux), [macOS](#macos)) and open a new terminal. Or call it by its full path. |
| The terminal finds it, the coding agent does not (*command not found*, *ENOENT*, *failed to start*) | The agent (or the app it runs in) was started before the change, or as a desktop app it does not read the shell's profile. | Restart the agent. Otherwise put the full path of `contextindex(.exe)` into its MCP configuration ([Connect a client](../mcp/connect-a-client.md)). |
| An old version runs | An old `PATH` entry or link, or two installations (archive and .NET tool): the first one on the `PATH` wins. | `contextindex --version`; `Get-Command contextindex -All` (PowerShell), `where.exe contextindex` or `type -a contextindex` show every match. Remove the old one. |
| <span class="ci-msg">Permission denied</span> (Linux, macOS) | The executable bit is missing. | `chmod +x <folder>/cli/contextindex` |
| macOS refuses to open it, or its libraries fail to load | Quarantine mark of the download. | `xattr -dr com.apple.quarantine <folder>` ([macOS](#macos)) |
| The CLI sees other projects, or no projects, than the web app | It uses another data directory or database. | `contextindex info` shows `dataDirectory` and `database`; see [Which data folder](#data-directory). |

### Which data folder the CLI uses {#data-directory}

The CLI works on the **same data directory** as the server, chosen in the same order: `--data <dir>`, then
`ContextIndex__DataDirectory`, then `CONTEXTINDEX_DATA`, then the platform default (Windows `%LOCALAPPDATA%\ContextIndex`, macOS
`~/Library/Application Support/ContextIndex`, Linux `~/.local/share/contextindex`). It reads only environment variables and `--data`,
not `appsettings.json`. A server with another data directory (a service, a configured folder, PostgreSQL) needs the same values for
the CLI: `--data`, or the variables ([The data directory](./index.md#the-data-directory), [Configuration](./index.md#configuration)).

### Local or remote mode {#local-or-remote}

Without further options the CLI runs in **local mode**, directly on the data directory of this computer. To work with a server on
another computer (or with what a running server holds in memory), use **remote mode**: `--server <url>` (or `CONTEXTINDEX_SERVER`)
and an API key in `CONTEXTINDEX_API_KEY` or a file named with `--api-key-file`:

```bash
export CONTEXTINDEX_API_KEY=cix_…        # PowerShell: $env:CONTEXTINDEX_API_KEY = 'cix_…'
contextindex --server https://contextindex.example.com projects list
```

Details: [Remote mode and API keys](./remote-mode.md).

### Coding agents {#coding-agents}

The MCP configurations that **Integrations & MCP** shows, and those of [Connect a client](../mcp/connect-a-client.md), start
`contextindex mcp`: either by the full path of the CLI found next to the server, or as the plain command `contextindex`. The plain
command works only when the CLI is on the `PATH` of the **agent's** process. After adding it, restart the agent (and the editor or
app it runs in). See [contextindex mcp](./mcp.md).

## Related pages {#related-pages}

- [CLI reference](./index.md) and the [command reference](./reference.mdx)
- [Install on Windows](../installation/windows.md), [Linux](../installation/linux.md), [macOS](../installation/macos.md), [Docker](../installation/docker.md)
- [Connect a coding agent](../mcp/connect-a-client.md)
- [Uninstall](../installation/uninstall.md): removing the `PATH` entry or the link
