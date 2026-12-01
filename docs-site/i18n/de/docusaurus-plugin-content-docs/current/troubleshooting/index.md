---
title: "Fehlerbehebung"
description: "Finde die Lösung anhand der Meldung, der Seite oder des Symptoms und sammle die richtigen Informationen, bevor du um Hilfe bittest."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Jede Meldung, die ContextIndex anzeigt, hat eine Ursache und eine Lösung in dieser Dokumentation. Suche mit dem Suchfeld oben auf der Seite
nach dem genauen Wortlaut der Meldung oder gehe vom passenden Symptom unten aus.

## Nach Symptom {#by-symptom}

| Symptom | Seite |
|---|---|
| ContextIndex beendet sich beim Start, die Seite ist nicht erreichbar, *400 Bad Request*, ein Upgrade wird verweigert | [ContextIndex startet nicht](./troubleshooting/startup-problems) |
| Falsches Passwort, ein gesperrtes Konto, *Externe Anmeldung fehlgeschlagen*, abgemeldet, das Einrichtungs-Token | [Anmeldeprobleme](./troubleshooting/sign-in-problems) |
| Ein PostgreSQL-Verbindungstest schlägt fehl (Erreichbarkeit, Authentifizierung, TLS, CREATEDB, Laufzeitrolle) | [PostgreSQL-Verbindungsprüfungen schlagen fehl](./troubleshooting/postgresql-connection) |
| *pgvector verfügbar* oder *pgvector in neuen Datenbanken* schlägt fehl | [pgvector ist nicht verfügbar](./troubleshooting/pgvector-not-available) |
| Ein Indizierungslauf schlägt fehl, wird mit Fehlern abgeschlossen, bleibt eingereiht, Dateien oder Ordner fehlen | [Indizierungsprobleme](./troubleshooting/indexing-problems) |
| Der lokale KI-Chat läuft auf der CPU, obwohl eine GPU vorhanden ist | [Die GPU wird nicht verwendet](./troubleshooting/gpu-not-used) |
| Ein Coding-Agent kann ContextIndex nicht starten oder erreichen, sieht keine Projekte, erhält 401 | [Der Coding-Agent kann ContextIndex nicht verwenden](./troubleshooting/mcp-connection) |

## Nach Seite {#by-screen}

| Seite | Wo Probleme erklärt werden |
|---|---|
| Ersteinrichtung | [Ersteinrichtung → Meldungen und Lösungen](./getting-started/first-run-setup#messages-and-solutions) |
| Anmelden | [Anmeldeprobleme](./troubleshooting/sign-in-problems#the-messages) |
| Überwachung → Indizierungsjobs | [Indizierungsprobleme](./troubleshooting/indexing-problems) |
| KI → Lokale KI-Modelle | [Lokale KI-Modelle](./user-guide/local-ai-models), [Die GPU wird nicht verwendet](./troubleshooting/gpu-not-used) |
| Administration → Datenbankverbindungen | [PostgreSQL-Verbindungsprüfungen schlagen fehl](./troubleshooting/postgresql-connection) |
| Administration → Datenbank | [PostgreSQL-Verbindungsprüfungen schlagen fehl → Administration → Datenbank](./troubleshooting/postgresql-connection#administration--database-the-management-database) |
| Administration → Diagnose → Richtlinie für Quellordner | [Indizierungsprobleme → Die Quellrichtlinie](./troubleshooting/indexing-problems#the-source-policy) |

## Informationen sammeln, bevor du um Hilfe bittest {#collect-information-before-asking-for-help}

1. **Die genaue Meldung**, als Text kopiert (nicht nur als Screenshot), und wo sie angezeigt wurde.
2. **Die Version**: `contextindex version` (Version, Laufzeit, Plattform).
3. **Die Installation**: Release-Archiv, Docker oder ein Build aus dem Quellcode; die Plattform; Local- oder Central-Modus; SQLite oder PostgreSQL.
4. **Das Protokoll** zum Zeitpunkt des Problems: die Konsole, `journalctl -u contextindex` oder `docker compose logs contextindex`.
5. **`contextindex info`**: Version, Datenverzeichnis, Datenbank und Modelle als JSON (die Verbindungszeichenfolge ist unkenntlich gemacht).
6. Bei der Indizierung: die Diagnose des Laufs (Überwachung → Indizierungsjobs, wähle den Lauf aus). Bei der GPU: die Begründung und die technischen Details
   im GPU-Bereich.

Administratoren können unter **Administration → Diagnose** auch ein Diagnosepaket herunterladen (siehe
[Diagnose](./administration/diagnostics)).

:::danger[Teile niemals Geheimnisse]

Bevor du ein Protokoll, eine Konfiguration oder eine Meldung veröffentlichst, entferne Passwörter, Verbindungszeichenfolgen mit Passwörtern, API-Schlüssel (`cix_…`), Token,
das Einrichtungs-Token und private Hostnamen. Backups und der Ordner `keys` enthalten Geheimnisse: Hänge sie niemals an.

:::

## Verwandte Seiten {#related-pages}

- [Installation](./installation)
- [Administration & Konfiguration](./administration)
