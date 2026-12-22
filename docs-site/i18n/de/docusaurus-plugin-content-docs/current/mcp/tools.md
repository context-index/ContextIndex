---
title: Tool-Referenz
description: Jedes MCP-Tool von ContextIndex mit seinen Argumenten (Typ, Standardwert, Grenzen), Ergebnisfeldern und Fehlermeldungen sowie Entitätsschlüsseln, Sicherheit und den gemeinsamen Belegfiltern der Graph-Tools.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex registriert die unten aufgeführten **eingebauten Tools**; jedes davon ist schreibgeschützt. Auf dem lokalen stdio-Server und am
entfernten `/mcp`-Endpunkt sind dieselben Tools verfügbar. Die Seite [Integrationen &amp; MCP](./connect-a-client.md#the-integrations-mcp-page) listet sie unter
<span class="ci-ui" data-key="McpTools">MCP-Tools</span> auf. Tools von Plugins erscheinen daneben nur, solange ein Administrator einen lizenzierten
Anbieter eingeschaltet hat; siehe [Plugin-Tools](#plugin-tools).
Diese Seite beschreibt jedes Argument und jedes Ergebnisfeld so, wie der Server sie implementiert. Die Tool-Beschreibungen in Anführungszeichen
entsprechen denen, die Agenten über `tools/list` erhalten.

Wenn ein Analysator ein verknüpftes Projekt angibt, enthält die aufgelöste Beziehung in `get_entity_relationships` das Feld `otherProjectId`. Graphkanten enthalten `targetProjectId`. Diese Felder geben das Projekt an, wenn derselbe Schlüssel in mehreren Projekten vorkommt. Der Graph-Explorer und `get_cross_project_map` zeigen das aufgelöste Ziel, wenn du beide Projekte lesen darfst.

## Auf einen Blick {#at-a-glance}

| Tool | Liefert | Typische Frage |
|---|---|---|
| [`search_documentation`](#search_documentation) | Abschnitte der Dokumentation von ContextIndex mit Links zu den Seiten | „Wie füge ich im Dashboard ein Projekt hinzu?“ |
| [`search_knowledge`](#search_knowledge) | Passagen aus Dokumentation und Code mit Quellenangaben | „Wo wird der Bestellstatus geändert?“ |
| [`get_document`](#get_document) | Den Text eines Dokuments nach Zeilenbereichen | „Zeige die Zeilen 40–80 von schema.sql.“ |
| [`get_json_value`](#get_json_value) | Einen Wert eines JSON-Dokuments per JSON Pointer, ohne die Datei zu lesen | „Was ist das Ergebnis von Fall 12 in evidence.json?“ |
| [`get_document_hierarchy`](#get_document_hierarchy) | Den nummerierten Dokumentationsbaum (1, 1.1, 1.1.2 …) | „Was steht unter Kapitel 1.2?“ |
| [`get_table_details`](#get_table_details) | Spalten, Schlüssel, Indizes, Trigger und Verwendungen einer Tabelle oder Sicht | „Wie sieht die Tabelle Orders aus und wer schreibt darin?“ |
| [`find_entities`](#find_entities) | Entitäten nach Namen: Tabellen, Klassen, Methoden, Endpunkte, Funktionen … | „Gibt es eine Klasse namens PaymentService?“ |
| [`get_entity_relationships`](#get_entity_relationships) | Die Definitionen und direkten Beziehungen einer Entität | „Was ruft OrderService auf und was ruft ihn auf?“ |
| [`trace_dependencies`](#trace_dependencies) | Einen mehrstufigen Abhängigkeitsgraphen | „Wovon hängt der Checkout bis zu einer Tiefe von drei Ebenen ab?“ |
| [`analyze_impact`](#analyze_impact) | Was von einer Änderung betroffen sein könnte, nach Art gruppiert | „Was funktioniert nicht mehr, wenn ich die Tabelle Orders ändere?“ |
| [`get_impact_diagram`](#get_impact_diagram) | Ein Mermaid-Flussdiagramm der Beziehungen | „Zeichne, was Orders verwendet.“ |
| [`get_project_structure`](#get_project_structure) | Teilprojekte, Projektmappen, Abhängigkeiten, Einstiegspunkte, Tests, Ordnerbaum | „Welche Projekte sind in der Projektmappe enthalten?“ |
| [`get_project_information`](#get_project_information) | Projekte, Quellordner, Git-Zustand, Verknüpfungen, Statistiken | „Welche Projekte sind indiziert?“ |
| [`get_indexing_status`](#get_indexing_status) | Ob der Index aktuell ist, der laufende Lauf pro Phase und Worker mit Restzeit, pausierte und letzte Läufe, Zustand des Vektorindex, Probleme | „Ist der Index aktuell?“ |
| [`get_architecture_map`](#get_architecture_map) | Module, Dienste, Controller, Datenzugriff und ihre Kommunikation | „Zeige die Architektur des Backends.“ |
| [`get_file_dependencies`](#get_file_dependencies) | Wovon eine Datei abhängt und was von ihr abhängt | „Wer verwendet Orders.cs?“ |
| [`get_cross_project_map`](#get_cross_project_map) | Beziehungen zwischen Projekten | „Wie sind die mobile App und die API verbunden?“ |
| [`get_token_usage_summary`](#get_token_usage_summary) | Die Tokens, die der Index zurückgegeben hat, und die Tokens, die ein Client ohne ihn gelesen hätte, pro Tag und Kanal | „Wie viele Tokens hat der Index diesen Monat gespart?“ |
| [`get_build_state`](#get_build_state) | Ob dieser Host ein offizieller, ein Entwicklungs- oder ein geänderter Build ist | „Ist das ein offizieller Build?“ |
| [`list_ui_contributions`](#list_ui_contributions) | Die Seiten, Abschnitte, Karten und Einstellungen, die Plugins der Oberfläche hinzufügen | „Welche Seiten fügt das Insights-Plugin hinzu?“ |
| [`list_plugin_data`](#list_plugin_data) | Was Plugins in ihrem Datenspeicher abgelegt haben, pro Plugin oder Eintrag für Eintrag | „Wie viele Daten hat jedes Plugin gespeichert?“ |
| [`export_plugin_data`](#export_plugin_data) | Die gespeicherten Einträge eines Plugins mit ihren Werten | „Exportiere, was das Review-Plugin für dieses Projekt gespeichert hat.“ |

## Prompt und Ressourcen {#prompt-and-resources}

Neben den Tools bietet der Server einen **Prompt** und **Ressourcen** für die Passagen an, die er zitiert. Beide sind immer eingeschaltet, auf dem
stdio-Server und auf `/mcp`; es gibt dafür keine Einstellung. Wie Clients sie anzeigen, steht unter
[Anklickbare Quellen in Programmierassistenten](./clickable-citations.md).

- **Prompt `cite_sources`** („Answer with numbered, clickable sources.“, keine Argumente). `prompts/list` listet ihn auf, und `prompts/get`
  gibt eine Nachricht zurück, die den Agenten bittet, nummerierte Quellen in der Reihenfolge der Belege mit den mitgelieferten anklickbaren
  `file:line`-Markdown-Links zu zitieren, bevorzugt die lokale Datei, wenn sie verfügbar ist, sonst das indizierte Dashboard. Derselbe Satz ist Teil der
  [Serveranweisungen](./index.md#what-the-server-tells-the-agent).
- **Ressourcenvorlage** `contextindex://project/{projectId}/file/{+path}` (Name `Indexed file`, `text/plain`), aufgeführt von
  `resources/templates/list`. `resources/read` akzeptiert eine solche URI mit einem optionalen Zeilenfragment (`#L12` oder `#L12-L40`) und gibt
  den indizierten Text dieser Zeilen zurück (höchstens etwa 4 MB; sonst <span class="ci-msg">This indexed passage is too large. Request a smaller line
  range.</span>). Auf unbekannte, nicht lesbare oder geänderte Passagen antwortet der Server mit dem Protokollfehler <span class="ci-msg">Indexed file not found.</span>
  Wie bei den Tools gelten die Projektberechtigungen des Aufrufers. Es gibt keine feste Liste von Ressourcen: Die URIs stammen aus den Quellenangaben.
- **Quellenangaben in Tool-Ergebnissen.** Siehe [Rückgabeformat der Ergebnisse](#result-format).

## Rückgabeformat der Ergebnisse {#result-format}

- Jeder Aufruf gibt **einen Textinhaltsblock** mit einem JSON-Dokument zurück (Namen in camelCase, Enum-Werte in Kleinbuchstaben). Felder mit dem Wert
  `null` werden weggelassen. `get_impact_diagram` ist die Ausnahme: Sein Text ist der Mermaid-Quelltext selbst.
- Die Tools, die Belege liefern (`search_knowledge`, `get_document`, `get_json_value`, `get_document_hierarchy`, `get_table_details`,
  `find_entities`, `get_entity_relationships`, `trace_dependencies`, `analyze_impact`, `get_impact_diagram`, `get_project_structure`,
  `get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`), fügen dem JSON-Dokument ein nummeriertes Array `citations` hinzu und
  geben dasselbe Dokument als `structuredContent` zurück (bei `get_impact_diagram`: `mermaid` plus `citations`). Jede Quellenangabe enthält `id`,
  `projectId`, `source`, `path`, `startLine`, `endLine`, `citation`, die `resourceUri` der Passage und, sofern verfügbar, `dashboardUrl`,
  `localUri` (eine passende Arbeitskopie unter den Arbeitsordnern des Clients), `freshness`, `excerpt` und einen fertigen Markdown-Link
  (`markdown`). Die ersten 20 Quellenangaben folgen dem Text ausserdem als `resource_link`-Blöcke. Welche Links erscheinen, richtet sich nach der
  Auswahl des Benutzers im Profil (lokale Datei, Dashboard oder beides); siehe [Anklickbare Quellen](./clickable-citations.md). Die übrigen Tools
  geben nur den JSON-Text zurück. Es gibt kein `outputSchema`.
- Jede Fundstelle enthält das Projekt, den Quellordner (`source`), den Pfad relativ zu diesem Ordner und Zeilennummern ab 1. Suchergebnisse
  enthalten ausserdem eine fertige Quellenangabe `citation` (`project/source/path:start-end`).
- Ergebnisse enthalten nur Projekte, die der Aufrufer lesen darf (beim lokalen stdio-Server alle aktivierten Projekte).

## Gemeinsame Konzepte {#common-concepts}

### Entitätsschlüssel und Namen {#entity-keys}

Die Graph-Tools nehmen eine `entity` (oder `table`) entgegen: entweder einen von anderen Tools zurückgegebenen **Schlüssel** oder einen **Namen**.

| Eingabe | Beispiel | Auflösung |
|---|---|---|
| Schlüssel | `table:sales.orders`, `type:shop.backend.order`, `endpoint:get /api/orders/{id}`, `feature:order management`, `module:billing` | Exakter Schlüssel. SQL-Schlüssel werden normalisiert (`table:dbo.Orders` → `table:dbo.orders`). Schlüssel dürfen Leerzeichen enthalten. |
| Name | `Orders`, `OrderService` | Namensabgleich ohne Beachtung der Gross-/Kleinschreibung. Ohne Treffer wird der Name als Tabellen-, Sicht-, Typ- und Funktionsschlüssel versucht. |
| Qualifizierter Name | `dbo.Orders`, `sales.Orders` | Abgleich anhand des letzten Segments, danach Vergleich mit dem qualifizierten Namensende. |

Dokumente und Abschnitte werden nicht anhand ihres Namens aufgelöst. Wenn ein Name mehreren Entitäten entspricht und keine davon eindeutig die
stärkere Definition ist, schlägt der Aufruf unter Angabe der Kandidaten fehl, zum Beispiel:
<span class="ci-msg">'Orders' matches 2 entities. Use one of the keys. Candidates: table:archive.orders (table, schema.sql:3), table:sales.orders (table, schema.sql:9)</span>
(höchstens 25 Kandidaten). Rufe das Tool erneut mit einem der Schlüssel auf oder schränke `projectIds` ein. Ein Entitätsschlüssel oder -name muss 1 bis 512 Zeichen lang sein.

### Sicherheit {#certainty}

| Wert | Bedeutung |
|---|---|
| `verified` | Durch einen Parser oder Compiler nachgewiesen (DDL-Constraint, aufgelöstes Roslyn-Symbol, Build-Manifest) |
| `documented` | Explizit in der Dokumentation angegeben (strukturierte Tabellen, Diagramme, Front Matter, dokumentiertes DDL, Links) |
| `inferred` | Heuristisch ermittelt (Namensübereinstimmung, Erwähnung im Text, Namenskonvention): nur eine mögliche Beziehung |
| `unknown` | Ziel oder Art unbestimmt: nicht aufgelöste oder mehrdeutige Referenzen |

Standardmässig verwenden die Graph-Tools **verifizierte und dokumentierte** Fakten. `includeInferred=true` fügt abgeleitete Fakten hinzu;
`minimumCertainty` (`verified`, `documented` oder `inferred`) legt die schwächste Sicherheit explizit fest und **überschreibt** `includeInferred`.
`minimumCertainty=verified` behält nur Fakten, die durch Code oder DDL nachgewiesen sind; ausgeschlossene Fakten werden in den Hinweisen zur Vollständigkeit gezählt. Jedes
Graph-Ergebnis gibt in `includedCertainty` an, was es verwendet hat (zum Beispiel `verified,documented`).

Beziehungen enthalten ausserdem eine `resolution`: `exact`, `name` (nur anhand des Namens aufgelöst), `ambiguous`, `unresolved`, `external` oder `pending`.

### Belegfilter {#common-filters}

Die meisten Tools akzeptieren dieselben drei Filter. Diese gelten für die **Belegdokumente** eines Fakts: Entitäten und Beziehungen werden
einmal pro Dokument gespeichert, in dem sie gefunden wurden. Ein Fakt wird berücksichtigt, wenn mindestens eines seiner Belegdokumente die Filter erfüllt. Eine Beziehung, die in einer
committeten Datei und in einer nicht committeten Kopie gefunden wurde, erfüllt daher `committedOnly` über die committete Datei, und nur dieser Beleg wird
zurückgegeben.

| Argument | Typ | Standardwert | Wirkung |
|---|---|---|---|
| `branch` | string | – | Nur Fakten mit Belegen aus Dokumenten, die aus diesem Git-Branch indiziert wurden. |
| `approvedOnly` | boolean | `false` | Nur Fakten mit Belegen aus freigegebenen (zentralen) Quellordnern; lokale Arbeitskopien werden ausgeschlossen. |
| `committedOnly` | boolean | `false` | Nur Fakten mit Belegen aus committeten Inhalten; nicht committete lokale Änderungen werden ausgeschlossen. |

Jede Belegfundstelle (`evidence`, `location`, `primaryLocation`) enthält `scope` (`local` oder `approved`), `branch`, `commit` und
`uncommitted`. Ergebnisse, deren Belege **nur** nicht committet sind, werden mit `uncommittedOnly: true` gekennzeichnet, Ergebnisse mit ausschliesslich lokalen Belegen
mit `localOnly: true` und Auswirkungseinträge, die nur über solche Beziehungen erreicht werden, mit `pathUncommitted: true`. Ohne Filter werden lokale und
nicht committete Fakten einbezogen und gekennzeichnet, damit Entwickler die Auswirkungen ihrer Arbeitskopie sehen; Agenten, die sich auf geprüftes
Wissen stützen müssen, übergeben `approvedOnly=true` und/oder `committedOnly=true`.

### Gemeinsame Ergebnisobjekte {#shared-objects}

**Fundstelle** (`primaryLocation`, `location`, `evidence`): `documentId`, `projectId`, `source`, `path`, `startLine`, `endLine`,
`certainty`, `scope`, `branch`, `commit`, `uncommitted`.

**Entitätsübersicht** (in `find_entities`, `get_entity_relationships`, `get_table_details`): `key`, `kind`, `name`, `qualifiedName`,
`projects`, `primaryLocation`, `definitions` (Anzahl der Definitionen), `certainty` (die stärkste), `uncommittedOnly`, `localOnly`.

**Definition**: `location`, `signature`, `description`, `properties` (zum Beispiel `{"schema": "sales"}`), `origin`.

**Beziehung** (in `get_entity_relationships`, `get_table_details`): `kind` (zum Beispiel `foreign_key`, `calls`, `reads`, `writes`,
`maps_to`, `on_table`), `direction` (`outgoing` oder `incoming`), `otherKey`, `otherName`, `otherKind`, `certainty`, `resolution`,
`evidence`, `description`, `crossProject`, `uncommittedOnly`, `localOnly`.

**Graphknoten** (in `trace_dependencies`, `analyze_impact`): `key`, `kind`, `name`, `projects`, `distance` (Schritte vom Start),
`resolved`, `location`, `uncommittedOnly`, `localOnly`.

**Graphkante**: `from`, `to`, `kind`, `certainty`, `resolution`, `evidence`, `crossProject`, `uncommittedOnly`, `localOnly`.

**Vollständigkeit** (Graph-Tools): `truncated`, `unresolvedReferences`, `ambiguousReferences`, `excludedInferredEdges`, `cyclesDetected`,
`notes` (Erklärungen in natürlicher Sprache wie <span class="ci-msg">The node limit was reached; the result is truncated.</span>) und
`isComplete` (true, wenn nichts gekürzt, nicht aufgelöst oder mehrdeutig war).

**Explorer-Graph** (`get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`):

| Feld | Inhalt |
|---|---|
| `view` | `architecture`, `files` oder `cross-project` |
| `nodes[]` | `id` (innerhalb der Ansicht stabil, zum Beispiel `m:shop/backend`; übergib sie in `expand`), `kind`, `category`, `label`, `key`, `projectId`, `parent`, `isGroup`, `collapsed`, `memberCount`, `counts` (Mitglieder nach Art), `summary`, `role`, `roleCertainty`, `certainty`, `location`, `resolved`, `focus`, `distance`, `expandable`, `storage`, `status`, `uncommittedOnly`, `localOnly`, `properties` |
| `edges[]` | `id`, `source`, `target`, `kind`, `certainty`, `verified`, `inferredOnly`, `resolution`, `count` (in der Kante zusammengefasste Beziehungen), `aggregated`, `crossProject`, `crossBoundary` (zwischen Modulen oder Projekten), `inCycle`, `declared`, `uncommittedOnly`, `localOnly`, `evidence[]` (`location`, `fromKey`, `toKey`, `fromName`, `toName`, `kind`, `certainty`, `resolution`, `origin`, `description`) |
| `focusId` | Der Knoten der fokussierten Datei oder des fokussierten Projekts |
| `cycles` | Listen von Knoten-IDs, die einen Zyklus bilden |
| `completeness` | `truncated`, `nodeLimit`, `edgeLimit`, `omittedNodes`, `omittedEdges`, `filteredNodes`, `depthLimitReached`, `scanLimitReached`, `unresolvedReferences`, `excludedInferred`, `cyclesDetected`, `notes`, `isComplete` |
| `includedCertainty` | Die verwendeten Sicherheitsstufen |
| `projects`, `failedProjects`, `partial` | Die einbezogenen Projekte (`id`, `name`, `storage`, `status`: `searched` oder `failed`), diejenigen mit einem Datenbankfehler und ob das Ergebnis unvollständig ist |
| `nodeKinds`, `relationKinds`, `branches` | Die vorhandenen Arten und Branches (zum Filtern) |
| `elapsedMs`, `generation` | Dauer und die Indexgeneration, aus der das Ergebnis erstellt wurde |

### Grenzen {#limits}

| Grenze | Standardwert | Maximum | Einstellung |
|---|---|---|---|
| Suchergebnisse pro Seite | 10 | 50 | `SearchDefaultPageSize`, `SearchMaxPageSize` |
| Über Seiten abrufbare Suchergebnisse | – | die ersten 1000 | – |
| `find_entities` pro Seite | 25 | 100 | – |
| Graphtiefe (`trace_dependencies`, `analyze_impact`, `get_impact_diagram`) | 3 | 8 | `GraphDefaultDepth`, `GraphMaxDepth` |
| Graphknoten (`trace_dependencies`, `analyze_impact`) | 100 | 1000 | `GraphDefaultNodeLimit`, `GraphMaxNodeLimit` |
| Explorer-Knoten (`get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`) | 150 | 1000 (`GraphMaxNodeLimit`) | Kanten: vier pro Knoten |
| `get_entity_relationships` pro Richtung | 50 | 500 | – |
| `get_document`-Zeilen pro Aufruf | 400 | 2000 | – |
| `get_document_hierarchy`-Knoten / -Tiefe | 300 / 6 | 5000 / 20 | – |
| `get_project_structure`-Teilprojekte und -Ordner | 200 | 1000 | – |

Werte über einem Maximum werden auf dieses gesenkt (kein Fehler); Werte unter 1 werden auf 1 angehoben. Die Einstellungen sind Systemeinstellungen der
Administratoren (siehe [Einstellungen](../administration/settings.mdx)).

## search_documentation {#search_documentation}

> Search ContextIndex's own documentation (the version of this server): how ContextIndex and its dashboard work, their
> pages, settings and features, installation, MCP, API and CLI. Use it first for every question about ContextIndex
> itself and give the page url with the answer; when no result covers the question, say that the documentation does not
> cover it instead of guessing. It never searches the user's projects (use search_knowledge for those).

| Argument | Typ | Standardwert | Regeln |
|---|---|---|---|
| `query` | string | **erforderlich** | Die gesuchten Wörter. Der Produktname und Fragewörter werden ignoriert. |
| `language` | string | `en` | `en`, `de`, `fr`, `es`, `it`, `pt`, `tr`, `el` oder `ar`. Ein unbekannter Code bedeutet Englisch; ohne Treffer in einer Sprache antworten die englischen Seiten. |
| `limit` | integer | `5` | Wird auf 1–10 begrenzt. |

**Ergebnis.** `query`, `results[]` (`title`, `url`, `text`) und, wenn nichts passt, `note`. Die Seiten sind die Dokumentation der Version des Servers und in ihm enthalten: Es wird kein Projekt gelesen, und weder ein Modell noch das Netzwerk sind nötig. `url` zeigt auf die Dokumentationswebsite (`ContextIndex:Documentation:BaseUrl`) und ist leer, wenn die Links zur Dokumentation abgeschaltet sind.

## search_knowledge {#search_knowledge}

> Search indexed documentation and source code (hybrid keyword + semantic by default) in one, several or all accessible projects, even
> when they use different databases. Every result names its originating project (projectId, projectName), source, path, exact line
> numbers and a citation; failedProjects lists projects whose database could not be searched (partial result); reranking (present when a
> search reranker is configured) tells whether it re-ordered the leading results (status applied, fallback or skipped; reranked results
> carry reranked and rerankScore). Use get_document for full text. Queries may be in any language supported by the embedding model (e.g.
> English, German, French, Italian).

| Argument | Typ | Standardwert | Regeln |
|---|---|---|---|
| `query` | string | **erforderlich** | 1 bis 1000 Zeichen (nach Entfernen führender und nachfolgender Leerzeichen). |
| `projectIds` | string[] | alle lesbaren Projekte | Unbekannte, deaktivierte oder nicht lesbare IDs lassen den Aufruf fehlschlagen. |
| `mode` | string | `hybrid` | `hybrid`, `keyword` oder `semantic`. |
| `page` | integer | `1` | Zählung ab 1. |
| `pageSize` | integer | `10` | Auf 1–50 begrenzt (das konfigurierte Maximum). |
| `documentKinds` | string[] | – | Dokumentarten wie `markdown`, `text`, `html`, `csharp`, `sql`, `typescript`, `yaml` oder eine Gruppe: `documentation` (auch `docs`: Markdown, Text, HTML, SVG, Mermaid), `code` (jede Programmiersprache ausser SQL), `schema` (`sql`), `configuration` (auch `config`). Ohne Beachtung der Gross-/Kleinschreibung. Die Art ergibt sich aus der Datei, nicht aus dem Ordner: Eine Markdown-Datei in einem als Code indizierten Ordner ist `markdown` und gehört zu `documentation`. |
| `branch` | string | – | Nur Dokumente, die aus diesem Git-Branch indiziert wurden. |
| `pathPrefix` | string | – | Nur Pfade, die mit diesem Präfix beginnen (`docs/` oder `source/docs/`; umgekehrte Schrägstriche werden akzeptiert). |
| `includeLinkedProjects` | boolean | `false` | Auch Projekte durchsuchen, die von den ausgewählten Projekten aus verknüpft sind. |
| `approvedOnly` | boolean | `false` | Nur freigegebene (zentrale) Quellordner. |
| `committedOnly` | boolean | `false` | Dokumente mit nicht committeten lokalen Änderungen ausschliessen. |
| `collapseDuplicates` | boolean | `false` | Identische Passagen, die in mehreren Projekten gefunden wurden, zu einem Ergebnis zusammenführen; die weiteren Fundstellen werden in `alsoFoundIn` aufgeführt. |

**Ergebnis.** `query`, `modeRequested`, `modeUsed`, `page`, `pageSize`, `totalResults`, `hasMore`, `projectsSearched`, `results[]`,
`relatedEntities[]`, `warnings[]`, `elapsedMs`, `projects[]` (`id`, `name`, `storage`, `status`: `searched` oder `failed`, `error`),
`failedProjects[]` (`projectId`, `reason`), `partial` und, nur solange für die Projekte ein Such-Reranker ausgewählt ist, `reranking`
(`status`: `applied`, `fallback` oder `skipped`; `reranker`, `name`, `candidates`, `durationMs`, `reason`; siehe
[Neuordnung](../user-guide/search#reranking)).

Jedes Ergebnis: `documentId`, `chunkId`, `projectId`, `projectName`, `storage` (`sqlite`, `postgresql`, `shared-sqlite` oder
`shared-postgresql`), `source`, `path`, `title`, `kind`, `headingPath`, `startLine`, `endLine`, `excerpt` (höchstens 8 Zeilen),
`excerptStartLine`, `excerptEndLine`, `score`, `matchedBy` (`keyword`, `semantic` oder `hybrid` für beides), `branch`, `commit`,
`uncommitted`, `scope`, `otherMatchesInDocument`, `citation`, `alsoFoundIn[]` (`projectId`, `source`, `path`, `startLine`,
`documentId`) und, nachdem ein Reranker es neu geordnet hat, `reranked` (`true`) und `rerankScore` (die Bewertung des Rerankers; `score` bleibt
die fusionierte Relevanz). `relatedEntities[]`: `key`, `kind`, `name`, `projectId`, `documentId`, `location` (`path:line`), `relations`.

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

`modeUsed` unterscheidet sich von `modeRequested`, wenn für die hybride Suche keine Vektoren für die ausgewählten Projekte vorhanden sind: Die Suche verwendet ausschliesslich Stichwörter und
`warnings` meldet <span class="ci-msg">Semantic search is unavailable for the selected projects; results are keyword-only.</span> Weitere
Warnungen nennen Projekte ohne Embedding-Modell, ein nicht verfügbares Modell oder Projekte mit einem Datenbankfehler (deren Ergebnisse fehlen
und `partial` ist true). Ohne lesbare Projekte ist das Ergebnis leer und enthält die Warnung <span class="ci-msg">No readable projects match
the request.</span>

## get_document {#get_document}

> Read an indexed document (by documentId, or projectId + path) with line-range paging. Content is returned exactly as indexed with its
> 1-based start line. For an attachment (PDF, Word, PowerPoint, Excel file or image) content is its extracted text (parts start with lines
> such as 'Page 3', 'Slide 4 › Title', 'Sheet Revenue'); attachment describes the file (format, size, pages or slides, image dimensions) and
> downloadLink is a short-lived link to the original file (no raw bytes are returned; the link is audited and expires after a few minutes).

| Argument | Typ | Standardwert | Regeln |
|---|---|---|---|
| `documentId` | integer | – | Aus einem Suchergebnis. Entweder dieses Argument oder `projectId` mit `path`. |
| `projectId` | string | – | Mit `path`. |
| `path` | string | – | Relativ zum Quellordner, optional mit dem Namen des Quellordners als Präfix (`docs/orders.md`). |
| `startLine` | integer | `1` | Erste Zeile (Zählung ab 1). |
| `endLine` | integer | – | Letzte Zeile. |
| `maxLines` | integer | `400` | Auf 1–2000 begrenzt. |
| `includeOutline` | boolean | `false` | Die Überschriftengliederung hinzufügen. |

**Ergebnis.** `document` (`documentId`, `projectId`, `source`, `path`, `title`, `kind`, `numbering`, `language`, `lineCount`, `sizeBytes`,
`branch`, `commit`, `uncommitted`, `scope`, `indexedAt`, `modifiedAt`, `analysisStatus`), `startLine`, `endLine`, `totalLines`,
`truncated`, `nextStartLine` (bei Kürzung: die als Nächstes anzufordernde Zeile), `content` und auf Anfrage `outline[]` (`numbering`, `title`,
`level`, `startLine`, `endLine`). Bei Anhängen zusätzlich `attachment` (`documentId`, `format`, `type`, `mediaType`, `sizeBytes`, `title`,
`parts`, `partKind`, `width`, `height`, `previewable`, `downloadUrl`, `previewUrl`) und `downloadLink` (`url`, `absoluteUrl`, `expiresAt`,
`fileName`, `mediaType`, `sizeBytes`): siehe [Anhänge](../user-guide/attachments.md#download-links). Jeder ausgestellte Link wird protokolliert
(`attachment.download-link-issued`). Suchergebnisse (`search_knowledge`) tragen `attachment` bei Passagen von Anhängen und `attachments[]`
für die Bilder und Dateien, die eine Markdown- oder HTML-Passage zeigt oder verlinkt.

Fehler: <span class="ci-msg">Specify a documentId, or a projectId together with a path (source/relative/path.md).</span> ·
<span class="ci-msg" data-key="DocumentNotFound">Das Dokument wurde nicht gefunden oder du hast keinen Zugriff darauf.</span>

## get_json_value {#get_json_value}

> Read one value of an indexed JSON document by JSON Pointer (RFC 6901, e.g. /cases/12/result) without reading the whole file: its JSON
> text as indexed (truncated at maxCharacters), type, line range, size, value hash and the pointers of its first members or elements to
> drill down. Search results of JSON files carry the pointer of each chunk as their heading path; JSON value entities (kind json_value)
> carry it as their qualified name.

| Argument | Typ | Standardwert | Regeln |
|---|---|---|---|
| `pointer` | string | `""` | `/cases/12/result`; in einem Schlüssel steht `~1` für einen Schrägstrich und `~0` für eine Tilde; leer: das ganze Dokument. |
| `documentId` | integer | – | Aus einem Suchergebnis. Entweder dieses Argument oder `projectId` mit `path`. |
| `projectId` | string | – | Mit `path`. |
| `path` | string | – | Relativ zum Quellordner, optional mit dem Namen des Quellordners als Präfix (`docs/evidence.json`). |
| `maxCharacters` | integer | `20000` | Auf 100–200000 begrenzt. |
| `maxChildren` | integer | `50` | Auf 0–500 begrenzt. |

**Ergebnis.** `document` (wie bei `get_document`) und `value`: `pointer`, `found`, `kind` (`object`, `array`, `string`, `number`,
`boolean`, `null`), `startLine`, `endLine`, `json`, `truncated`, `sizeBytes`, `childCount`, `children[]` (Pointer), `childrenTruncated`,
`hash` (16 Hexadezimalziffern; derselbe wie der `valueHash` der Entität) und, wenn nichts gefunden wurde, `error` (der Pointer existiert
nicht, oder das JSON ist davor ungültig). Der Wert wird als Stream aus dem Index gelesen: Eine JSON-Datei von 45 MB wird nie auf einmal
geladen. Nur lesend.

Fehler: <span class="ci-msg">A JSON Pointer is empty or starts with '/', e.g. /cases/12/result.</span> ·
<span class="ci-msg" data-key="DocumentNotFound">Das Dokument wurde nicht gefunden oder du hast keinen Zugriff darauf.</span>

## get_document_hierarchy {#get_document_hierarchy}

> Documentation hierarchy derived from numbered headings (e.g. 1.2.3) and document structure, with missing/ambiguous parent detection.
> Not a code dependency graph.

| Argument | Typ | Standardwert | Regeln |
|---|---|---|---|
| `projectId` | string | **erforderlich** | |
| `documentId` | integer | – | Nur ein Dokument (dann werden auch nicht nummerierte Überschriften einbezogen). |
| `numberingPrefix` | string | – | Nur der Teilbaum dieser Nummerierung, zum Beispiel `1.2`. |
| `includeUnnumbered` | boolean | `false` | Nicht nummerierte Überschriften einbeziehen. |
| `maxDepth` | integer | `6` | Auf 1–20 begrenzt. |
| `maxNodes` | integer | `300` | Auf 1–5000 begrenzt. |

**Ergebnis.** `projectId`, `roots[]`, `issues[]`, `totalSections`, `returnedNodes`, `truncated` und der Hinweis `note` <span class="ci-msg">Documentation
hierarchy derived from heading numbering and document structure. It is not a code dependency graph.</span> Jeder Knoten: `sectionId`,
`documentId`, `path`, `numbering`, `title`, `level`, `startLine`, `endLine`, `parentResolution` (`structural` = dasselbe Dokument,
`same-directory`, `source` = derselbe Quellordner, `none` = Wurzel oder fehlender übergeordneter Abschnitt), `issues` und `children[]`. Jedes Problem: `type` (zum
Beispiel `missing-parent`), `sectionId`, `path`, `numbering`, `message` (<span class="ci-msg">No section numbered 1 exists for
1.1.</span>, <span class="ci-msg">Parent 1.2 of 1.2.3 is ambiguous (2 candidates).</span>), `candidates`.

## get_table_details {#get_table_details}

> Consolidated database table/view details: columns, primary/foreign keys, indexes, triggers, code and SQL that read or write it, and
> documentation — each with source provenance (scope, branch, commit, uncommitted) and certainty.

| Argument | Typ | Standardwert | Regeln |
|---|---|---|---|
| `table` | string | **erforderlich** | Name oder Schlüssel: `Orders`, `dbo.Orders`, `table:dbo.orders`. |
| `projectIds` | string[] | alle lesbaren | |
| `includeInferred` | boolean | `false` | Mögliche Verwendungen wie Erwähnungen im Text einbeziehen. |
| `minimumCertainty` | string | – | Siehe [Sicherheit](#certainty). |
| `branch`, `approvedOnly`, `committedOnly` | | | Siehe [Belegfilter](#common-filters). |

**Ergebnis.** `table` (Entitätsübersicht), `definitions[]`, `columns[]` (`name`, `dataType`, `nullable`, `primaryKey`, `foreignKey`,
`references` – der Schlüssel der referenzierten Spalte, `description`, `sources` wie `database/schema.sql:10 (verified, uncommitted)`),
`foreignKeys[]`, `referencedBy[]`, `indexes[]`, `triggers[]`, `usedBy[]` (Code und SQL, die die Tabelle lesen oder in sie schreiben), `documentation[]`
(alle als Beziehungen) und `notes[]` (zum Beispiel, dass abgeleitete Verwendungen ausgeschlossen wurden).

## find_entities {#find_entities}

> Find technical entities (tables, columns, triggers, procedures, classes, methods, endpoints, features, services, ...) by name.
> Locations carry scope (local/approved), branch, commit and uncommitted; entities defined only in uncommitted files are labelled
> uncommittedOnly.

| Argument | Typ | Standardwert | Regeln |
|---|---|---|---|
| `name` | string | **erforderlich** | Ein Name oder Teil eines Namens (ohne Beachtung der Gross-/Kleinschreibung). Ein einfacher Name (`Dictionary`, `TryInsert`) trifft Entitätsnamen; ein qualifizierter mit `.`, `:` oder `/` (`Collections.Generic.Dictionary`, `sales.orders`, `table:sales.orders`) trifft auch Entitätsschlüssel, zum Beispiel die Member eines passenden Typs. |
| `kinds` | string[] | alle | Zum Beispiel `table`, `view`, `trigger`, `procedure`, `class`, `interface`, `method`, `endpoint`, `feature`, `service`. |
| `projectIds` | string[] | alle lesbaren | |
| `exact` | boolean | `false` | Exakter Namensabgleich ohne Beachtung der Gross-/Kleinschreibung. |
| `page` | integer | `1` | |
| `pageSize` | integer | `25` | Auf 1–100 begrenzt. |
| `branch`, `approvedOnly`, `committedOnly` | | | Siehe [Belegfilter](#common-filters). |

**Ergebnis.** `page`, `pageSize`, `hasMore` und `entities[]` (Entitätsübersichten). Kein Treffer ergibt eine leere Liste, keinen Fehler. Die Reihenfolge:

1. Wie der Name passt: zuerst derselbe Name, dann Namen, die mit ihm beginnen, dann Namen, die ihn enthalten (danach, bei qualifizierten
   Namen, Treffer nur im Schlüssel).
2. Definitionen benannter Dinge (Anwendungen, Dienste, Module, Endpunkte, Typen, Tabellen, Sichten, Prozeduren) vor Membern (Methoden,
   Konstruktoren, Eigenschaften, Felder, Spalten), Dokumente und Abschnitte zuletzt.
3. Die exakte Schreibweise (`Span` vor einem Feld `span`).
4. Wo die Definition liegt, anhand des Pfads: die Implementierung vor generiertem Code (`*.g.cs`, `*.Designer.cs`, `*.pb.go`,
   `generated/`), Quellen von Referenzassemblys (ein Ordner `ref/`), Beispielen (`samples/`, `examples/`, `benchmarks/`) und Tests.
5. Sichtbarkeit (public vor internal und private), Sicherheit, der kürzere Name, dann Art und Name.

Eine Entität, die in mehreren Dateien definiert ist (ein Typ, der in einer Referenzassembly-Quelle deklariert und in `src/` implementiert
ist, eine partielle Klasse), ist ein einziger Eintrag; ihr `primaryLocation` ist die stärkste Definition und, unter gleich sicheren, die
Implementierung.

## get_entity_relationships {#get_entity_relationships}

> An entity's definitions and its direct incoming/outgoing relationships with certainty (verified, documented, inferred, unknown) and
> evidence locations (scope, branch, commit, uncommitted). Verified and documented only unless includeInferred or
> minimumCertainty=inferred is set.

| Argument | Typ | Standardwert | Regeln |
|---|---|---|---|
| `entity` | string | **erforderlich** | Schlüssel oder Name; siehe [Entitätsschlüssel](#entity-keys). |
| `projectIds` | string[] | alle lesbaren | |
| `includeInferred` | boolean | `false` | Damit werden auch nicht aufgelöste Referenzen aufgelistet. |
| `limit` | integer | `50` | Beziehungen pro Richtung, auf 1–500 begrenzt. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Siehe oben. |

**Ergebnis.** `entity` (Zusammenfassung), `definitions[]`, `outgoing[]`, `incoming[]` (Beziehungen), `children[]` (enthaltene Entitäten, etwa die
Spalten einer Tabelle), `truncated` (mehr Beziehungen als `limit`) und `notes[]`.

## trace_dependencies {#trace_dependencies}

> Multi-level dependency traversal from an entity: downstream (what it depends on), upstream (what depends on it) or both. Bounded,
> deterministic, with cycle detection and completeness notes. Edges backed only by uncommitted local changes are labelled
> uncommittedOnly.

| Argument | Typ | Standardwert | Regeln |
|---|---|---|---|
| `entity` | string | **erforderlich** | Schlüssel oder Name. |
| `direction` | string | `downstream` | `downstream` (auch `outgoing`), `upstream` (auch `incoming`, `reverse`) oder `both`. |
| `depth` | integer | `3` | Auf 1–8 begrenzt. |
| `relationKinds` | string[] | alle | Zum Beispiel `calls`, `reads`, `writes`, `foreign_key`, `references`, `depends_on`. |
| `includeInferred` | boolean | `false` | |
| `includeUnresolved` | boolean | `false` | Nicht aufgelöste Referenzen als Knoten hinzufügen. |
| `maxNodes` | integer | `100` | Auf 1–1000 begrenzt. |
| `projectIds`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Siehe oben. |

**Ergebnis.** `root` (Knoten), `direction`, `depth` (wie angewendet), `nodes[]`, `edges[]`, `cycles[]` (Listen von Schlüsseln), `unresolvedEdges[]`
(höchstens 100), `completeness` und `includedCertainty`. `trace_dependencies` auf `module:<name>` folgt `depends_on` zwischen Teilprojekten.

## analyze_impact {#analyze_impact}

> Which applications, services, classes, endpoints, tables, triggers, procedures, features and documents may be affected by changing an
> entity. Grouped by kind with dependency paths, weakest-link certainty, evidence and an explicit completeness assessment. Inferred
> relationships only on request; items reached only through uncommitted local changes are labelled pathUncommitted.

| Argument | Typ | Standardwert | Regeln |
|---|---|---|---|
| `entity` | string | **erforderlich** | Schlüssel oder Name, zum Beispiel `table:dbo.orders` oder `Orders`. |
| `projectIds` | string[] | alle lesbaren | |
| `depth` | integer | `3` | Auf 1–8 begrenzt. |
| `includeInferred` | boolean | `false` | |
| `maxNodes` | integer | `100` | Betroffene Entitäten, auf 1–1000 begrenzt. |
| `includeDiagram` | boolean | `false` | Zusätzlich ein Mermaid-Diagramm in `mermaid` zurückgeben. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Siehe oben. |

Eine Änderung an einer Entität ändert auch ihre Teile: Die Analyse geht von der Entität **und** ihren enthaltenen Teilen aus (den Spalten einer Tabelle, den
Membern einer Klasse), die in `includedParts` aufgelistet sind.

**Ergebnis.** `target` (Knoten), `includedParts[]`, `affectedProjects[]`, `groups[]` (`kind`, `count`, `items[]`), `unresolvedEdges[]`,
`cycles[]`, `completeness`, `includedCertainty`, `mermaid` (auf Anfrage) und der `disclaimer` <span class="ci-msg">Derived from indexed,
source-backed evidence only. Absence of a result does not prove absence of a dependency.</span> Jedes Element: `entity` (Knoten), `distance`,
`pathCertainty` (die schwächste Sicherheit entlang des Pfads), `pathUncommitted`, `explanation` (die Abhängigkeitskette in Worten) und `path[]`
(Kanten).

## get_impact_diagram {#get_impact_diagram}

> Mermaid flowchart of an entity's relationship graph (solid = verified/documented, dotted = inferred/unresolved).

| Argument | Typ | Standardwert | Regeln |
|---|---|---|---|
| `entity` | string | **erforderlich** | Schlüssel oder Name. |
| `direction` | string | `upstream` | `upstream`, `downstream` oder `both` (beachte den abweichenden Standardwert). |
| `depth` | integer | `3` | Auf 1–8 begrenzt. |
| `includeInferred` | boolean | `false` | |
| `projectIds`, `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Siehe oben. |

**Ergebnis.** Mermaid-Quelltext (kein JSON), zum Beispiel:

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

| Argument | Typ | Standardwert | Regeln |
|---|---|---|---|
| `projectId` | string | jedes lesbare Projekt (höchstens 10) | ID oder Name. |
| `depth` | integer | `2` | Tiefe des Ordnerbaums, 0–4; `0` lässt ihn weg. |
| `includePackages` | boolean | `false` | Die externen Pakete jedes Teilprojekts mit Versionen auflisten (sonst nur Anzahlen). |
| `maxNodes` | integer | `200` | Teilprojekte und Ordnerknoten pro Projekt, 1–1000. |

**Ergebnis.** `projects[]` und `notes[]` (zum Beispiel <span class="ci-msg">Only the first 10 of 12 readable projects are described; pass
projectId for another one.</span>). Pro Projekt: `projectId`, `projectName`, `subProjectCount`, `solutions[]` (`key`, `name`, `kind`:
`solution` oder `workspace`, `ecosystem`, `manifest`, `members` – Solution-Mitglieder als `folder/name`), `subProjects[]`, `dependencies[]`
(`from`, `to`, `external`), `entryPoints[]` (`name`, `type`, `certainty`: aus dem Manifest verifiziert oder aus einer `main`-Funktion oder
`Program`-Klasse abgeleitet, `location`), `testProjects[]`, `folderTree[]` (`path`, `depth`, `files`, `kinds`, `subProject`), `sourceFolders[]`
(`name`, `kind`, `enabled`, `gitMode`, `gitRef`, `path` – nur für Verwalter, `lastIndexedAt`), `indexedFiles`, `truncated`, `notes[]`.

Jedes Teilprojekt: `key`, `name`, `ecosystem`, `type` (`web`, `worker`, `console`, `desktop`, `app`, `apphost`, `library`, `test`),
`frameworks`, `sdk`, `outputType`, `assemblyName`, `language`, `version`, `description`, `path`, `manifest`, `manifestLine`,
`certainty`, `files`, `filesByKind`, `dependsOn[]`, `usedBy[]`, `packageCount` und mit `includePackages` auch `packages[]` (`name`,
`version`, `scope`).

:::tip[Fragen zur Struktur]

„Hat X Teilprojekte?“, „Welche Projekte sind in der Solution?“, „Welche Module gibt es?“, „Was hängt von Y ab?“ und „Wie ist X
organisiert?“ beantwortet `get_project_structure`. `get_project_information` listet die **in ContextIndex konfigurierten
Quellordner** auf, die nicht die Teilprojekte des Projekts sind. `get_architecture_map` zeigt dieselben Teilprojekte als `module`-Knoten in einem
Graphen zusammen mit Diensten, Controllern und Datenzugriff.

:::

## get_project_information {#get_project_information}

> Without projectId: list accessible projects with statistics. With projectId: source folders, Git branch/commit, links to other
> projects, document/entity/relationship statistics, embedding model and a short subProjects summary (names and types of the
> sub-projects found in build manifests). The configured source folders are not the project's sub-projects: for sub-projects,
> solutions, modules, dependencies between them and the folder structure call get_project_structure.

| Argument | Typ | Standardwert | Regeln |
|---|---|---|---|
| `projectId` | string | – | Ohne Angabe: eine Liste aller lesbaren Projekte. |

**Ergebnis.** Eine Liste von Projekten oder ein einzelnes Projekt mit: `id`, `name`, `enabled`, `indexingMode`, `folders[]` (`id`, `name`, `kind`,
`enabled`, `path` – nur für Verwalter, `gitMode`, `gitRef`, `scope`, `lastIndexedAt`, `lastIndexedBranch`, `lastIndexedCommit`),
`linkedProjects[]`, `documents`, `chunks`, `entities`, `relations`, `unresolvedRelations`, `embeddedChunks`, `documentsByKind`,
`entitiesByKind`, `relationsByCertainty`, `lastIndexedAt`, `lastRunStatus` und `storage`. Mit `projectId` zusätzlich `embeddingModel` und
`subProjects` (`count`, `items[]` mit `name`, `type`, `ecosystem` und einem `hint`, `get_project_structure` aufzurufen).

## get_indexing_status {#get_indexing_status}

> Indexing state (read-only): whether each project's index is up to date; the running run with an overall progress and ETA, its concurrent
> stages (scan, parse, write, corpus, link, embed, vector-index) each with counts, throughput, ETA and per-worker progress; paused runs;
> last (successful) runs; pending embeddings; unresolved relationships; recent problems; with projectId also the vector index state
> (PostgreSQL: deferred/building/ready, searches are exact until ready).

| Argument | Typ | Standardwert | Regeln |
|---|---|---|---|
| `projectId` | string | alle lesbaren Projekte | |

**Ergebnis.** `projects[]` mit `projectId`, `running`, `upToDate` (nichts läuft, ist eingereiht oder pausiert, der letzte Lauf ist beendet und
jeder Chunk hat einen Vektor), `progress` (der laufende Lauf: `phase`, `overallPercent`, `etaSeconds`, `filesProcessed`/`filesTotal`,
`embeddingsDone`/`embeddingsTotal` und `stages[]` mit `stage`, `state`, `done`, `total`, `perSecond`, `etaSeconds`, `queueDepth`,
`unit` und `workers[]` (`id`, `label`, `state`, `done`, `perSecond`, `current`, `device`)), `pausedRun`, `vectorIndexes[]` (nur mit einer
`projectId`: `modelKey`, `dimensions`, `state`, `vectors`), `lastRun`, `lastSuccessfulRun`, `queuedRuns`, `documents`, `chunks`,
`embeddedChunks`, `unresolvedRelations` und `recentProblems[]` (`id`, `runId`, `stage`, `component`, `severity`, `message`, `attempts`,
`createdAt`) sowie `recentRuns[]` (die letzten 10). Ein Lauf: `id`, `projectId`, `status`, `trigger`, `fullRebuild`, `queuedAt`, `startedAt`,
`finishedAt`, `durationSeconds`, `filesDiscovered`, `filesAdded`, `filesChanged`, `filesUnchanged`, `filesDeleted`, `filesRenamed`,
`filesFailed`, `filesSkipped`, `chunksEmbedded`, `embeddingsPending`, `entitiesExtracted`, `relationsExtracted`, `summary`, `requestedBy`,
`phase`, `filesProcessed`, `embeddingsTotal`, `progressUpdatedAt` (der Fortschritt, den der Lauf während der Arbeit gespeichert hat) und `timings` (Phasendauer in Millisekunden, gelesene Bytes, CPU-Zeit und -Prozentanteil, maximaler Arbeitsspeicherbedarf, Dateien und Embeddings pro Sekunde).

## get_architecture_map {#get_architecture_map}

> Architecture map of one or more projects as a graph: applications, modules (top-level folders and the sub-projects from build
> manifests), services, workers, API controllers with their endpoints, entry points, data access, database objects and features, with
> the communication between them (aggregated relations with counts and evidence). Roles are labelled verified (resolved framework base
> type), documented or inferred (naming convention); crossBoundary marks communication between modules or projects. Bounded; large
> modules are collapsed (pass their ids in expand). For a compact list of sub-projects, their dependencies, entry points and tests use
> get_project_structure.

| Argument | Typ | Standardwert | Regeln |
|---|---|---|---|
| `projectIds` | string[] | alle lesbaren | |
| `expand` | string[] | – | Knoten-IDs von Modulen oder Gruppen aus einem vorherigen Ergebnis, die geöffnet werden sollen (zum Beispiel `m:shop/backend`). |
| `maxNodes` | integer | `150` | Auf 1–1000 begrenzt. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Siehe oben. |

**Ergebnis.** Ein [Explorer-Graph](#shared-objects) mit `view: "architecture"`. Modulknoten enthalten `role`, `roleCertainty`
(`verified`, `documented` oder `inferred`) und `properties.boundary` (`folder` für Ordner der obersten Ebene).

## get_file_dependencies {#get_file_dependencies}

> File-level dependencies of one file: the files it depends on (imports, references, calls, inheritance, mappings, documentation links),
> the database objects it reads or writes, and the files and linked projects that depend on it. Every edge aggregates entity relations
> with a count and its strongest evidence (path, lines, certainty).

| Argument | Typ | Standardwert | Regeln |
|---|---|---|---|
| `projectId` | string | **erforderlich** | |
| `path` | string | **erforderlich** | `source/path`, ein Pfad oder ein Dokumentschlüssel. |
| `direction` | string | `both` | `both`, `outgoing` (auch `downstream`) oder `incoming` (auch `upstream`). Andernfalls: <span class="ci-msg" data-key="Svc_ExplorerDirectionInvalid">direction muss both, outgoing oder incoming sein.</span> |
| `maxNodes` | integer | `150` | Auf 1–1000 begrenzt. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Siehe oben. |

**Ergebnis.** Ein [Explorer-Graph](#shared-objects) mit `view: "files"` und `focusId` (der Knoten der Datei, zum Beispiel
`f:shop/backend/Orders.cs`). Quellordner erscheinen als Gruppenknoten.

## get_cross_project_map {#get_cross_project_map}

> Cross-project map: the readable projects (each in its own database), the project links configured between them and the relations the
> linker resolved from one project into another, aggregated per project pair and kind. With focusProjectId the cross-project relations
> of that project are listed entity by entity. Entities of different projects are never merged; name-only resolutions and endpoint
> contract matches are inferred.

| Argument | Typ | Standardwert | Regeln |
|---|---|---|---|
| `projectIds` | string[] | alle lesbaren | |
| `focusProjectId` | string | – | Die projektübergreifenden Beziehungen dieses Projekts Entität für Entität auflisten. |
| `minimumCertainty`, `branch`, `approvedOnly`, `committedOnly` | | | Siehe oben. |

**Ergebnis.** Ein [Explorer-Graph](#shared-objects) mit `view: "cross-project"`; Projektknoten enthalten `storage`, `status` und `counts`
(`documents`, `entities`, `relations`). Bei nur einem lesbaren Projekt lautet ein Hinweis <span class="ci-msg">Only one project is readable
or selected: there are no cross-project relations to show.</span>

## get_token_usage_summary {#get_token_usage_summary}

> Token usage summary (read-only): for a period, how many searches, tool calls, chat answers and API reads returned context, the tokens
> they returned, the tokens a client would have read without the index (the whole files of the hits, a conservative estimate) and the
> tokens saved, per day and per channel. Your own usage; administrators see the whole installation and may filter by project. Counts
> only: no query, passage or file name is stored.

| Argument | Typ | Standardwert | Regeln |
|---|---|---|---|
| `range` | string | `30d` | `7d`, `30d`, `90d`, `365d` oder `all` (seit dem ältesten Tag mit Daten) |
| `projectId` | string | alle Projekte | nur Administratoren |

**Ergebnis.** `range`, `from`, `to` (UTC-Tage), `enabled` (ob die Erfassung eingeschaltet ist), `rawRetentionDays`, `oldestDay`, `ownOnly`,
`totals` (`calls`, `returnedTokens`, `naiveTokens`, `naiveCalls`, `naiveReturnedTokens`, `savedTokens`, `savedPercent`, `results`,
`durationMs`, `estimatedCalls`), `byDay[]` (`day`, `calls`, `returnedTokens`, `naiveTokens`, `savedTokens`), `byChannel[]` (`channel`,
`totals`), `estimationMethod` und `estimationVersion`; für Administratoren zusätzlich `overhead` (die gemessenen Kosten der Erfassung).
`returnedTokens` sind Zeichen / 4 (eine Schätzung), ausser bei Chat-Antworten, die das Chat-Modell gezählt hat. Wie die Zahlen berechnet
werden und was gespeichert wird, steht unter [Token-Analyse](../user-guide/token-analytics). Aufrufe dieses Tools werden selbst nicht
erfasst.

## get_build_state {#get_build_state}

> Read this ContextIndex host's build state (official, development or modified).

Keine Argumente. **Ergebnis.** Der Text `official`, `development` oder `modified` (kein JSON). Denselben Status zeigen
`GET /api/v1/admin/diagnostics` und `contextindex diagnostics`; Plugins können einen offiziellen Build voraussetzen, siehe
[Plugins](../administration/plugins.mdx).

## list_ui_contributions {#list_ui_contributions}

> The user interface plugins add to ContextIndex (extension point ui-contributions): pages, sections and cards on existing pages, top-bar
> items, settings sections and themes, with their keys, kinds, slots and stable UI ids. Administrators also see the contributions an
> administrator hid and those that are not available now (with the reason). Read-only: hiding and showing happen in the administration,
> the API or the CLI. Empty without a selected, licensed plugin.

Keine Argumente. **Ergebnis.** Eine Liste mit `key`, `point`, `pluginId`, `pluginName`, `id`, `kind`, `title`, `description`, `slot`, `audience`,
`icon`, `uiId`, `route`, `order`, `hidden`, `available` und `problem`. Siehe [Seiten, Karten und Designs von Plugins](../administration/plugin-ui.mdx).

## list_plugin_data {#list_plugin_data}

> List what plugins stored in their data store (plugin API 1.6), read-only. Without pluginId: per plugin the number of entries, size,
> projects and whether it may write (writable is false after its licence ended: the data stays readable). With pluginId: the entries
> (project, collection, key, kind, size, SHA-256, version, ETag, tags, times; never the values) in pages (pass next as after).
> Administrators see every entry, other callers the entries of the projects they may read. Read values with export_plugin_data.

| Argument | Typ | Standardwert | Regeln |
|---|---|---|---|
| `pluginId` | string | – | Ohne Angabe: die Belegung jedes Plugins. |
| `projectId` | string | – | Nur die Einträge dieses Projekts. |
| `collection` | string | – | Nur diese Sammlung. |
| `keyPrefix` | string | – | Nur Schlüssel, die mit diesem Text beginnen. |
| `tag` | string | – | Nur Einträge mit diesem Tag. |
| `limit` | integer | `50` | höchstens 500 Einträge pro Seite |
| `after` | string | – | Der Wert `next` der vorherigen Seite |

Siehe [Plugin-Daten](../administration/plugin-data.mdx).

## export_plugin_data {#export_plugin_data}

> Export a plugin's stored entries with their values (plugin API 1.6), read-only and audited: JSON values as JSON (json), binary values as
> Base64 (base64), with project, collection, key, version, ETag, tags and times. At most limit entries and about one megabyte of values per
> call (valuesTruncated: some values were left out; ask for fewer entries); pass next as after for the next page. Works after a plugin's
> licence ended. Administrators see every entry, other callers the entries of the projects they may read.

| Argument | Typ | Standardwert | Regeln |
|---|---|---|---|
| `pluginId` | string | **erforderlich** | Die Manifest-ID des Plugins |
| `projectId`, `collection`, `keyPrefix`, `tag` | string | – | Dieselben Filter wie bei `list_plugin_data` |
| `limit` | integer | `100` | höchstens 500 Einträge pro Seite |
| `after` | string | – | Der Wert `next` der vorherigen Seite |

**Ergebnis.** `pluginId`, `entries[]` (`projectId`, `collection`, `key`, `kind`, `contentType`, `tags`, `version`, `eTag`, `size`, `sha256`,
`createdAt`, `updatedAt`, `expiresAt`, `createdBy`, `updatedBy` und der Wert als `json` oder `base64`), `next` und `valuesTruncated`.

## Plugin-Tools {#plugin-tools}

Plugins des Erweiterungspunkts `mcp-tools` können eigene Tools hinzufügen. Diese erscheinen in `tools/list` nur, solange ein Administrator den
Anbieter unter [Erweiterungspunkte](../administration/plugins.mdx#extension-points) ausgewählt hat und dessen Lizenz es erlaubt; ein Plugin kann
kein eingebautes Tool ersetzen. Plugin-Tools, die nur lesen, stehen jedem Aufrufer zur Verfügung. Plugin-Tools, die Daten ändern, werden nur auf
`/mcp` aufgeführt und lassen sich nur dort aufrufen, mit einem API-Schlüssel oder OAuth-Token mit dem Scope `mcp:write`, und handeln in den
Projekten, die der Benutzer verwalten darf; der lokale stdio-Server bietet sie nie an. Jeder Aufruf eines Plugin-Tools wird protokolliert
(`plugin.mcp-tool-called`, `plugin.mcp-tool-denied`). Siehe [Wer darauf zugreifen darf](./remote-mcp.md#authentication).

## Fehler {#errors}

Ungültige Argumente und fehlendes Wissen werden als **Tool-Ergebnisse mit `isError: true`** zurückgegeben, nicht als Protokollfehler. Der Text lautet
`An error occurred invoking '<tool>': <message>`, zum Beispiel
<span class="ci-msg">An error occurred invoking 'search_knowledge': Mode must be hybrid, keyword or semantic.</span>

| Meldung | Ursache |
|---|---|
| <span class="ci-msg">Keine indizierte Entität passt zu '…'.</span> | Keine Entität mit diesem Schlüssel oder Namen (in den lesbaren Projekten, nach Anwendung der Filter). |
| <span class="ci-msg">'…' matches N entities. Use one of the keys. Candidates: …</span> | Mehrdeutiger Name; siehe [Entitätsschlüssel](#entity-keys). |
| <span class="ci-msg">An entity key or name of 1-512 characters is required.</span> | `entity` ist leer oder zu lang. |
| <span class="ci-msg">Project '…' was not found or you do not have access to it.</span> | Unbekanntes, deaktiviertes oder nicht lesbares Projekt. |
| <span class="ci-msg">The query must contain 1-1000 characters.</span> | `query` ist leer oder zu lang. |
| <span class="ci-msg">Mode must be hybrid, keyword or semantic.</span> | Ungültiger `mode`. |
| <span class="ci-msg">Pagination is limited to the first 1000 results; refine the query.</span> | `page` liegt zu weit hinten. |
| <span class="ci-msg">direction must be downstream, upstream or both.</span> | Ungültige `direction` (`trace_dependencies`, `get_impact_diagram`). |
| <span class="ci-msg" data-key="Svc_ExplorerDirectionInvalid">direction muss both, outgoing oder incoming sein.</span> | Ungültige `direction` (`get_file_dependencies`). |
| <span class="ci-msg" data-key="Svc_MinimumCertaintyInvalid">minimumCertainty muss verified, documented oder inferred sein.</span> | Ungültige `minimumCertainty`. |
| <span class="ci-msg">Specify a documentId, or a projectId together with a path (source/relative/path.md).</span> | `get_document` ohne ein Dokument. |
| <span class="ci-msg" data-key="DocumentNotFound">Das Dokument wurde nicht gefunden oder du hast keinen Zugriff darauf.</span> | Unbekanntes oder nicht lesbares Dokument. |
| <span class="ci-msg">Authentication is required.</span> | Das Konto des Aufrufers wurde unbenutzbar (zum Beispiel gesperrt), während der Anmeldenachweis noch akzeptiert wurde. |
| <span class="ci-msg">The request could not be completed. The error has been logged.</span> | Ein unerwarteter Serverfehler; Details stehen nur im Serverprotokoll. |

**Wie Fehler protokolliert und gezählt werden.** Diese Fehler werden durch die Anfrage verursacht (ein unbekanntes Projekt, Dokument oder eine unbekannte Entität, fehlender Zugriff,
ungültige oder fehlende Argumente). Der Server protokolliert sie als eine **Information**-Zeile ohne Stacktrace, damit ein Client, der ein
nicht vorhandenes Dokument anfordert, die Seite [Protokolle](../administration/logs), den Protokollexport, die Alarme oder die Fehlerzähler nicht mit
Fehlern füllt. Die [MCP-Analyse](../user-guide/mcp-analytics) zählt sie als fehlgeschlagene Aufrufe mit dem Status, den die HTTP-API für denselben Fehler verwendet
(400, 401, 403, 404 oder 409). Nur unerwartete Serverfehler werden auf der Stufe **Fehler** mit dem Stacktrace protokolliert; sie zählen als Status 500, und der
Client erhält die allgemeine Meldung <span class="ci-msg">The request could not be completed. The error has been logged.</span>

Ein abgebrochener Aufruf (der Client sendet `notifications/cancelled` oder schliesst die Verbindung) stoppt die Arbeit auf dem Server und wird
in der Analyse als abgebrochen erfasst.

## Änderungen gegenüber dem Prototyp {#changes-from-the-prototype}

Agenten oder Prompts, die für den von Hand geschriebenen stdio-Server des Prototyps (vor Version 1) erstellt wurden, verwenden andere Namen:

| Prototyp | Aktuell |
|---|---|
| `trace_relations` (`entityId`; direkte, dokumentierte Beziehungskandidaten) | `get_entity_relationships` (direkte Beziehungen mit Sicherheit und Belegen) oder `trace_dependencies` (mehrstufig) |
| `get_index_statistics` | `get_project_information` (Statistiken) und `get_indexing_status` (Läufe, ausstehende Embeddings, Probleme) |
| `allProjects=true` bei `search_knowledge` | `projectIds` weglassen: Jedes lesbare Projekt wird durchsucht |
| `projectId` bei `search_knowledge` / `find_entities`, zugehörige Projekte automatisch hinzugefügt | `projectIds` (Array); verknüpfte Projekte nur mit `includeLinkedProjects=true` |
| `includeCandidates` bei `analyze_impact` / `get_impact_diagram` | `includeInferred` |
| `entityId` (`<project>:table:<name>`) | `entity`: ein Schlüssel (`table:sales.orders`) oder ein Name; Projekte mit `projectIds` einschränken |
| `limit` | `pageSize` + `page` (Suche, `find_entities`), `maxNodes` (Graph-Tools), `limit` (`get_entity_relationships`) |
| `get_document` mit `id` / `full` | `documentId` oder `projectId` + `path`, mit `startLine` / `endLine` / `maxLines` |
| Fehler als `{ "error": … }` mit `isError: false` | Fehler als Tool-Ergebnisse mit `isError: true` |

## Verwandte Seiten {#related-pages}

- [MCP](./index.md) und [Einen Coding-Agenten verbinden](./connect-a-client.md).
- [Remote-MCP über HTTP](./remote-mcp.md): Authentifizierung, Grenzen und HTTP-Fehler.
- [Konzepte](../getting-started/concepts.md): Projekte, Quellen, Entitäten und Beziehungen.
- [HTTP-API](../http-api/index.md): dasselbe Wissen über REST.
