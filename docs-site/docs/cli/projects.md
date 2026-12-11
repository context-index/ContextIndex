---
title: "contextindex projects"
description: "Create, show, update and remove projects from the command line: the folder specification and its kind detection, folders, links, schedules, validation messages and examples."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

`contextindex projects` manages projects without the web app: for scripted setups, containers and servers without a browser. It
has every setting of the project pages: name, description, schedule, enabled state, folders with their file rules, links, the embedding
model and the project database. Locally it works on the data directory (a running web app is told about the change at once); with
`--server` it uses the HTTP API ([Remote mode](./remote-mode.md)).

```text
contextindex projects list | show <id> | stats <id>
contextindex projects add <id> [--name <name>] [--description <text>] [--schedule Manual|Interval|Watch|Inherit] [--interval-minutes <n>]
                         [--folder <spec> ...] [--storage sqlite|postgresql|shared] [--embedding-model <id>] [--index]
contextindex projects update <id> [--name …] [--description …] [--schedule …] [--interval-minutes …] [--enabled true|false]
                         [--embedding-profile <id>|default] [--embedding-model <id>]
contextindex projects enable <id> | disable <id> | remove <id>
contextindex projects folders list|add|update|remove …    contextindex projects links list|add|remove …
contextindex projects git <id> | structure <id>            contextindex projects embedding … | storage …   (remote)
```

