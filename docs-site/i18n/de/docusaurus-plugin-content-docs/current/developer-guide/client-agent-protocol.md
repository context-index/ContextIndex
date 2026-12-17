---
title: "Sync-Protokoll des Client-Agents"
description: "Wie der Client-Agent Ordner in den Inhaltsspeicher des jeweiligen Benutzers synchronisiert: Sitzungen, Manifeste, fehlende Inhalte, Packs, fortsetzbare Uploads, Commit, Übernahme durch ein anderes Gerät, Kontingente und Lastdrosselung, Bereinigung."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Der Client-Agent synchronisiert Ordner von den Computern der Mitarbeitenden in ihr jeweiliges persönliches Projekt. Der Server legt die Dateien in
einem **Inhaltsspeicher** ab: ein Bereich pro Benutzer, in dem jede Datei genau einmal unter ihrem SHA-256-Hash gespeichert wird. Jeder Commit
eines Ordners schreibt eine neue **Generation** seines Manifests (der Liste der Pfade mit ihren Hashes). Die Indizierung liest die
festgeschriebene Generation, nie die Festplatte des Agents.

Das Protokoll liegt unter `/api/agent/v1` (Konstanten in `ClientAgentProtocol`, Records in `ContextIndex.Core.ClientAgents`). Es ist nur für
Aufrufer erreichbar, die sich als Gerät authentifizieren: mit dem Gerätetoken eines registrierten, nicht widerrufenen Geräts, dessen Besitzer
den Client-Agent verwenden darf. Andere Anmeldeinformationen (Anmeldesitzungen, API-Schlüssel, OAuth-Tokens) werden abgelehnt. Die Endpunkte
gehören nicht zum öffentlichen OpenAPI-Dokument.

## Eine Synchronisierung Schritt für Schritt {#one-sync}

| Schritt | Anfrage | Was der Server tut |
|---|---|---|
| 1. Sitzung öffnen | `POST /sources/{sourceId}/sessions` mit der Basisgeneration und dem Modus (`full` oder `delta`) | Prüft die Richtlinie, das Gerät und den Ordner; lehnt eine zweite offene Sitzung desselben Ordners (`409 session-open`) und eine veraltete Basisgeneration (`409 generation-conflict`) ab. Eine Sitzung gilt 24 Stunden und wird durch jede Anfrage verlängert. |
| 2. Manifest senden | `PUT /sessions/{id}/manifest` (vollständig) oder `PUT /sessions/{id}/changes` (Änderungen): Brotli-komprimiertes NDJSON | Prüft jeden Eintrag (Pfadregeln, Hash, Grössenlimit, Ausschlüsse wie Geheimnisse, Duplikate, Konflikte bei Gross- und Kleinschreibung oder Unicode, Dateilimit) und antwortet mit den abgelehnten Einträgen und den Hashes, die im Bereich des Besitzers fehlen. |
| 3. Fehlende Inhalte seitenweise abrufen | `GET /sessions/{id}/missing?page=<cursor>` | 10.000 Hashes pro Seite; auf der letzten Seite ist `nextPage` null. |
| 4. Hochladen | `POST /blobs/packs` (kleine Dateien) oder ein fortsetzbarer Upload (grosse Dateien) | Prüft jeden Hash gegen den Inhalt, bevor er ihn speichert; Inhalte, die nicht passen, werden als `invalid` gemeldet und nie gespeichert. |
| 5. Commit | `POST /sessions/{id}/commit` | Lehnt ab, solange Inhalte fehlen (`409 missing-blobs` mit der Liste), schreibt die neue Generation und löst `ClientSourceCommitted` aus, das die Indizierung startet. |

Ein Änderungsmanifest enthält Zeilen vom Typ `upsert`, `delete` und `rename` relativ zur Basisgeneration; ein vollständiges Manifest ersetzt
sie. Geprüft werden nur Hashes, auf die die Basisgeneration nicht verweist, daher wird eine unveränderte Datei nie erneut übertragen.
`DELETE /sessions/{id}` bricht eine Sitzung ab.

### Git-bewusste Synchronisierung {#git-aware}

