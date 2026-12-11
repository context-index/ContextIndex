---
title: "contextindex index"
description: "Projekte über die Befehlszeile indizieren: inkrementelle und vollständige Läufe, die mit der Web-App geteilte Sperre, die Zusammenfassungszeile und Exitcodes."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

`contextindex index` indiziert Projekte **in diesem Prozess** mit derselben Indizierungspipeline wie die Web-App: Der Befehl liest die Quellordner,
analysiert geänderte Dateien, verknüpft den Wissensgraphen und erstellt Embeddings für neuen Text, wenn das Embedding-Modell installiert ist. Er ist
für Skripte, CI-Jobs, Server ohne grafische Oberfläche und grosse Erstläufe ausserhalb der Web-App gedacht.

```text
contextindex index [project ...] [--full] [--data <data-directory>]
```

| Argument / Option | Standard | Wirkung |
|---|---|---|
| `project ...` | alle **aktivierten** Projekte | IDs der zu indizierenden Projekte, die nacheinander in der angegebenen Reihenfolge verarbeitet werden. Ein angegebenes Projekt wird auch dann indiziert, wenn es deaktiviert ist. |
| `--full` | aus (inkrementell) | Ein vollständiger Neuaufbau: Jede Datei wird erneut analysiert, nicht nur die geänderten. |

## Was ein Lauf macht {#what-a-run-does}

Für jedes Projekt:

1. Der Befehl erwirbt die **Indizierungssperre** des Projekts (eine Datei in `<data>/locks`). Wenn ein anderer Prozess die Sperre hält, zum Beispiel die Web-App, wird das
   Projekt mit <span class="ci-msg">&lt;project&gt;: the project is being indexed by another process (e.g. the
   ContextIndex web host); try again later.</span> übersprungen.
2. Er zeichnet einen Indizierungslauf mit dem Auslöser **CLI** und dem Anforderer `cli` auf. Der Lauf erscheint in der Web-App im
   Indizierungsverlauf des Projekts wie jeder andere Lauf.
3. Er gibt `Indexing <project>...` aus, führt die Pipeline aus und gibt die **Zusammenfassungszeile** aus:

   ```text
   shop: Succeeded — 4 added, 0 changed, 0 renamed, 0 deleted, 0 unchanged, 0 failed; 6 unresolved relations; 0 chunks embedded, 17 pending
   ```

   Der Status ist `Succeeded`, `CompletedWithErrors`, `Failed` oder `Cancelled`; danach folgt die Zusammenfassung des Laufs oder dessen Fehler.

**Inkrementell** ausgeführte Läufe (Standard) verwenden Inhalts-Hashes und Git-Blob-IDs: Unveränderte Dateien werden übersprungen, umbenannte und gelöschte Dateien werden
erkannt, und für unveränderten Text werden nie erneut Embeddings erstellt. Ein zweiter Lauf ohne Änderungen meldet daher nur Dateien mit dem Status `unchanged`. Verwende
`--full`, nachdem du Einstellungen für die Analyzer geändert hast oder wenn du ein Projekt vollständig neu aufbauen möchtest.

**Embeddings:** Der Lauf erstellt Embeddings für die neuen Chunks mit dem Embedding-Modell des Projekts, wenn dieses Modell im Datenverzeichnis installiert ist.
Andernfalls bleiben die Chunks ausstehend (`… chunks embedded, N pending`), und die Stichwortsuche funktioniert bereits; installiere das Modell mit
[`contextindex models download`](./models.md) und indiziere erneut.

Der Zeitplan eines Projekts (*Manuell*, *Intervall*, *Überwachen*) spielt hier keine Rolle: Die CLI indiziert, wenn du sie aufrufst.

## Abbrechen {#cancelling}

**Ctrl+C** bricht das aktuelle Projekt sauber ab: Der Lauf wird als `Cancelled` aufgezeichnet, und der nächste Lauf setzt die Indizierung inkrementell fort. Die
verbleibenden Projekte desselben Aufrufs werden weiterhin gestartet; drücke für jedes erneut Ctrl+C oder beende den Prozess.

