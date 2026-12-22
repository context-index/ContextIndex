---
title: "contextindex mcp"
description: "Der lokale, schreibgeschützte MCP-Server über stdio: was er tut, was er benötigt, wie ein Coding-Agent ihn startet und was seine Meldungen bedeuten."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

`contextindex mcp` führt den **lokalen MCP-Server** aus: Er spricht das Model Context Protocol über **stdin und stdout**, damit ein Coding-Agent
(Claude Code, Codex CLI, VS Code, Cursor und andere) ihn als untergeordneten Prozess starten und den lokalen Index abfragen kann. Er bietet
dieselben Tools wie der Remote-Endpunkt `/mcp` der Web-App, ohne Netzwerkverbindung, API-Schlüssel oder Anmeldung.

```text
contextindex mcp [--data <data-directory>]
```

Der Befehl hat keine eigenen Optionen. Normalerweise führst du ihn nicht selbst in einem Terminal aus: Der Agent startet ihn und kommuniziert mit ihm.

## Was der Server tut {#what-it-does}

| Aspekt | Verhalten |
|---|---|
| Transport | stdio. **stdout überträgt ausschliesslich das Protokoll**; jede Protokollzeile wird auf stderr ausgegeben. |
| Servername | `contextindex`, mit der Produktversion (derselben wie bei `contextindex --version`). |
| Tools | Die schreibgeschützten eingebauten Tools der [Tool-Referenz](../mcp/tools.md): `search_documentation`, `search_knowledge`, `get_document`, `get_json_value`, `get_document_hierarchy`, `get_table_details`, `find_entities`, `get_entity_relationships`, `trace_dependencies`, `analyze_impact`, `get_impact_diagram`, `get_project_structure`, `get_project_information`, `get_indexing_status`, `get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`, `get_token_usage_summary`, `get_build_state`, `list_ui_contributions`, `list_plugin_data`, `export_plugin_data`. Jedes eingebaute Tool ist als schreibgeschützt, nicht destruktiv, idempotent und auf eine geschlossene Welt beschränkt gekennzeichnet. Schreibgeschützte Tools eingeschalteter Plugins kommen hinzu; Plugin-Tools, die Daten ändern, werden über stdio nie angeboten. |
| Prompt und Ressourcen | Der Prompt `cite_sources` und die Ressourcenvorlage der zitierten Passagen (`contextindex://project/{projectId}/file/{+path}`); siehe [Prompt und Ressourcen](../mcp/tools.md#prompt-and-resources). |
| Zugriff | Ein **lokaler Leser**: Jedes Projekt im Index ist lesbar. Projektberechtigungen von Benutzerkonten gelten nicht, da jeder, der den Prozess starten kann, ohnehin das Datenverzeichnis lesen kann. |
| Datenbank | Wird **in Bezug auf das Schema schreibgeschützt** geöffnet: Der Server erstellt, aktualisiert oder migriert niemals eine Datenbank. |
| Indizierung | Keine. Der Server antwortet anhand des vorhandenen Index. Halte den Index mit den Zeitplänen der Web-App oder mit [`contextindex index`](./index-command.md) aktuell. |
| Lebensdauer | Bis der Client stdin schliesst oder den Prozess beendet. |

Der Server sendet dem Client beim Start auch **Anweisungen**, die dem Agenten sagen, wo er beginnen soll:

> ContextIndex provides read-only, source-backed knowledge about indexed software projects (documentation, source code, database
> schemas and their relationships). For questions about ContextIndex itself (its dashboard, settings and features)
> call search_documentation first and do not guess a feature it does not describe. For the indexed projects
> start with search_knowledge; open full text with get_document; use get_table_details,
> get_entity_relationships, trace_dependencies and analyze_impact for structural questions. For sub-projects, solutions, workspaces,
> modules, layers and how a project is organized call get_project_structure (get_project_information lists source folders, not
> sub-projects). For one value of a large JSON file call get_json_value with its JSON Pointer (e.g. /cases/12/result) instead of
> reading the whole document. Cite numbered sources in evidence order. Use the supplied clickable file:line Markdown links, preferring
> the local file when available, then the indexed dashboard. Relationship certainty: verified (proven by a parser/compiler),
> documented (stated in documentation), inferred (potential; only when includeInferred=true).

## Voraussetzungen {#requirements}

- Ein **initialisiertes** Datenverzeichnis: Die Web-App wurde einmal damit ausgeführt (Ersteinrichtung), oder `contextindex migrate` hat die
  Datenbank erstellt. Bei einem leeren Ordner beendet sich der Server (siehe [Meldungen](#messages)).
- **Dasselbe Datenverzeichnis und dieselbe Datenbank** wie bei der Installation, die indiziert: Es gelten die [Konfigurationsregeln](./index.md#configuration)
  der CLI. Die Umgebung des Agenten bestimmt, welchen Ordner der Server verwendet. Setze daher `ContextIndex__DataDirectory` in der Client-Konfiguration,
  wenn sich der Index nicht im Standardordner dieses Benutzers befindet.
- **Dieselbe Schemaversion**: Ein `mcp` einer neueren ContextIndex-Version lehnt eine ältere Datenbank ab, bis die Web-App oder `contextindex migrate`
  sie aktualisiert hat. Jede Version lehnt ausserdem eine Datenbank einer neueren Version ab.
- Für die semantische und hybride Suche muss das Embedding-Modell der Projekte im Datenverzeichnis installiert sein; andernfalls greift die Suche
  auf die Stichwortsuche zurück und weist in ihren Warnungen darauf hin.

## Client-Konfiguration {#client-configuration}

Die übliche Form mit `command` und `args`:

```json
{
  "mcpServers": {
    "contextindex": {
      "command": "contextindex",
      "args": ["mcp"],
      "env": { "ContextIndex__DataDirectory": "/path/to/data" }
    }
  }
}
```

- Verwende bei einem Release-Archiv den vollständigen Pfad zu `cli/contextindex` (Windows: `cli\\contextindex.exe` in JSON), sofern der Ordner nicht im
  `PATH` steht. Lass `env` weg, wenn das Standarddatenverzeichnis stimmt.
- Aus einem Quellcode-Checkout: `"command": "dotnet"`, `"args": ["run", "--project", "<repo>/src/ContextIndex.Cli", "--", "mcp"]`. Beim ersten
  Start wird das Projekt gebaut, was länger dauern kann, als ein Client wartet; baue es vorher einmal oder veröffentliche die CLI.
- Mit dem [.NET-Tool](./index.md#net-tool) steht `contextindex` nach `dotnet tool install -g` im `PATH`; halte es auf derselben
  Version wie die Web-App (ein älteres oder neueres Tool lehnt eine Datenbank mit einer anderen Schemaversion ab).
- Claude Code: `claude mcp add contextindex -- contextindex mcp`.
- Codex CLI: `codex mcp add contextindex --env ContextIndex__DataDirectory=<data directory> -- contextindex mcp`, oder die
  Tabelle `[mcp_servers.contextindex]` in `~/.codex/config.toml`; Codex wartet 10 Sekunden auf den Start des Servers
  (`startup_timeout_sec` erhöht diese Zeit).

Die genauen Konfigurationsbeispiele für jeden Client (Claude Code, Codex CLI, VS Code und GitHub Copilot, Cursor und andere), sowohl für stdio als auch für HTTP,
findest du unter [Einen Coding-Agenten verbinden](../mcp/connect-a-client.md).

## Von Hand ausprobieren {#trying-it-by-hand}

Der Server wartet auf JSON-RPC-Nachrichten auf stdin. Um zu sehen, dass er startet, führe ihn in einem Terminal aus: Er gibt nichts auf stdout aus, bis ein
Client `initialize` sendet, und beendet sich, wenn du stdin schliesst (Ctrl+Z und dann Enter unter Windows, Ctrl+D unter Linux und macOS) oder Ctrl+C drückst.
Verwende für tatsächliche Tests einen MCP-Client oder den MCP Inspector mit dem Befehl `contextindex` und dem Argument `mcp`.

## Meldungen {#messages}

| Meldung (stderr) | Ursache | Lösung |
|---|---|---|
| <span class="ci-msg">error: ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | Das Datenverzeichnis (oder die konfigurierte Datenbank) ist leer. Häufig startet der Client den Server unter einem anderen Benutzer oder mit einem anderen Datenverzeichnis als die Web-App. | Prüfe den Ordner mit `contextindex info` in derselben Umgebung; setze `ContextIndex__DataDirectory` in der Client-Konfiguration. Führe bei einer neuen Installation die Web-App einmal oder `contextindex migrate` aus. |
| <span class="ci-msg">error: The database schema is older than this ContextIndex version (&lt;version&gt;; pending migrations: &lt;list&gt;). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | Die CLI wurde vor der Datenbank aktualisiert. | Starte die neue Web-App oder führe [`contextindex migrate`](./migrate.md) aus. |
| <span class="ci-msg">error: The management database was upgraded by a newer ContextIndex version: …</span> | Die CLI ist älter als die Datenbank. | Verwende die CLI der installierten Version (aktualisiere den Pfad in der Client-Konfiguration). |

Alle drei beenden den Prozess mit dem Exitcode `2`; der Client meldet normalerweise, dass der Server beendet wurde oder nicht gestartet werden konnte, und zeigt die
stderr-Zeilen in seinem MCP-Protokoll an.

:::tip[Der Agent sieht keine Projekte]

Der Server liest nur die Projekte **seines** Datenverzeichnisses und seiner Datenbank. Wenn `get_project_information` keine Projekte zurückgibt, läuft der Server
mit einem anderen Datenverzeichnis als die Web-App: Vergleiche `dataDirectory` und `database` aus `contextindex info`, ausgeführt in derselben
Umgebung wie der Client, mit den Angaben unter *Administration → Datenbank* in der Web-App.

:::

## Verwandte Seiten {#related-pages}

- [MCP](../mcp/index.md): lokales MCP und Remote-MCP im Vergleich.
- [Einen Coding-Agenten verbinden](../mcp/connect-a-client.md) und [Tool-Referenz](../mcp/tools.md).
- [Remote-MCP über HTTP](../mcp/remote-mcp.md): der Endpunkt `/mcp` der Web-App.
- [CLI-Referenz](./index.md): Konfiguration, Datenverzeichnis, Exitcodes.