`contextindex projects` without a sub-command is `projects list`. Every sub-command with its options:
[command reference](./reference.mdx#projects).

## projects list {#projects-list}

Prints every project with its folders:

```text
shop  Shop system  (enabled, Inherit)
    - docs: /srv/sources/shop-system [Mixed, git Auto]
    - mirror:  [Mixed, git RemoteMirror main, remote https://git.example.org/platform.git]
```

Line 1: id, name, `enabled` or `disabled`, and the schedule (`Inherit`, `Manual`, `Interval` or `Watch`). Each folder: name, path,
kind (`Documentation`, `Code`, `Mixed`), Git mode (`Auto`, `WorkingTree`, `Ref`, `RemoteMirror`, `None`), the ref when one is set
and, for a remote mirror, its remote URL. No projects: no output, exit code `0`.

## projects add {#projects-add}

Creates a project in the default project storage of the installation (*Administration → Database*).

| Argument / option | Default | Effect |
|---|---|---|
| `<id>` | required | The project id: 1–63 lowercase letters, digits, `-` or `_`, starting with a letter or digit. Capitals are converted to lowercase (`Shop` becomes `shop`). It cannot be changed later. |
| `--name <name>` | the id | The display name, 1–120 characters. |
| `--schedule <mode>` | `Inherit` | `Inherit` (the default schedule of the settings), `Manual`, `Interval` or `Watch`. Not case-sensitive; an unknown value becomes `Inherit` without a message. With `Interval`, the interval is the default interval of the settings; change it in the web app. |
| `--folder <spec>` | none | A source folder; repeat the option for more folders (at most 64). A project without folders can be created and completed in the web app. |

### The folder specification {#the-folder-specification}

```text
name=path[;kind=documentation|code|mixed][;ref=branch][;remote=url][;scope=local|approved][;git=mode]
```

| Part | Default | Meaning |
|---|---|---|
| `name=path` | required, first | The folder name (1–63 lowercase letters, digits, `-` or `_`, unique in the project; capitals are converted to lowercase) and its **absolute** path as seen by this machine (or by the container). For a remote mirror leave the path empty: `mirror=`. |
| `kind=` | from the files, see below | `documentation`, `code` or `mixed`. |
| `ref=` | – | A branch, tag or commit: index that ref from Git objects (Git mode `Ref`), never the working tree. |
| `remote=` | – | A remote repository URL (`https://`, `ssh://` or `git@host:path`, without credentials): ContextIndex keeps a private mirror in the data directory and indexes the ref (Git mode `RemoteMirror`). Requires a `ref=` (before or after it). |
| `scope=` | `local` | `local` or `approved`. Approved sources are what agents get with `approvedOnly=true`. |
| `git=` | derived, see below | The Git mode explicitly: `Auto`, `WorkingTree`, `Ref`, `RemoteMirror` or `None` (plain file system even inside a repository). |

Parts are separated by `;`, spaces around them are trimmed, and the values are not case-sensitive (except names, paths, refs and
URLs). `name=path` comes first; **the other parts may come in any order**, each at most once. The Git mode follows from the parts, not
from their order:

1. `git=` when it is given;
2. otherwise `RemoteMirror` when there is a `remote=`;
3. otherwise `Ref` when there is a `ref=`;
4. otherwise `Auto`.

So `ref=main;remote=<url>` and `remote=<url>;ref=main` are the same remote mirror. (Earlier versions applied the parts from left to
right, and the last of `ref=` and `remote=` decided the mode.) Include and exclude patterns, the maximum file size and `.gitignore`
handling keep their defaults; change them in the web app.

On success: <span class="ci-msg">Project '&lt;id&gt;' created with &lt;n&gt; folder(s).</span> The project is not indexed yet: run
[`contextindex index <id>`](./index-command.md), or let its schedule do it in the web app.

### The folder kind {#the-folder-kind}

The kind decides which files are indexed: a documentation folder indexes the documentation extensions (and `.sql`), a code folder the
code extensions (and README files), a mixed folder both. Without `kind=`, the CLI looks at the folder (up to 5,000 files, skipping
hidden folders, `node_modules`, `bin`, `obj`, `build` and similar) and chooses:

| Found | Kind |
|---|---|
| Mostly code files (documentation files below 20 %) | `code` |
| Mostly documentation files (code files below 20 %) | `documentation` |
| A real share of both, or neither | `mixed` |
| A remote mirror (`remote=`) | `mixed` |

It says what it chose on standard error, for example <span class="ci-msg">note: Folder 'src': kind=code (412 code files, 9
documentation files; add ;kind=... to choose).</span> A folder that cannot be read on this machine (for example a server path in remote
mode) needs `kind=`: <span class="ci-msg">error: Folder 'docs': '/srv/docs' cannot be read here to choose its kind; add ;kind=code,
;kind=documentation or ;kind=mixed.</span>

### Validation messages {#validation-messages}

Validation errors start with <span class="ci-msg">error: Validation failed:</span> followed by `field: message` pairs, separated by
`;`. Exit code `2`.

| Message | Cause |
|---|---|
| <span class="ci-msg">Id: Use 1-63 lowercase letters, digits, '-' or '_' (starting with a letter or digit).</span> | The id has spaces or other characters, starts with `-` or `_`, or is too long. |
| <span class="ci-msg">Id: A project with id '&lt;id&gt;' already exists.</span> | The id is taken. |
| <span class="ci-msg">Name: A name of 1-120 characters is required.</span> | `--name` is empty or too long. |
| <span class="ci-msg">Folders: A project can have at most 64 source folders.</span> | Too many `--folder` options. |
| <span class="ci-msg">Folders: Folder name '&lt;name&gt;' is used twice.</span> | Two folders with one name. |
| <span class="ci-msg">Folders: The folder '&lt;path&gt;' is configured more than once with the same mode.</span> | The same path twice with the same Git mode and ref. |
| <span class="ci-msg">Folders[&lt;name&gt;].Name: Use 1-63 lowercase letters, digits, '-' or '_'.</span> | Invalid folder name. |
| <span class="ci-msg">Folders[&lt;name&gt;].Path: The path must be absolute (as seen by the server).</span> | A relative path such as `./docs`. |
| <span class="ci-msg">Folders[&lt;name&gt;].Path: The folder does not exist or is not accessible to the server.</span> | Wrong path, or no permission for the user running the CLI. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: A branch, tag or commit is required when indexing a Git ref.</span> | `git=Ref` without `ref=`. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: A branch, tag or commit is required for remote mirrors.</span> | `remote=` without `ref=`. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: The Git ref contains unsupported characters.</span> | A ref that starts with `-`, contains `..` or another unsafe form. |
| <span class="ci-msg">Folders[&lt;name&gt;].RemoteUrl: A remote repository URL (https://host/path, ssh://host/path or git@host:path) without embedded credentials is required.</span> | An unsupported URL, or one with a password in it. |

Other errors:

| Message | Cause |
|---|---|
| <span class="ci-msg">error: Missing project id. Usage: contextindex projects add &lt;id&gt; [--name &lt;text&gt;] …</span> | No id. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;' must start with name=path (name=path[;kind=documentation\|code\|mixed][;ref=branch][;remote=url][;scope=local\|approved][;git=mode]).</span> | The first part of a `--folder` value has no `=` or no name. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;part&gt;' must look like key=value (…).</span> | A later part without `=` or without a value (earlier versions crashed here). |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;key&gt;=' is given twice.</span> | A part appears twice. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': unknown part '&lt;key&gt;='. Use kind=, ref=, remote=, scope= or git= (…).</span> | A misspelled part. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;value&gt;' is not a valid kind= value. Use one of: documentation, code, mixed.</span> | An unknown `kind=` value; the same for `scope=` (`local, approved`) and `git=` (`Auto, WorkingTree, Ref, RemoteMirror, None`). |
| A source policy message, for example <span class="ci-msg">Network (UNC) paths are only accepted under an explicitly allowed UNC root. …</span> | The path is outside the allowed source roots (`ContextIndex__AllowedSourceRoots__*`), is a device path, a broken link or the data directory itself, or the remote host is not allowed (`ContextIndex__Git__AllowedRemoteHosts__*`). The message names the configuration entry that would allow it. See [Security hardening](../administration/security-hardening.md). |

## projects remove {#projects-remove}

```text
contextindex projects remove <id>
```

Deletes the project and its index data, and removes it from permissions, API key scopes, project links, runs and diagnostics. Its
project database is **retired**, not deleted: the file or PostgreSQL database is kept until an administrator removes it under
*Administration → Database connections*. **Source files and repositories are never touched.** Output:
<span class="ci-msg">Removed (index data deleted; source files untouched).</span> Like the web UI it asks first
(<span class="ci-msg">Delete project '&lt;id&gt;' and its index data (the source files stay)? [y/N]</span>); scripts without a terminal
add `--yes`. The deletion is recorded in the audit log.

| Message | Cause |
|---|---|
| <span class="ci-msg">error: Missing project id. Usage: contextindex projects remove &lt;id&gt;</span> | No id. |
| <span class="ci-msg">error: Delete project '&lt;id&gt;' and its index data (the source files stay)? Repeat with --yes to confirm (no terminal to ask on).</span> | No terminal and no `--yes`. |
| <span class="ci-msg">error: Project '&lt;id&gt;' was not found.</span> | Wrong id. |

## Examples {#examples}

bash:

```bash
contextindex projects add shop --name "Shop system" \
  --folder "docs=/srv/sources/shop/docs;kind=documentation" \
  --folder "api=/srv/sources/shop/src;kind=code;ref=main;scope=approved"
contextindex projects add platform --schedule Interval \
  --folder "mirror=;kind=mixed;ref=main;remote=https://git.example.org/platform.git"
contextindex projects list
contextindex projects update shop --description "Shop system: docs and API" --schedule Watch
contextindex projects folders update shop api --exclude "**/generated/**"
contextindex projects remove shop --yes
```

PowerShell (backtick for line breaks):

```powershell
contextindex projects add shop --name "Shop system" `
  --folder "docs=C:\Sources\shop\docs;kind=documentation" `
  --folder "api=C:\Sources\shop\src;kind=code;ref=main;scope=approved"
```

Docker (paths as mounted in the container):

```bash
docker compose exec contextindex contextindex projects add shop --folder "docs=/sources/shop;kind=mixed"
```

## Related pages {#related-pages}

- [Projects](../user-guide/projects.mdx) in the user guide: every project setting.
- [contextindex index](./index-command.md).
- [CLI reference](./index.md): configuration and exit codes.
