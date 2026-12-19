---
title: "Was ist ContextIndex?"
description: "Eine Offline-First-Wissensengine, die deinen Code und deine Dokumentation indiziert und deinen Coding-Agenten Antworten mit quellenbasierten Belegen liefert."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

import ThemedImage from '@theme/ThemedImage';
import useBaseUrl from '@docusaurus/useBaseUrl';

ContextIndex ist eine **Wissens- und Kontextengine für Softwareprojekte**. Es liest deinen Quellcode, deine Dokumentation und deine Konfiguration
aus Ordnern und Git-Repositorys, erstellt daraus einen durchsuchbaren Index und einen Wissensgraphen und beantwortet Fragen dazu: in
der Weboberfläche, über eine HTTP-API, auf der Kommandozeile und über das **Model Context Protocol (MCP)**, die Schnittstelle, über die Coding-Agenten
wie Claude Code, VS Code oder Cursor Tools aufrufen.

Anstatt Tausende von Dateien zu lesen, kann ein Agent fragen: *„Welche Anwendungen, Dienste, Tabellen und Trigger könnten betroffen sein, wenn ich
die Tabelle Orders ändere?“* Er erhält eine gruppierte Antwort mit Abhängigkeitspfaden, einem Sicherheitsgrad für jede Beziehung und der genauen Datei und
Zeile, aus der die Beziehung stammt.

Alles läuft auf deinem eigenen Rechner oder deinem eigenen Server. Weder ein Cloud-Dienst noch ein Konto sind erforderlich. Das Netzwerk wird nur genutzt, wenn du
ein Modell herunterlädst, die optionale Websuche des KI-Chats nutzt oder die anonyme Nutzungsstatistik sendest, sowie für die Update-Prüfung (standardmässig
aktiviert, eine Anfrage pro Tag an GitHub ohne Installationsdaten; Administratoren können sie ausschalten).

## Was ContextIndex kann {#what-it-does}

