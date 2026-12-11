---
title: "Erste Schritte"
description: "Hier geht es los: was ContextIndex macht, was dein Rechner braucht und wie du vom Download zur ersten Suche und zum ersten verbundenen Coding-Agenten gelangst."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Dieser Abschnitt führt dich von null zu einer funktionierenden Installation: Ein Projekt ist indiziert, du hast es durchsucht, und dein Coding-Agent
fragt ContextIndex, statt deine Dateien einzeln zu lesen.

## Der Weg {#the-path}

| Schritt | Seite | Zeit |
|---|---|---|
| 1. Verstehe, was ContextIndex ist und was es mit deinen Dateien macht | [Was ist ContextIndex?](./getting-started/what-is-contextindex) | 3 Minuten |
| 2. Prüfe, ob dein Rechner geeignet ist | [Systemanforderungen](./getting-started/system-requirements) | 2 Minuten |
| 3. Herunterladen, starten, den Administrator anlegen, ein Projekt indizieren, suchen, einen Agenten verbinden | [Schnellstart](./getting-started/quick-start) | 5 bis 10 Minuten plus Indizierung |
| 4. Die Einrichtungsseite im Detail: SQLite oder PostgreSQL, das Einrichtungs-Token | [Ersteinrichtung](./getting-started/first-run-setup) | bei Bedarf |
| 5. Lerne die Begriffe kennen, die überall verwendet werden: Projekte, Quellordner, Chunks, Embeddings, Entitäten | [Konzepte und Glossar](./getting-started/concepts) | 5 Minuten |

## Welche Installation? {#which-installation}

| Situation | Installation | Datenbank |
|---|---|---|
| Dein eigener Windows-PC | [Windows](./installation/windows) | [SQLite](./installation/sqlite) (Standard) |
| Deine eigene Linux-Workstation | [Linux](./installation/linux) | SQLite |
| Ein Mac mit Apple Silicon | [macOS](./installation/macos) | SQLite |
| Container oder ein kurzer Test, ohne etwas zu installieren | [Docker](./installation/docker) | SQLite oder PostgreSQL mit dem Overlay |
| Ein Server für ein Team | [Linux](./installation/linux) oder [Docker](./installation/docker), Central-Modus | [PostgreSQL mit pgvector](./installation/postgresql) |

Alle Installationen bieten dieselben Funktionen. Nur die GPU-Beschleunigung des lokalen KI-Chats hängt von der Plattform ab (Windows und Linux auf
x64; siehe [Systemanforderungen](./getting-started/system-requirements#gpu-optional)).

## Nach dem Start {#after-the-start}

- [Das Benutzerhandbuch](./user-guide) erklärt jede Ansicht der Weboberfläche.
- [Administration & Konfiguration](./administration) behandelt Benutzer, Anmeldung, Datenbanken, Einstellungen und Sicherheit.
- [Fehlerbehebung](./troubleshooting) listet Probleme nach Meldung und Symptom auf.
