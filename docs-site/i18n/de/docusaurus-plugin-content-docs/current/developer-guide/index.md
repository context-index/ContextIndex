---
title: "Entwicklerhandbuch"
description: "ContextIndex bauen, ausführen, testen und erweitern: der Einstieg für neue Entwickler, die Seiten dieses Handbuchs und der neue Ort der früheren Entwicklernotizen aus docs/."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Das Entwicklerhandbuch richtet sich an alle, die ContextIndex bauen, ändern, testen oder veröffentlichen. Benutzer und
Administratoren finden ihre Themen im [Benutzerhandbuch](../user-guide/index.md) und unter [Administration](../administration/index.md); die Referenzabschnitte
([CLI](../cli/index.md), [MCP](../mcp/index.md), [HTTP-API](../http-api/index.md)) dienen beiden Gruppen.

## Wo du anfängst {#where-to-start}

1. **[Aus Visual Studio starten](developer-guide/visual-studio)**: vom frisch geklonten Repository zur laufenden ContextIndex-Instanz, die startbaren Projekte, Ports, das
   Datenverzeichnis, Debug und Release.
2. **[Architektur](./architecture.md)**: die Projekte und ihre Abhängigkeiten, Speicherrouting, die Indizierungspipeline, die Chat-Laufzeitumgebung,
   MCP, die API und der Plugin-Host.
3. **[Tests](./testing.md)**: die vier Testsuiten, die Variablen zur ausdrücklichen Aktivierung und die Richtlinie für instabile Tests.
4. **[Mitwirken und Releases](./contributing.md)**: die Lizenz und die Vereinbarung für Mitwirkende, der Arbeitsablauf, die Versionierung und die Release-Pipeline.

## Die Seiten dieses Handbuchs {#pages}

| Seite | Lies sie, wenn du … |
|---|---|
| [Aus Visual Studio starten](developer-guide/visual-studio) | die Projektmappe einrichtest, die Web-App, den Aspire AppHost, die CLI oder den Test-Identitätsanbieter startest. |
| [Architektur](./architecture.md) | einen Überblick über den Code brauchst: Module, Hosts, Hintergrunddienste, Speicherung, Pipeline, Suche und Graph, Chat, MCP, Plugins, Benachrichtigungen. |
| [Analyzer und Sprachen](./analyzers.md) | an einem Analyzer arbeitest oder wissen musst, was ContextIndex aus einer Sprache extrahiert. |
| [Tests](./testing.md) | Tests ausführst, schreibst oder debuggst oder PostgreSQL, Modelle oder die GPU für die optionalen Testsuiten einrichtest. |
| [Datenbankmigrationen](./database-migrations.md) | das Verwaltungsschema (EF Core, beide Anbieter) oder das Wissensschema änderst. |
| [Sync-Protokoll des Client-Agents](./client-agent-protocol.md) | am Client-Agent oder seiner Serverseite arbeitest: Sitzungen, Manifeste, Packs, fortsetzbare Uploads, Übernahme, Kontingente, Bereinigung. |
| [Lokalisierung](./localization.md) | einen UI-Text, eine Sprache oder das Verhalten bei der Schreibrichtung von rechts nach links hinzufügst oder änderst. |
| [Designsystem](./design-system.md) | UI-Komponenten erstellst oder änderst: Tokens, Komponenten, Themes, die Content-Security-Policy. |
| [Dokumentation und Screenshots](./documentation.md) | Seiten dieser Website schreibst oder ihre Screenshots und die README-Bilder neu erzeugst. |
| [Mitwirken und Releases](./contributing.md) | einen Pull Request eröffnest, die Vereinbarung für Mitwirkende unterzeichnest oder ein Beta- oder stabiles Release erstellst. |

## Wo die früheren Notizen aus `docs/` jetzt sind {#former-notes}

Die Markdown-Notizen, die früher in `docs/` im Stammverzeichnis des Repositorys lagen, sind auf diese Website umgezogen. Dateien, die im Code, in Skripten, Tests oder
Produkttexten noch genannt werden, bleiben als einzeilige Verweise erhalten; die übrigen wurden entfernt.

| Frühere Datei | Jetzt |
|---|---|
| `ARCHITECTURE.md`, `GRAPH.md` (interne Details) | [Architektur](./architecture.md) |
| `ANALYZERS.md` | [Analyzer und Sprachen](./analyzers.md) |
| `LOCALIZATION.md` | [Lokalisierung](./localization.md) |
| `design-system.md` | [Designsystem](./design-system.md) |
| `RELEASING.md`, `VERSIONING.md` | [Mitwirken und Releases](./contributing.md) |
| „Eine Schemaänderung hinzufügen“ aus `UPGRADING.md`, die Migrationsabschnitte von `DATABASE.md` | [Datenbankmigrationen](./database-migrations.md) |
| Sicherheitstestabdeckung aus `SECURITY.md` | [Tests](./testing.md#security-regression-tests) |
| „Für Entwickler“ aus `NOTIFICATIONS.md` | [Architektur: Benachrichtigungen für Entwickler](./architecture.md#notifications-for-developers) |
| `MCP.md` | [MCP](../mcp/index.md), [Tool-Referenz](../mcp/tools.md), [Remote-MCP](../mcp/remote-mcp.md), [`contextindex mcp`](../cli/mcp.md) |
| `API.md` | [HTTP-API](../http-api/index.md) und die Referenz unter `/api/docs` einer Instanz |
| `UPGRADING.md`, `DEPLOYMENT.md` | [Installation](../installation/index.md) und [Upgrade](../installation/upgrading.md); die Befehle unter [`migrate`](../cli/migrate.md) und [`backup`](../cli/backup.md) |
| `CONFIGURATION.md`, `DATABASE.md`, `SECURITY.md`, `OBSERVABILITY.md`, `NOTIFICATIONS.md`, `UPDATES.md`, die Administratorabschnitte von `PLUGINS.md` | [Administration](../administration/index.md) |
| `CHAT.md`, `EMBEDDINGS.md`, die Benutzeroberfläche aus `GRAPH.md` | [Benutzerhandbuch](../user-guide/index.md): [KI-Chat](../user-guide/ai-chat.mdx), [Lokale KI-Modelle](user-guide/local-ai-models), [Modelle & Embeddings](../user-guide/models-and-embeddings.mdx), [Graph-Explorer](../user-guide/graph-explorer.mdx) |

`docs/brand` (Logos) und `docs/images/showcase` (die README-Bilder) bleiben an ihrem bisherigen Ort.

## Verwandte Seiten {#related-pages}

- [Erste Schritte](../getting-started/index.md)
- [CLI-Referenz](../cli/index.md)
- [Fehlerbehebung](../troubleshooting/index.md)