Ein Ordner, der eine Git-Arbeitskopie mit einem Remote ist, hängt `gitBase=<commit>` (bis zu dreimal: HEAD, der Upstream seines Branches,
`origin/HEAD`) an `PUT …/manifest` und `PUT …/changes` an. Hat ein Firmenprojekt einen Remote-Mirror-Ordner desselben Repositorys (Remotes
ohne Schema, Anmeldedaten und `.git` verglichen), den der Eigentümer des Ordners lesen darf, wählt der Server den ersten dieser Commits auf
dem indizierten Branch dieses Ordners, sonst die Spitze des Branches, und nimmt jeden fehlenden Inhalt, dessen Pfad dieser Ordner indiziert
und dessen Inhalt in diesem Commit den gemeldeten Hash hat (auch mit CRLF-Zeilenenden), aus seinem Bare-Mirror. `seeded` in der Antwort
zählt sie: Sie stehen nicht in `missing`, zählen wie hochgeladener Inhalt zum Kontingent, und der Audit-Eintrag des Commits nennt sie.
Inhalt über 16 MB und alles, wenn auf dem Server kein Git installiert ist, wird wie gewohnt hochgeladen. Die Nutzung wird unter
`agent.sync.git-seeded` gezählt.

### Packs und fortsetzbare Uploads {#packs-and-uploads}

Ein Pack ist ein Brotli-komprimierter Strom von Frames: 32 Bytes Hash, eine 8 Byte lange Längenangabe im Big-Endian-Format und der Inhalt.
Nach der Dekomprimierung ist ein Pack auf 32 MB begrenzt, eine Dekompressionsbombe endet also mit `413 too-large`. Dateien ab 8 MB verwenden
einen fortsetzbaren Upload: `POST /blobs/uploads` mit Hash und Grösse startet ihn (derselbe Hash findet denselben Upload wieder),
`PUT /blobs/uploads/{id}/parts/{n}` sendet Teil `n` (8 MB, ab 0 nummeriert, der letzte Teil kürzer), `GET /blobs/uploads/{id}` listet die
bereits empfangenen Teile auf, und `POST /blobs/uploads/{id}/complete` setzt die Datei zusammen und prüft sie. Nach einer Unterbrechung fragt
der Agent ab, welche Teile vorhanden sind, und sendet den Rest.

## Isolation {#isolation}

Jeder Benutzer hat einen eigenen Bereich, benannt nach einem HMAC der Benutzer-ID mit einem Geheimnis des Speichers (`v1/owner-key`), sodass
weder der Benutzername noch die ID auf der Festplatte erscheinen. Alle Abfragen gehen ausschliesslich in den Bereich des Aufrufers: Ob ein
anderer Benutzer bestimmte Inhalte besitzt, wird nie preisgegeben (kein Hash-Orakel), daher wird dieselbe Datei zweier Benutzer zweimal
hochgeladen und zweimal gespeichert. Eine Sitzung, ein Upload oder ein Ordner eines anderen Benutzers liefert `404`. Leg den Speicher auf ein
verschlüsseltes Volume; er enthält denselben Quellcode wie die Indizes.

## Ein Gerät pro Ordner {#takeover}

Ein Ordner wird jeweils von genau einem Gerät synchronisiert. Ein anderes Gerät desselben Besitzers erhält `409 source-taken-over`, bis es
`POST /sources/{sourceId}/takeover` aufruft: Dann synchronisiert es den Ordner, die offene Sitzung des bisherigen Geräts wird abgebrochen, und
das bisherige Gerät erhält von da an `409 source-taken-over`. Die Übernahme wird als `agent.source-taken-over` auditiert.

## Ordner {#folders}

