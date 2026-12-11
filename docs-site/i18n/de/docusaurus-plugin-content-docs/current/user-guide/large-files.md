---
title: Grosse Dateien
description: "Wie ContextIndex Dateien von Hunderten Megabyte indiziert: die maximale Dateigrösse (Server, Projekt, Ordner), Streaming und Aufteilen nach Struktur, JSON Pointer, das Embedding-Limit pro Datei und wie übersprungene Dateien gemeldet werden."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

import Screenshot from '@site/src/components/Screenshot';

# Grosse Dateien

Ein Projekt kann ein Handbuch von 200 MB enthalten, eine exportierte Beweisdatei von 45 MB in JSON, generierten Code oder Datendateien.
ContextIndex indiziert sie so, dass sie an ihrem Anfang, in der Mitte und am Ende durchsuchbar und nach Zeilenbereich lesbar sind; JSON-Werte
sind per JSON Pointer adressierbar. Nichts wird stillschweigend übersprungen.

## Die maximale Dateigrösse {#the-maximum-file-size}

Dateien bis **256 MB** werden standardmässig indiziert. Das Limit hat drei Ebenen; die spezifischste gilt:

| Ebene | Wo | Standard | Bereich |
|---|---|---|---|
| Server | Administration → Einstellungen → <span class="ci-ui" data-key="MaxFileSizeKb">Maximale Dateigrösse (KB)</span> | 262144 KB (256 MB) | 1 KB bis 4 GB |
| Projekt | Projektseite → *Indizierungsleistung* → <span class="ci-ui" data-key="LargeFilesTitle">Grosse Dateien</span> | leer: der Serverstandard | 1 KB bis 4 GB |
| Ordner | <span class="ci-ui" data-key="MaxFileSizeKb">Maximale Dateigrösse (KB)</span> des Ordners | 0: das Limit des Projekts oder des Servers | 0 oder 1 KB bis 4 GB |

Warum 256 MB: Das deckt grosse Handbücher, exportierte Beweisdateien und generierte Datendateien mit Reserve ab, während ein einzelner
versehentlicher Dump von Gigabytes (ein Datenbankexport, ein Log-Archiv) aus dem Index bleibt, bis jemand das Limit dafür erhöht. Streaming
hält den Speicherbedarf begrenzt, daher kostet ein hohes Limit Zeit und Speicherplatz, nicht Arbeitsspeicher. Die Obergrenze von 4 GB ist
das, was eine Projektdatenbank noch bequem aufnimmt.

Über **50 MB** zeigen die Einstellungen eine Warnung: Sehr grosse Dateien brauchen länger zum Indizieren, mehr Speicherplatz (etwa das
2,5-Fache ihres Texts) und erzeugen viel mehr Chunks für das Embedding.

Befehlszeile und API: `contextindex projects file-size-limit <project> <size|inherit> [--folder <name>]` (zum Beispiel `512MB`),
`contextindex projects update <project> --max-file-size 1GB`, `contextindex projects folders update <project> <folder> --max-file-size inherit`;
`PUT /api/v1/manage/projects/{id}/file-size-limit`. Jede Änderung wird mit dem alten und dem neuen Wert protokolliert
(`project.file-size-limit-changed`, `project.updated`, `settings.updated`).

Upgrade: Ordner, die noch den früheren Standard von 2,048 KB hatten, haben nie ein Limit gewählt; sie übernehmen nach dem Upgrade die
neuen Limits. Servereinstellungen, die noch 2,048 KB hatten, erhalten 256 MB. Ein Limit, das jemand gewählt hat, bleibt erhalten.

## Wie grosse Dateien indiziert werden {#how-large-files-are-indexed}

