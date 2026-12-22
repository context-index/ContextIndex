---
title: "Client agent"
description: "Install the client agent on Windows, macOS or Linux, connect it with a one-time enrollment code, add folders, keep them in sync, and fix the usual problems."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

The **client agent** (`contextindex-agent`) runs on an employee's computer and syncs chosen folders into **personal projects** on a
ContextIndex server. Only the owner can search a personal project; administrators see counts and storage, never names, paths or
content. This page installs the agent, connects it and adds folders. What the dashboard shows is described in
[Client agent](../user-guide/client-agent), every command in [Client agent reference](../cli/agent).

Before you start:

- The server runs in **Central** mode and an administrator has **switched the client agent on** and allows you to use it
  ([Client agents](../administration/client-agents)). It is off by default. When it is on, <span class="ci-ui" data-key="NavClientAgent">Client agent</span> appears in the
  sidebar of the dashboard (address `/account/agent`).
- The server is reachable with **HTTPS** from your computer. Plain HTTP is accepted only for a server on the same computer (loopback
  address), for tests.

## Download {#download}

Every ContextIndex release on [GitHub](https://github.com/context-index/ContextIndex/releases) has one archive of the agent per
platform. The dashboard page links to the archives of your server's version and offers the usual one for your operating system first
(`win-x64`, `osx-arm64`, `linux-x64`); on Windows on ARM or an Intel Mac, pick yours from the list. The agent has every feature on all
six platforms. On an Intel Mac, the agent is the only part of ContextIndex: the server runs on another computer
([System requirements](../getting-started/system-requirements#windows-arm64-and-intel-macs)).

| Platform | Archive |
|---|---|
| Windows (x64) | `contextindex-agent-<version>-win-x64.zip` |
| Windows on ARM (ARM64) | `contextindex-agent-<version>-win-arm64.zip` |
| macOS (Apple silicon) | `contextindex-agent-<version>-osx-arm64.tar.gz` |
| macOS (Intel) | `contextindex-agent-<version>-osx-x64.tar.gz` |
| Linux (x64) | `contextindex-agent-<version>-linux-x64.tar.gz` |
| Linux (ARM64) | `contextindex-agent-<version>-linux-arm64.tar.gz` |
| Windows installer (x64) | `contextindex-agent-<version>-win-x64.msi` |
| Windows installer (ARM64) | `contextindex-agent-<version>-win-arm64.msi` |

For macOS and Linux there are also installer packages (`.pkg`, `.deb`, `.rpm`) that set the agent up for every user of the computer,
run it in the background and take a machine configuration from IT or an MDM:
[Client agent packages for macOS and Linux](./client-agent-macos-linux).

Each archive holds one self-contained executable (`contextindex-agent`, on Windows `contextindex-agent.exe`; no .NET installation
needed), a short `README.md`, the licence files and `VERSION`. The release's `SHA256SUMS.txt` lists the checksum of every archive;
check it before you run the agent ([Verify a download](./verify-download)):

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing        # Linux; macOS: shasum -a 256 -c SHA256SUMS.txt --ignore-missing
```

```powershell
Get-FileHash .\contextindex-agent-<version>-win-x64.zip -Algorithm SHA256   # compare with its line in SHA256SUMS.txt
```

### From your server {#download-from-server}

When your administrator has stored the agent on the server, the dashboard page offers its installers (`.msi`, `.pkg`, `.deb`, `.rpm`)
and archives from the server, with the same `SHA256SUMS.txt`. Next to them, **Settings file for the installer** downloads
`contextindex-agent.json` with the server address (and, if you ask for it, a one-time enrollment code); put it next to the installer
before you run it.

## Install {#install}

The agent runs for the signed-in operating-system user; it needs no administrator rights.

**Windows, with the installer**: run `contextindex-agent-<version>-win-x64.msi` (ARM64: `contextindex-agent-<version>-win-arm64.msi`). It installs the agent for you (no administrator
rights) into `%LOCALAPPDATA%\Programs\ContextIndex Agent`, puts it on your `PATH` and starts it in the background at every sign-in
([Run in the background](#background)). The package is not code-signed: if SmartScreen asks, check the checksum, then choose
**More info → Run anyway**. Administrators who install it on many computers: [Roll out the client agent](./client-agent-rollout).

**Windows, from the archive** (PowerShell):

```powershell
Unblock-File .\contextindex-agent-<version>-win-x64.zip
Expand-Archive .\contextindex-agent-<version>-win-x64.zip "$env:LOCALAPPDATA\Programs"
$dir = "$env:LOCALAPPDATA\Programs\contextindex-agent-<version>-win-x64"
[Environment]::SetEnvironmentVariable("Path", [Environment]::GetEnvironmentVariable("Path", "User") + ";$dir", "User")
```

Open a new terminal afterwards. `Unblock-File` removes the "downloaded from the internet" mark, so
[SmartScreen](./verify-download#windows-smartscreen) does not ask on the first start.

**macOS** (on an Intel Mac, `osx-x64` instead of `osx-arm64`):

```bash
tar -xzf contextindex-agent-<version>-osx-arm64.tar.gz
mkdir -p ~/.local/bin && cp contextindex-agent-<version>-osx-arm64/contextindex-agent ~/.local/bin/
xattr -d com.apple.quarantine ~/.local/bin/contextindex-agent 2>/dev/null || true
```

The executable is signed ad hoc but not notarized; the `xattr` command removes the quarantine mark a browser download sets
([macOS Gatekeeper](./verify-download#macos-gatekeeper)). Add `~/.local/bin` to your `PATH` if it is not there yet.

**Linux**:

```bash
tar -xzf contextindex-agent-<version>-linux-x64.tar.gz
install -D -m 0755 contextindex-agent-<version>-linux-x64/contextindex-agent ~/.local/bin/contextindex-agent
```

Check the installation with `contextindex-agent --version`.

### As a .NET tool {#net-tool}

Where the .NET 11 SDK is installed (developer machines), the agent can also be installed as a .NET tool, like the
[CLI](../cli/index.md#net-tool). Each release carries `ContextIndex.Agent.<version>.nupkg` (the package you name) and one package per
platform, `ContextIndex.Agent.<rid>.<version>.nupkg` for `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-x64` and `osx-arm64`.
Download the first one and the one of your platform into one folder, check them against `SHA256SUMS.txt`, then:

```bash
dotnet tool install -g ContextIndex.Agent --source ./downloads --version <version>
contextindex-agent --version
```

It is the same program as the archives, but framework-dependent: it runs on the .NET 11 runtime of the SDK, and
`dotnet tool update -g ContextIndex.Agent --source ./downloads --version <newer version>` updates it. The enrollment, the folders and the
settings are the same as with the archive.

## Connect the computer {#enroll}

1. In the dashboard, open <span class="ci-ui" data-key="NavClientAgent">Client agent</span> and select <span class="ci-ui" data-key="AgentCreateCode">Create enrollment code</span>. The code is shown only
   once, works once and expires after a few minutes (15 by default).
2. Run the command the page shows, with your server's address:

   ```bash
   contextindex-agent enroll https://contextindex.example.org --code XXXX-XXXX-XXXX
   ```

   `--name` sets the device name shown in the dashboard (default: the computer name). Without `--code` the agent asks for the code,
   so it does not end up in the shell history.

The agent stores its **device token** in the protected store of your operating-system user (DPAPI on Windows, a file only you can
read on macOS and Linux) and never stores the code. You get a notification in the dashboard when a device is connected to your
account; your devices are listed under <span class="ci-ui" data-key="AgentDevicesTitle">My devices</span>, where you can rename or revoke them.

### Connect in the browser {#enroll-browser}

Without a code, the agent connects through your browser:

```bash
contextindex-agent enroll https://contextindex.example.org
```

It shows a short code and opens the dashboard page **Approve a computer**; sign in, check the code and approve. The agent then
receives its device token and continues. `--browser` asks for this explicitly (for example in a script with redirected input),
`--no-open` only prints the address and the code (for a remote shell).

## Add folders {#add-folders}

```bash
contextindex-agent add ~/src/my-app                      # a new personal project named after the folder
contextindex-agent add ~/notes --project "Team notes"    # a new personal project with this name
contextindex-agent add ~/src/api --project u-abcd2345ef  # another folder of one of your personal projects
```

Only the folder's name, a random id and the Git remote without credentials go to the server, never the local path. The server
decides which files are indexed (`.gitignore`, its exclusions, extensions and size limit) and sends these rules to the agent, so files
the server would not index are never uploaded.

## Sync {#sync}

```bash
contextindex-agent sync     # uploads the changes of every folder once and exits
contextindex-agent run      # keeps running: watches the folders, syncs a few seconds after changes settle, stop with Ctrl+C
```

The first sync uploads every selected file; later syncs send only what changed, renamed or deleted. Content the server already has
is never uploaded twice, and an interrupted upload resumes. After a sync, the server indexes the folder in its own lane for personal
projects (by default about a minute after the last sync), then you find it in search, the AI chat and through MCP.

**Git-aware sync.** When a folder is a Git working copy of a repository that is also a company project on the server (indexed from
the server's copy of that repository), and you can read that project, the agent names the commits your working copy is based on, and the
server takes every file you have unchanged from its own copy instead of asking for it. Only what differs (your changes, new files) is
uploaded, which saves most of the first upload of a large repository. For this only the commit ids leave your computer. Nothing is taken
from a project you cannot read, or for a file that project does not index.

`contextindex-agent status` shows the server, your account, the device, every folder with its pending changes, skipped files and
index state, and your storage. `contextindex-agent pause` and `resume` stop and restart syncing of a folder.

**Without a connection** (no network, the VPN not connected, the server down or busy), `run` keeps watching your folders: it records
the changed files on your computer (paths and hashes only, never content), and `status` shows them as queued, together with the time
since when the server has not answered. A folder in this state is *waiting*, not in error. When the network changes (for example the
VPN connects) the agent tries again at once; otherwise it retries after growing pauses of up to 15 minutes. Before it uploads anything
again it fetches the server's current rules, so exclusions or a stricter secret scan set in the meantime also apply to the queued
changes.

What the agent never uploads, and reports instead:

- **Files that look like they contain secrets** (keys, tokens, passwords in configuration files). Move the secret out of the
  folder or exclude the file; nothing of it leaves the computer.
- **Cloud placeholders** (on Windows, OneDrive and Dropbox files that are only online), so a sync does not download them.
- **Locked files** (open exclusively in another program); they are picked up with the next sync.
- **Files over the size limit** and files with names the server cannot store (for example two names that differ only in their
  Unicode normalization).

## Run in the background {#background}

`run` keeps working only while its terminal is open. To sync without a terminal, let the agent start in the background at every
sign-in of your operating-system user:

```bash
contextindex-agent autostart install --start   # registers the background start and starts the agent now
contextindex-agent autostart status            # installed? running? which executable?
contextindex-agent autostart uninstall         # stops the agent and removes the background start
```

| | Background start |
|---|---|
| Windows | a scheduled task `ContextIndex Agent (<your user SID>)` at sign-in, without a window (the Windows installer registers it) |
| macOS | a LaunchAgent `~/Library/LaunchAgents/local.contextindex.agent.plist` |
| Linux | a systemd user unit `~/.config/systemd/user/contextindex-agent.service` |

The background agent runs `contextindex-agent run --background`: it writes only to its log, runs with low priority, and never ends by
itself. Before the computer is enrolled it waits for the enrollment; after the server refused the device it waits for a new
enrollment. Only one agent runs per operating-system user, so a `run` in a terminal ends at once while the background agent runs.
Install the background start from the executable's final place: it starts that file. On Linux the user unit runs while you are
signed in; `loginctl enable-linger` keeps it running without a session.

Administrators can set it up for every user of the computer with `--all-users` (elevated prompt or `sudo`): a scheduled task for
the group Users, a LaunchAgent in `/Library/LaunchAgents`, a unit in `/etc/systemd/user`. It starts at each user's next sign-in, as
that user.

## Tray icon {#tray-icon}

On a desktop the background agent shows an icon in the Windows notification area, the macOS menu bar or a Linux panel. Its menu shows
the server, the account, the number of synced folders, the changes that wait and the last sync, and offers **Connect this computer…**
(the [browser approval](#enroll-browser), when a server address is configured), **Pause syncing**, **Resume syncing**, **Open the
dashboard** and **Hide this icon** (until the next sign-in). Its texts follow the display language of the computer.

```bash
contextindex-agent tray   # shows the icon now
```

- `run --background` starts the icon when there is a desktop. Servers and SSH sessions work as before, without an icon.
- To switch it off, set the environment variable `CONTEXTINDEX_AGENT_TRAY` to `0`.
- The icon is a process of its own: it reads and writes the agent's state like the commands do, and a fault of the desktop never stops the
  syncing.

## Set up your AI tools {#ai-tools}

The agent can add your company's ContextIndex MCP server to the AI tools on your computer, so that they can search the server's
knowledge with your account. It changes nothing until you run `tools setup`:

```bash
contextindex-agent tools list                    # the tools found, and whether they have the entry
contextindex-agent tools setup all --dry-run     # shows the files that would change, writes nothing
contextindex-agent tools setup all               # every tool found; or one: claude, vscode, cursor
contextindex-agent tools remove all              # removes the entry again
```

| Tool | File |
|---|---|
| Claude Code | `~/.claude.json` (with `CLAUDE_CONFIG_DIR` set: `.claude.json` in that folder) |
| VS Code (default profile) | Windows `%APPDATA%\Code\User\mcp.json`, macOS `~/Library/Application Support/Code/User/mcp.json`, Linux `~/.config/Code/User/mcp.json` |
| Cursor | `~/.cursor/mcp.json` |

Only the entry named `contextindex` is added, changed or removed; other servers and settings stay, and the previous file is kept
next to it as `<file>.contextindex-backup-<time>`. A file that is not plain JSON (comments included) is left untouched; add the
server by hand then ([Connect a coding agent](../mcp/connect-a-client)). A server named `contextindex` that points somewhere else is left
alone unless you add `--replace`.

The tools do not get the agent's device token, which can only sync. They sign in on their own. Without `--auth` the agent asks the
server: OAuth when applications may register themselves (or with `--client-id`), otherwise an API key.

- **OAuth** (`--auth oauth`): the entry holds only the address. The tool opens the browser when it connects for the first time (in
  Claude Code: `/mcp`), and you allow read access. The server has to let applications register themselves
  (`ContextIndex:RemoteMcp:AllowDynamicClientRegistration`), or an administrator registers a client and you pass its ID with `--client-id`.
- **API key** (`--auth api-key`): no key is written into the file. Create a key with the access <span class="ci-ui" data-key="ApiKeyAccessRead">Read only</span> under
  <span class="ci-ui" data-key="NavDevelopers">Developers</span> → <span class="ci-ui" data-key="NavApiAccess">API Access</span>. VS Code asks for it once and keeps it in its secret storage. Claude Code and
  Cursor read it from the environment variable `CONTEXTINDEX_API_KEY` of your user: set it and restart the tool.

Administrators who register one client for all three tools under [<span class="ci-ui" data-key="OAuthClients">OAuth clients</span>](../administration/oauth-clients)
enter these redirect URIs: `http://localhost/callback`, `http://127.0.0.1/`, `https://vscode.dev/redirect` and
`http://localhost:8787/callback`.

`logout` does not touch these files; use `tools remove`.

## Remove a folder or the computer {#remove}

```bash
contextindex-agent remove ~/src/my-app                        # stops syncing; the server copy is kept and stays searchable
contextindex-agent remove ~/src/my-app --delete-server-copy   # also deletes the server copy and its personal project
contextindex-agent logout                                     # revokes this device and deletes the token and the local state
```

`logout` stops a running agent first; the background start stays and waits for a new enrollment.

Revoking the device in the dashboard has the same effect as `logout` on the server: the agent stops with its next request.

## Settings, proxies and certificates {#settings}

`contextindex-agent configure` shows the effective settings and where each comes from. The agent uses the system proxy (on Windows the
WinHTTP and PAC settings, elsewhere `HTTPS_PROXY` and `NO_PROXY`) with the signed-in user's credentials. For a proxy that inspects
TLS, or a server with a certificate of a private certificate authority, add that root certificate:

```bash
contextindex-agent configure --proxy http://proxy.example.org:8080
contextindex-agent configure --extra-root-certificate /path/to/company-root-ca.pem
```

Settings come from, highest first: the Windows policy of your organization (Group Policy or Intune) and a locked machine
configuration, command-line options, `CONTEXTINDEX_AGENT_*` environment variables, your user configuration, the machine
configuration and the values of the Windows installer. Where the files are:

| | Windows | macOS | Linux |
|---|---|---|---|
| Machine configuration | `%ProgramData%\ContextIndex Agent\agent.json` | `/Library/Application Support/ContextIndex Agent/agent.json` | `/etc/contextindex-agent/agent.json` |
| User configuration | `%APPDATA%\ContextIndex Agent\agent.json` | `~/Library/Application Support/ContextIndex Agent/agent.json` | `~/.config/contextindex-agent/agent.json` |
| State and device token | `%LOCALAPPDATA%\ContextIndex Agent` | `~/Library/Application Support/ContextIndex Agent` | `~/.local/state/contextindex-agent` |
| Logs | `%LOCALAPPDATA%\ContextIndex Agent\logs` | `~/Library/Logs/ContextIndex Agent` | `~/.local/state/contextindex-agent/logs` |

The state holds paths, sizes, times and hashes of the synced files, never their content.

## Update and uninstall {#update}

To update, install the newer Windows installer package, or replace the executable with the one of a newer archive (run
`contextindex-agent autostart uninstall` first, and `autostart install --start` afterwards, if the background agent runs); the
enrollment and the folders stay. When the server needs a newer agent, the agent says so and stops syncing until it is updated.

To uninstall the Windows installer package, remove **ContextIndex Agent** in **Settings → Apps**: it removes the background start,
signs this device out and removes the program. Otherwise run `contextindex-agent autostart uninstall` and
`contextindex-agent logout`, then delete the executable and the folders of the table above.

## Troubleshooting {#troubleshooting}

Every command ends with an exit code: `0` done, `1` done with a negative outcome (for example a folder could not be synced
completely), `2` wrong usage or refused, `3` the server could not be reached, `4` the server refused the device.

| Message or symptom | What to do |
|---|---|
| *The agent connects with HTTPS only* | Use the `https://` address of the server. Plain HTTP works only for a server on the same computer. |
| *The enrollment code is invalid, expired or already used* | Create a new code in the dashboard; a code works once and only for your account. |
| *already has 5 connected devices* | Revoke a device you no longer use under <span class="ci-ui" data-key="AgentDevicesTitle">My devices</span>, then enroll again. |
| *The client agent is switched off* or exit code `4` right away | The administrator has switched the client agent off or does not allow your account. Ask your administrator. |
| Exit code `4` from `run` or `sync` later | The device was revoked (in the dashboard, by an administrator or because a copied token was detected), or your account was disabled. Enroll again with a new code. |
| Exit code `3`, *could not be reached* | Check the address, the network and the proxy settings (above). `run` keeps your changes and retries on its own. |
| TLS or certificate errors | A proxy inspects TLS or the server uses a private certificate authority: add its root certificate with `configure --extra-root-certificate`. |
| *quota exceeded* in `status` | Your storage on the server is full. Remove folders you no longer need with `--delete-server-copy`, or ask for a larger quota. |
| A file is not found in search | Run `contextindex-agent status`: it lists skipped files with the reason (secret, placeholder, locked, too large, excluded) and the state of the last index run. |
| macOS: *Apple could not verify "contextindex-agent"* | Remove the quarantine mark (see [Install](#install)). Folders in Documents, Desktop or Downloads may need your permission for the terminal in **System Settings → Privacy & Security**. |
| *The agent already runs for this OS user* | The background agent (or a `run` in another terminal) is running; `contextindex-agent autostart status` shows it. Stop it with `autostart uninstall` before you run `run` in a terminal. |
| The background agent does not sync | `contextindex-agent autostart status` shows whether it is installed and running; its log (below) says why it waits (not enrolled, device refused, server unreachable). |
| Linux: `autostart install` fails with *Failed to connect to bus* | There is no systemd user session (for example over SSH without a login session): sign in on the desktop, or run `loginctl enable-linger` and try again. |
| Linux: `run` picks up changes only every few minutes | The file watcher limit is reached (`fs.inotify.max_user_watches`) and the agent falls back to rescans; raise the limit or run `sync` after changes. |

The agent writes one log file per day (`agent-YYYYMMDD.log`, kept for 7 days, folder in the table above). It never contains file
content or the device token.
