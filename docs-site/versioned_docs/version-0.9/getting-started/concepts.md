---
title: "Concepts and glossary"
description: "Projects, source folders, indexing runs, chunks, embeddings, entities, relationships and their certainty, management and knowledge databases, Local and Central mode, MCP: what each term means in ContextIndex."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

This page explains the words used everywhere in ContextIndex and in this documentation. Read the first section once; use the
[glossary](#glossary) to look a term up later.

## The big picture {#the-big-picture}

```text
Project "orders"
├── Source folder "api"     (code, Git working tree)     ─┐
├── Source folder "docs"    (documentation)               ├─ indexing run ─► knowledge database of "orders"
└── Source folder "db"      (code: SQL)                  ─┘                  ├── documents and chunks
                                                                            ├── embeddings (vectors)
Project link: "orders" depends on "billing"                                 └── entities and relationships

Management database: users, roles, permissions, projects, folders, settings, indexing runs, audit
```

1. A **project** groups the sources that belong together, for example an application with its code, its database scripts and its
   documentation.
2. Each project has one or more **source folders**: folders on the server or Git repositories. They are only read.
3. An **indexing run** reads the folders, splits every file into **chunks**, computes an **embedding** for each chunk and extracts
   **entities** (classes, tables, endpoints, …) and the **relationships** between them.
4. All of this is stored in the project's own **knowledge database**. Users, settings and the list of projects are in the
   **management database**.
5. **Search**, the **knowledge graph**, **impact analysis**, the **AI chat** and the **MCP tools** read the knowledge databases of the
   projects you may read.

## Projects and sources {#projects-and-sources}

**Project.** The unit of indexing, permissions and search. It has an id (lower-case letters, digits, `-` and `_`; it cannot be changed
later), a name, a description, an indexing schedule, an embedding profile and a knowledge database. Users are granted access per
project.

**Source folder.** A folder that belongs to a project, entered as an **absolute path as seen by the server** (on a team server, a
path on the server, not on your computer). Each folder has a **folder name** (a short slug used in paths, for example `docs`), a
**kind** and its own file rules:

| Kind | What is indexed by default |
|---|---|
| <span class="ci-ui" data-key="Documentation">Documentation</span> | Markdown, text, HTML, Mermaid and SVG files, and SQL scripts |
| <span class="ci-ui" data-key="Code">Code</span> | Source code and configuration files of the supported languages, plus Markdown and text files, and well-known file names such as `Dockerfile` or `Makefile` |
| <span class="ci-ui" data-key="KindMixed">Mixed</span> | Both |

The file types can be changed per folder (<span class="ci-ui" data-key="IncludeExtensions">Include extensions</span>, <span class="ci-ui" data-key="ExcludePatterns">Exclude
patterns</span>, <span class="ci-ui" data-key="MaxFileSizeKb">Maximum file size (KB)</span>, <span class="ci-ui" data-key="RespectGitIgnore">Respect .gitignore</span>) and globally under
Administration → Settings. Secret files (`.env`, keys, certificates, credential files) are never indexed. Files up to 256 MB are indexed by
default (projects and folders can raise it to 4 GB); files above 16 MB are read as a stream, see [Large files](../user-guide/large-files.md).

**Git mode.** How a folder that is a Git repository is read:

| Mode | Meaning |
|---|---|
| <span class="ci-ui" data-key="GitModeAuto">Auto</span> | Working tree via Git when the folder is a repository. |
| <span class="ci-ui" data-key="GitModeWorkingTree">Working tree</span> | Includes uncommitted local changes (flagged as such). |
| <span class="ci-ui" data-key="GitModeRef">Branch / tag / commit</span> | Committed content of a ref; the working tree is never touched. |
| <span class="ci-ui" data-key="GitModeRemoteMirror">Remote mirror</span> | Private bare mirror of a remote repository in the data directory. |
| <span class="ci-ui" data-key="GitModeNone">File system only</span> | Plain file enumeration, even inside a repository. |

**Scope** (<span class="ci-ui" data-key="ScopeLocal">local</span> or <span class="ci-ui" data-key="ScopeApproved">approved</span>): approved content is the central, reviewed
knowledge, for example the main branch of a repository. Searches and MCP tools can be limited to approved content.

**Project link.** A documented dependency between two projects (<span class="ci-ui" data-key="LinkDependsOn">Depends on</span>, <span class="ci-ui" data-key="LinkRelated">Related</span>,
<span class="ci-ui" data-key="LinkSharesDatabase">Shares database</span>). Links enable cross-project search and resolve references between applications, for
example a client calling a backend.

**Sub-project.** A project found in a build manifest inside a source folder: a .NET project of a solution, an npm workspace package, a
Go module, a Maven module and so on. Sub-projects are recognized by indexing; they are not configured. A source folder is not a
sub-project.

## Indexing {#indexing}

**Indexing run.** One pass over a project's folders. It finds new, changed, renamed and deleted files, reads and analyzes the changed
ones, links the relationships and computes the missing embeddings. Its status is <span class="ci-ui" data-key="JobQueued">Queued</span>,
<span class="ci-ui" data-key="DeletionRunning">Running</span>, <span class="ci-ui" data-key="RunStatus_Succeeded">Succeeded</span>, <span class="ci-ui" data-key="RunStatus_CompletedWithErrors">Completed with errors</span> (searchable,
but some files or folders failed), <span class="ci-ui" data-key="AccelerationState_failed">Failed</span>, <span class="ci-ui" data-key="CloudDownloadStatus_cancelled">Cancelled</span> or
<span class="ci-ui" data-key="ChatStatusInterrupted">Interrupted</span> (the application stopped during the run).

**Incremental indexing.** Only files whose content changed are read and analyzed again (content hashes, Git blob ids, rename
detection). <span class="ci-ui" data-key="FullRebuild">Full rebuild</span> re-reads, re-analyzes and re-embeds every file.

**Indexing mode** (schedule):

| Mode | When a run starts |
|---|---|
| <span class="ci-ui" data-key="IndexingModeManual">Manual</span> | Only when started by a user or the API. |
| <span class="ci-ui" data-key="IndexingModeInterval">Interval</span> | Re-indexes changed files periodically (out of the box every 30 minutes). |
| <span class="ci-ui" data-key="IndexingModeWatch">Watch</span> | Watches the folders and re-indexes shortly after changes. |
| <span class="ci-ui" data-key="EmbeddingChoiceDefaultProfile">System default</span> | Uses the default from the administration settings. |

Runs also start when the application starts (<span class="ci-ui" data-key="IndexOnStartup">Index on startup</span>), when a project's configuration is saved,
and after an embedding model was downloaded.

**Diagnostic.** A message of an indexing run about one file, folder or stage, with a severity (info, warning, error). Shown under
Monitoring → Indexing Jobs.

**Analyzer.** The part that understands one kind of file: Roslyn for C#, a T-SQL and DDL parser for SQL, a Dart parser, Markdown,
Mermaid and HTML/SVG diagram parsers, a structural analyzer for 25+ further languages and a key-path-aware analyzer for configuration
files. Plugins can add analyzers.

## Documents, chunks and embeddings {#documents-chunks-and-embeddings}

**Document.** One indexed file in one folder (and, for Git refs, one branch).

**Chunk.** A section of a document that is searched and cited on its own: a Markdown section, a declaration of a class or method, a
key path of a configuration file. Every chunk keeps its line numbers, so every result can be cited as `file:line`.

**Embedding.** A vector of numbers (for example 384 of them) that describes the meaning of a chunk. Two texts with similar meaning have
similar vectors, which is what semantic search uses. Embeddings are computed locally by an **embedding model**.

**Embedding model.** A small neural network that turns text into vectors. The default is **multilingual-e5-small** (about 135 MB,
fast on the CPU); larger models in the catalog give better quality. Models are downloaded under AI → Models & Embeddings.

**Embedding profile.** Which model (or which local embedding server) a project uses. Vectors of different models are never mixed:
changing a project's model re-embeds the project at its next indexing run. Unchanged text is never embedded twice.

**Pending embeddings.** Chunks that are indexed but have no vector yet (the model is missing, or embedding is still running). Keyword
search finds them; semantic search does not, until they are embedded.

**Search modes.**

| Mode | How it finds results |
|---|---|
| Keyword | Words and identifiers in the text (BM25 ranking). Finds exact names. |
| Semantic | Vectors close to the vector of your question. Finds text with the same meaning in other words or another language. |
| Hybrid (default) | Both, merged into one ranking (reciprocal-rank fusion). |

## Entities, relationships and evidence {#entities-relationships-and-evidence}

**Entity.** Something the analyzers recognized: an application, a service, a feature, a class, a method, an endpoint, a table, a
column, a key, an index, a trigger, a procedure, a file. Entities have a key such as `table:sales.orders`.

**Relationship.** A directed connection between two entities: a call, an inheritance, an import, a reference, a foreign key, a
trigger on a table, a documentation link. Every relationship carries its **evidence** (the file and lines it was found in) and a
**certainty**:

| Certainty | Meaning | Shown by default |
|---|---|---|
| **verified** | Proven by a parser or compiler from a source artifact (a DDL constraint, a resolved C# symbol). | yes |
| **documented** | Stated explicitly in documentation (structured tables, diagrams, front matter, links). | yes |
| **inferred** | Derived heuristically (name matches, text mentions): a *possible* relationship only. | no, only on request |
| **unknown** | The target or the nature could not be determined (unresolved or ambiguous reference). | as unresolved references |

**Knowledge graph.** All entities and relationships of the projects you may read, across projects through project links.

**Impact analysis.** Follows the relationships from an entity, downstream or upstream, to show what may be affected by changing it,
grouped by kind, with the paths, cycles and a completeness note.

## Databases and storage {#databases-and-storage}

**Management database.** One per installation. It holds users, roles, permissions, API keys, OAuth clients, settings, the projects and
their folders, indexing runs, notifications, monitoring and the audit log. SQLite (`contextindex.db` in the data directory) or a
PostgreSQL database. It is chosen in the [first-run setup](./first-run-setup).

**Knowledge database** (project database). One per project. It holds the project's documents, chunks, vectors, entities and
relationships. SQLite files in the data directory (`projects/<project-id>-<hash>.db`) or PostgreSQL databases on the configured server
(`ci_<project-id>_<hash>`). Each project can use a different provider; search works across them.

**Shared database.** A compatibility mode: the project's knowledge lives in shared tables of the management database instead of a
database of its own. Projects created before per-project databases existed use it.

**Database connection.** The one saved PostgreSQL server (Administration → Database connections) that creates and opens the
PostgreSQL project databases. It has a **provisioning user** (needs `CREATEDB`; owns the project databases and their schema) and an
optional **runtime user** (no `CREATEDB`; reads and writes).

**pgvector.** The PostgreSQL extension that stores vectors and searches them with an HNSW index. Required on PostgreSQL.

**Data directory.** The folder with everything ContextIndex stores locally: the SQLite databases, `database.json` (which management
database is used), the **key ring** (`keys/`, the keys that encrypt passwords, cookies and OAuth keys), models, Git mirrors, plugins and
backups. See [The data directory](../administration/data-directory).

## Deployment {#deployment}

**Local mode** (the default). A personal installation: the web host listens only on `127.0.0.1:5184`, accepts only the host names
`localhost`, `127.0.0.1` and `[::1]`, and any local folder can be indexed.

**Central mode.** A team server: HTTPS behind a reverse proxy (secure cookies, HSTS, forwarded headers from trusted proxies), only
folders under the configured source roots (`ContextIndex:AllowedSourceRoots`) can be indexed. See [Deployment modes](../administration/deployment-modes).

**Setup token.** A one-time code printed to the server's console and log while no user exists, valid for 30 minutes. Every first-run
setup needs it, also on the same machine, so that only someone with access to the server can create the first administrator.

**Web host and CLI.** The web host (`ContextIndex.Web`) runs the interface, the API, the remote MCP endpoint and the background
indexing. The CLI (`contextindex`) runs the same functions in a terminal and the local MCP server. Both use the same data directory; a
lock file per project makes sure only one of them indexes a project at a time.

## Users and access {#users-and-access}

**Roles.**

| Role | Meaning |
|---|---|
| <span class="ci-ui" data-key="RoleAdministrator">Administrator</span> | Full access, including users, settings and all projects. |
| <span class="ci-ui" data-key="RoleMaintainer">Maintainer</span> | Manages projects with a Manage grant; reads granted projects. |
| <span class="ci-ui" data-key="RoleReader">Reader</span> | Reads granted projects and never manages one: the role caps every grant, also Manage grants to their identity-provider groups. |

**Project permission** (grant). Read or manage access to a project (or `*` for all projects) for a user, a role or a group of the
identity provider.

**API key.** A key (`cix_…`) for the HTTP API and remote MCP, owned by a user and limited to that user's projects. Read-only unless write or administration access was chosen for the HTTP API. Revocable.

**Single sign-on (OIDC).** Sign-in with the company's identity provider through OpenID Connect, next to the local accounts.

## AI {#ai}

**MCP (Model Context Protocol).** The standard interface coding agents use to call tools. ContextIndex offers read-only built-in tools (see the [tool reference](../mcp/tools.md)),
locally over **stdio** (`contextindex mcp`, started by the agent) and remotely over **Streamable HTTP** at `/mcp` (API key or OAuth).

**AI chat.** Optional, on by default; it needs a downloaded model. Questions about your projects are answered by a local language model from the evidence that
search finds, with validated citations.

**Chat model.** A language model file in the GGUF format, downloaded from the curated catalog (Qwen3, Gemma 3, Phi-4-mini, IBM
Granite) and run by **llama.cpp** inside ContextIndex, on the CPU or on a GPU through **Vulkan**.

**Pinning.** Assigning a chat model to a device (a GPU or the CPU only) instead of the automatic placement.

## Glossary {#glossary}

| Term | Short definition | Section |
|---|---|---|
| Analyzer | Understands one kind of file and extracts chunks and entities | [Indexing](#indexing) |
| API key | `cix_…` key for the API and remote MCP, read-only by default | [Users and access](#users-and-access) |
| Approved (scope) | Reviewed, central content of a folder | [Projects and sources](#projects-and-sources) |
| Central mode | Team-server mode behind HTTPS | [Deployment](#deployment) |
| Certainty | verified, documented, inferred, unknown | [Entities, relationships and evidence](#entities-relationships-and-evidence) |
| Chunk | Searchable, citable section of a document | [Documents, chunks and embeddings](#documents-chunks-and-embeddings) |
| Data directory | Local folder with databases, keys and models | [Databases and storage](#databases-and-storage) |
| Diagnostic | Message of an indexing run | [Indexing](#indexing) |
| Document | One indexed file | [Documents, chunks and embeddings](#documents-chunks-and-embeddings) |
| Embedding | Vector describing the meaning of a chunk | [Documents, chunks and embeddings](#documents-chunks-and-embeddings) |
| Embedding profile | The model a project's vectors come from | [Documents, chunks and embeddings](#documents-chunks-and-embeddings) |
| Entity | Recognized element: class, table, endpoint, … | [Entities, relationships and evidence](#entities-relationships-and-evidence) |
| Evidence | File and lines a relationship was found in | [Entities, relationships and evidence](#entities-relationships-and-evidence) |
| Git mode | How a repository folder is read | [Projects and sources](#projects-and-sources) |
| Hybrid search | Keyword and semantic search merged | [Documents, chunks and embeddings](#documents-chunks-and-embeddings) |
| Impact analysis | What a change may affect | [Entities, relationships and evidence](#entities-relationships-and-evidence) |
| Indexing run | One pass over a project's folders | [Indexing](#indexing) |
| Key ring | Keys in `keys/` that encrypt secrets and cookies | [Databases and storage](#databases-and-storage) |
| Knowledge database | A project's own database | [Databases and storage](#databases-and-storage) |
| Local mode | Personal mode, loopback only | [Deployment](#deployment) |
| Management database | Users, settings, projects, runs | [Databases and storage](#databases-and-storage) |
| MCP | Tool interface for coding agents | [AI](#ai) |
| pgvector | PostgreSQL extension for vectors | [Databases and storage](#databases-and-storage) |
| Project | Unit of indexing, permissions and search | [Projects and sources](#projects-and-sources) |
| Project link | Documented dependency between projects | [Projects and sources](#projects-and-sources) |
| Provisioning user | PostgreSQL role with CREATEDB that owns project databases | [Databases and storage](#databases-and-storage) |
| Relationship | Directed connection between two entities | [Entities, relationships and evidence](#entities-relationships-and-evidence) |
| Runtime user | Optional PostgreSQL role without CREATEDB for reads and writes | [Databases and storage](#databases-and-storage) |
| Setup token | One-time code that the first-run setup always asks for | [Deployment](#deployment) |
| Source folder | A folder or repository of a project | [Projects and sources](#projects-and-sources) |
| Sub-project | A project found in a build manifest | [Projects and sources](#projects-and-sources) |

## Related pages {#related-pages}

- [What is ContextIndex?](./what-is-contextindex)
- [How indexing works](./how-indexing-works)
- [Projects](../user-guide/projects) and [Search](../user-guide/search)
- [Deployment modes](../administration/deployment-modes)
- [The data directory](../administration/data-directory)
