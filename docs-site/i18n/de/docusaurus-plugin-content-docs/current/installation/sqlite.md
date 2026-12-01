---
title: "SQLite (Standarddatenbank)"
description: "Die integrierte Datenbank: wo die Dateien liegen, wie gross sie werden, wie sie im laufenden Betrieb von ContextIndex gesichert werden und wann du ein Projekt oder die gesamte Installation auf PostgreSQL umstellen solltest."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

SQLite ist die Standarddatenbank von ContextIndex. Die Datenbank ist integriert: nichts zu installieren, nichts zu konfigurieren, kein Passwort. Jede Installation
startet damit, sofern du bei der [Ersteinrichtung](../getting-started/first-run-setup) nicht PostgreSQL wählst.

## Die Dateien {#the-files}

Alle SQLite-Dateien liegen im [Datenverzeichnis](../administration/data-directory):

| Datei | Inhalt |
|---|---|
| `contextindex.db` | Die **Verwaltungsdatenbank**: Benutzer, Rollen, Berechtigungen, API-Schlüssel, Einstellungen, Projekte und Ordner, Indizierungsläufe, Benachrichtigungen, Überwachung, Audit-Protokoll |
| `contextindex.db-wal`, `contextindex.db-shm` | Das Write-Ahead-Protokoll von SQLite und dessen Index. Diese Dateien gehören zur Datenbank: Lösche sie niemals, während ContextIndex läuft. |
| `projects/<project-id>-<hash>.db` | Eine **Wissensdatenbank pro Projekt**: Dokumente, Chunks, Vektoren, Entitäten und Beziehungen (jeweils mit eigenen `-wal` und `-shm`) |
| `projects/backups/` | Eine Kopie einer Projektdatenbank vor der Aktualisierung ihres Schemas |
| `backups/` | Sicherungen von `contextindex backup` und vor jeder Aktualisierung der Verwaltungsdatenbank |
| `contextindex.db.schema.lock` | Existiert, während ein Prozess das Schema aktualisiert |

Der Ordner der Projektdatenbanken lässt sich mit `ContextIndex:Storage:SqliteDirectory` (Umgebungsvariable
`ContextIndex__Storage__SqliteDirectory`) verschieben, zum Beispiel auf ein schnelleres oder grösseres Laufwerk.

## Wie SQLite verwendet wird {#how-sqlite-is-used}

| Funktion | Mit SQLite |
|---|---|
| Stichwortsuche | FTS5-Volltextindex (BM25), der Bezeichner berücksichtigt |
| Semantische Suche | Exakte Suche über alle Vektoren des Projekts, im Arbeitsspeicher, mit SIMD-Instruktionen |
| Gleichzeitige Zugriffe | WAL-Modus: viele lesende Zugriffe, ein schreibender Zugriff pro Datei. Verschiedene Projekte werden parallel indiziert, da jedes seine eigene Datei hat. |
| Vektoren im Arbeitsspeicher | Werden bei der ersten semantischen Suche in einem Projekt oder beim Aufwärmen während des Starts (`ContextIndex:Search:WarmUp`) als int8 geladen (etwa ein Viertel ihrer Grösse im Float-Format: ≈ 90 MB für 117,000 Vektoren mit 768 Dimensionen). Werden nach 15 Minuten ohne semantische Suche (`ContextIndex:Storage:VectorCacheIdleMinutes`) oder bei Speicherknappheit nach einer Minute freigegeben. |

