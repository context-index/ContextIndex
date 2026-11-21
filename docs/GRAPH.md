# Architecture & graph explorer

The explorer (`/graph` in the web UI, `GET /api/v1/graph/explorer/…` in the [HTTP API](API.md#architecture--graph-explorer-cookie-or-api-key),
`get_architecture_map`, `get_file_dependencies` and `get_cross_project_map` over [MCP](MCP.md#tools)) shows the indexed knowledge
as interactive graphs. It is read-only and built only from indexed, source-backed facts: every relationship can be traced to the
file and lines it was found in. The absence of an edge does not prove the absence of a dependency.

## Views

| View | Route | Content |
|---|---|---|
| Architecture map | `/graph/architecture` | Projects → modules (top-level folders) → components: applications, modules (including the sub-projects, solutions and workspaces found in build manifests, with their `depends_on` edges, role certainty *verified*), services, background workers, API controllers with their endpoints, entry points, data access (DbContexts, repositories), database objects, features. Edges summarize the relations of the components' members (method calls, mappings, reads/writes); `crossBoundary` marks communication between modules or projects. |
| File graph | `/graph/files` | One project's source folders and directories (groups), files, and file-level dependencies derived from the relations of the entities each file defines (imports, references, calls, inheritance, EF mappings, documentation links), plus the database objects files read, write or map to. Focusing a file adds its outgoing and incoming dependencies, including relations from linked projects. Source folders show the Git mode, ref, branch and commit of the last index run; files carry branch, commit and the uncommitted flag. |
| Knowledge graph | `/graph/knowledge` | The neighbourhood of one entity (features, documents, classes, methods, services, tables, columns, foreign keys, triggers, procedures, endpoints, diagrams) up to a depth, in both or one direction; *include structure* also follows containment (table → columns, class → members). |
| Cross-project map | `/graph/cross-project` | One node per readable project with its database (`sqlite`, `postgresql`, `shared-*`), the project links configured by administrators (dotted, *declared*), and the relations the linker resolved from one project into another, aggregated per project pair. Expanding a project lists those relations entity by entity. |

## Sub-projects

Build manifests (solutions, project and package files) add one `module` entity per sub-project, solution and workspace, `contains`
relations from solutions/workspaces to their members, `depends_on` between sub-projects and `references` to external
`package:{ecosystem}/{name}` keys (see [ANALYZERS.md](ANALYZERS.md#build-manifests-and-project-structure) for keys and properties).
Every indexed file belongs to the sub-project whose `directory` property is its deepest ancestor, which answers "which project contains
file X". The compact form of this part of the graph is MCP `get_project_structure` and the *Structure* section of the project page.

## Evidence and certainty

- Every edge aggregates relations of the same kind between two nodes. `count` says how many evidence rows exist; up to six of
  the strongest are returned (document, line range, certainty, resolution, analyzer and provenance — scope, branch, commit,
  uncommitted). The evidence panel shows them with a source excerpt and a link to the read-only document view.
- Certainty is never upgraded: **verified** (parser/compiler), **documented** (stated by documentation), **inferred**
  (heuristic) and **unknown**. The canvas draws them differently (solid, blue, dashed, dotted) and the legend and the table name
  them, so color is never the only signal. By default the API, the file graph and the knowledge graph use verified and
  documented facts; the architecture and cross-project maps in the UI start with inferred relations included (and visibly
  dashed) because naming conventions and contract matches are part of the overview.
- Architecture roles carry a `roleCertainty`: *verified* when a compiler-resolved base type proves the role (`BackgroundService`,
  `IHostedService`, `DbContext`, `ControllerBase`, SignalR `Hub`) or an endpoint is exposed by the type, *documented* for kinds
  declared in documentation (applications, services, modules, features), *inferred* for naming conventions (`…Service`,
  `…Repository`, `…Client`, `Program`, `main`). Module boundaries are top-level folders (inferred).

## Identity and cross-project resolution

Nodes have stable, project-qualified ids: `e:{project}|{entity key}` (entities), `f:{project}/{source}/{path}` (files),
`d:…` (directories), `s:…` (source folders), `m:…` (modules), `p:{project}` (projects). Entities of different projects are never
merged — not even when they share a key or a name. A relationship leaves a project only when the linker resolved it, through a
configured project link, to an entity of the linked project (`crossProject`). Two refinements keep this explicit:

- relations resolved across projects **by name only** are reported as inferred;
- endpoints with exactly the same key (method + normalized route) in two projects connected by a `depends on` link are shown as an
  inferred `implemented_by` edge with resolution `link-key` (typically a client's REST call and the server endpoint). Projects
  without a link are never connected this way.

## Authorization

Every requested project is authorized individually (unknown or unreadable projects are reported as not found) and read from its
own database. Relations that the linker resolved into a project the caller cannot read are shown as unresolved references; the
cross-project map only contains readable projects and links between them. Projects whose database fails or times out are listed
in `failedProjects` and marked on their node; the rest of the graph is still returned (partial result, never cached).

## Large graphs

- **Server-side limits.** `depth`, `maxNodes` (default 150, at most the configured graph node limit) and `maxEdges` (default four
  per node) are capped by the graph limits in the system settings; at most 40 nodes can be expanded per request. Per request the
  file graph lists at most 20,000 files and analyzes the dependencies of at most 600, and every view reads at most 30,000 entity
  keys and 60,000 relation rows; the architecture map keeps at most 400 components per project. When a bound is hit the result
  says so (`truncated`, `omittedNodes`, `omittedEdges`, `scanLimitReached`, notes) and the UI shows a warning.
- **Lazy loading and clustering.** Nothing loads a whole repository by default: the file tree opens small directories
  automatically (up to about 40 visible children) and summarizes collapsed directories as one node whose edges aggregate the
  dependencies of its files; large architecture modules (more than 25 components, or more than fit the node limit) start collapsed.
  The client expands directories, modules, projects and entities on demand; the request carries the complete view state, so links
  are shareable and the server stays stateless.
- **Bounded traversal and cycles.** Traversals are breadth first with depth and node limits and batched per project database.
  Cycles are detected on the returned graph (strongly connected components); their edges are flagged `inCycle` and up to 20
  cycles are listed.
- **Cancellation and caching.** Every request is cancellable (closing or re-running a view in the UI cancels the previous load).
  Complete results are cached for 90 seconds per caller, readable projects, request and knowledge generation; partial results and
  the cross-project map (which depends on project links) are not cached. The canvas keeps node positions per view, so returning to
  a view or expanding a node does not rearrange what was already shown.

## User interface

- **Canvas.** [Cytoscape.js](https://js.cytoscape.org/) (MIT), self-hosted under `wwwroot/lib/cytoscape` — no CDN, works
  offline. The layout is deterministic: inside every group the members are ranked along their dependencies (left to right) and
  groups are packed as boxes, so the picture only depends on the graph. Pan by dragging, zoom with the wheel or the toolbar, fit,
  re-layout, optional edge labels. Double-click (or Enter) expands a node.
- **Keyboard.** The canvas is focusable: arrow keys move the selection to the nearest node in that direction, Enter expands,
  `+`/`-` zoom, `0` fits, Escape clears the selection. The table view is the complete accessible alternative.
- **Toolbar.** Find a node (name, key or path; matches are highlighted and the first one selected); group by structure, project,
  kind or not at all; show relationships of a minimum certainty; collapse/expand all groups; kind and project filter chips;
  Mermaid export of exactly what is shown (copy or download `.mmd`); graph or table view.
- **Evidence panel.** Node: kind, project, role and role certainty, definition location, key, database, group contents and its
  relationships in view, with actions to expand outgoing/incoming neighbours, focus, collapse a group, load a collapsed group's
  contents, open the source (read-only), open the entity page or the knowledge graph. Relationship: kind, count, flags
  (declared, cross-project, cycle, aggregated, cross-boundary) and the evidence rows with an excerpt of the first one.
- **Small screens.** Below 720 px the table replaces the canvas. The views use the design-system tokens in the dark and the
  light theme and are localized (all UI languages, docs/LOCALIZATION.md).

A 3D view is not offered: the graphs are layered dependency structures with grouping, which read better as 2D boxes and arrows,
and 3D navigation would make keyboard access, text legibility and the table equivalence worse.

## Performance

`tests/ContextIndex.IntegrationTests/Performance/GraphExplorerPerformanceTests.cs` writes a synthetic project of 4,000 files
(4,000 classes, 20,000 methods, 40,000 calls) and checks that every view stays within its node limit, returns in bounded time
and produces a bounded response.
