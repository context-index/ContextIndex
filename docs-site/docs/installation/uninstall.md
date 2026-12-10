---
title: "Uninstall"
description: "Remove ContextIndex: stop it, remove the program, and decide what happens to the data directory, the models, the backups, the PostgreSQL databases and the Docker volumes."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Uninstalling ContextIndex has two independent parts: removing the **program** (a folder or a container) and, if you want, removing the
**data** (the data directory, PostgreSQL databases, Docker volumes). The program can be removed at any time without losing data: a
later installation with the same data directory continues where you stopped. **Your source folders are never touched**: ContextIndex
only reads them.

:::tip[Back up first if you might come back]

`contextindex backup` saves the users, settings, projects and the key ring. See [Backup and restore](./backup-and-restore).

:::

## 1. Stop ContextIndex {#1-stop-contextindex}

| Installation | Stop and remove the autostart |
|---|---|
| Started by hand | Close the console window or press <kbd>Ctrl</kbd>+<kbd>C</kbd>. |
| Windows scheduled task | `Stop-ScheduledTask ContextIndex; Unregister-ScheduledTask ContextIndex -Confirm:$false` (and `'ContextIndex backup'` if you created it) |
| Windows service | `contextindex service uninstall` in an elevated terminal (stops and removes the service; the data directory `C:\ProgramData\ContextIndex` is kept). A service set up with a wrapper: remove it with the wrapper's tools. |
| Linux user service | `systemctl --user disable --now contextindex; rm ~/.config/systemd/user/contextindex.service` |
| Linux system service | `sudo contextindex service uninstall`, or by hand `sudo systemctl disable --now contextindex; sudo rm /etc/systemd/system/contextindex.service; sudo systemctl daemon-reload`. The service user `contextindex` and `/var/lib/contextindex` stay: `sudo userdel contextindex`, and delete the data directory as below. |
| macOS launch agent | `launchctl bootout gui/$(id -u)/org.contextindex.web; rm ~/Library/LaunchAgents/org.contextindex.web.plist` |
| macOS launchd daemon | `sudo contextindex service uninstall`, or by hand `sudo launchctl bootout system/local.contextindex; sudo rm /Library/LaunchDaemons/local.contextindex.plist`. The service user `_contextindex`, `/Library/Application Support/ContextIndex` and `/Library/Logs/ContextIndex` stay: `sudo dscl . -delete /Users/_contextindex; sudo dscl . -delete /Groups/_contextindex`, and delete the data directory as below. |
| Docker | `docker compose -f compose.release.yaml down` (add the PostgreSQL overlay if you use it) |

Also remove ContextIndex from your coding agents' MCP configuration (for Claude Code: `claude mcp remove contextindex`), or they will
try to start `contextindex mcp`.

## 2. Remove the program {#2-remove-the-program}

Delete the folder you extracted the archive into (all versions):

| Platform | Typical folder |
|---|---|
| Windows | `%LOCALAPPDATA%\Programs\ContextIndex\` |
| Linux | `~/.local/opt/contextindex-<version>-<platform>/`, or `/opt/contextindex/` for a server |
| macOS | `~/Applications/ContextIndex/` |

Then remove what you added for it: the `PATH` entry of the `cli` folder (Windows: *Edit environment variables for your account*), the
symbolic link `~/.local/bin/contextindex`, the environment variables `ContextIndex__*`, `/etc/contextindex/` and the service user
(`sudo userdel contextindex`) on a server.

ContextIndex writes no registry entries, installs no drivers and adds no system services by itself. Docker: remove the image with
`docker image rm ghcr.io/context-index/contextindex:<version>`.

## 3. Remove the data (optional) {#3-remove-the-data-optional}

:::danger[This cannot be undone]

Removing the data directory deletes all users, API keys, settings, projects, indexes, downloaded models and the **backups** stored in
it, and the key ring that decrypts them. Backups stored elsewhere cannot be decrypted without a copy of that key ring.

:::

### The data directory {#the-data-directory}

| Platform | Default data directory |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex` or `~/.local/share/contextindex` (`/var/lib/contextindex` for the server layout) |
| Elsewhere | Wherever `ContextIndex__DataDirectory` or `CONTEXTINDEX_DATA` pointed |

