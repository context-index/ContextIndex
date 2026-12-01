---
title: "Benutzerhandbuch"
description: "Jede Ansicht von ContextIndex, Komponente für Komponente."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Das Benutzerhandbuch erklärt jede Ansicht von ContextIndex, eine Seite pro Ansicht, in der Reihenfolge der Navigation. Jede Seite zeigt die
echte Ansicht mit nummerierten Markierungen und erklärt jeden Teil, seine Zustände und Meldungen und wie dieselbe Aktion in der HTTP-API und
der CLI aussieht.

## Wer was sieht {#roles}

Was du siehst, hängt von deiner Rolle ab. **Leser** suchen, erkunden und chatten in den Projekten, die sie lesen dürfen; **Maintainer**
fügen ausserdem Projekte hinzu, ändern sie und starten Indizierungen; **Administratoren** sehen alles, auch die Dashboards, die Modelle, die
Plugins und die [Administrationsseiten](../administration/index.md). Eine Seite oder ein Abschnitt, den eine Rolle nicht öffnen darf, erscheint
nicht in der Navigation.

## Die Seiten {#the-pages}

| Seite | Zweck |
|---|---|
| [Die Oberfläche](./interface.mdx) | Die Seitenleiste, die obere Leiste, die globale Suche (Ctrl K), Benachrichtigungen, Sprache, Design und das Benutzermenü. |
| [Anmeldung und Kontosicherheit](./signing-in.mdx) | Die Anmeldeseite, vergessene Passwörter, Wiederherstellungscodes, Bestätigung in zwei Schritten, Anmeldelinks und dein Profil. |
| [Übersicht](./overview.mdx) | Das Dashboard nach der Anmeldung. |
| [Projekte](./projects.mdx) | Die Projektliste, der Assistent «Projekt hinzufügen» und die Projektseite. |
| [Grosse Dateien](./large-files.md) | Dateien von Hunderten Megabyte: Limits, Streaming, JSON Pointer und übersprungene Dateien. |
| [Anhänge](./attachments.md) | PDF-, Word-, PowerPoint- und Excel-Dateien und Bilder: Suche, Vorschauen und Download-Links. |
| [Suche](./search.mdx) | Die Suchseite: Modi, Filter, Ergebnisse und Quellenangaben. |
| [Wissens-Explorer](./knowledge-explorer.mdx) | Entitäten mit ihren Beziehungen, Definitionen und Verwendungen. |
| [Auswirkungsanalyse](./impact-analysis.mdx) | Was bricht, wenn sich eine Tabelle, eine Klasse oder ein Feature ändert. |
| [Architektur- & Graph-Explorer](./graph-explorer.mdx) | Die Architekturkarte, der Dateigraph, der Wissensgraph und die projektübergreifende Karte. |
| [KI-Chat](./ai-chat.mdx) | Fragen zu deinen Projekten oder zu allem anderen, beantwortet von einem lokalen Modell mit Quellenangaben. |
| [ContextIndex unterstützen](./support.mdx) | Die Wege, das Projekt zu unterstützen. |
| [Versionshinweise](./release-notes.mdx) | Was neu ist, Version für Version. |
| [Indizierungsjobs](./indexing-jobs.mdx) | Laufende Jobs, die Warteschlange, der Laufverlauf und das Protokoll eines Laufs. |
| [Berichte](./reports.mdx) | Statistiken zu Wissen, Indizierung und Nutzung, und der HTML- und PDF-Bericht. |
| [Integrationen & MCP](./integrations.mdx) | Coding-Agenten verbinden (lokales und Remote-MCP). |
| [API-Dokumentation](./api-docs.mdx) | Die interaktive Referenz der HTTP-API. |
| [API-Zugriff](./api-access.mdx) | Persönliche API-Schlüssel. |
| [Meine Nutzung](./my-usage.mdx) | Deine eigene Chat-Nutzung und deine MCP-Aufrufe. |
| [Meine Benachrichtigungen](./my-notifications.mdx) | Welche Ereignisse dich auf welchem Kanal erreichen. |
| [Lokale KI-Modelle](./local-ai-models.mdx) | Die lokalen Chat-Modelle laden, beobachten und abstimmen; ein Laden abbrechen. |
| [Modelle & Embeddings](./models-and-embeddings.mdx) | Die Embedding-Modelle der semantischen Suche, ihre Hardware und ihre Live-Auslastung. |
| [Modell-Leistung](./model-performance.mdx) | Abdeckung, Durchsatz und Latenz jedes Embedding-Profils. |

### Überwachung {#monitoring}

| Seite | Zweck |
|---|---|
| [Betriebsübersicht](./operations-dashboard.mdx) | Projekte, Indexzustand, Aktivität, Ressourcen, Dienstzustand und Warnungen der Installation. |
| [Systemmonitor](./system-monitor.mdx) | CPU, Arbeitsspeicher, Datenträger, Netzwerk, GPUs, NPUs und Temperaturen des Computers. |
| [MCP-Analyse](./mcp-analytics.mdx) | Die MCP-Toolaufrufe der Coding-Agenten. |
| [KI-Chat-Analyse](./chat-analytics.mdx) | Wie alle den KI-Chat nutzen. |
| [API-Analyse](./api-analytics.mdx) | Jede Anfrage an die HTTP-API, den MCP-Endpunkt und den OAuth-Server. |
| [Suchqualität](./search-quality.mdx) | Wie gut Suchen finden, wonach Benutzer suchen. |
