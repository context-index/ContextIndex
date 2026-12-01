---
title: MCP
description: Wie ContextIndex Coding-Agenten über das Model Context Protocol Projektwissen bereitstellt, lokal über stdio oder remote über Streamable HTTP, immer nur lesend.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

ContextIndex ist ein **MCP-Server**. Ein Coding-Agent (Claude Code, Codex CLI, GitHub Copilot in VS Code, Cursor und jeder andere MCP-Client)
verbindet sich damit und ruft dessen Tools auf, statt Tausende von Dateien zu lesen: hybride Suche mit Zeilenbelegen, vollständige
Dokumente, Datenbanktabellen, Beziehungen zwischen Entitäten, Abhängigkeits-Traces, Auswirkungsanalyse, Architektur und Projektstruktur.

Dieselben 17 Tools werden über zwei Transportwege angeboten. Beide sind **nur lesend**: Kein Tool kann eine Quelldatei, Dokumentation, den Git-Verlauf,
den Index oder die Konfiguration von ContextIndex ändern.

## Lokal oder remote {#local-or-remote}

| | Lokal (stdio) | Remote (Streamable HTTP) |
|---|---|---|
| Ausführung | Der Agent startet `contextindex mcp`, einen Befehl der [CLI](../cli/mcp.md), als Kindprozess und kommuniziert damit über stdin und stdout | Der Agent verbindet sich mit `http(s)://<host>/mcp` eines laufenden ContextIndex-Webhosts |
| Ort | Auf dem Rechner, auf dem der Agent läuft, neben dem Index (dem Datenverzeichnis) | Jeder Rechner, der den Server erreichen kann |
| Authentifizierung | Keine: Wer das Datenverzeichnis lesen kann, kann jedes darin enthaltene Projekt lesen | Ein [API-Schlüssel](./remote-mcp.md#api-keys) oder ein [OAuth-Zugriffstoken](./remote-mcp.md#oauth) eines Benutzers |
| Sichtbarkeit | Jedes aktivierte Projekt des lokalen Index | Die aktivierten Projekte, die der Benutzer lesen darf (ein API-Schlüssel kann zusätzlich auf bestimmte Projekte beschränkt werden) |
| Datenbank | Öffnet den Index nur lesend; erstellt, aktualisiert oder ändert niemals eine Datenbank | Die eigene Verbindung des Webhosts |
| Anfragelimit | Keines | Token-Bucket pro API-Schlüssel, Benutzer oder Adresse (`RemoteMcp:RequestsPerMinute`, standardmässig 240) |
| Analyse | Tool-Aufrufe werden mit dem Transport `stdio` und dem Aufrufer `local` aufgezeichnet | Tool-Aufrufe werden mit dem Transport `http` und dem Benutzer, der API-Schlüssel-ID oder der OAuth-Client-ID aufgezeichnet |
| Typische Verwendung | Der eigene Rechner eines Entwicklers mit lokal installiertem ContextIndex | Ein Teamserver (Central-Modus) oder ein Container |

Beide Transportwege stellen dieselben Tools mit denselben Argumenten und Ergebnissen bereit; die [Tool-Referenz](./tools.md) gilt für beide.
Beide können gleichzeitig verwendet werden: Mehrere Agenten können ihren eigenen stdio-Server ausführen, während der Webhost `/mcp` bereitstellt.

:::tip[Welchen Transportweg soll ich verwenden?]

Wenn ContextIndex auf deinem eigenen Rechner läuft, verwende **lokal (stdio)**: kein Schlüssel, kein Netzwerk, ausser dem Befehl nichts zu konfigurieren. Wenn
ContextIndex auf einem Server, in Docker oder für ein Team läuft, verwende **remote (HTTP)** mit einem API-Schlüssel oder mit OAuth, falls dein Client dies unterstützt.
Unter [Einen Coding-Agenten verbinden](./connect-a-client.md) findest du die fertige Konfiguration für jeden Client.

:::

## Was der Server dem Agenten mitteilt {#what-the-server-tells-the-agent}

Wenn sich ein Client verbindet (`initialize`), meldet ContextIndex:

| Feld | Wert |
|---|---|
| `serverInfo.name` | `contextindex` |
| `serverInfo.version` | Die Produktversion, dieselbe wie bei `contextindex --version` und in der Weboberfläche (zum Beispiel `0.9.0-beta.1`) |
| `capabilities` | `tools` und `logging`. Es gibt keine MCP-Ressourcen und keine Prompts: `resources/list` und `prompts/list` antworten mit dem JSON-RPC-Fehler `-32601` (<span class="ci-msg">Method 'resources/list' is not available.</span>). |
| `instructions` | Die unten stehenden Serveranweisungen. Die meisten Agenten fügen sie ihrem System-Prompt hinzu. |

Die Serveranweisungen im Wortlaut:

> ContextIndex provides read-only, source-backed knowledge about indexed software projects (documentation, source code, database
> schemas and their relationships). Start with search_knowledge; open full text with get_document; use get_table_details,
> get_entity_relationships, trace_dependencies and analyze_impact for structural questions. For sub-projects, solutions, workspaces,
> modules, layers and how a project is organized call get_project_structure (get_project_information lists source folders, not
> sub-projects). Results cite project, path and line numbers. Relationship certainty: verified (proven by a parser/compiler),
> documented (stated in documentation), inferred (potential; only when includeInferred=true).

Jedes Tool trägt die MCP-Annotationen `readOnlyHint: true`, `destructiveHint: false`, `idempotentHint: true` und
`openWorldHint: false`. Clients, die vor Tools mit Schreibzugriff eine Bestätigung verlangen, können sie daher ohne Rückfrage ausführen lassen.

### Protokollversionen und Transportdetails {#protocol-versions}

ContextIndex verwendet das offizielle MCP C# SDK (`ModelContextProtocol` 2.4.0). Es antwortet mit der vom Client angeforderten Protokollversion,
wenn es diese kennt (zum Beispiel `2024-11-05`, `2025-06-18` oder `2025-11-25`), andernfalls mit seiner neuesten Version, `2025-11-25`.

Der HTTP-Transport ist **zustandsloses** Streamable HTTP:

- Jede Anfrage ist ein `POST` an `/mcp`; die Antwort ist ein Server-Sent-Event-Stream (`Content-Type: text/event-stream`) mit einem
  `message`-Ereignis, das die JSON-RPC-Antwort enthält;
- es gibt keine Sitzung (keine `Mcp-Session-Id`) und keinen vom Server initiierten Stream: `GET /mcp` (einen Stream öffnen) und `DELETE /mcp` (eine Sitzung
  beenden) antworten mit `405 Method Not Allowed`, `Allow: POST` und einem Problem-Antworttext, der den Grund erklärt, wie es die MCP-Spezifikation
  für Server ohne einen solchen Stream oder ohne Sitzungsbeendigung vorsieht;
- die Anfrage muss sowohl `application/json` als auch `text/event-stream` akzeptieren, andernfalls lautet die Antwort `406 Not Acceptable`;
- Antworten enthalten `Cache-Control: no-store` (der Stream: `no-cache,no-store`).

## Was der Server niemals tut {#what-it-never-does}

- **Keine Schreibzugriffe.** Kein Tool ändert Quelldateien, Dokumentation, den Git-Verlauf, den Index, Einstellungen, Benutzer oder Schlüssel. Indizierung,
  Projektkonfiguration und Administration sind nur in der Weboberfläche, über die HTTP-API (mit einer Browsersitzung) und über die CLI verfügbar.
- **Nichts ausserhalb des Index.** Tools geben zurück, was indiziert wurde. Die Tools öffnen keine beliebigen Dateien, führen keine Befehle aus und greifen nicht auf das Netzwerk zu.
- **Kein Chat und keine Modelle.** MCP stellt weder den KI-Chat noch die Modellverwaltung bereit.
- **Keine Geheimnisse.** Ergebnisse enthalten niemals API-Schlüssel, Token oder Verbindungszeichenfolgen. Serverpfade von Quellordnern werden nur
  Aufrufern angezeigt, die das Projekt verwalten dürfen; API-Schlüssel, OAuth-Token und der lokale stdio-Server bekommen sie niemals zu sehen.
- **Keine Informationen über andere Projekte.** Ergebnisse sind auf die Projekte beschränkt, die der Aufrufer lesen darf. Ein Projekt, das der Aufrufer nicht
  lesen kann, wird genauso gemeldet wie ein nicht vorhandenes Projekt: <span class="ci-msg">Project '…' was not found or you do not have access
  to it.</span>
- **Keine gespeicherten Argumente.** Die MCP-Analyse zeichnet den Tool-Namen, die Dauer, das Ergebnis und die Grössen auf, niemals die Argumente oder die zurückgegebenen Ergebnisse.
- **Der lokale Server ändert niemals eine Datenbank.** `contextindex mcp` verweigert den Start, wenn die Datenbank fehlt oder älter als das
  Programm ist; siehe [contextindex mcp](../cli/mcp.md).

## Sicherheit und lokales Wissen im Überblick {#certainty}

Jede Entität und jede Beziehung in einem Ergebnis hat eine **Sicherheit**:

| Sicherheit | Bedeutung | Standardmässig enthalten |
|---|---|---|
| `verified` | Durch einen Parser oder Compiler anhand eines Quellartefakts nachgewiesen (eine DDL-Einschränkung, ein aufgelöstes C#-Symbol, ein Build-Manifest) | Ja |
| `documented` | In der Dokumentation ausdrücklich angegeben (strukturierte Tabellen, Diagramme, Front Matter, Links) | Ja |
| `inferred` | Heuristisch abgeleitet (übereinstimmende Namen, Erwähnungen im Text, Namenskonventionen): lediglich eine potenzielle Beziehung | Nein: Übergib `includeInferred=true` oder `minimumCertainty=inferred` |
| `unknown` | Das Ziel konnte nicht ermittelt werden (eine nicht aufgelöste oder mehrdeutige Referenz) | Nein: wird als nicht aufgelöste Referenz gemeldet |

Belege geben auch an, woher eine Tatsache stammt: `scope` (eine Arbeitskopie mit `local` oder eine Quelle mit `approved`), Git-`branch` und -`commit`
sowie `uncommitted` für Dateien mit lokalen Änderungen. Agenten, die sich auf geprüftes Wissen stützen müssen, übergeben `approvedOnly=true` und/oder
`committedOnly=true`. Die [Tool-Referenz](./tools.md#common-filters) erklärt diese Filter.

## Anwendungsfälle {#use-cases}

- **Vor dem Ändern einer Tabelle:** „Welche Anwendungen, Dienste, Tabellen und Trigger könnten betroffen sein, wenn ich die Tabelle Orders ändere?“
  Der Agent ruft `analyze_impact` auf und erhält eine gruppierte Antwort mit Abhängigkeitspfaden, Sicherheit sowie Datei- und Zeilenbelegen.
- **Einarbeitung:** „Wie ist dieses Repository organisiert und was hängt vom Abrechnungsmodul ab?“ → `get_project_structure`,
  `get_architecture_map`, `trace_dependencies`.
- **Belegte Antworten:** Der Agent sucht mit `search_knowledge`, öffnet die belegten Zeilen mit `get_document` und zitiert sie,
  statt zu raten.
- **Mehrere Repositorys:** Eine ContextIndex-Instanz enthält viele Projekte, jedes in seiner eigenen Datenbank; `search_knowledge` durchsucht alle
  gleichzeitig und nennt für jedes Ergebnis das Ursprungsprojekt.

## Verwandte Seiten {#related-pages}

- [Einen Coding-Agenten verbinden](./connect-a-client.md): Konfiguration für jeden Client.
- [Remote-MCP über HTTP](./remote-mcp.md): API-Schlüssel, OAuth, Limits und Fehler.
- [Tool-Referenz](./tools.md): jedes Tool, Argument und Ergebnisfeld.
- [contextindex mcp](../cli/mcp.md): der lokale stdio-Server.
- [MCP-Analyse](../user-guide/mcp-analytics.mdx): wer welches Tool aufruft, wie oft und wie schnell.