Dateien bis 16 MB werden wie bisher ganz gelesen und von jedem Analyzer analysiert. Dateien über 16 MB werden als **Stream** gelesen:
ContextIndex hält nie die ganze Datei im Arbeitsspeicher. Gemessen auf SQLite (maximaler Working Set des ganzen Indizierungsprozesses,
Datenbank-Cache eingeschlossen): 230 bis 380 MB für ein Handbuch von 50 MB, 180 bis 230 MB für eine JSON-Datei von 45 MB und etwa 410 MB
für ein Handbuch von 200 MB; die Dateien von 50 MB und 45 MB ganz zu lesen brauchte 830 und 730 MB. Der Text wird an der Struktur seines
Formats in Chunks geschnitten:

| Format | Chunks enden an |
|---|---|
| Markdown | Überschriften (ausserhalb von Codeblöcken); der Überschriftenpfad ist die Folge der Überschriften, jede Überschrift ist ein Abschnitt |
| JSON | Werten: Elementen grosser Arrays, Einträgen grosser Objekte; der Überschriftenpfad ist der JSON Pointer (`/cases/12 … /cases/14`) |
| YAML | Dokumenten (`---`) und Schlüsseln der ersten und zweiten Ebene |
| XML | den Kindelementen der Wurzel (eingerücktes XML) |
| CSV, TSV | Zeilen; die Kopfzeile ist der Überschriftenpfad jedes Chunks |
| Quellcode | Deklarationen der obersten Ebene (Klassen, Funktionen); aus Dateien über 16 MB werden keine Symbole extrahiert (gemeldet) |
| Text, Logs | Absätzen und Log-Einträgen, die mit einem Zeitstempel beginnen |

Chunks sind exakte, zusammenhängende Ausschnitte der Datei, daher wird der Text einer gestreamten Datei nur in ihren Chunks gespeichert, und
jeder Zeilenbereich wird aus ihnen wiederhergestellt (`get_document`, die Dokumentseite). Eine Zeile, die länger als die maximale
Chunk-Grösse ist (minifiziertes JSON), wird geteilt. Binäre und generierte Dateien werden an ihren ersten Bytes erkannt, nie an ihrer Grösse.

## JSON {#json}

JSON-Dateien jeder Grösse werden vom selben Streaming-Analyzer analysiert (ohne Grenze für die Anzahl der Schlüssel): Werte der ersten drei
Ebenen werden zu **JSON-Wert-Entitäten** (Art `json_value`) mit ihrem JSON Pointer, Typ, Zeilenbereich, ihrer Grösse, der Anzahl ihrer
untergeordneten Elemente und einem Wert-Hash, der die Formatierung ignoriert (gleiche Werte in verschiedenen Dateien haben denselben Hash).
Höchstens 10,000 pro Datei werden erfasst, auf jeder tieferen Ebene halb so viele, sodass die Datensätze eines grossen Arrays vor ihren
Feldern kommen; jeder Wert bleibt durchsuchbar und lesbar.

Um einen Wert ohne die ganze Datei zu lesen, rufen Agenten das schreibgeschützte MCP-Tool `get_json_value` mit einem Pointer wie
`/cases/12/result` auf; die API hat `GET /api/v1/documents/{id}/json?pointer=…` und
`GET /api/v1/projects/{projectId}/document/json?path=…&pointer=…`, die Befehlszeile `contextindex documents json <id> <pointer>`. Die
Antwort enthält den JSON-Text des Werts (standardmässig bei 20,000 Zeichen abgeschnitten), seinen Typ, seine Zeilen, Grösse, seinen Hash
und die Pointer seiner ersten Elemente oder Einträge.

## Embedding-Aufwand {#embedding-cost}

Ein Handbuch von 200 MB hat etwa 120,000 Chunks. Chunks einer Datei über **Embedding-Limit pro Datei (Chunks)** hinaus
(Administration → Einstellungen → *Indizierungsleistung*, Standard 20,000, 0 = kein Limit) erhalten keinen Vektor: Stichwort- und hybride
Suche finden Text weiterhin überall in der Datei; die semantische Suche deckt ihren ersten Teil ab. Die Zusammenfassung des Laufs zählt sie
(*… wegen des Embedding-Limits pro Datei nur per Stichwort*).

