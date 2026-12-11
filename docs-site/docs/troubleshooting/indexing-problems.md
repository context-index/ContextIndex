---
title: "Indexing problems"
description: "Index runs that fail, complete with errors, hang, stay queued or miss files: where to see why, every message of the source policy, Git, file reading, embeddings and databases, and what to do."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

An indexing run reads a project's source folders, analyzes the changed files, links the relationships and computes the embeddings. This
page explains how to find out why a run did not do what you expected, and what each message means.

## Where to look {#where-to-look}

| Place | What it shows |
|---|---|
| **Monitoring → Indexing Jobs** | <span class="ci-ui" data-key="IndexingNow">Indexing now</span> (live progress: files, embeddings, errors), <span class="ci-ui" data-key="ProjectStatus">Project status</span>, <span class="ci-ui" data-key="RunHistory">Queue and run history</span> (<span class="ci-ui" data-key="RunHistoryHint">Click a run to show its diagnostics.</span>), and <span class="ci-ui" data-key="DiagnosticsTitle">Indexing diagnostics</span>. |
| The project page | <span class="ci-ui" data-key="RecentRuns">Recent runs</span>, <span class="ci-ui" data-key="IndexNow">Index now</span>, <span class="ci-ui" data-key="FullRebuild">Full rebuild</span>, warnings about the folders. |
| The Overview | Attention items such as <span class="ci-ui">Last indexing run failed · …</span>, <span class="ci-ui">… files failed · …</span>, <span class="ci-ui">… has not been indexed yet</span>, <span class="ci-ui">… chunks are waiting for embeddings</span>, with <span class="ci-ui" data-key="OpenJobAndRetry">Open job and retry</span>. |
| Notifications | <span class="ci-ui">Indexing of … failed</span>, <span class="ci-ui">… files of … failed</span>, <span class="ci-ui">Index of … is stale</span>, <span class="ci-ui">Embedding model '…' unavailable</span>. |
| The server log | File watcher problems, Git availability and everything else that is not tied to one run. |

:::tip[Info diagnostics are hidden by default]

The diagnostics list starts with <span class="ci-ui" data-key="MinimumSeverity">Minimum severity</span> = warning. Skipped files (binary, generated) are *info*
diagnostics: select a run in the history (the list then switches to info), or set the minimum severity to
<span class="ci-ui" data-key="SeverityInfo">Info</span>.

:::

## Run statuses {#run-statuses}