| Anfrage | Was der Server tut |
|---|---|
| `POST /sources` mit `rootId` (der stabilen ID, die der Agent dem lokalen Ordner gibt), `displayName` und optional `gitRemote`, `projectName` und `existingProjectId` | Erstellt ein persönliches Projekt (zufällige `u-`-ID, eigene Wissensdatenbank: standardmässig SQLite, auch unter PostgreSQL) mit dem Ordner oder fügt den Ordner zu `existingProjectId` hinzu, das ein persönliches Projekt desselben Besitzers sein muss (sonst `404`). Antwortet mit `201` und dem Ordner oder mit `200`, wenn das Gerät diese `rootId` bereits registriert hat (ein gestoppter Ordner wird fortgesetzt). Mehr Ordner, als die Richtlinie erlaubt, ergeben `409 limit`. |
| `GET /sources` | Die synchronisierten Ordner des Besitzers mit ihrem Projekt, ihrem Zustand, ihrer aktuellen Generation und ihrer Art (Code, Dokumente oder gemischt, erkannt beim ersten Commit). |
| `DELETE /sources/{sourceId}` | Das Gerät beendet die Synchronisierung des Ordners; das darf nur das Gerät, das ihn synchronisiert (sonst `409 source-taken-over`). Die Serverkopie **bleibt erhalten** und ist für ihren Besitzer weiterhin durchsuchbar. Mit `?deleteProject=true` werden der Index des Ordners, seine Manifeste und die Inhalte, die nur er genutzt hat, gelöscht, und das ganze persönliche Projekt, wenn dies sein letzter Ordner war. |
| `GET /sources/{sourceId}/status` | Der Sync-Zustand des Ordners und sein letzter Indizierungslauf: `runState` (`queued`, `running`, `succeeded`, `failed`, …), `runFinishedAt`, `filesIndexed` und `diagnosticCount`. |

Der Agent sendet nur den Anzeigenamen des Ordners und ein bereinigtes Git-Remote, nie einen lokalen Pfad. Der Ordner wird als Quellordner
mit dem Git-Modus `ClientSync` und ohne Serverpfad gespeichert; weder das Dashboard noch die API können ihm einen Serverpfad, eine
Verknüpfung oder eine Speicheränderung hinzufügen.

## Indizierung {#indexing}

Ein Commit löst `ClientSourceCommitted` aus. Nach einer Wartezeit (die Sekunden der Richtlinie, standardmässig 60; weitere Commits innerhalb
dieser Zeit starten einen einzigen Lauf) wird das Projekt mit dem Auslöser `ClientSync` in eine eigene **persönliche Spur** des
Indizierungskoordinators eingereiht: Persönliche Läufe nehmen Firmenprojekten nie den Platz weg, gleichzeitig laufen höchstens so viele, wie
die Richtlinie festlegt (standardmässig 1), und jeder ist auf den CPU-Anteil der Richtlinie begrenzt (standardmässig 50 Prozent). Der
Konnektor `client-sync` liest die festgeschriebene Generation aus dem Inhaltsspeicher, nie von der Festplatte des Agents; die Generation
bleibt bis zum Ende des Laufs fixiert, sodass die nächtliche Bereinigung sie nicht entfernt.