`contextindex info` prints the data directory before you remove the program. What it contains:

| Folder or file | Content | Size |
|---|---|---|
| `contextindex.db` (+ `-wal`, `-shm`) | Management database (SQLite) | small to medium |
| `projects/` | SQLite project databases and their pre-upgrade copies | the largest part: up to several GB per large project |
| `models/`, `chat-models/` | Embedding models (135 MB to 2.4 GB each) and chat models (0.5 to 4.7 GB each) | large |
| `backups/` | Backups of `contextindex backup` and before upgrades | a copy of the databases each |
| `keys/`, `database.json` | Key ring and database selection | tiny |
| `logs/` | The [log store](../administration/observability#local-log-store): application and security log | grows unless limits are set |
| `git-mirrors/`, `plugins/`, `plugin-data/`, `plugin-native/`, `reports/`, `updates/`, `certificates/`, `locks/` | Mirrors of remote repositories, plugins, reports, downloaded update archives, certificates, lock files | varies |

Some locations can be configured outside the data directory; check your configuration for `ContextIndex:Chat:ModelsDirectory`,
`ContextIndex:Storage:SqliteDirectory`, `ContextIndex:Database:Migrations:BackupDirectory`, `ContextIndex:Updates:DownloadDirectory` and
`ContextIndex:Plugins:Directory`.

```powershell
# Windows
Remove-Item -Recurse -Force "$env:LOCALAPPDATA\ContextIndex"
```

```bash
# Linux (personal installation) / macOS
rm -rf ~/.local/share/contextindex
rm -rf ~/Library/Application\ Support/ContextIndex
```

**Only the models:** to free space but keep everything else, delete the models under AI → Models & Embeddings and AI → Local AI models
(or `contextindex models delete <model>`); they can be downloaded again.

### PostgreSQL databases {#postgresql-databases}

With PostgreSQL, the data lives on the server, not in the data directory. List the databases of this installation:

```sql
SELECT datname FROM pg_database WHERE datname = 'contextindex' OR datname LIKE 'ci\_%';
```

`contextindex` is the default name of the management database (yours may differ); `ci_<project>_<hash>` are the project databases,
including the databases of deleted projects, which ContextIndex keeps until an administrator removes them. Drop them as a superuser or
as their owner, and the roles if nobody else uses them:

```sql
DROP DATABASE "ci_orders_3f2a9c1b07";     -- once per project database
DROP DATABASE contextindex;
DROP ROLE contextindex_runtime;           -- if you created a runtime role
DROP ROLE contextindex;
```

Check first that the `ci_` databases belong to this installation: several installations can share one server.

### Docker volumes {#docker-volumes}

```bash
docker compose -f compose.release.yaml down --volumes                                         # SQLite: data and models
docker compose -f compose.release.yaml -f compose.release.postgres.yaml down --volumes        # also the PostgreSQL volume
```

`--volumes` removes the named volumes of the Compose project (`contextindex-data`, `contextindex-models`, `contextindex-postgres`).
Without it, `down` keeps them and a later `up` continues with the same data.

## Other traces {#other-traces}

| What | Where | Remove |
|---|---|---|
| The browser's cookies and saved settings for `127.0.0.1:5184` | Your browser | Delete the site data in the browser, if you want. |
| MCP client configuration | `.mcp.json`, `.vscode/mcp.json`, `.cursor/mcp.json`, `claude_desktop_config.json`, Claude Code's settings | Remove the `contextindex` entry. |
| API keys and OAuth tokens given to agents on other machines | Their configuration | Remove them; with the server gone they no longer work anyway. |
| Logs | `<data>/logs/` (removed with the data directory, unless another folder was chosen), the console, the systemd journal, `~/Library/Logs/ContextIndex.log` (if you configured it), the Docker log | Delete the log file if you created one. |

## Related pages {#related-pages}

- [Backup and restore](./backup-and-restore)
- [The data directory](../administration/data-directory)
