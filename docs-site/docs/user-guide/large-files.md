---
title: Large files
description: "How ContextIndex indexes files of hundreds of megabytes: the maximum file size (server, project, folder), streaming and chunking by structure, JSON Pointer, the per-file embedding limit, and how skipped files are reported."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

import Screenshot from '@site/src/components/Screenshot';

# Large files

A project may contain a handbook of 200 MB, an exported evidence file of 45 MB in JSON, generated code or data files. ContextIndex indexes
them: they are searchable at their beginning, middle and end, readable by line range, and JSON values are addressable by JSON Pointer.
Nothing is skipped silently.

## The maximum file size {#the-maximum-file-size}

Files up to **256 MB** are indexed by default. The limit has three levels; the most specific wins:

| Level | Where | Default | Range |
|---|---|---|---|
| Server | Administration → Settings → <span class="ci-ui" data-key="MaxFileSizeKb">Maximum file size (KB)</span> | 262144 KB (256 MB) | 1 KB to 4 GB |
| Project | Project page → *Indexing performance* → <span class="ci-ui" data-key="LargeFilesTitle">Large files</span> | empty: the server default | 1 KB to 4 GB |
| Folder | The folder's <span class="ci-ui" data-key="MaxFileSizeKb">Maximum file size (KB)</span> | 0: the project's or the server's limit | 0, or 1 KB to 4 GB |

Why 256 MB: it covers large handbooks, exported evidence and generated data files with room to spare, while a single accidental dump of
gigabytes (a database export, a log archive) stays out of the index until someone raises the limit for it. Streaming keeps the memory
bounded, so a large limit costs time and disk space, not memory. The ceiling of 4 GB is what one project database still holds comfortably.

Above **50 MB** the settings show a warning: very large files take longer to index, need more disk space (about 2.5 times their text) and
produce many more chunks to embed.

Command line and API: `contextindex projects file-size-limit <project> <size|inherit> [--folder <name>]` (for example `512MB`),
`contextindex projects update <project> --max-file-size 1GB`, `contextindex projects folders update <project> <folder> --max-file-size inherit`;
`PUT /api/v1/manage/projects/{id}/file-size-limit`. Every change is audited with the old and the new value
(`project.file-size-limit-changed`, `project.updated`, `settings.updated`).

Upgrading: folders that still had the earlier default of 2,048 KB never chose a limit; they inherit the new limits after the upgrade.
Server settings that still had 2,048 KB get 256 MB. A limit someone chose is kept.

## How large files are indexed {#how-large-files-are-indexed}

Files up to 16 MB are read whole and analyzed by every analyzer, as before. Files above 16 MB are read as a **stream**: ContextIndex never
holds the whole file in memory. Measured on SQLite (peak working set of the whole indexing process, database cache included): 230 to
380 MB for a 50 MB handbook, 180 to 230 MB for a 45 MB JSON file and about 410 MB for a 200 MB handbook; reading the 50 MB and 45 MB
files whole took 830 and 730 MB. The text is cut into chunks at the structure of its format:

| Format | Chunks end at |
|---|---|
| Markdown | headings (outside code blocks); the heading path is the heading trail, every heading is a section |
| JSON | values: elements of large arrays, members of large objects; the heading path is the JSON Pointer (`/cases/12 … /cases/14`) |
| YAML | documents (`---`) and top-level and second-level keys |
| XML | the root's child elements (indented XML) |
| CSV, TSV | rows; the header row is the heading path of every chunk |
| Source code | top-level declarations (classes, functions); symbols are not extracted from files above 16 MB (reported) |
| Text, logs | paragraphs and log records that start with a timestamp |

Chunks are exact, contiguous slices of the file, so the text of a streamed file is stored in its chunks only and any line range is rebuilt
from them (`get_document`, the document page). A line longer than the maximum chunk size (minified JSON) is split. Binary and generated
files are recognized by their first bytes, never by their size.

## JSON {#json}