Die Indizierung ist inkrementell: Der Inhalts-Hash dient als Änderungsmerkmal, daher wird eine unveränderte Datei übersprungen, eine
geänderte Datei allein neu indiziert, eine umbenannte Datei behält ihre Chunks, und eine aus dem Manifest entfernte Datei verschwindet aus
dem Index. Ein fehlendes Manifest lässt den Lauf fehlschlagen, und der bisherige Index bleibt erhalten. Suche, Dokumente, KI-Chat und MCP
liefern ein persönliches Projekt nur an seinen Besitzer ([Persönliche
Projekte](../administration/users-and-access#personal-projects)).

## Kontingente und Lastdrosselung {#quotas-and-backpressure}

| Antwort | Wann |
|---|---|
| `507 quota-exceeded` | Die fehlenden Inhalte einer Sitzung (oder eines Uploads) würden das Kontingent des Besitzers überschreiten (unkomprimierte Bytes; das Kontingent der Richtlinie, standardmässig 5 GB, oder ein benutzerspezifischer Wert). Die Sitzung wird abgebrochen und der Ordner als `quota-exceeded` markiert, bis wieder eine Synchronisierung hineinpasst. |
| `507 insufficient-storage` | Das Speichern der Inhalte würde weniger als `ContextIndex:ClientAgents:MinimumFreeSpaceMb` freien Platz auf dem Volume des Speichers übrig lassen. |
| `503 server-busy` | Eine neue Sitzung, während das Volume diese Reserve bereits unterschritten hat (mit `Retry-After`). |
| `429 server-busy` | Mehr als `ContextIndex:ClientAgents:MaxConcurrentUploads` gleichzeitige Uploads (mit `Retry-After`). |
| `413 too-large` | Eine Anfrage oder eine Datei über ihrem Limit (die maximale Dateigrösse der Richtlinie, standardmässig 50 MB). |

Jede Ablehnung ist eine Problem-Details-Antwort mit einem `code` (`ClientAgentErrorCodes`) und, wo es hilft, `missing` und `Retry-After`.

## Registrierung im Browser {#browser-connect}

Neben `POST /enroll` mit einem einmaligen Code kann sich ein Agent über den Browser registrieren (nach dem Vorbild des OAuth Device Authorization Grant):

| Schritt | Anfrage | Was der Server tut |
|---|---|---|
| 1. Starten | `POST /connect` (anonym, pro Adresse begrenzt) mit Gerätename, Plattform und Agent-Version | Speichert die Anfrage mit Hashes eines Abfragegeheimnisses (`deviceCode`) und eines kurzen Benutzercodes (`XXXX-XXXX`) und antwortet mit beiden sowie der Bestätigungsseite (`/account/agent/connect?code=…`), dem Ablaufzeitpunkt und dem Abfrageintervall. |
| 2. Bestätigen | Der Benutzer öffnet die Seite in einer angemeldeten Browsersitzung und bestätigt oder lehnt ab | Prüft die Richtlinie, die Berechtigung des Benutzers und die Gerätegrenze; eine Entscheidung pro Anfrage. |
| 3. Abfragen | `POST /connect/poll` mit dem `deviceCode` | `pending`, `slow-down` (zu früh abgefragt: das Intervall wächst um 5 Sekunden), `denied` oder `expired`; nach der Bestätigung erhält die erste Abfrage `approved` mit dem Gerätetoken, einmal, und jede spätere Abfrage `expired`. |

Die Anfrage gilt so lange wie ein Registrierungscode (Minuten der Richtlinie). Das Token wird bei der Auslieferung erstellt und nie in der Anfrage gespeichert.

## Audit und Nutzung {#audit-and-usage}

Jede Sitzung wird mit Summen auditiert, nie mit Pfaden: `agent.sync-started`, `agent.sync-committed` (Generation, Dateien, Bytes, hinzugefügte,
geänderte, gelöschte und umbenannte Dateien, hochgeladene Bytes), `agent.sync-rejected` und `agent.sync-aborted`. Das Hinzufügen und
Entfernen eines Ordners wird als `agent.source-added` und `agent.source-removed` auditiert, nur mit IDs. Die Übertragung der Inhalte
innerhalb einer Sitzung (Manifeste, Packs, Teile) wird nicht einzeln auditiert. Die Nutzung wird unter `agent.sync.full`, `agent.sync.delta`,
`agent.sync.conflict`, `agent.sync.rejected.quota`, `agent.sync.rejected.policy`, `agent.source.taken-over`, `agent.source.added` und
`agent.source.removed` gezählt.

## Bereinigung {#cleanup}

Die nächtliche Wartung lässt Sitzungen ablaufen, die einen Tag lang keine Aktivität hatten (ihr reservierter Platz wird freigegeben), und
bereinigt jeden Bereich: unfertige Staging-Daten und Uploads, die älter als einen Tag sind, Generationen, die älter als die aktuelle sind,
sofern kein Indizierungslauf sie noch liest, und Inhalte, die kein Manifest mehr nutzt, sobald sie älter als 48 Stunden sind. Fehlen das
aktuelle Manifest oder Inhalte, auf die es verweist (zum Beispiel nach dem Wiederherstellen einer älteren Sicherung), wird der Ordner als
`resync-required` markiert, und die nächste vollständige Synchronisierung des Agents lädt hoch, was fehlt. Das Löschen eines persönlichen
Projekts entfernt die Manifeste seiner Ordner und die Inhalte, die nur sie genutzt haben. Die Bereinigung wird als `agent.blobs-collected`
auditiert.