| Status | Meaning | What to do |
|---|---|---|
| <span class="ci-ui" data-key="JobQueued">Queued</span> | Waiting: another run of the same project, too many runs at once, or another process indexes the project. | Wait. See [Stays queued](#stays-queued). |
| <span class="ci-ui" data-key="DeletionRunning">Running</span> | In progress; the phase shows where: <span class="ci-ui" data-key="Phase_scanning">Scanning</span>, <span class="ci-ui" data-key="Phase_indexing">Indexing files</span>, <span class="ci-ui" data-key="Phase_analyzing-corpus">Analyzing code</span>, <span class="ci-ui" data-key="PhaseLinkMs">Linking</span>, <span class="ci-ui" data-key="LuEmbedding">Embedding</span>. | – |
| <span class="ci-ui" data-key="RunStatus_Succeeded">Succeeded</span> | Everything read; warnings are possible. | – |
| <span class="ci-ui" data-key="RunStatus_CompletedWithErrors">Completed with errors</span> | The project is searchable, but at least one file or folder failed. A folder rejected by the source policy or missing on disk also ends here, often with *0 failed* files. | Open the run's diagnostics; the failed files are retried by the next run. |
| <span class="ci-ui" data-key="AccelerationState_failed">Failed</span> | The run stopped with an error (shown as the run's error, and as a diagnostic of the stage *run*). | Read the error; fix; <span class="ci-ui" data-key="IndexNow">Index now</span>. |
| <span class="ci-ui" data-key="CloudDownloadStatus_cancelled">Cancelled</span> | Cancelled by a user (*Cancelled.*, or *Cancelled before start.* for a queued run), or because the project was deleted. | – |
| <span class="ci-ui" data-key="ChatStatusInterrupted">Interrupted</span> | ContextIndex stopped during the run (*Interrupted by an application restart.*). | Nothing: the next run continues incrementally; with <span class="ci-ui" data-key="IndexOnStartup">Index on startup</span> it starts by itself. |

The summary of a run reads, for example, `12 added, 3 changed, 0 renamed, 1 deleted, 5,402 unchanged, 0 failed; 17 unresolved
relations; 340 chunks embedded` (with `, … pending` when embeddings are still missing).

## Folders that are not indexed {#folders-that-are-not-indexed}

### The source policy {#the-source-policy}

Every run checks each folder against the server's source policy. A folder that violates it is skipped, its existing index is kept, and
the run reports an error:

`Folder '<name>' is not indexed: <reason>`

| Reason | Cause | Solution |
|---|---|---|
| *the folder overlaps the ContextIndex data directory, which is never indexed.* | The folder is the data directory, inside it, or a parent of it. | Choose a folder outside the data directory. |
| *the folder overlaps a protected location of the ContextIndex installation, which is never indexed.* | The program folder, a database outside the data directory, backups or certificates. | Choose another folder. |
| *central deployments index only folders under ContextIndex:AllowedSourceRoots, and no roots are configured.* | Central mode without source roots. | An administrator configures `ContextIndex:AllowedSourceRoots` and restarts the server. |
| *the folder is not inside an allowed source root (ContextIndex:AllowedSourceRoots).* | The folder is outside every configured root. | Add a root (for example `ContextIndex__AllowedSourceRoots__1=/srv/docs`) and restart, or move the folder. |
| *the folder is a link whose target is outside the allowed source roots (ContextIndex:AllowedSourceRoots).* | A symbolic link or junction points outside the roots. | Register the target inside a root, or add the target as a root. |
| *network (UNC) paths are only accepted under an explicitly allowed UNC root (ContextIndex:AllowedSourceRoots).* | `\\server\share\…` without a matching root. | Add the share as a root (`ContextIndex__AllowedSourceRoots__2=\\fileserver\docs`). |
| *the folder is not on a local fixed drive and no source roots (ContextIndex:AllowedSourceRoots) are configured.* | Windows, Local mode: a network, optical or unknown drive. | Add the drive or folder as a root, or copy the sources to a local drive. |
| *the remote host is not allowed (ContextIndex:Git:AllowedRemoteHosts).* | A remote mirror on a host that is not listed. | Add the host to `ContextIndex:Git:AllowedRemoteHosts`. |
| *device paths (\\?\…, \\.\…) are not accepted. …* | A Windows device path. | Enter a drive path (`C:\…`) or a UNC path. |
| *the path cannot be resolved by the server: a symbolic link or junction in it is broken or not accessible. …* | A broken link in the path. | Fix the link or register its target directly. |

The roots are read at startup: restart after changing them. **Administration → Diagnostics → Source folder policy** lists every
registered folder that violates the policy (<span class="ci-ui">… registered folders violate the source policy and are not
indexed</span>) with the configuration entry that would allow it. Locations that no configuration can allow say
<span class="ci-ui" data-key="SourcePolicyNotFixable">Configuration cannot allow this location: change the folder path or remove the folder.</span>

### The folder is missing or unreadable {#the-folder-is-missing-or-unreadable}

| Message | Cause | Solution |
|---|---|---|
| `No source connector can read folder '<name>'.` | The folder no longer exists on the server (deleted, renamed, a drive or share not mounted, a Docker volume not mounted), or its Git mode needs Git and Git is not installed. | Restore or mount the folder, correct its path, or install Git. The existing index of the folder is kept. |
| `Scanning '<name>' failed after <n> attempt(s): <message>` | Listing the folder failed after the retries (default 3). | Read the inner message (below). |
| `Cannot read directory '<path>': Access to the path '…' is denied.` (warning) | No read permission for a subfolder. | Give the account that runs ContextIndex read access. While a scan is incomplete, missing files are **not** removed from the index: `The scan was incomplete; <n> missing file(s) were kept in the index for safety.` |
| `Could not read file: …` (error, with the number of attempts) | A file could not be read, for example locked by another program or no permission. Its previous version stays searchable. | Fix the permission; the next run retries it. |
| `The project has no enabled source folders.` | All folders are disabled or none exist. | Add or enable a folder (<span class="ci-ui" data-key="NoFoldersHint">Add at least one source folder to index this project.</span>). |

On saving a folder, the path is checked: <span class="ci-msg" data-key="SourcePathDoesNotExist">The folder does not exist or is not accessible to the server.</span>
Remember that the path is **on the server** (in Docker: the path in the container, `/sources/...`). ContextIndex does not scan the folder
before you save: <span class="ci-ui" data-key="NoDryRunHint">ContextIndex does not scan the folders before you save: file counts, skipped files and errors are
reported by the first indexing run.</span>

### Git {#git}

| Message | Cause | Solution |
|---|---|---|
| `Git is not installed or not on PATH.`, or in the log `Git is not available; Git-aware indexing falls back to file-system enumeration.` | Git is missing. Working-tree folders are read as plain folders; folders with a Git ref or a remote mirror cannot be read. | Install Git and put it on the `PATH` of the account that runs ContextIndex (also for services and launch agents). |
| No branch, commit or uncommitted flags for a repository | Git refuses the repository because it belongs to another user (*dubious ownership*); the folder is read as plain files. | Run ContextIndex as the owner, or for trusted repositories set `CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true`. |
| `Git ref '<ref>' was not found: …` | The branch, tag or commit does not exist (or Git refused the repository, see above). | Correct the ref; fetch it into the repository. |
| `'<path>' is no longer a Git working tree.` | The `.git` folder was removed or moved. | Fix the repository, or set the Git mode to <span class="ci-ui" data-key="GitModeNone">File system only</span>. |
| `Cloning the remote mirror failed: …` | Wrong URL, no network, or authentication failed. ContextIndex never asks for credentials (no prompts, no SSH agent). | Use a URL without embedded credentials, configure an SSH key with `ContextIndex:Git:SshCommand` (for example `ssh -i /keys/deploy -o IdentitiesOnly=yes -o BatchMode=yes`), and allow the host. |
| `Fetching the remote mirror failed; indexing the last fetched state: …` (warning) | The remote was not reachable this time. | The last fetched state is indexed; fix the network or credentials. |
| `git … exceeded <n> s.` | Git took longer than 5 minutes (listing) or 30 minutes (clone or fetch). | Check the repository and the network; very large repositories may need a first clone by hand. |
| `Skipped: the project mixes worktrees or branches of one Git repository, which this server blocks.` | Two folders are different worktrees or branches of the same repository, and the setting <span class="ci-ui" data-key="WorktreeMixingPolicy">Mixing worktrees/branches of one repository in a project</span> blocks it (default in Central mode). | Put each worktree in its own project, index the other branch as a snapshot (Git mode <span class="ci-ui" data-key="GitModeRef">Branch / tag / commit</span>), or disable one folder. |

## Files that are missing from the index {#files-that-are-missing-from-the-index}

Most exclusions are intentional and silent. Check them in this order:

| Reason | Details | What to change |
|---|---|---|
| The extension is not included | Documentation folders: `.md .markdown .txt .html .htm .mmd .mermaid .svg` and `.sql`. Code folders: the code and configuration extensions of the supported languages plus `.md .markdown .txt`. `.xml`, `.pdf`, `.docx`, `.rst` and `.adoc` are not included by default. A folder's own <span class="ci-ui" data-key="IncludeExtensions">Include extensions</span> list replaces the defaults completely. | Administration → Settings: <span class="ci-ui" data-key="DocumentationExtensions">Documentation file extensions</span>, <span class="ci-ui" data-key="CodeExtensions">Code file extensions</span>; or the folder's list; or the folder kind <span class="ci-ui" data-key="KindMixed">Mixed</span>. |
| An exclude pattern matches | The <span class="ci-ui" data-key="GlobalExcludePatterns">Global exclude patterns</span> exclude `.git/ .vs/ .idea/ .vscode/ bin/ obj/ node_modules/ build/ dist/ out/ target/ coverage/ vendor/ .venv/ __pycache__/` and more, plus generated and lock files (`*.min.js`, `*.g.cs`, `*.Designer.cs`, `*.lock`, `package-lock.json`, `go.sum`, …). | Remove the pattern under Settings, or check the folder's <span class="ci-ui" data-key="ExcludePatterns">Exclude patterns</span>. |
| `.gitignore` | With <span class="ci-ui" data-key="RespectGitIgnore">Respect .gitignore</span> (default on), files ignored by Git are not indexed. Tracked files are indexed even when they match `.gitignore`. | Switch it off for the folder if you need ignored files. |
| Too large | Files larger than the effective <span class="ci-ui" data-key="MaxFileSizeKb">Maximum file size (KB)</span> (the folder's, else the project's, else the server default of 256 MB; at most 4 GB) are skipped and reported: a warning diagnostic *Skipped: … is larger than the maximum file size of …* and an entry under <span class="ci-ui" data-key="FileLimitsTitle">Skipped and limited files</span> on the run page and the project's quality tab. A file that grows past the limit is removed from the index at the next run. | <span class="ci-ui">Raise to …</span> next to the folder (one click, audited), or the limits on the project page and under Settings. See [Large files](../user-guide/large-files.md). |
| A secret file | `.env` and `.env.*` (except templates such as `.env.example`), keys and certificates (`.pem`, `.key`, `.pfx`, `.p12`, …), credential files (`credentials.json`, `.npmrc`, `.pypirc`, `nuget.config`, `kubeconfig`, …), anything under `.ssh/ .gnupg/ .aws/ .azure/ .kube/ .m2/`, and configuration files with *secret* in the name are **never** indexed. | Not configurable, by design. |
| Binary or generated | *Skipped binary file.* (a NUL byte or many control characters at the start) and *Skipped generated file.* (markers such as `<auto-generated`, `@generated`, `Code generated by`, `DO NOT EDIT`) are info diagnostics, listed with their reason under <span class="ci-ui" data-key="FileLimitsTitle">Skipped and limited files</span>. The type is detected by content, never by size. | Not configurable. |
| A symbolic link | Links and reparse points inside a folder are not followed. Git submodules are skipped. | Register the link target or the submodule as a folder of its own. |
| Not yet indexed | The schedule is <span class="ci-ui" data-key="IndexingModeManual">Manual</span>, or the next interval has not come. | <span class="ci-ui" data-key="IndexNow">Index now</span>. |

Text files that are not valid UTF-8 are read as Windows-1252 and listed with the reason *Encoding*. Too many or invalid patterns are reported as
`Invalid pattern '<pattern>': <reason>`.

## Semantic search finds nothing new {#semantic-search-finds-nothing-new}

Embeddings are computed after the files are indexed. Problems there never fail the run; keyword search works, and the chunks stay
*pending*:

| Message (diagnostic or notification) | Cause | Solution |
|---|---|---|
| `Semantic search is disabled for this project (no embedding profile).` | The project has no embedding profile. | Choose a profile for the project. |
| `Embedding model unavailable: Model files for '<model>' are not installed. …` | The model was never downloaded, or was deleted. | Download it under AI → Models & Embeddings, or `contextindex models download <model>`. The projects are indexed again automatically after the download. |
| `Embedding failed: …` | The model failed on a batch (for example out of memory). | Read the message; reduce other load; index again. |
| `<endpoint> is not reachable or the model '<model>' is not available: …` | An external embedding server (Ollama or OpenAI-compatible) is down. | Start it, or change the profile. |
| <span class="ci-ui">Embedding model '…' unavailable</span>: *Semantic search falls back to keyword search and new chunks are not embedded.* | The same, as a notification. | As above. |

Changing a project's model or profile re-embeds the whole project at its next run (<span class="ci-ui" data-key="EmbeddingProfileHint">Changing the model re-embeds the
project on the next indexing run.</span>); vectors of different models are never mixed.

## Stays queued {#stays-queued}

| Cause | How to recognize it | Solution |
|---|---|---|
| Another process indexes the project | The CLI (`contextindex index`) or another web host with the same data directory holds the project's lock. The run waits and retries every 15 s (log: `Project … is being indexed by another process; run … waits`). | Wait for the other process, or stop it. |
| Too many runs at once | Only a limited number of projects are indexed in parallel (`ContextIndex:Monitoring:Budgets:MaxConcurrentIndexingRuns`). | Wait, or raise the limit. |
| The `locks` folder is not writable | The run waits forever, like a lock held by another process. | Give the account write access to `<data>/locks`. |

The lock is a file per project in `<data>/locks`. The operating system releases it when a process ends, so a crashed process never
leaves a stale lock.

## A run takes very long or seems to hang {#a-run-takes-very-long-or-seems-to-hang}

There is no time limit for a whole run, but its parts are bounded: an analyzer stops after 60 s per file
(`Analyzer '<id>' timed out after 60 s.`) and is paused for the run after 25 failures in a row
(`Analyzer '<id>' is disabled for this run after repeated failures.`, shown as <span class="ci-ui" data-key="CircuitOpen">Paused (repeated failures)</span>);
Git commands stop after 5 or 30 minutes.

- **The first run of a large repository** takes minutes (measured: about 3 minutes for 5,500 files without embeddings) plus the
  embeddings. Later runs read only changes.
- **The CPU limit**: indexing uses at most the <span class="ci-ui" data-key="IndexingMaxCpuPercent">Indexing CPU limit</span> (default 50 % of the processor threads,
  Administration → Settings). Raise it for faster indexing on a machine you do not work on.
- **Large C# solutions**: very large C# code is analyzed syntax-only (`C# corpus too large for semantic analysis …`), which is faster.
- **Cancel** a run with <span class="ci-ui" data-key="CancelRun">Cancel run</span> in the run history; it stops at the next file.

## Relations to a linked project are missing {#linked-project-relations}

An analyzer plugin can create relations into a linked project. When it cannot, the run's diagnostics say why
([dropped relations](../developer-guide/analyzers#dropped-relations)):

| Diagnostic | Cause | Solution |
|---|---|---|
| <span class="ci-msg" data-key="Svc_RelationTargetProjectRejected">Relation skipped because target project '…' is invalid or is not directly linked to the emitting project.</span> | The analyzer named a project that is not linked to this one. | Link the project, or correct the analyzer. |
| <span class="ci-msg" data-key="Svc_RelationsDroppedTargetMissing">… relation(s) were dropped: the target key does not exist in the linked project.</span> <span class="ci-msg" data-key="Svc_RelationsDroppedTargetMissingBy">… relation(s) of '…' were dropped: the target key does not exist in the linked project.</span> | The linked project does not have the key, or is not indexed yet. | Index the linked project, then this one again. |

## Databases {#databases}

| Message | Cause | Solution |
|---|---|---|
| `SqliteException: SQLite Error 13: 'database or disk is full'.` | The drive of the data directory is full. | Free space (old backups in `<data>/backups` are never deleted automatically). |
| `SQLite Error 5: 'database is locked'.` | Another program holds the database file (backup tool, virus scanner, sync client). | Exclude the data directory from such programs. |
| `The PostgreSQL knowledge database of project '<id>' is unavailable. It was not replaced by another database; check the database server and the connection profile.` | The PostgreSQL server is not reachable, or the saved connection is wrong. | [PostgreSQL connection checks fail](./postgresql-connection). |
| `The PostgreSQL database of project '<id>' cannot be opened: no PostgreSQL connection profile is configured.` | The connection under Database connections was removed. | Save it again. |
| `Too many PostgreSQL project databases are in use at the same time; try again shortly (ContextIndex:Storage:PostgresMaxOpenDatabases).` | All database slots were busy for a minute. | Retry; raise the limit within the [connection budget](../installation/postgresql#the-connection-budget). |
| `The knowledge database <db> has schema version <n>, written by a newer ContextIndex version; …` | The project database was upgraded by a newer version. | Use the newer version again, or restore the backup. |
| `… needs an upgrade to version <n>. This process does not upgrade databases: start the web host or run 'contextindex migrate'.` | The CLI found an old project database. | Start the web host once, or `contextindex migrate`. |

## The CLI: `contextindex index` {#the-cli-contextindex-index}

| Output | Exit code | Meaning |
|---|---|---|
| `Indexing <id>...` then `<id>: Succeeded — …` | 0 | Done (`CompletedWithErrors` also exits 0). |
| `<id>: the project is being indexed by another process (e.g. the ContextIndex web host); try again later.` | 1 | The web host indexes the project right now; the other projects continue. |
| `<id>: Failed — …` or `Cancelled` | 1 | See the message. |
| `error: No projects to index. Create one with 'contextindex projects add'.` | 2 | No (enabled) project in this data directory: check `--data` / `ContextIndex__DataDirectory`. |
| `error: …` | 2 | A configuration or database error, for example an old schema (run `contextindex migrate`). |

Runs of the CLI appear in the run history of the web interface, but without live progress. When the web host starts while a CLI run is
still going, it marks that run as Interrupted.

## Watch mode does not react {#watch-mode-does-not-react}

- Only folders with the Git mode Auto, Working tree or File system only are watched; **Git refs and remote mirrors are never watched**
  (they follow the interval).
- Changes under `.git/` and files with extensions that are not included are ignored.
- A folder that cannot be watched is shown on the project page and raises a notification, see [below](#watch-failed).
- Network drives and Docker bind mounts on Windows and macOS may not deliver change events. Use the Interval mode there.

### Watching for changes failed {#watch-failed}

A folder of a project in watch mode that cannot be watched, or whose watcher stops with an error, no longer goes unnoticed (earlier
versions only wrote it to the log, and changes silently stopped being indexed):

- The **project page** shows the warning <span class="ci-ui" data-key="WatchProblemTitle">Changes are not watched.</span> with the reason, for example
  <span class="ci-msg">The folder '…' cannot be watched for changes: the operating system's limit of file watches is reached (Linux: raise
  fs.inotify.max_user_watches and fs.inotify.max_user_instances). Until it is watched, changes are indexed by manual runs.</span>, or
  <span class="ci-msg">The folder '…' cannot be watched for changes: …</span> and <span class="ci-msg">Watching the folder '…' for
  changes stopped: …</span> with the error of the operating system.
- The **notification** <span class="ci-ui">Watching … for changes failed</span> (type `indexing.watch_failed`, warning, to the readers of
  the project): <span class="ci-ui">… The project is in watch mode: start indexing manually to pick up changes until watching works
  again.</span> It is resolved by itself once the folder is watched again.
- A watcher that stopped is set up again at the next scheduler cycle, so a passing problem clears itself.

Until then, start runs by hand (<span class="ci-ui" data-key="IndexNow">Index now</span>) or switch the project to the *Interval* mode. On **Linux** the
usual cause in large repositories is the kernel's inotify limit: every watched folder needs a watch, and every watching process an
instance. Check and raise the limits (as root):

```bash
sysctl fs.inotify.max_user_watches fs.inotify.max_user_instances      # the current values
sudo sysctl -w fs.inotify.max_user_watches=524288 fs.inotify.max_user_instances=512
printf 'fs.inotify.max_user_watches=524288\nfs.inotify.max_user_instances=512\n' | sudo tee /etc/sysctl.d/90-contextindex.conf
```

The limits count per user, so the service user and other programs of the same user (IDEs, file sync tools) share them. In a container
they are the limits of the host.

## A stale index {#a-stale-index}

<span class="ci-ui">Index of … is stale</span>: no successful run for more than 72 hours (configurable) for a project that is not
Manual. The banner <span class="ci-ui">… may be stale</span> means the sources changed after the last successful index. Look at the
last runs of the project for the reason.

## Related pages {#related-pages}

- [Indexing jobs](../user-guide/indexing-jobs)
- [Projects](../user-guide/projects)
- [Settings](../administration/settings)
- [The GPU is not used](./gpu-not-used), [PostgreSQL connection checks fail](./postgresql-connection)
