---
title: "contextindex index"
description: "Index projects from the command line: incremental and full runs, the lock shared with the web app, the summary line and exit codes."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex index` indexes projects **in this process**, with the same indexing pipeline as the web app: it reads the source
folders, analyzes changed files, links the knowledge graph and embeds new text when the embedding model is installed. It is meant
for scripts, CI jobs, headless servers and large first runs outside the web app.

```text
contextindex index [project ...] [--full] [--data <data-directory>]
```

| Argument / option | Default | Effect |
|---|---|---|
| `project ...` | all **enabled** projects | Project ids to index, one after the other, in the given order. A named project is indexed even when it is disabled. |
| `--full` | off (incremental) | A full rebuild: every file is analyzed again, not only the changed ones. |

## What a run does {#what-a-run-does}

For each project:

1. It takes the project's **indexing lock** (a file in `<data>/locks`). If another process holds it, for example the web app, the
   project is skipped with <span class="ci-msg">&lt;project&gt;: the project is being indexed by another process (e.g. the
   ContextIndex web host); try again later.</span>
2. It records an indexing run with the trigger **CLI** and the requester `cli`. The run appears in the web app under the project's
   indexing history like any other run.
3. It prints `Indexing <project>...`, runs the pipeline and prints the **summary line**:

   ```text
   shop: Succeeded — 4 added, 0 changed, 0 renamed, 0 deleted, 0 unchanged, 0 failed; 6 unresolved relations; 0 chunks embedded, 17 pending
   ```

   The status is `Succeeded`, `CompletedWithErrors`, `Failed` or `Cancelled`; after it comes the run's summary, or its error.

**Incremental** runs (the default) use content hashes and Git blob ids: unchanged files are skipped, renamed and deleted files are
recognized, and unchanged text is never embedded again. A second run without changes therefore reports only `unchanged` files. Use
`--full` after changing analyzer-related settings or when you want a clean rebuild of a project.

**Embeddings:** the run embeds the new chunks with the project's embedding model when that model is installed in the data directory.
Otherwise the chunks stay pending (`… chunks embedded, N pending`) and keyword search works already; install the model with
[`contextindex models download`](./models.md) and index again.

The schedule of a project (*Manual*, *Interval*, *Watch*) does not matter here: the CLI indexes when you call it.

## Cancelling {#cancelling}

**Ctrl+C** cancels the current project cleanly: the run is recorded as `Cancelled`, the next run continues incrementally. The
remaining projects of the same call are still started; press Ctrl+C again for each, or stop the process.

## Exit codes {#exit-codes}

| Code | When |
|---|---|
| `0` | Every project ended `Succeeded` or `CompletedWithErrors` (per-file problems are recorded as diagnostics of the run). |
| `1` | At least one project ended `Failed` or `Cancelled`, or was skipped because another process indexed it. The other projects still ran. |
| `2` | <span class="ci-msg">error: No projects to index. Create one with 'contextindex projects add'.</span>: no project is enabled and no id was given. Also every [general error](./index.md#exit-codes), for example an outdated schema. |

## Messages {#messages}

| Output | Cause | Solution |
|---|---|---|
| <span class="ci-msg">&lt;project&gt;: the project is being indexed by another process (e.g. the ContextIndex web host); try again later.</span> | The web app (or a second CLI) indexes this project right now. | Wait and run again, or watch the run in the web app. |
| <span class="ci-msg">nope: Failed — Project 'nope' no longer exists.</span> (with a `fail:` log entry) | The project id is wrong. | `contextindex projects list` shows the ids. |
| <span class="ci-msg">Failed — Skipped: the project mixes worktrees or branches of one Git repository, which this server blocks.</span> | The project's folders combine worktrees or branches of one repository, which the server's policy forbids. | Change the folders in the web app (*Projects → Edit*). |
| A diagnostic <span class="ci-msg">The project has no enabled source folders.</span> in the run | All folders of the project are disabled. | Enable a folder in the web app. |

The details of a run (per-file diagnostics, timings) are in the web app under the project and in [Indexing jobs](../user-guide/indexing-jobs.mdx).
For slow or failing runs see [Indexing problems](../troubleshooting/indexing-problems.md).

## Examples {#examples}

```bash
contextindex index                      # all enabled projects, incremental
contextindex index shop billing         # two projects
contextindex index shop --full          # full rebuild of one project
```

A nightly job that fails when indexing fails (bash):

```bash
contextindex index --data /srv/contextindex || echo "indexing failed" >&2
```

PowerShell:

```powershell
contextindex index --data C:\ContextIndex
if ($LASTEXITCODE -ne 0) { Write-Error "indexing failed" }
```

:::tip[Large first runs]

The first run of a large repository is CPU-bound. Running it with the CLI keeps the web app responsive and gives a plain log; add
`Logging__LogLevel__ContextIndex=Information` to see the timing of each phase. Prefer a Release build over a debug session.

:::

## Related pages {#related-pages}

- [contextindex projects](./projects.md): create the projects to index.
- [contextindex models](./models.md): the embedding model for semantic search.
- [Indexing jobs](../user-guide/indexing-jobs.mdx) and [Projects](../user-guide/projects.mdx) in the user guide.
- [CLI reference](./index.md): configuration, data directory, exit codes.