| Bereich | Was du erhältst | Mehr |
|---|---|---|
| **Indizierung** | Beliebig viele Ordner und Git-Repositorys pro Projekt, auf die nur lesend zugegriffen wird: Dokumentation (Markdown, Text, HTML- und SVG-Diagramme, Mermaid), Code (C#, SQL und Dart/Flutter mit semantischen Analyzern; TypeScript, JavaScript, Python, Java, Kotlin, Go, Rust, PHP, Ruby, Swift, C/C++, Shell, PowerShell und weitere mit einem strukturellen Analyzer) und Konfiguration (YAML, JSON, TOML, INI, Dockerfiles, Makefiles, Build-Manifeste). Inkrementell: Nur geänderte Dateien werden erneut gelesen. | [Projekte](../user-guide/projects), [Indizierungsjobs](../user-guide/indexing-jobs) |
| **Suche** | Hybride Suche: Stichwortsuche (BM25) und semantische Suche mit lokalen Embeddings, zu einer gemeinsamen Rangfolge zusammengeführt, mit Filtern für Projekt, Art, Branch und Pfad sowie Auszügen mit Zeilennummern. | [Suche](../user-guide/search) |
| **Wissensgraph** | Anwendungen, Dienste, Klassen, Methoden, Endpunkte, Tabellen, Spalten, Schlüssel, Trigger, Prozeduren und ihre Beziehungen, jeweils mit einem Sicherheitsgrad: *verifiziert*, *dokumentiert*, *abgeleitet* oder *unbekannt*. | [Wissens-Explorer](../user-guide/knowledge-explorer), [Graph-Explorer](../user-guide/graph-explorer) |
| **Auswirkungsanalyse** | Was von der Änderung einer Entität betroffen sein könnte, in vor- und nachgelagerter Richtung, auch projektübergreifend, mit Pfaden, Zyklen und einem Mermaid-Diagramm. | [Auswirkungsanalyse](../user-guide/impact-analysis) |
| **KI-Chat** (optional, standardmässig aktiviert; braucht ein heruntergeladenes Modell) | Antworten eines lokalen Sprachmodells (llama.cpp, auf der CPU oder über Vulkan auf einer GPU), gestützt auf die indizierten Belege, mit validierten Quellenangaben. | [KI-Chat](../user-guide/ai-chat), [Lokale KI-Modelle](../user-guide/local-ai-models) |
| **MCP-Server** | Tools mit reinem Lesezugriff für Coding-Agenten: Suche, Dokumente, Tabellen, Entitäten, Beziehungen, Abhängigkeiten, Auswirkungen, Architektur, Projektstruktur, Indizierungsstatus, Token-Verbrauch und Plugin-Daten, mit nummerierten, anklickbaren Quellenangaben. Lokal über stdio, remote über HTTP mit einem API-Schlüssel oder OAuth. | [MCP](../mcp/), [Einen Client verbinden](../mcp/connect-a-client) |
| **HTTP-API und CLI** | Eine versionierte REST-API mit interaktiver Dokumentation unter `/api/docs` und das Kommandozeilentool `contextindex` für Indizierung, Suche, Benutzer, Modelle, Sicherungen und Migrationen. | [HTTP-API](../http-api/), [CLI-Referenz](../cli/) |
| **Teamserver** | Central-Modus hinter HTTPS, PostgreSQL mit pgvector, Unternehmensanmeldung (OpenID Connect), Rollen und Projektberechtigungen, API-Schlüssel, ein Audit-Protokoll, Überwachung und Benachrichtigungen. | [Betriebsmodi](../administration/deployment-modes) |

Die Weboberfläche ist in neun Sprachen verfügbar (Englisch, Deutsch, Französisch, Spanisch, Italienisch, Portugiesisch, Türkisch, Griechisch und Arabisch)
und bietet ein helles Design; das dunkle Design ist das Plugin [Dark Mode](../plugins/dark-mode.mdx), kostenlos im Plugin-Katalog.

## Was ContextIndex nicht tut {#what-it-does-not-do}

- **Es verändert deine Quellen niemals.** Ordner und Repositorys werden nur gelesen. ContextIndex schreibt ausschliesslich in seine eigenen Datenbanken und sein
  [Datenverzeichnis](../administration/data-directory).
- **Es stellt Vermutungen nicht stillschweigend als Fakten dar.** Eine von einem Parser oder Compiler gefundene Beziehung ist *verifiziert*; eine in der Dokumentation angegebene Beziehung ist
  *dokumentiert*; eine namensbasierte Vermutung ist *abgeleitet* und wird nur angezeigt, wenn du danach fragst. Nicht auflösbare Referenzen werden
  als nicht aufgelöst gemeldet.
- **Es indiziert keine Geheimnisse.** `.env`-Dateien, private Schlüssel, Zertifikate, Dateien mit Anmeldedaten und ähnliche Dateien werden niemals indiziert,
  unabhängig von den Einstellungen eines Ordners.
- **Es benötigt keine Cloud.** Embedding-Modelle und Chat-Modelle laufen lokal. Jede ausgehende Verbindung wird von dir gestartet oder lässt sich
  deaktivieren: Modelldownloads, die Update-Prüfung (standardmässig aktiviert; Administratoren schalten sie unter **Administration → Updates** aus), die
  Websuche des KI-Chats und die
  anonyme Nutzungsstatistik (eine Option bei der Ersteinrichtung, später unter **Administration → Nutzungsstatistik**).

## Wie die Teile zusammenspielen {#how-the-parts-fit-together}

<ThemedImage
  alt="So funktioniert ContextIndex: Dein Code, deine Dokumentation und deine Datenbankschemas werden auf deinem Rechner analysiert, eingebettet und in einen Wissensgraphen indexiert; du und KI-Coding-Agenten (über MCP und die HTTP-API) erhalten Antworten mit Quellen bis auf Datei und Zeile."
  sources={{
    light: useBaseUrl('/img/diagrams/how-it-works-light.svg'),
    dark: useBaseUrl('/img/diagrams/how-it-works-dark.svg'),
  }}
/>

ContextIndex besteht aus zwei Programmen:

- **Der Webhost** (`ContextIndex.Web`): die Weboberfläche, die HTTP-API, der Remote-MCP-Endpunkt (`/mcp`) und die Indizierung
  im Hintergrund. Standardmässig lauscht er auf `http://127.0.0.1:5184` und ist nur vom selben Rechner aus erreichbar.
- **Das Kommandozeilentool** (`contextindex`): Indizierung, Suche und Administration in einem Terminal sowie der **lokale MCP-Server**
  (`contextindex mcp`), den ein Coding-Agent selbst über stdio startet.

Beide verwenden dasselbe Datenverzeichnis und dieselben Datenbanken. Die in dieser Dokumentation verwendeten Begriffe werden unter
[Konzepte und Glossar](./concepts) erklärt.

## Für wen ContextIndex gedacht ist {#who-it-is-for}

| Du bist | Typische Einrichtung |
|---|---|
| Entwickler auf deinem eigenen Rechner | Das Release-Archiv, SQLite, Local-Modus. Dein Coding-Agent startet `contextindex mcp`. |
| Teil eines Teams | Ein zentraler Server im Central-Modus hinter HTTPS, PostgreSQL mit pgvector, Unternehmensanmeldung, Remote-MCP mit API-Schlüsseln. |
| Am Evaluieren | Das Release-Archiv oder Docker Compose mit SQLite und einem oder zwei deiner Repositorys. |

## Nächste Schritte {#next-steps}

- [Systemanforderungen](./system-requirements): was dein Rechner benötigt.
- [Schnellstart](./quick-start): vom Download zur ersten Suche und zum ersten verbundenen Coding-Agenten.
- [Installation](../installation/): jede Plattform im Detail.