## Exitcodes {#exit-codes}

| Code | Wann |
|---|---|
| `0` | Jedes Projekt endete mit `Succeeded` oder `CompletedWithErrors` (Probleme einzelner Dateien werden als Diagnosen des Laufs aufgezeichnet). |
| `1` | Mindestens ein Projekt endete mit `Failed` oder `Cancelled` oder wurde übersprungen, weil ein anderer Prozess es indizierte. Die anderen Projekte wurden dennoch verarbeitet. |
| `2` | <span class="ci-msg">error: No projects to index. Create one with 'contextindex projects add'.</span>: Kein Projekt ist aktiviert, und es wurde keine ID angegeben. Ausserdem bei jedem [allgemeinen Fehler](./index.md#exit-codes), zum Beispiel einem veralteten Schema. |

## Meldungen {#messages}

| Ausgabe | Ursache | Lösung |
|---|---|---|
| <span class="ci-msg">&lt;project&gt;: the project is being indexed by another process (e.g. the ContextIndex web host); try again later.</span> | Die Web-App (oder eine zweite CLI) indiziert dieses Projekt gerade. | Warte und führe den Befehl erneut aus oder verfolge den Lauf in der Web-App. |
| <span class="ci-msg">nope: Failed — Project 'nope' no longer exists.</span> (mit einem Protokolleintrag `fail:`) | Die Projekt-ID ist falsch. | `contextindex projects list` zeigt die IDs an. |
| <span class="ci-msg">Failed — Skipped: the project mixes worktrees or branches of one Git repository, which this server blocks.</span> | Die Ordner des Projekts kombinieren Worktrees oder Branches eines Repositorys, was die Richtlinie des Servers verbietet. | Ändere die Ordner in der Web-App (*Projekte → Bearbeiten*). |
| Eine Diagnose <span class="ci-msg">The project has no enabled source folders.</span> im Lauf | Alle Ordner des Projekts sind deaktiviert. | Aktiviere einen Ordner in der Web-App. |

Die Details eines Laufs (Diagnosen pro Datei, Zeitmessungen) findest du in der Web-App beim Projekt und unter [Indizierungsjobs](../user-guide/indexing-jobs.mdx).
Bei langsamen oder fehlgeschlagenen Läufen siehe [Indizierungsprobleme](../troubleshooting/indexing-problems.md).

## Beispiele {#examples}

```bash
contextindex index                      # all enabled projects, incremental
contextindex index shop billing         # two projects
contextindex index shop --full          # full rebuild of one project
```

Ein nächtlicher Job, der bei fehlgeschlagener Indizierung fehlschlägt (bash):

```bash
contextindex index --data /srv/contextindex || echo "indexing failed" >&2
```

PowerShell:

```powershell
contextindex index --data C:\ContextIndex
if ($LASTEXITCODE -ne 0) { Write-Error "indexing failed" }
```

:::tip[Grosse Erstläufe]

Der erste Lauf eines grossen Repositorys ist durch die CPU-Leistung begrenzt. Wenn du ihn mit der CLI ausführst, bleibt die Web-App reaktionsfähig, und du erhältst ein einfaches Protokoll; ergänze
`Logging__LogLevel__ContextIndex=Information`, um die Dauer jeder Phase zu sehen. Bevorzuge einen Release-Build gegenüber einer Debug-Sitzung.

:::

## Verwandte Seiten {#related-pages}

- [contextindex projects](./projects.md): die zu indizierenden Projekte erstellen.
- [contextindex models](./models.md): das Embedding-Modell für die semantische Suche.
- [Indizierungsjobs](../user-guide/indexing-jobs.mdx) und [Projekte](../user-guide/projects.mdx) im Benutzerhandbuch.
- [CLI-Referenz](./index.md): Konfiguration, Datenverzeichnis, Exitcodes.