Es gibt kein Limit pro Embedding-Modell: Was eine grosse Datei kostet, ist die Anzahl ihrer Chunks mal die Geschwindigkeit des Modells, und
das Limit pro Datei begrenzt das für jedes Modell; das eigene Eingabelimit des Modells berücksichtigt bereits die Chunk-Grösse. Ein Limit pro
Modell würde den Index ausserdem vom Modell abhängig machen, und ein Modellwechsel würde ändern, was semantisch durchsuchbar ist.

Vor einem vollständigen Neuaufbau eines Projekts mit Dateien über 50 MB zeigen die Projektseite und die Bestätigung, was sie kosten:
*Dateien über 50 MB: 3 (1.2 GB): etwa 780,000 Chunks, davon 60,000 mit Vektoren. Ein vollständiger Lauf braucht für diese Dateien etwa
7 min und etwa 20 min für ihr Embedding.* Das CPU-Limit der Indizierung und die GPU-Limits gelten wie für jeden Lauf.

## Übersprungene und begrenzte Dateien {#skipped-and-limited-files}

Jede Datei, die ein Lauf übersprungen oder mit einem Limit indiziert hat, ist ein Diagnoseeintrag mit Grund und Grösse, aufgelistet unter
<span class="ci-ui" data-key="FileLimitsTitle">Übersprungene und begrenzte Dateien</span> auf der Seite des Laufs und auf dem Qualitäts-Tab des Projekts
(*Statistik & Qualität → Wissensqualität*):

| Grund | Bedeutung |
|---|---|
| <span class="ci-ui" data-key="AiHfTooLarge">Zu gross</span> | Grösser als die maximale Dateigrösse; <span class="ci-ui" data-key="FileLimitsRaise">Auf … erhöhen</span> neben dem Ordner setzt das Limit des Ordners auf die nächste Zweierpotenz, die sie einschliesst |
| <span class="ci-ui" data-key="FileLimitReason_binary">Binär</span>, <span class="ci-ui" data-key="FileLimitReason_generated">Generiert</span> | Nach Inhalt ausgeschlossen |
| <span class="ci-ui" data-key="FileLimitReason_encoding">Codierung</span> | Kein gültiges UTF-8; als Windows-1252 gelesen |
| <span class="ci-ui" data-key="FileLimitReason_analyzer">Analyzer-Limit</span> | Struktur teilweise erfasst (JSON-Entitäten, Gliederung), oder Quellcode über 16 MB als Text indiziert |
| <span class="ci-ui" data-key="FileLimitReason_embedding">Embedding-Limit</span> | Chunks über dem Embedding-Limit pro Datei sind nur per Stichwort durchsuchbar |
| <span class="ci-ui" data-key="FileLimitReason_streamed">Grosse Datei</span> | Als Stream gelesen (Information: Grösse, Chunks, Zeilen) |

<Screenshot
  name="projects/file-limits"
  pending
  alt="Übersprungene und begrenzte Dateien auf dem Qualitäts-Tab eines Projekts: die Anzahl je Grund und die maximale Dateigrösse jedes Ordners"
  marks={[
    {n: 1, region: 'reasons'},
    {n: 2, region: 'folders'},
  ]}
/>

1. Die Dateien des letzten Laufs, gezählt nach Grund, oder <span class="ci-ui" data-key="FileLimitsNone">Keine Datei wurde übersprungen oder begrenzt.</span>
2. <span class="ci-ui" data-key="FileLimitsFolders">Maximale Dateigrösse pro Ordner</span>: das Limit jedes Ordners und woher es kommt, die Dateien,
   die es wegen ihrer Grösse übersprungen hat, und <span class="ci-ui" data-key="FileLimitsRaise">Auf … erhöhen</span>, wenn ein grösseres Limit sie einschliessen würde.
   Darunter die Dateien selbst (25 pro Seite) mit Ordner, Pfad, Grund, Grösse und Meldung.

`contextindex projects file-limits <project> [--run <run>]` und `GET /api/v1/monitoring/projects/{projectId}/file-limits`
(`…/indexing/runs/{runId}/file-limits`) zeigen dasselbe.
