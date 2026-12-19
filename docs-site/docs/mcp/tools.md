---
title: Tool reference
description: Every MCP tool of ContextIndex with its arguments (type, default, limits), its result fields and its error messages, plus entity keys, certainty and the evidence filters shared by the graph tools.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex registers the **built-in tools** listed below; every one of them is read-only. They are the same on the local stdio server and
on the remote `/mcp` endpoint, and the [Integrations &amp; MCP](./connect-a-client.md#the-integrations-mcp-page) page lists them under
<span class="ci-ui" data-key="McpTools">MCP tools</span>. Tools of plugins are listed next to them only while an administrator has enabled a
licensed provider; see [Plugin tools](#plugin-tools).
This page describes each argument and each result field as the server implements them. The tool descriptions in quotes are the ones
agents receive in `tools/list`.

When an analyzer names a linked project, `get_entity_relationships` includes `otherProjectId` on the resolved relationship and graph edges include `targetProjectId`. These fields identify the project when the same key exists in several projects. The graph explorer and `get_cross_project_map` show the resolved target when you can read both projects.

## At a glance {#at-a-glance}

| Tool | Answers | Typical question |
|---|---|---|
| [`search_documentation`](#search_documentation) | Sections of ContextIndex's own documentation, with links to the pages | "How do I add a project in the dashboard?" |
| [`search_knowledge`](#search_knowledge) | Passages of documentation and code, with citations | "Where is the order status changed?" |
| [`get_document`](#get_document) | The text of one document, by line ranges | "Show lines 40–80 of schema.sql." |
| [`get_json_value`](#get_json_value) | One value of a JSON document by JSON Pointer, without reading the file | "What is the result of case 12 in evidence.json?" |
| [`get_document_hierarchy`](#get_document_hierarchy) | The numbered documentation tree (1, 1.1, 1.1.2 …) | "What is under chapter 1.2?" |
| [`get_table_details`](#get_table_details) | Columns, keys, indexes, triggers, usages of a table or view | "What does the Orders table look like and who writes it?" |
| [`find_entities`](#find_entities) | Entities by name: tables, classes, methods, endpoints, features … | "Is there a class called PaymentService?" |
| [`get_entity_relationships`](#get_entity_relationships) | One entity's definitions and direct relationships | "What does OrderService call and what calls it?" |
| [`trace_dependencies`](#trace_dependencies) | A multi-level dependency graph | "What does the checkout depend on, three levels deep?" |
| [`analyze_impact`](#analyze_impact) | What may be affected by a change, grouped by kind | "What breaks if I change the Orders table?" |
| [`get_impact_diagram`](#get_impact_diagram) | A Mermaid flowchart of the relationships | "Draw what uses Orders." |
| [`get_project_structure`](#get_project_structure) | Sub-projects, solutions, dependencies, entry points, tests, folder tree | "Which projects are in the solution?" |
| [`get_project_information`](#get_project_information) | Projects, source folders, Git state, links, statistics | "Which projects are indexed?" |
| [`get_indexing_status`](#get_indexing_status) | Whether the index is up to date, the running run per stage and worker with ETA, paused and recent runs, vector index state, problems | "Is the index up to date?" |
| [`get_architecture_map`](#get_architecture_map) | Modules, services, controllers, data access and their communication | "Show the architecture of the backend." |
| [`get_file_dependencies`](#get_file_dependencies) | What one file depends on and what depends on it | "Who uses Orders.cs?" |
| [`get_cross_project_map`](#get_cross_project_map) | Relations between projects | "How do the mobile app and the API connect?" |
| [`get_token_usage_summary`](#get_token_usage_summary) | The tokens the index returned and the tokens a client would have read without it, per day and channel | "How many tokens did the index save this month?" |
| [`get_build_state`](#get_build_state) | Whether this host is an official, development or modified build | "Is this an official build?" |
| [`list_ui_contributions`](#list_ui_contributions) | The pages, sections, cards and settings plugins add to the interface | "Which pages does the insights plugin add?" |
| [`list_plugin_data`](#list_plugin_data) | What plugins stored in their data store, per plugin or entry by entry | "How much data has each plugin stored?" |
| [`export_plugin_data`](#export_plugin_data) | A plugin's stored entries with their values | "Export what the review plugin stored for this project." |

## Prompt and resources {#prompt-and-resources}

Besides the tools, the server offers one **prompt** and **resources** for the passages it cites. Both are always on, on the stdio server
and on `/mcp`; there is no setting for them. See [Clickable citations in coding assistants](./clickable-citations.md) for how clients show
them.

- **Prompt `cite_sources`** ("Answer with numbered, clickable sources.", no arguments). `prompts/list` lists it and `prompts/get`
  returns one message that asks the agent to cite numbered sources in evidence order with the supplied clickable `file:line` Markdown
  links, preferring the local file when available, then the indexed dashboard. The same sentence is part of the
  [server instructions](./index.md#what-the-server-tells-the-agent).
- **Resource template** `contextindex://project/{projectId}/file/{+path}` (name `Indexed file`, `text/plain`), listed by
  `resources/templates/list`. `resources/read` accepts such a URI with an optional line fragment (`#L12` or `#L12-L40`) and returns the
  indexed text of those lines (at most about 4 MB; otherwise <span class="ci-msg">This indexed passage is too large. Request a smaller line
  range.</span>). Unknown, unreadable or changed passages answer the protocol error <span class="ci-msg">Indexed file not found.</span> The
  caller's project permissions apply as for the tools. There is no fixed list of resources: the URIs come from the citations.
- **Citations in tool results.** See [How results are returned](#result-format).

## How results are returned {#result-format}

- Each call returns **one text content block** with a JSON document (camelCase names, enum values in lower case). Fields whose value
  is `null` are left out. `get_impact_diagram` is the exception: its text is the Mermaid source itself.
- The tools that return evidence (`search_knowledge`, `get_document`, `get_json_value`, `get_document_hierarchy`, `get_table_details`,
  `find_entities`, `get_entity_relationships`, `trace_dependencies`, `analyze_impact`, `get_impact_diagram`, `get_project_structure`,
  `get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`) add a numbered `citations` array to the JSON document and
  return the same document as `structuredContent` (for `get_impact_diagram`: `mermaid` plus `citations`). Each citation has `id`,
  `projectId`, `source`, `path`, `startLine`, `endLine`, `citation`, the `resourceUri` of the passage and, when available, `dashboardUrl`,
  `localUri` (a matching checkout among the client's workspace roots), `freshness`, `excerpt` and a ready-made Markdown link
  (`markdown`). The first 20 citations also follow the text as `resource_link` blocks. Which links appear follows the user's choice on
  the profile (local file, dashboard or both); see [Clickable citations](./clickable-citations.md). The other tools return the JSON text
  only. There is no `outputSchema`.
- Every location carries the project, the source folder (`source`), the path relative to that folder and 1-based lines. Search results
  also carry a ready-made `citation` (`project/source/path:start-end`).
- Results only contain projects the caller may read (all enabled projects for the local stdio server).

## Common concepts {#common-concepts}

### Entity keys and names {#entity-keys}

The graph tools take an `entity` (or `table`): either a **key** as returned by other tools, or a **name**.

| Input | Example | Resolution |
|---|---|---|
| Key | `table:sales.orders`, `type:shop.backend.order`, `endpoint:get /api/orders/{id}`, `feature:order management`, `module:billing` | Exact key. SQL keys are normalized (`table:dbo.Orders` → `table:dbo.orders`). Keys may contain spaces. |
| Name | `Orders`, `OrderService` | Case-insensitive name match. Without a match, the name is tried as a table, view, type and feature key. |
| Qualified name | `dbo.Orders`, `sales.Orders` | Matched by the last segment, then compared with the qualified tail. |

Documents and sections are not resolved by name. When a name matches several entities and none is clearly the stronger definition, the
call fails with the candidates, for example:
<span class="ci-msg">'Orders' matches 2 entities. Use one of the keys. Candidates: table:archive.orders (table, schema.sql:3), table:sales.orders (table, schema.sql:9)</span>
(at most 25 candidates). Call again with one of the keys, or restrict `projectIds`. An entity key or name must have 1 to 512 characters.

### Certainty {#certainty}

| Value | Meaning |
|---|---|
| `verified` | Proven by a parser or compiler (DDL constraint, resolved Roslyn symbol, build manifest) |
| `documented` | Stated explicitly in documentation (structured tables, diagrams, front matter, documented DDL, links) |
| `inferred` | Heuristic (name match, text mention, naming convention): a potential relationship only |
| `unknown` | Target or nature undetermined: unresolved or ambiguous references |

By default the graph tools use **verified and documented** facts. `includeInferred=true` adds inferred ones;
`minimumCertainty` (`verified`, `documented` or `inferred`) sets the weakest certainty explicitly and **overrides** `includeInferred`.
`minimumCertainty=verified` keeps only facts proven from code or DDL; excluded facts are counted in the completeness notes. Each
graph result states what it used in `includedCertainty` (for example `verified,documented`).

Relationships also carry a `resolution`: `exact`, `name` (resolved by name only), `ambiguous`, `unresolved`, `external` or `pending`.

### Evidence filters {#common-filters}

Most tools accept the same three filters. They apply to the **evidence documents** of a fact: entities and relationships are stored
once per document they were found in, and a fact counts when at least one of its evidence documents passes. A relationship found in a
committed file and in an uncommitted copy therefore passes `committedOnly` through the committed file, and only that evidence is
returned.

| Argument | Type | Default | Effect |
|---|---|---|---|
| `branch` | string | – | Only facts with evidence from documents indexed from this Git branch. |
| `approvedOnly` | boolean | `false` | Only facts with evidence from approved (central) source folders; local working copies are excluded. |
| `committedOnly` | boolean | `false` | Only facts with evidence from committed content; uncommitted local changes are excluded. |

Every evidence location (`evidence`, `location`, `primaryLocation`) carries `scope` (`local` or `approved`), `branch`, `commit` and
`uncommitted`. Results whose evidence is **only** uncommitted are labelled `uncommittedOnly: true`, results with only local evidence
`localOnly: true`, and impact items reached only through such relationships `pathUncommitted: true`. Without filters, local and
uncommitted facts are included and labelled, so a developer sees the effect of their working copy; agents that must rely on reviewed
knowledge pass `approvedOnly=true` and/or `committedOnly=true`.

### Shared result objects {#shared-objects}

**Location** (`primaryLocation`, `location`, `evidence`): `documentId`, `projectId`, `source`, `path`, `startLine`, `endLine`,
`certainty`, `scope`, `branch`, `commit`, `uncommitted`.

**Entity summary** (in `find_entities`, `get_entity_relationships`, `get_table_details`): `key`, `kind`, `name`, `qualifiedName`,
`projects`, `primaryLocation`, `definitions` (number of definitions), `certainty` (the strongest), `uncommittedOnly`, `localOnly`.

**Definition**: `location`, `signature`, `description`, `properties` (for example `{"schema": "sales"}`), `origin`.

**Relationship** (in `get_entity_relationships`, `get_table_details`): `kind` (for example `foreign_key`, `calls`, `reads`, `writes`,
`maps_to`, `on_table`), `direction` (`outgoing` or `incoming`), `otherKey`, `otherName`, `otherKind`, `certainty`, `resolution`,
`evidence`, `description`, `crossProject`, `uncommittedOnly`, `localOnly`.

**Graph node** (in `trace_dependencies`, `analyze_impact`): `key`, `kind`, `name`, `projects`, `distance` (steps from the start),
`resolved`, `location`, `uncommittedOnly`, `localOnly`.

**Graph edge**: `from`, `to`, `kind`, `certainty`, `resolution`, `evidence`, `crossProject`, `uncommittedOnly`, `localOnly`.

**Completeness** (graph tools): `truncated`, `unresolvedReferences`, `ambiguousReferences`, `excludedInferredEdges`, `cyclesDetected`,
`notes` (plain-language explanations such as <span class="ci-msg">The node limit was reached; the result is truncated.</span>) and
`isComplete` (true when nothing was truncated, unresolved or ambiguous).

**Explorer graph** (`get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`):

| Field | Content |
|---|---|
| `view` | `architecture`, `files` or `cross-project` |
| `nodes[]` | `id` (stable within the view, for example `m:shop/backend`; pass it in `expand`), `kind`, `category`, `label`, `key`, `projectId`, `parent`, `isGroup`, `collapsed`, `memberCount`, `counts` (members by kind), `summary`, `role`, `roleCertainty`, `certainty`, `location`, `resolved`, `focus`, `distance`, `expandable`, `storage`, `status`, `uncommittedOnly`, `localOnly`, `properties` |
| `edges[]` | `id`, `source`, `target`, `kind`, `certainty`, `verified`, `inferredOnly`, `resolution`, `count` (relations aggregated into the edge), `aggregated`, `crossProject`, `crossBoundary` (between modules or projects), `inCycle`, `declared`, `uncommittedOnly`, `localOnly`, `evidence[]` (`location`, `fromKey`, `toKey`, `fromName`, `toName`, `kind`, `certainty`, `resolution`, `origin`, `description`) |
| `focusId` | The node of the focused file or project |
| `cycles` | Lists of node ids that form a cycle |
| `completeness` | `truncated`, `nodeLimit`, `edgeLimit`, `omittedNodes`, `omittedEdges`, `filteredNodes`, `depthLimitReached`, `scanLimitReached`, `unresolvedReferences`, `excludedInferred`, `cyclesDetected`, `notes`, `isComplete` |
| `includedCertainty` | The certainties used |
| `projects`, `failedProjects`, `partial` | The projects included (`id`, `name`, `storage`, `status`: `searched` or `failed`), those whose database failed, and whether the result is partial |
| `nodeKinds`, `relationKinds`, `branches` | The kinds and branches present (for filtering) |
| `elapsedMs`, `generation` | Duration and the index generation the result was built from |

### Limits {#limits}

| Limit | Default | Maximum | Setting |
|---|---|---|---|
| Search results per page | 10 | 50 | `SearchDefaultPageSize`, `SearchMaxPageSize` |
| Pageable search results | – | the first 1000 | – |
| `find_entities` per page | 25 | 100 | – |
| Graph depth (`trace_dependencies`, `analyze_impact`, `get_impact_diagram`) | 3 | 8 | `GraphDefaultDepth`, `GraphMaxDepth` |
| Graph nodes (`trace_dependencies`, `analyze_impact`) | 100 | 1000 | `GraphDefaultNodeLimit`, `GraphMaxNodeLimit` |
| Explorer nodes (`get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`) | 150 | 1000 (`GraphMaxNodeLimit`) | edges: four per node |
| `get_entity_relationships` per direction | 50 | 500 | – |
| `get_document` lines per call | 400 | 2000 | – |
| `get_document_hierarchy` nodes / depth | 300 / 6 | 5000 / 20 | – |
| `get_project_structure` sub-projects and folders | 200 | 1000 | – |

Values above a maximum are lowered to it (no error); values below 1 are raised to 1. The settings are system settings of the
administrators (see [Settings](../administration/settings.mdx)).

## search_documentation {#search_documentation}

> Search ContextIndex's own documentation (the version of this server): how ContextIndex and its dashboard work, their
> pages, settings and features, installation, MCP, API and CLI. Use it first for every question about ContextIndex
> itself and give the page url with the answer; when no result covers the question, say that the documentation does not
> cover it instead of guessing. It never searches the user's projects (use search_knowledge for those).

| Argument | Type | Default | Rules |
|---|---|---|---|
| `query` | string | **required** | Words to look for. The product name and question words are ignored. |
| `language` | string | `en` | `en`, `de`, `fr`, `es`, `it`, `pt`, `tr`, `el` or `ar`. An unknown code means English; a language without a match is answered with the English pages. |
| `limit` | integer | `5` | Clamped to 1–10. |

**Result.** `query`, `results[]` (`title`, `url`, `text`) and, when nothing matches, `note`. The pages are the documentation of the server's own version, included in it: no project is read, and neither a model nor the network is needed. `url` points to the documentation site (`ContextIndex:Documentation:BaseUrl`) and is empty when the documentation links are switched off.

## search_knowledge {#search_knowledge}

> Search indexed documentation and source code (hybrid keyword + semantic by default) in one, several or all accessible projects, even
> when they use different databases. Every result names its originating project (projectId, projectName), source, path, exact line
> numbers and a citation; failedProjects lists projects whose database could not be searched (partial result); reranking (present when a
> search reranker is configured) tells whether it re-ordered the leading results (status applied, fallback or skipped; reranked results
> carry reranked and rerankScore). Use get_document for full text. Queries may be in any language supported by the embedding model (e.g.
> English, German, French, Italian).

| Argument | Type | Default | Rules |
|---|---|---|---|
| `query` | string | **required** | 1 to 1000 characters (trimmed). |
| `projectIds` | string[] | all readable projects | Unknown, disabled or unreadable ids fail the call. |
| `mode` | string | `hybrid` | `hybrid`, `keyword` or `semantic`. |
| `page` | integer | `1` | 1-based. |
| `pageSize` | integer | `10` | Clamped to 1–50 (the configured maximum). |
| `documentKinds` | string[] | – | Document kinds such as `markdown`, `text`, `html`, `csharp`, `sql`, `typescript`, `yaml`, or a group: `documentation` (also `docs`: Markdown, text, HTML, SVG, Mermaid), `code` (every programming language except SQL), `schema` (`sql`), `configuration` (also `config`). Case-insensitive. The kind comes from the file, not from the folder: a Markdown file in a folder indexed as code is `markdown` and belongs to `documentation`. |
| `branch` | string | – | Only documents indexed from this Git branch. |
| `pathPrefix` | string | – | Only paths starting with this prefix (`docs/` or `source/docs/`; backslashes are accepted). |
| `includeLinkedProjects` | boolean | `false` | Also search projects linked from the selected ones. |
| `approvedOnly` | boolean | `false` | Approved (central) sources only. |
| `committedOnly` | boolean | `false` | Exclude documents with uncommitted local changes. |
| `collapseDuplicates` | boolean | `false` | Merge identical passages found in several projects into one result; the other places are listed in `alsoFoundIn`. |

**Result.** `query`, `modeRequested`, `modeUsed`, `page`, `pageSize`, `totalResults`, `hasMore`, `projectsSearched`, `results[]`,
`relatedEntities[]`, `warnings[]`, `elapsedMs`, `projects[]` (`id`, `name`, `storage`, `status`: `searched` or `failed`, `error`),
`failedProjects[]` (`projectId`, `reason`), `partial` and, only while a search reranker is selected for the projects, `reranking`
(`status`: `applied`, `fallback` or `skipped`; `reranker`, `name`, `candidates`, `durationMs`, `reason`; see
[Reranking](../user-guide/search#reranking)).

Each result: `documentId`, `chunkId`, `projectId`, `projectName`, `storage` (`sqlite`, `postgresql`, `shared-sqlite` or
`shared-postgresql`), `source`, `path`, `title`, `kind`, `headingPath`, `startLine`, `endLine`, `excerpt` (at most 8 lines),
`excerptStartLine`, `excerptEndLine`, `score`, `matchedBy` (`keyword`, `semantic` or `hybrid` for both), `branch`, `commit`,
`uncommitted`, `scope`, `otherMatchesInDocument`, `citation`, `alsoFoundIn[]` (`projectId`, `source`, `path`, `startLine`,
`documentId`), and after a reranker re-ordered it `reranked` (`true`) and `rerankScore` (the reranker's score; `score` stays the fused
relevance). `relatedEntities[]`: `key`, `kind`, `name`, `projectId`, `documentId`, `location` (`path:line`), `relations`.

```json
{
  "query": "order status", "modeRequested": "keyword", "modeUsed": "keyword",
  "page": 1, "pageSize": 2, "totalResults": 4, "hasMore": true, "projectsSearched": ["shop"],
  "results": [{
    "documentId": 1099511627778, "chunkId": 1099511627789, "projectId": "shop", "projectName": "Shop system",
    "storage": "sqlite", "source": "database", "path": "schema.sql", "kind": "sql",
    "headingPath": "CREATE PROCEDURE sales.usp_CloseOrder", "startLine": 45, "endLine": 50,
    "excerpt": "BEGIN\n    UPDATE sales.Orders SET Status = 'Closed' WHERE Id = @OrderId;\n…",
    "excerptStartLine": 47, "excerptEndLine": 50, "matchedBy": "keyword", "scope": "local",
    "citation": "shop/database/schema.sql:45-50", "alsoFoundIn": []
  }]
}
```

`modeUsed` differs from `modeRequested` when hybrid search has no vectors for the selected projects: the search runs keyword-only and
`warnings` says <span class="ci-msg">Semantic search is unavailable for the selected projects; results are keyword-only.</span> Other
warnings name projects without an embedding model, an unavailable model, or projects whose database failed (their results are missing
and `partial` is true). Without readable projects the result is empty with the warning <span class="ci-msg">No readable projects match
the request.</span>

## get_document {#get_document}

> Read an indexed document (by documentId, or projectId + path) with line-range paging. Content is returned exactly as indexed with its
> 1-based start line. For an attachment (PDF, Word, PowerPoint, Excel file or image) content is its extracted text (parts start with lines
> such as 'Page 3', 'Slide 4 › Title', 'Sheet Revenue'); attachment describes the file (format, size, pages or slides, image dimensions) and
> downloadLink is a short-lived link to the original file (no raw bytes are returned; the link is audited and expires after a few minutes).

| Argument | Type | Default | Rules |
|---|---|---|---|
| `documentId` | integer | – | From a search result. Either this, or `projectId` with `path`. |
| `projectId` | string | – | With `path`. |
| `path` | string | – | Relative to the source folder, optionally prefixed with the source name (`docs/orders.md`). |
| `startLine` | integer | `1` | First line (1-based). |
| `endLine` | integer | – | Last line. |
| `maxLines` | integer | `400` | Clamped to 1–2000. |
| `includeOutline` | boolean | `false` | Add the heading outline. |

**Result.** `document` (`documentId`, `projectId`, `source`, `path`, `title`, `kind`, `numbering`, `language`, `lineCount`, `sizeBytes`,
`branch`, `commit`, `uncommitted`, `scope`, `indexedAt`, `modifiedAt`, `analysisStatus`), `startLine`, `endLine`, `totalLines`,
`truncated`, `nextStartLine` (when truncated: the line to ask for next), `content` and, on request, `outline[]` (`numbering`, `title`,
`level`, `startLine`, `endLine`). For attachments also `attachment` (`documentId`, `format`, `type`, `mediaType`, `sizeBytes`, `title`,
`parts`, `partKind`, `width`, `height`, `previewable`, `downloadUrl`, `previewUrl`) and `downloadLink` (`url`, `absoluteUrl`, `expiresAt`,
`fileName`, `mediaType`, `sizeBytes`): see [Attachments](../user-guide/attachments.md#download-links). Every link issued is audited
(`attachment.download-link-issued`). Search results (`search_knowledge`) carry `attachment` for passages of attachments and `attachments[]`
for the images and files a Markdown or HTML passage shows or links.

Errors: <span class="ci-msg">Specify a documentId, or a projectId together with a path (source/relative/path.md).</span> ·
<span class="ci-msg" data-key="DocumentNotFound">The document was not found or you do not have access to it.</span>

## get_json_value {#get_json_value}

> Read one value of an indexed JSON document by JSON Pointer (RFC 6901, e.g. /cases/12/result) without reading the whole file: its JSON
> text as indexed (truncated at maxCharacters), type, line range, size, value hash and the pointers of its first members or elements to
> drill down. Search results of JSON files carry the pointer of each chunk as their heading path; JSON value entities (kind json_value)
> carry it as their qualified name.

| Argument | Type | Default | Rules |
|---|---|---|---|
| `pointer` | string | `""` | `/cases/12/result`; `~1` is a slash and `~0` a tilde in a key; empty: the whole document. |
| `documentId` | integer | – | From a search result. Either this, or `projectId` with `path`. |
| `projectId` | string | – | With `path`. |
| `path` | string | – | Relative to the source folder, optionally prefixed with the source name (`docs/evidence.json`). |
| `maxCharacters` | integer | `20000` | Clamped to 100–200000. |
| `maxChildren` | integer | `50` | Clamped to 0–500. |

**Result.** `document` (as for `get_document`) and `value`: `pointer`, `found`, `kind` (`object`, `array`, `string`, `number`,
`boolean`, `null`), `startLine`, `endLine`, `json`, `truncated`, `sizeBytes`, `childCount`, `children[]` (pointers), `childrenTruncated`,
`hash` (16 hex digits; the same as the entity's `valueHash`) and, when nothing was found, `error` (the pointer does not exist, or the JSON
is invalid before it). The value is read from the index as a stream: a JSON file of 45 MB is never loaded at once. Read-only.

Errors: <span class="ci-msg">A JSON Pointer is empty or starts with '/', e.g. /cases/12/result.</span> ·
<span class="ci-msg" data-key="DocumentNotFound">The document was not found or you do not have access to it.</span>

## get_document_hierarchy {#get_document_hierarchy}

> Documentation hierarchy derived from numbered headings (e.g. 1.2.3) and document structure, with missing/ambiguous parent detection.
> Not a code dependency graph.

| Argument | Type | Default | Rules |
|---|---|---|---|
| `projectId` | string | **required** | |
| `documentId` | integer | – | Only one document (then unnumbered headings are included too). |
| `numberingPrefix` | string | – | Only the subtree of this numbering, for example `1.2`. |
| `includeUnnumbered` | boolean | `false` | Include unnumbered headings. |
| `maxDepth` | integer | `6` | Clamped to 1–20. |
| `maxNodes` | integer | `300` | Clamped to 1–5000. |

**Result.** `projectId`, `roots[]`, `issues[]`, `totalSections`, `returnedNodes`, `truncated` and the `note` <span class="ci-msg">Documentation
hierarchy derived from heading numbering and document structure. It is not a code dependency graph.</span> Each node: `sectionId`,
`documentId`, `path`, `numbering`, `title`, `level`, `startLine`, `endLine`, `parentResolution` (`structural` = same document,
`same-directory`, `source` = same source folder, `none` = root or missing parent), `issues` and `children[]`. Each issue: `type` (for
example `missing-parent`), `sectionId`, `path`, `numbering`, `message` (<span class="ci-msg">No section numbered 1 exists for
1.1.</span>, <span class="ci-msg">Parent 1.2 of 1.2.3 is ambiguous (2 candidates).</span>), `candidates`.

## get_table_details {#get_table_details}

> Consolidated database table/view details: columns, primary/foreign keys, indexes, triggers, code and SQL that read or write it, and
> documentation — each with source provenance (scope, branch, commit, uncommitted) and certainty.

| Argument | Type | Default | Rules |
|---|---|---|---|
| `table` | string | **required** | Name or key: `Orders`, `dbo.Orders`, `table:dbo.orders`. |
| `projectIds` | string[] | all readable | |
| `includeInferred` | boolean | `false` | Include potential usages such as text mentions. |
| `minimumCertainty` | string | – | See [Certainty](#certainty). |
| `branch`, `approvedOnly`, `committedOnly` | | | See [Evidence filters](#common-filters). |

**Result.** `table` (entity summary), `definitions[]`, `columns[]` (`name`, `dataType`, `nullable`, `primaryKey`, `foreignKey`,
`references` – the referenced column key, `description`, `sources` such as `database/schema.sql:10 (verified, uncommitted)`),
`foreignKeys[]`, `referencedBy[]`, `indexes[]`, `triggers[]`, `usedBy[]` (code and SQL that read or write the table), `documentation[]`
(all as relationships) and `notes[]` (for example that inferred usages were excluded).

## find_entities {#find_entities}

> Find technical entities (tables, columns, triggers, procedures, classes, methods, endpoints, features, services, ...) by name.
> Locations carry scope (local/approved), branch, commit and uncommitted; entities defined only in uncommitted files are labelled
> uncommittedOnly.

| Argument | Type | Default | Rules |
|---|---|---|---|
| `name` | string | **required** | A name or part of a name (case-insensitive). A plain name (`Dictionary`, `TryInsert`) matches entity names; a qualified one with `.`, `:` or `/` (`Collections.Generic.Dictionary`, `sales.orders`, `table:sales.orders`) also matches entity keys, for example the members of a matching type. |
| `kinds` | string[] | all | For example `table`, `view`, `trigger`, `procedure`, `class`, `interface`, `method`, `endpoint`, `feature`, `service`. |
| `projectIds` | string[] | all readable | |
| `exact` | boolean | `false` | Exact, case-insensitive name match. |
| `page` | integer | `1` | |
| `pageSize` | integer | `25` | Clamped to 1–100. |
| `branch`, `approvedOnly`, `committedOnly` | | | See [Evidence filters](#common-filters). |

**Result.** `page`, `pageSize`, `hasMore` and `entities[]` (entity summaries). No match is an empty list, not an error. The order:

1. How the name matches: the same name first, then names that start with it, then names that contain it (then, for qualified names,
   key-only matches).
2. Definitions of named things (applications, services, modules, endpoints, types, tables, views, procedures) before members (methods,
   constructors, properties, fields, columns), documents and sections last.
3. The exact spelling (`Span` before a field `span`).
4. Where the definition is, from the path: the implementation before generated code (`*.g.cs`, `*.Designer.cs`, `*.pb.go`,
   `generated/`), reference-assembly sources (a `ref/` folder), samples (`samples/`, `examples/`, `benchmarks/`) and tests.
5. Visibility (public before internal and private), certainty, the shorter name, then kind and name.

An entity defined in several files (a type declared in a reference-assembly source and implemented in `src/`, a partial class) is one
entry; its `primaryLocation` is the strongest definition and, among equally certain ones, the implementation.

## get_entity_relationships {#get_entity_relationships}

> An entity's definitions and its direct incoming/outgoing relationships with certainty (verified, documented, inferred, unknown) and
> evidence locations (scope, branch, commit, uncommitted). Verified and documented only unless includeInferred or
> minimumCertainty=inferred is set.

| Argument | Type | Default | Rules |
|---|---|---|---|
| `entity` | string | **required** | Key or name; see [Entity keys](#entity-keys). |
| `projectIds` | string[] | all readable | |
| `includeInferred` | boolean | `false` | With it, unresolved references are listed too. |
| `limit` | integer | `50` | Relationships per direction, clamped to 1–500. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | See above. |

**Result.** `entity` (summary), `definitions[]`, `outgoing[]`, `incoming[]` (relationships), `children[]` (contained entities, such as a
table's columns), `truncated` (more relationships than `limit`) and `notes[]`.

## trace_dependencies {#trace_dependencies}

> Multi-level dependency traversal from an entity: downstream (what it depends on), upstream (what depends on it) or both. Bounded,
> deterministic, with cycle detection and completeness notes. Edges backed only by uncommitted local changes are labelled
> uncommittedOnly.

| Argument | Type | Default | Rules |
|---|---|---|---|
| `entity` | string | **required** | Key or name. |
| `direction` | string | `downstream` | `downstream` (also `outgoing`), `upstream` (also `incoming`, `reverse`) or `both`. |
| `depth` | integer | `3` | Clamped to 1–8. |
| `relationKinds` | string[] | all | For example `calls`, `reads`, `writes`, `foreign_key`, `references`, `depends_on`. |
| `includeInferred` | boolean | `false` | |
| `includeUnresolved` | boolean | `false` | Add unresolved references as nodes. |
| `maxNodes` | integer | `100` | Clamped to 1–1000. |
| `projectIds`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | See above. |

**Result.** `root` (node), `direction`, `depth` (as applied), `nodes[]`, `edges[]`, `cycles[]` (lists of keys), `unresolvedEdges[]`
(at most 100), `completeness` and `includedCertainty`. `trace_dependencies` on `module:<name>` follows `depends_on` between sub-projects.

## analyze_impact {#analyze_impact}

> Which applications, services, classes, endpoints, tables, triggers, procedures, features and documents may be affected by changing an
> entity. Grouped by kind with dependency paths, weakest-link certainty, evidence and an explicit completeness assessment. Inferred
> relationships only on request; items reached only through uncommitted local changes are labelled pathUncommitted.

| Argument | Type | Default | Rules |
|---|---|---|---|
| `entity` | string | **required** | Key or name, for example `table:dbo.orders` or `Orders`. |
| `projectIds` | string[] | all readable | |
| `depth` | integer | `3` | Clamped to 1–8. |
| `includeInferred` | boolean | `false` | |
| `maxNodes` | integer | `100` | Affected entities, clamped to 1–1000. |
| `includeDiagram` | boolean | `false` | Also return a Mermaid diagram in `mermaid`. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | See above. |

A change to an entity also changes its parts: the analysis starts from the entity **and** its contained parts (a table's columns, a
class's members), listed in `includedParts`.

**Result.** `target` (node), `includedParts[]`, `affectedProjects[]`, `groups[]` (`kind`, `count`, `items[]`), `unresolvedEdges[]`,
`cycles[]`, `completeness`, `includedCertainty`, `mermaid` (on request) and the `disclaimer` <span class="ci-msg">Derived from indexed,
source-backed evidence only. Absence of a result does not prove absence of a dependency.</span> Each item: `entity` (node), `distance`,
`pathCertainty` (the weakest certainty along the path), `pathUncommitted`, `explanation` (the dependency chain in words) and `path[]`
(edges).

## get_impact_diagram {#get_impact_diagram}

> Mermaid flowchart of an entity's relationship graph (solid = verified/documented, dotted = inferred/unresolved).

| Argument | Type | Default | Rules |
|---|---|---|---|
| `entity` | string | **required** | Key or name. |
| `direction` | string | `upstream` | `upstream`, `downstream` or `both` (note the different default). |
| `depth` | integer | `3` | Clamped to 1–8. |
| `includeInferred` | boolean | `false` | |
| `projectIds`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | See above. |

**Result.** Mermaid source text (not JSON), for example:

```text
flowchart LR
    n0[("table: Orders")]
    n1(["feature: Order Management"])
    n4[["procedure: usp_CloseOrder"]]
    n1 -->|"reads"| n0
    n4 -->|"writes"| n0
    classDef root fill:#1f6feb,color:#fff,stroke:#0b3d91;
```

## get_project_structure {#get_project_structure}

> The structure of a project: its sub-projects (the projects of a .NET solution, npm/pnpm/yarn workspace packages, Dart/Flutter
> packages, Go modules, Cargo crates, Maven/Gradle modules, Python packages) with type (web, worker, console, desktop, app, library,
> test), target framework, path and file counts; project-to-project dependencies (dependsOn/usedBy); entry points; test projects;
> solutions and workspaces with their members and solution folders; a compact folder tree with indexed files per kind; and the source
> folders configured in ContextIndex. […] Facts come from the indexed build manifests (.sln/.slnx, .csproj, package.json,
> pubspec.yaml, go.mod/go.work, Cargo.toml, pom.xml, settings.gradle, pyproject.toml) and are verified. Bounded and token-efficient;
> add includePackages for the external packages with versions.

| Argument | Type | Default | Rules |
|---|---|---|---|
| `projectId` | string | every readable project (at most 10) | Id or name. |
| `depth` | integer | `2` | Depth of the folder tree, 0–4; `0` leaves it out. |
| `includePackages` | boolean | `false` | List each sub-project's external packages with versions (otherwise only counts). |
| `maxNodes` | integer | `200` | Sub-projects and folder nodes per project, 1–1000. |

**Result.** `projects[]` and `notes[]` (for example <span class="ci-msg">Only the first 10 of 12 readable projects are described; pass
projectId for another one.</span>). Per project: `projectId`, `projectName`, `subProjectCount`, `solutions[]` (`key`, `name`, `kind`:
`solution` or `workspace`, `ecosystem`, `manifest`, `members` – solution members as `folder/name`), `subProjects[]`, `dependencies[]`
(`from`, `to`, `external`), `entryPoints[]` (`name`, `type`, `certainty`: verified from the manifest or inferred from a `main` function or
`Program` class, `location`), `testProjects[]`, `folderTree[]` (`path`, `depth`, `files`, `kinds`, `subProject`), `sourceFolders[]`
(`name`, `kind`, `enabled`, `gitMode`, `gitRef`, `path` – managers only, `lastIndexedAt`), `indexedFiles`, `truncated`, `notes[]`.

Each sub-project: `key`, `name`, `ecosystem`, `type` (`web`, `worker`, `console`, `desktop`, `app`, `apphost`, `library`, `test`),
`frameworks`, `sdk`, `outputType`, `assemblyName`, `language`, `version`, `description`, `path`, `manifest`, `manifestLine`,
`certainty`, `files`, `filesByKind`, `dependsOn[]`, `usedBy[]`, `packageCount` and, with `includePackages`, `packages[]` (`name`,
`version`, `scope`).

:::tip[Structure questions]

"Does X have sub-projects?", "which projects are in the solution?", "what are the modules?", "what depends on Y?" and "how is X
organized?" are answered by `get_project_structure`. `get_project_information` lists the **source folders configured in
ContextIndex**, which are not the project's sub-projects. `get_architecture_map` shows the same sub-projects as `module` nodes in a
graph together with services, controllers and data access.

:::

## get_project_information {#get_project_information}

> Without projectId: list accessible projects with statistics. With projectId: source folders, Git branch/commit, links to other
> projects, document/entity/relationship statistics, embedding model and a short subProjects summary (names and types of the
> sub-projects found in build manifests). The configured source folders are not the project's sub-projects: for sub-projects,
> solutions, modules, dependencies between them and the folder structure call get_project_structure.

| Argument | Type | Default | Rules |
|---|---|---|---|
| `projectId` | string | – | Without it: a list of all readable projects. |

**Result.** A list of projects, or one project, with: `id`, `name`, `enabled`, `indexingMode`, `folders[]` (`id`, `name`, `kind`,
`enabled`, `path` – managers only, `gitMode`, `gitRef`, `scope`, `lastIndexedAt`, `lastIndexedBranch`, `lastIndexedCommit`),
`linkedProjects[]`, `documents`, `chunks`, `entities`, `relations`, `unresolvedRelations`, `embeddedChunks`, `documentsByKind`,
`entitiesByKind`, `relationsByCertainty`, `lastIndexedAt`, `lastRunStatus` and `storage`. With `projectId` also `embeddingModel` and
`subProjects` (`count`, `items[]` with `name`, `type`, `ecosystem`, and a `hint` to call `get_project_structure`).

## get_indexing_status {#get_indexing_status}

> Indexing state (read-only): whether each project's index is up to date; the running run with an overall progress and ETA, its concurrent
> stages (scan, parse, write, corpus, link, embed, vector-index) each with counts, throughput, ETA and per-worker progress; paused runs;
> last (successful) runs; pending embeddings; unresolved relationships; recent problems; with projectId also the vector index state
> (PostgreSQL: deferred/building/ready, searches are exact until ready).

| Argument | Type | Default | Rules |
|---|---|---|---|
| `projectId` | string | all readable projects | |

**Result.** `projects[]` with `projectId`, `running`, `upToDate` (nothing running, queued or paused, the last run finished and every
chunk has a vector), `progress` (the running run: `phase`, `overallPercent`, `etaSeconds`, `filesProcessed`/`filesTotal`,
`embeddingsDone`/`embeddingsTotal` and `stages[]` with `stage`, `state`, `done`, `total`, `perSecond`, `etaSeconds`, `queueDepth`,
`unit` and `workers[]` (`id`, `label`, `state`, `done`, `perSecond`, `current`, `device`)), `pausedRun`, `vectorIndexes[]` (with a
`projectId` only: `modelKey`, `dimensions`, `state`, `vectors`), `lastRun`, `lastSuccessfulRun`, `queuedRuns`, `documents`, `chunks`,
`embeddedChunks`, `unresolvedRelations` and `recentProblems[]` (`id`, `runId`, `stage`, `component`, `severity`, `message`, `attempts`,
`createdAt`), and `recentRuns[]` (the last 10). A run: `id`, `projectId`, `status`, `trigger`, `fullRebuild`, `queuedAt`, `startedAt`,
`finishedAt`, `durationSeconds`, `filesDiscovered`, `filesAdded`, `filesChanged`, `filesUnchanged`, `filesDeleted`, `filesRenamed`,
`filesFailed`, `filesSkipped`, `chunksEmbedded`, `embeddingsPending`, `entitiesExtracted`, `relationsExtracted`, `summary`, `requestedBy`,
`phase`, `filesProcessed`, `embeddingsTotal`, `progressUpdatedAt` (the progress the run persisted while it worked) and `timings` (stage durations in milliseconds, bytes read, CPU time and percentage, peak working set, files and embeddings per second).

## get_architecture_map {#get_architecture_map}

> Architecture map of one or more projects as a graph: applications, modules (top-level folders and the sub-projects from build
> manifests), services, workers, API controllers with their endpoints, entry points, data access, database objects and features, with
> the communication between them (aggregated relations with counts and evidence). Roles are labelled verified (resolved framework base
> type), documented or inferred (naming convention); crossBoundary marks communication between modules or projects. Bounded; large
> modules are collapsed (pass their ids in expand). For a compact list of sub-projects, their dependencies, entry points and tests use
> get_project_structure.

| Argument | Type | Default | Rules |
|---|---|---|---|
| `projectIds` | string[] | all readable | |
| `expand` | string[] | – | Node ids of modules or groups to open, from a previous result (for example `m:shop/backend`). |
| `maxNodes` | integer | `150` | Clamped to 1–1000. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | See above. |

**Result.** An [explorer graph](#shared-objects) with `view: "architecture"`. Module nodes carry `role`, `roleCertainty`
(`verified`, `documented` or `inferred`) and `properties.boundary` (`folder` for top-level folders).

## get_file_dependencies {#get_file_dependencies}

> File-level dependencies of one file: the files it depends on (imports, references, calls, inheritance, mappings, documentation links),
> the database objects it reads or writes, and the files and linked projects that depend on it. Every edge aggregates entity relations
> with a count and its strongest evidence (path, lines, certainty).

| Argument | Type | Default | Rules |
|---|---|---|---|
| `projectId` | string | **required** | |
| `path` | string | **required** | `source/path`, a path, or a document key. |
| `direction` | string | `both` | `both`, `outgoing` (also `downstream`) or `incoming` (also `upstream`). Otherwise: <span class="ci-msg" data-key="Svc_ExplorerDirectionInvalid">direction must be both, outgoing or incoming.</span> |
| `maxNodes` | integer | `150` | Clamped to 1–1000. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | See above. |

**Result.** An [explorer graph](#shared-objects) with `view: "files"` and `focusId` (the node of the file, for example
`f:shop/backend/Orders.cs`). Source folders appear as group nodes.

## get_cross_project_map {#get_cross_project_map}

> Cross-project map: the readable projects (each in its own database), the project links configured between them and the relations the
> linker resolved from one project into another, aggregated per project pair and kind. With focusProjectId the cross-project relations
> of that project are listed entity by entity. Entities of different projects are never merged; name-only resolutions and endpoint
> contract matches are inferred.

| Argument | Type | Default | Rules |
|---|---|---|---|
| `projectIds` | string[] | all readable | |
| `focusProjectId` | string | – | List this project's cross-project relations entity by entity. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | See above. |

**Result.** An [explorer graph](#shared-objects) with `view: "cross-project"`; project nodes carry `storage`, `status` and `counts`
(`documents`, `entities`, `relations`). With only one readable project, a note says <span class="ci-msg">Only one project is readable
or selected: there are no cross-project relations to show.</span>

## get_token_usage_summary {#get_token_usage_summary}

> Token usage summary (read-only): for a period, how many searches, tool calls, chat answers and API reads returned context, the tokens
> they returned, the tokens a client would have read without the index (the whole files of the hits, a conservative estimate) and the
> tokens saved, per day and per channel. Your own usage; administrators see the whole installation and may filter by project. Counts
> only: no query, passage or file name is stored.

| Argument | Type | Default | Rules |
|---|---|---|---|
| `range` | string | `30d` | `7d`, `30d`, `90d`, `365d` or `all` (since the oldest day with data) |
| `projectId` | string | all projects | administrators only |

**Result.** `range`, `from`, `to` (UTC days), `enabled` (whether the collection is on), `rawRetentionDays`, `oldestDay`, `ownOnly`,
`totals` (`calls`, `returnedTokens`, `naiveTokens`, `naiveCalls`, `naiveReturnedTokens`, `savedTokens`, `savedPercent`, `results`,
`durationMs`, `estimatedCalls`), `byDay[]` (`day`, `calls`, `returnedTokens`, `naiveTokens`, `savedTokens`), `byChannel[]` (`channel`,
`totals`), `estimationMethod` and `estimationVersion`; for administrators also `overhead` (the measured cost of the collection).
`returnedTokens` are characters / 4 (an estimate) except chat answers, which the chat model counted. See
[Token analytics](../user-guide/token-analytics) for how the figures are computed and what is stored. Calls of this tool are not
recorded themselves.

## get_build_state {#get_build_state}

> Read this ContextIndex host's build state (official, development or modified).

No arguments. **Result.** The text `official`, `development` or `modified` (not JSON). The same state is shown by
`GET /api/v1/admin/diagnostics` and `contextindex diagnostics`; plugins can require an official build, see
[Plugins](../administration/plugins.mdx).

## list_ui_contributions {#list_ui_contributions}

> The user interface plugins add to ContextIndex (extension point ui-contributions): pages, sections and cards on existing pages, top-bar
> items, settings sections and themes, with their keys, kinds, slots and stable UI ids. Administrators also see the contributions an
> administrator hid and those that are not available now (with the reason). Read-only: hiding and showing happen in the administration,
> the API or the CLI. Empty without a selected, licensed plugin.

No arguments. **Result.** A list with `key`, `point`, `pluginId`, `pluginName`, `id`, `kind`, `title`, `description`, `slot`, `audience`,
`icon`, `uiId`, `route`, `order`, `hidden`, `available` and `problem`. See [Plugin user interface](../administration/plugin-ui.mdx).

## list_plugin_data {#list_plugin_data}

> List what plugins stored in their data store (plugin API 1.6), read-only. Without pluginId: per plugin the number of entries, size,
> projects and whether it may write (writable is false after its licence ended: the data stays readable). With pluginId: the entries
> (project, collection, key, kind, size, SHA-256, version, ETag, tags, times; never the values) in pages (pass next as after).
> Administrators see every entry, other callers the entries of the projects they may read. Read values with export_plugin_data.

| Argument | Type | Default | Rules |
|---|---|---|---|
| `pluginId` | string | – | Without it: the usage of every plugin. |
| `projectId` | string | – | Only this project's entries. |
| `collection` | string | – | Only this collection. |
| `keyPrefix` | string | – | Only keys starting with this text. |
| `tag` | string | – | Only entries with this tag. |
| `limit` | integer | `50` | at most 500 entries per page |
| `after` | string | – | The `next` value of the previous page |

See [Plugin data](../administration/plugin-data.mdx).

## export_plugin_data {#export_plugin_data}

> Export a plugin's stored entries with their values (plugin API 1.6), read-only and audited: JSON values as JSON (json), binary values as
> Base64 (base64), with project, collection, key, version, ETag, tags and times. At most limit entries and about one megabyte of values per
> call (valuesTruncated: some values were left out; ask for fewer entries); pass next as after for the next page. Works after a plugin's
> licence ended. Administrators see every entry, other callers the entries of the projects they may read.

| Argument | Type | Default | Rules |
|---|---|---|---|
| `pluginId` | string | required | The plugin's manifest id |
| `projectId`, `collection`, `keyPrefix`, `tag` | string | – | The same filters as `list_plugin_data` |
| `limit` | integer | `100` | at most 500 entries per page |
| `after` | string | – | The `next` value of the previous page |

**Result.** `pluginId`, `entries[]` (`projectId`, `collection`, `key`, `kind`, `contentType`, `tags`, `version`, `eTag`, `size`, `sha256`,
`createdAt`, `updatedAt`, `expiresAt`, `createdBy`, `updatedBy`, and the value as `json` or `base64`), `next` and `valuesTruncated`.

## Plugin tools {#plugin-tools}

Plugins of the extension point `mcp-tools` can add their own tools. They appear in `tools/list` only while an administrator has selected
the provider under [Extension points](../administration/plugins.mdx#extension-points) and its licence allows it; a plugin cannot replace a
built-in tool. Plugin tools that only read are available to every caller. Plugin tools that change data are listed and callable only
on `/mcp`, with an API key or OAuth token that carries the scope `mcp:write`, and act within the projects the user may manage; the local
stdio server never offers them. Every call of a plugin tool is audited (`plugin.mcp-tool-called`, `plugin.mcp-tool-denied`). See
[Who may call it](./remote-mcp.md#authentication).

## Errors {#errors}

Invalid arguments and missing knowledge are returned as **tool results with `isError: true`**, not as protocol errors. The text is
`An error occurred invoking '<tool>': <message>`, for example
<span class="ci-msg">An error occurred invoking 'search_knowledge': Mode must be hybrid, keyword or semantic.</span>

| Message | Cause |
|---|---|
| <span class="ci-msg">No indexed entity matches '…'.</span> | No entity with this key or name (in the readable projects, after the filters). |
| <span class="ci-msg">'…' matches N entities. Use one of the keys. Candidates: …</span> | Ambiguous name; see [Entity keys](#entity-keys). |
| <span class="ci-msg">An entity key or name of 1-512 characters is required.</span> | Empty or too long `entity`. |
| <span class="ci-msg">Project '…' was not found or you do not have access to it.</span> | Unknown, disabled or unreadable project. |
| <span class="ci-msg">The query must contain 1-1000 characters.</span> | Empty or too long `query`. |
| <span class="ci-msg">Mode must be hybrid, keyword or semantic.</span> | Invalid `mode`. |
| <span class="ci-msg">Pagination is limited to the first 1000 results; refine the query.</span> | `page` too far. |
| <span class="ci-msg">direction must be downstream, upstream or both.</span> | Invalid `direction` (`trace_dependencies`, `get_impact_diagram`). |
| <span class="ci-msg" data-key="Svc_ExplorerDirectionInvalid">direction must be both, outgoing or incoming.</span> | Invalid `direction` (`get_file_dependencies`). |
| <span class="ci-msg" data-key="Svc_MinimumCertaintyInvalid">minimumCertainty must be verified, documented or inferred.</span> | Invalid `minimumCertainty`. |
| <span class="ci-msg">Specify a documentId, or a projectId together with a path (source/relative/path.md).</span> | `get_document` without a document. |
| <span class="ci-msg" data-key="DocumentNotFound">The document was not found or you do not have access to it.</span> | Unknown or unreadable document. |
| <span class="ci-msg">Authentication is required.</span> | The caller's account became unusable (for example locked) while the credential was still accepted. |
| <span class="ci-msg">The request could not be completed. The error has been logged.</span> | An unexpected server error; details are only in the server log. |

**How errors are logged and counted.** These errors are caused by the request (an unknown project, document or entity, no access,
invalid or missing arguments). The server logs them as one **Information** line without a stack trace, so a client that asks for a
document that does not exist does not fill the [Logs](../administration/logs) page, the log export, the alerts or the error counters with
errors. The [MCP analytics](../user-guide/mcp-analytics) count them as failed calls with the status the HTTP API uses for the same error
(400, 401, 403, 404 or 409). Only unexpected server errors are logged at **Error** with the stack trace; they count as status 500, and the
client gets the generic <span class="ci-msg">The request could not be completed. The error has been logged.</span>

A cancelled call (the client sends `notifications/cancelled` or closes the connection) stops the work on the server and is recorded as
cancelled in the analytics.

## Changes from the prototype {#changes-from-the-prototype}

Agents or prompts written for the hand-written stdio server of the prototype (before version 1) use other names:

| Prototype | Current |
|---|---|
| `trace_relations` (`entityId`; direct, documented candidate relations) | `get_entity_relationships` (direct relationships with certainty and evidence) or `trace_dependencies` (multi-level) |
| `get_index_statistics` | `get_project_information` (statistics) and `get_indexing_status` (runs, pending embeddings, problems) |
| `allProjects=true` on `search_knowledge` | Leave out `projectIds`: every readable project is searched |
| `projectId` on `search_knowledge` / `find_entities`, related projects added automatically | `projectIds` (array); linked projects only with `includeLinkedProjects=true` |
| `includeCandidates` on `analyze_impact` / `get_impact_diagram` | `includeInferred` |
| `entityId` (`<project>:table:<name>`) | `entity`: a key (`table:sales.orders`) or a name; restrict projects with `projectIds` |
| `limit` | `pageSize` + `page` (search, `find_entities`), `maxNodes` (graph tools), `limit` (`get_entity_relationships`) |
| `get_document` with `id` / `full` | `documentId` or `projectId` + `path`, with `startLine` / `endLine` / `maxLines` |
| Errors as `{ "error": … }` with `isError: false` | Errors as tool results with `isError: true` |

## Related pages {#related-pages}

- [MCP](./index.md) and [Connect a coding agent](./connect-a-client.md).
- [Remote MCP over HTTP](./remote-mcp.md): authentication, limits and HTTP errors.
- [Concepts](../getting-started/concepts.md): projects, sources, entities and relationships.
- [HTTP API](../http-api/index.md): the same knowledge over REST.