Die erste semantische Suche nach einem Start lädt das Embedding-Modell und die Vektoren des Projekts: bei einem grossen Projekt dauert das einige Sekunden; die
Suchseite erscheint sofort und zeigt an, dass die Suche läuft. Der Webhost bereitet beides direkt nach seinem Start im Hintergrund vor,
wenn der Rechner genügend freien Arbeitsspeicher hat (`ContextIndex:Search:WarmUp`, Standard `Auto`; `Keyword` hält beides bis zur
ersten semantischen Suche aus dem Arbeitsspeicher, `Off` schaltet das Aufwärmen aus; siehe [Konfigurationsreferenz](../administration/configuration-reference#search)). Die erste semantische Suche nach einem Indizierungslauf baut einen Filtercache
neu auf (etwa 0.1 s bei einem grossen Index).

## Wie gross die Datenbank wird {#how-large-it-grows}

Die Grösse hängt von den Quellen und vom Embedding-Modell ab (mehr Dimensionen, mehr Bytes pro Chunk). Gemessene Werte:

| Projekt | Dokumente | Chunks | Vektoren | Datenbank |
|---|---|---|---|---|
| dotnet/efcore | 5,530 | 72,340 | 384 Dimensionen (multilingual-e5-small) | 853 MB |
| Ein grosses gemischtes Repository | 16,000 | 117,000 | 768 Dimensionen (EmbeddingGemma) | 1.4 GB |

Plane freien Speicherplatz für mindestens eine weitere Kopie der Datenbanken ein: Die Aktualisierung einer SQLite-Datenbank erfolgt erst nach einer überprüften Sicherung und
wird verweigert, wenn der Datenträger zu voll ist (die Meldung gibt an, wie viel Speicherplatz benötigt wird).

## Wann du stattdessen PostgreSQL verwenden solltest {#when-to-use-postgresql-instead}

SQLite ist die richtige Wahl für einen einzelnen Rechner und für kleine und mittlere Projekte. ContextIndex empfiehlt PostgreSQL mit pgvector, wenn ein
Projekt **50,000 Chunks** oder eine Datenbankdatei von **1 GB** überschreitet:

- Die Projektseite zeigt <span class="ci-ui" data-key="LargeSqliteHintTitle">Grosses Projekt auf SQLite</span>: <span class="ci-ui">Dieses Projekt hat … Chunks in einer SQLite-Datenbank mit ….
  Für Projekte dieser Grösse empfehlen wir PostgreSQL mit pgvector: Die Vektoren bleiben mit einem HNSW-Index in der Datenbank,
  statt für die semantische Suche in den Arbeitsspeicher geladen zu werden.</span>
- Administratoren erhalten eine einmalige Benachrichtigung, <span class="ci-ui">Projekt … ist gross für SQLite</span>.

Die Grenzwerte sind `ContextIndex:Storage:LargeSqliteProjectChunks` (Standard `50000`) und `LargeSqliteProjectSizeMb` (Standard `1024`; `0`
schaltet die Empfehlung aus).

Weitere Gründe für PostgreSQL: ein Teamserver mit vielen gleichzeitigen Benutzern, mehrere Webhosts, zentrale Sicherungen eines Datenbankservers.
Der Durchsatz mit SQLite ist durch die CPU begrenzt: Die exakte Vektorbewertung greift auf jeden Vektor des Modells zu (≈ 5 ms pro Abfrage bei 72,000
Vektoren), und FTS5 bewertet jeden Chunk, der einen häufigen Begriff enthält. Gemessen am efcore-Index: etwa 446 Anfragen pro Sekunde bei
20 gleichzeitigen Benutzern (95. Perzentil 103 ms).

### Ein Projekt verschieben {#move-one-project}

Auf der Projektseite bietet der Bereich <span class="ci-ui" data-key="KnowledgeDatabase">Wissensdatenbank</span> die Option <span class="ci-ui" data-key="ChangeDatabase">Datenbank wechseln</span>:
<span class="ci-ui" data-key="ChangeDatabaseHint">Verschiebt das Wissen des Projekts in eine neue Datenbank. Die aktuelle Datenbank bleibt in Gebrauch, bis die neue geprüft ist,
und wird danach aufbewahrt.</span> Zwei Methoden:

| Methode | Wirkung |
|---|---|
| <span class="ci-ui" data-key="MethodCopy">Vorhandene Daten migrieren</span> | Kopiert Dokumente, Chunks, Fakten, Beziehungen, Analyzer-Zustand und Vektoren; Bezeichner bleiben innerhalb der neuen Datenbank erhalten. |
| <span class="ci-ui" data-key="MethodReindex">Aus den Quellen neu indizieren</span> | Baut alles aus den Quellordnern neu auf. Wissen, das sich aus den aktuellen Quellen nicht reproduzieren lässt, wird nicht übernommen. |

Ein PostgreSQL-Server muss zuerst unter Administration → Datenbankverbindungen gespeichert werden ([PostgreSQL mit pgvector](./postgresql)).

### Die Verwaltungsdatenbank verschieben {#move-the-management-database}

Die Verwaltungsdatenbank wird einmalig bei der Ersteinrichtung gewählt. Du kannst sie später unter Administration → Datenbank ändern, aber das
ist **keine Migration**: ContextIndex startet dann mit einer **leeren** Verwaltungsdatenbank (Benutzer, Einstellungen und Projekte werden nicht kopiert),
und alle Projekte müssen erneut hinzugefügt und indiziert werden. Entscheide dich frühzeitig.

## Sicherungen im laufenden Betrieb von ContextIndex {#backups-while-contextindex-runs}

Kopiere keine `.db`-Dateien, während ContextIndex läuft: Ohne die WAL-Datei kann die Kopie unvollständig oder beschädigt sein. Verwende die integrierte Sicherung,
die eine konsistente Kopie einer laufenden Datenbank erstellt (`VACUUM INTO`) und überprüft:

```bash
contextindex backup
```

Dabei werden die Verwaltungsdatenbank, jede SQLite-Projektdatenbank, der Schlüsselbund und `database.json` kopiert. Siehe
[Sicherung und Wiederherstellung](./backup-and-restore).

## Probleme {#problems}

| Meldung oder Symptom | Ursache | Lösung |
|---|---|---|
| `SQLite Error 13: 'database or disk is full'` in einer Indizierungsdiagnose | Das Laufwerk des Datenverzeichnisses ist voll. | Schaffe freien Speicherplatz oder verschiebe die Projektdatenbanken (`Storage:SqliteDirectory`). Entferne alte Sicherungen in `backups/` und `projects/backups/` (diese werden niemals automatisch gelöscht). |
| `SQLite Error 5: 'database is locked'` | Ein anderes Programm hält die Datei geöffnet, zum Beispiel ein Sicherungstool, ein Virenscanner oder ein Synchronisierungsclient (OneDrive, Dropbox), der auf das Datenverzeichnis zugreift. | Schliesse das Datenverzeichnis von Synchronisierungsclients und Echtzeitscans aus; öffne die Dateien nicht mit anderen Tools, während ContextIndex läuft. |
| Langsame Suchen auf einem Netzlaufwerk | SQLite ist auf Netzwerkdateisystemen langsam, und seine Dateisperren sind dort unzuverlässig. | Belasse das Datenverzeichnis auf einem lokalen Laufwerk. |
| Die erste semantische Suche dauert Sekunden | Modell und Vektoren werden bei Bedarf geladen. | Das ist einmal pro Start (und nach Ablauf der Inaktivitätszeit) zu erwarten. Verwende für sehr grosse Projekte PostgreSQL. |

## Verwandte Seiten {#related-pages}

- [PostgreSQL mit pgvector](./postgresql)
- [Sicherung und Wiederherstellung](./backup-and-restore)
- [Das Datenverzeichnis](../administration/data-directory)
- [Datenbank](../administration/database) und [Datenbankverbindungen](../administration/database-connections)