JSON files of any size are analyzed by the same streaming analyzer (no limit on the number of keys): values of the first three levels
become **JSON value entities** (kind `json_value`) with their JSON Pointer, type, line range, size, number of children and a value hash that
ignores formatting (equal values in different files have the same hash). At most 10,000 per file are recorded, half as many on each deeper
level, so the records of a large array come before their fields; every value stays searchable and readable.

To read one value without the whole file, agents call the read-only MCP tool `get_json_value` with a pointer such as `/cases/12/result`;
the API has `GET /api/v1/documents/{id}/json?pointer=…` and `GET /api/v1/projects/{projectId}/document/json?path=…&pointer=…`, the command
line `contextindex documents json <id> <pointer>`. The answer has the value's JSON text (cut at 20,000 characters by default), its type,
lines, size, hash and the pointers of its first members or elements.

## Embedding cost {#embedding-cost}

A 200 MB handbook has about 120,000 chunks. Chunks of one file beyond **Embedding limit per file (chunks)** (Administration → Settings →
*Indexing performance*, default 20,000, 0 = no limit) get no vector: keyword and hybrid search still find text anywhere in the file;
semantic search covers its first part. The run summary counts them (*… keyword-only by the per-file embedding limit*).

There is no limit per embedding model: what a large file costs is its number of chunks times the model's speed, which the per-file limit
caps for every model; the model's own input limit is already respected by the chunk size. A limit per model would also make the index
depend on the model, and switching models would change what is semantically searchable.

Before a full rebuild of a project with files above 50 MB, the project page and the confirmation show what they cost: *3 file(s) above
50 MB (1.2 GB): about 780,000 chunks, 60,000 of them with vectors. A full run takes about 7 min for these files and about 20 min to
embed them.* The indexing CPU limit and the GPU limits apply as for every run.

## Skipped and limited files {#skipped-and-limited-files}

Every file a run skipped or indexed with a limit is a diagnostic with its reason and size, listed under <span class="ci-ui" data-key="FileLimitsTitle">Skipped and
limited files</span> on the run page and on the project's quality tab (*Project statistics → Knowledge quality*):

| Reason | Meaning |
|---|---|
| <span class="ci-ui" data-key="AiHfTooLarge">Too large</span> | Larger than the maximum file size; <span class="ci-ui" data-key="FileLimitsRaise">Raise to …</span> next to the folder sets the folder's limit to the next power of two that includes it |
| <span class="ci-ui" data-key="FileLimitReason_binary">Binary</span>, <span class="ci-ui" data-key="FileLimitReason_generated">Generated</span> | Excluded by content |
| <span class="ci-ui" data-key="FileLimitReason_encoding">Encoding</span> | Not valid UTF-8; read as Windows-1252 |
| <span class="ci-ui" data-key="FileLimitReason_analyzer">Analyzer limit</span> | Structure recorded in part (JSON entities, outline), or source code above 16 MB indexed as text |
| <span class="ci-ui" data-key="FileLimitReason_embedding">Embedding limit</span> | Chunks beyond the per-file embedding limit are keyword-only |
| <span class="ci-ui" data-key="FileLimitReason_streamed">Large file</span> | Read as a stream (information: size, chunks, lines) |

<Screenshot
  name="projects/file-limits"
  pending
  alt="Skipped and limited files on the quality tab of a project: the counts by reason and the maximum file size of every folder"
  marks={[
    {n: 1, region: 'reasons'},
    {n: 2, region: 'folders'},
  ]}
/>

1. The files of the latest run counted by reason, or <span class="ci-ui" data-key="FileLimitsNone">No file was skipped or limited.</span>
2. <span class="ci-ui" data-key="FileLimitsFolders">Maximum file size per folder</span>: each folder's limit and where it comes from, the
   files it skipped for their size, and <span class="ci-ui" data-key="FileLimitsRaise">Raise to …</span> when a larger limit would include them. Below, the files
   themselves (25 per page) with their folder, path, reason, size and message.

`contextindex projects file-limits <project> [--run <run>]` and `GET /api/v1/monitoring/projects/{projectId}/file-limits`
(`…/indexing/runs/{runId}/file-limits`) show the same.
