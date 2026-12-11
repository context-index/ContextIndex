---
title: "Indizierungsprobleme"
description: "Indizierungsläufe, die fehlschlagen, mit Fehlern enden, hängen bleiben, eingereiht bleiben oder Dateien auslassen: wo du die Gründe findest, was die einzelnen Meldungen zu Quellrichtlinie, Git, Dateizugriff, Embeddings und Datenbanken bedeuten und was du tun kannst."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Ein Indizierungslauf liest die Quellordner eines Projekts, analysiert die geänderten Dateien, verknüpft die Beziehungen und berechnet die Embeddings. Diese
Seite erklärt, wie du herausfindest, warum ein Lauf nicht das erwartete Ergebnis geliefert hat, und was die einzelnen Meldungen bedeuten.

## Wo du nachsehen kannst {#where-to-look}

| Ort | Was dort angezeigt wird |
|---|---|
| **Überwachung → Indizierungsjobs** | <span class="ci-ui" data-key="IndexingNow">Aktuelle Indizierung</span> (Live-Fortschritt: Dateien, Embeddings, Fehler), <span class="ci-ui" data-key="ProjectStatus">Projektstatus</span>, <span class="ci-ui" data-key="RunHistory">Warteschlange und Laufhistorie</span> (<span class="ci-ui" data-key="RunHistoryHint">Klicke auf einen Lauf, um seine Diagnosen anzuzeigen.</span>) und <span class="ci-ui" data-key="DiagnosticsTitle">Indizierungsdiagnosen</span>. |
| Die Projektseite | <span class="ci-ui" data-key="RecentRuns">Letzte Läufe</span>, <span class="ci-ui" data-key="IndexNow">Jetzt indizieren</span>, <span class="ci-ui" data-key="FullRebuild">Neuaufbau</span>, Warnungen zu den Ordnern. |
| Die Übersicht | Hinweise wie <span class="ci-ui">Letzter Indizierungslauf fehlgeschlagen · …</span>, <span class="ci-ui">… Dateien fehlgeschlagen · …</span>, <span class="ci-ui">… wurde noch nicht indiziert</span>, <span class="ci-ui">… Chunks warten auf Embeddings</span>, mit <span class="ci-ui" data-key="OpenJobAndRetry">Job öffnen und erneut versuchen</span>. |
| Benachrichtigungen | <span class="ci-ui">Indizierung von … fehlgeschlagen</span>, <span class="ci-ui">… fehlgeschlagen</span>, <span class="ci-ui">Index von … ist veraltet</span>, <span class="ci-ui">Embedding-Modell „…“ nicht verfügbar</span>. |
| Das Serverprotokoll | Probleme mit der Dateiüberwachung, Verfügbarkeit von Git und alles Weitere, das keinem einzelnen Lauf zugeordnet ist. |

:::tip[Info-Diagnosen sind standardmässig ausgeblendet]

Die Diagnoseliste beginnt mit <span class="ci-ui" data-key="MinimumSeverity">Mindestschweregrad</span> = Warnung. Übersprungene Dateien (binär, generiert) sind *Info*-Diagnosen:
Wähle einen Lauf in der Historie aus (die Liste wechselt dann zu Info), oder setze den Mindestschweregrad auf
<span class="ci-ui" data-key="SeverityInfo">Info</span>.

:::

## Laufstatus {#run-statuses}

| Status | Bedeutung | Was du tun kannst |
|---|---|---|
| <span class="ci-ui" data-key="JobQueued">Eingereiht</span> | Wartet: Ein anderer Lauf desselben Projekts läuft, zu viele Läufe laufen gleichzeitig, oder ein anderer Prozess indiziert das Projekt. | Warte. Siehe [Bleibt eingereiht](#stays-queued). |
| <span class="ci-ui" data-key="DeletionRunning">Läuft</span> | In Bearbeitung; die Phase zeigt, wo: <span class="ci-ui" data-key="Phase_scanning">Durchsuchen</span>, <span class="ci-ui" data-key="Phase_indexing">Dateien indizieren</span>, <span class="ci-ui" data-key="Phase_analyzing-corpus">Code analysieren</span>, <span class="ci-ui" data-key="PhaseLinkMs">Verknüpfen</span>, <span class="ci-ui" data-key="LuEmbedding">Berechnet Vektoren</span>. | – |
| <span class="ci-ui" data-key="RunStatus_Succeeded">Erfolgreich</span> | Alles gelesen; Warnungen sind möglich. | – |
| <span class="ci-ui" data-key="RunStatus_CompletedWithErrors">Mit Fehlern abgeschlossen</span> | Das Projekt ist durchsuchbar, aber bei mindestens einer Datei oder einem Ordner ist ein Fehler aufgetreten. Auch ein Ordner, den die Quellrichtlinie ablehnt oder der auf dem Datenträger fehlt, führt zu diesem Status, oft mit *0 failed* Dateien. | Öffne die Diagnosen des Laufs; Dateien mit Fehlern werden beim nächsten Lauf erneut versucht. |
| <span class="ci-ui" data-key="AccelerationState_failed">Fehlgeschlagen</span> | Der Lauf wurde mit einem Fehler beendet (angezeigt als Fehler des Laufs und als Diagnose der Stufe *run*). | Lies den Fehler; behebe ihn; <span class="ci-ui" data-key="IndexNow">Jetzt indizieren</span>. |
| <span class="ci-ui" data-key="CloudDownloadStatus_cancelled">Abgebrochen</span> | Von einem Benutzer abgebrochen (*Cancelled.* oder *Cancelled before start.* bei einem eingereihten Lauf) oder weil das Projekt gelöscht wurde. | – |
| <span class="ci-ui" data-key="ChatStatusInterrupted">Unterbrochen</span> | ContextIndex wurde während des Laufs beendet (*Interrupted by an application restart.*). | Nichts: Der nächste Lauf setzt die Indizierung inkrementell fort; mit <span class="ci-ui" data-key="IndexOnStartup">Beim Start indizieren</span> startet er von selbst. |

Die Zusammenfassung eines Laufs lautet zum Beispiel `12 added, 3 changed, 0 renamed, 1 deleted, 5,402 unchanged, 0 failed; 17 unresolved
relations; 340 chunks embedded` (mit `, … pending`, wenn noch Embeddings fehlen).

## Ordner, die nicht indiziert werden {#folders-that-are-not-indexed}

### Die Quellrichtlinie {#the-source-policy}

Jeder Lauf prüft jeden Ordner anhand der Quellrichtlinie des Servers. Ein Ordner, der dagegen verstösst, wird übersprungen, sein bestehender Index bleibt erhalten, und
der Lauf meldet einen Fehler:

`Folder '<name>' is not indexed: <reason>`

| Grund | Ursache | Lösung |
|---|---|---|
| *the folder overlaps the ContextIndex data directory, which is never indexed.* | Der Ordner ist das Datenverzeichnis, liegt darin oder ist ihm übergeordnet. | Wähle einen Ordner ausserhalb des Datenverzeichnisses. |
| *the folder overlaps a protected location of the ContextIndex installation, which is never indexed.* | Der Programmordner, eine Datenbank ausserhalb des Datenverzeichnisses, Backups oder Zertifikate. | Wähle einen anderen Ordner. |
| *central deployments index only folders under ContextIndex:AllowedSourceRoots, and no roots are configured.* | Central-Modus ohne konfigurierte Quell-Stammordner. | Ein Administrator konfiguriert `ContextIndex:AllowedSourceRoots` und startet den Server neu. |
| *the folder is not inside an allowed source root (ContextIndex:AllowedSourceRoots).* | Der Ordner liegt ausserhalb aller konfigurierten Quell-Stammordner. | Füge einen Quell-Stammordner hinzu (zum Beispiel `ContextIndex__AllowedSourceRoots__1=/srv/docs`) und starte neu, oder verschiebe den Ordner. |
| *the folder is a link whose target is outside the allowed source roots (ContextIndex:AllowedSourceRoots).* | Ein symbolischer Link oder eine Junction verweist auf ein Ziel ausserhalb der Quell-Stammordner. | Registriere das Ziel innerhalb eines Quell-Stammordners, oder füge das Ziel als Quell-Stammordner hinzu. |
| *network (UNC) paths are only accepted under an explicitly allowed UNC root (ContextIndex:AllowedSourceRoots).* | `\\server\share\…` ohne passenden Quell-Stammordner. | Füge die Netzwerkfreigabe als Quell-Stammordner hinzu (`ContextIndex__AllowedSourceRoots__2=\\fileserver\docs`). |
| *the folder is not on a local fixed drive and no source roots (ContextIndex:AllowedSourceRoots) are configured.* | Windows, Local-Modus: ein Netzlaufwerk, ein optisches oder ein unbekanntes Laufwerk. | Füge das Laufwerk oder den Ordner als Quell-Stammordner hinzu, oder kopiere die Quellen auf ein lokales Laufwerk. |
| *the remote host is not allowed (ContextIndex:Git:AllowedRemoteHosts).* | Ein Remote-Spiegel auf einem Host, der nicht aufgeführt ist. | Füge den Host zu `ContextIndex:Git:AllowedRemoteHosts` hinzu. |
| *device paths (\\?\…, \\.\…) are not accepted. …* | Ein Windows-Gerätepfad. | Gib einen Laufwerkspfad (`C:\…`) oder einen UNC-Pfad ein. |
| *the path cannot be resolved by the server: a symbolic link or junction in it is broken or not accessible. …* | Ein defekter Link im Pfad. | Repariere den Link, oder registriere sein Ziel direkt. |

Die Quell-Stammordner werden beim Start gelesen: Starte nach Änderungen neu. **Administration → Diagnose → Richtlinie für Quellordner** listet alle
registrierten Ordner auf, die gegen die Richtlinie verstossen (<span class="ci-ui">… registrierte Ordner verletzen die Quellrichtlinie und werden nicht
indiziert</span>), zusammen mit dem Konfigurationseintrag, der sie erlauben würde. Bei Orten, die keine Konfiguration erlauben kann, steht
<span class="ci-ui" data-key="SourcePolicyNotFixable">Die Konfiguration kann diesen Ort nicht erlauben: Ändere den Ordnerpfad oder entferne den Ordner.</span>

### Der Ordner fehlt oder ist nicht lesbar {#the-folder-is-missing-or-unreadable}

| Meldung | Ursache | Lösung |
|---|---|---|
| `No source connector can read folder '<name>'.` | Der Ordner existiert auf dem Server nicht mehr (gelöscht, umbenannt, ein Laufwerk oder eine Netzwerkfreigabe ist nicht eingebunden, ein Docker-Volume ist nicht eingebunden), oder sein Git-Modus benötigt Git, und Git ist nicht installiert. | Stelle den Ordner wieder her oder binde ihn ein, korrigiere seinen Pfad, oder installiere Git. Der bestehende Index des Ordners bleibt erhalten. |
| `Scanning '<name>' failed after <n> attempt(s): <message>` | Das Auflisten des Ordners ist nach den Wiederholungsversuchen fehlgeschlagen (standardmässig 3). | Lies die enthaltene Meldung (unten). |
| `Cannot read directory '<path>': Access to the path '…' is denied.` (Warnung) | Keine Leseberechtigung für einen Unterordner. | Gib dem Konto, unter dem ContextIndex läuft, Lesezugriff. Solange ein Scan unvollständig ist, werden fehlende Dateien **nicht** aus dem Index entfernt: `The scan was incomplete; <n> missing file(s) were kept in the index for safety.` |
| `Could not read file: …` (Fehler, mit der Anzahl der Versuche) | Eine Datei konnte nicht gelesen werden, zum Beispiel weil ein anderes Programm sie gesperrt hat oder die Berechtigung fehlt. Die vorherige Version der Datei bleibt durchsuchbar. | Korrigiere die Berechtigung; der nächste Lauf versucht es erneut. |
| `The project has no enabled source folders.` | Alle Ordner sind deaktiviert, oder es gibt keine. | Füge einen Ordner hinzu oder aktiviere einen (<span class="ci-ui" data-key="NoFoldersHint">Füge mindestens einen Quellordner hinzu, um dieses Projekt zu indizieren.</span>). |

Beim Speichern eines Ordners wird der Pfad geprüft: <span class="ci-msg" data-key="SourcePathDoesNotExist">Der Ordner existiert nicht oder ist für den Server nicht zugänglich.</span>
Denk daran, dass der Pfad **auf dem Server** liegt (in Docker: der Pfad im Container, `/sources/...`). ContextIndex durchsucht den Ordner nicht
vor dem Speichern: <span class="ci-ui" data-key="NoDryRunHint">ContextIndex durchsucht die Ordner nicht vor dem Speichern: Dateianzahlen, übersprungene Dateien und Fehler meldet
der erste Indizierungslauf.</span>

### Git {#git}

| Meldung | Ursache | Lösung |
|---|---|---|
| `Git is not installed or not on PATH.` oder im Protokoll `Git is not available; Git-aware indexing falls back to file-system enumeration.` | Git fehlt. Ordner mit einem Arbeitsverzeichnis werden als gewöhnliche Ordner gelesen; Ordner mit einer Git-Referenz oder einem Remote-Spiegel können nicht gelesen werden. | Installiere Git und füge es dem `PATH` des Kontos hinzu, unter dem ContextIndex läuft (auch bei Diensten und Launch Agents). |
| Keine Angaben zu Branch, Commit oder nicht committeten Änderungen für ein Repository | Git lehnt das Repository ab, weil es einem anderen Benutzer gehört (*dubious ownership*); der Ordner wird als gewöhnliche Dateien gelesen. | Führe ContextIndex als Eigentümer aus, oder setze für vertrauenswürdige Repositorys `CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true`. |
| `Git ref '<ref>' was not found: …` | Der Branch, Tag oder Commit existiert nicht (oder Git hat das Repository abgelehnt, siehe oben). | Korrigiere die Referenz; rufe sie mit Git im Repository ab. |
| `'<path>' is no longer a Git working tree.` | Der Ordner `.git` wurde entfernt oder verschoben. | Repariere das Repository, oder setze den Git-Modus auf <span class="ci-ui" data-key="GitModeNone">Nur Dateisystem</span>. |
| `Cloning the remote mirror failed: …` | Falsche URL, kein Netzwerk oder fehlgeschlagene Authentifizierung. ContextIndex fragt nie nach Zugangsdaten (keine Eingabeaufforderungen, kein SSH-Agent). | Verwende eine URL ohne eingebettete Zugangsdaten, konfiguriere einen SSH-Schlüssel mit `ContextIndex:Git:SshCommand` (zum Beispiel `ssh -i /keys/deploy -o IdentitiesOnly=yes -o BatchMode=yes`), und erlaube den Host. |
| `Fetching the remote mirror failed; indexing the last fetched state: …` (Warnung) | Das Remote-Repository war diesmal nicht erreichbar. | Der zuletzt abgerufene Stand wird indiziert; behebe das Netzwerkproblem oder korrigiere die Zugangsdaten. |
| `git … exceeded <n> s.` | Git hat länger als 5 Minuten (Auflisten) oder 30 Minuten (Klonen oder Abrufen) benötigt. | Prüfe das Repository und das Netzwerk; bei sehr grossen Repositorys kann ein erster manueller Klonvorgang nötig sein. |
| `Skipped: the project mixes worktrees or branches of one Git repository, which this server blocks.` | Zwei Ordner sind unterschiedliche Worktrees oder Branches desselben Repositorys, und die Einstellung <span class="ci-ui" data-key="WorktreeMixingPolicy">Worktrees/Branches eines Repositorys in einem Projekt mischen</span> blockiert dies (Standard im Central-Modus). | Lege jeden Worktree in einem eigenen Projekt ab, indiziere den anderen Branch als Momentaufnahme (Git-Modus <span class="ci-ui" data-key="GitModeRef">Branch / Tag / Commit</span>), oder deaktiviere einen Ordner. |

## Dateien, die im Index fehlen {#files-that-are-missing-from-the-index}

Die meisten Ausschlüsse sind beabsichtigt und erfolgen ohne Meldung. Prüfe sie in dieser Reihenfolge:

| Grund | Details | Was du ändern kannst |
|---|---|---|
| Die Dateiendung ist nicht eingeschlossen | Dokumentationsordner: `.md .markdown .txt .html .htm .mmd .mermaid .svg` und `.sql`. Codeordner: die Code- und Konfigurationsendungen der unterstützten Sprachen sowie `.md .markdown .txt`. `.xml`, `.pdf`, `.docx`, `.rst` und `.adoc` sind standardmässig nicht eingeschlossen. Die ordnereigene Liste <span class="ci-ui" data-key="IncludeExtensions">Einzuschliessende Endungen</span> ersetzt die Standardwerte vollständig. | Administration → Einstellungen: <span class="ci-ui" data-key="DocumentationExtensions">Dateiendungen für Dokumentation</span>, <span class="ci-ui" data-key="CodeExtensions">Dateiendungen für Code</span>; oder die Liste des Ordners; oder die Ordnerart <span class="ci-ui" data-key="KindMixed">Gemischt</span>. |
| Ein Ausschlussmuster trifft zu | Die <span class="ci-ui" data-key="GlobalExcludePatterns">Globale Ausschlussmuster</span> schliessen `.git/ .vs/ .idea/ .vscode/ bin/ obj/ node_modules/ build/ dist/ out/ target/ coverage/ vendor/ .venv/ __pycache__/` und weitere aus, ausserdem generierte Dateien und Lock-Dateien (`*.min.js`, `*.g.cs`, `*.Designer.cs`, `*.lock`, `package-lock.json`, `go.sum`, …). | Entferne das Muster unter Einstellungen, oder prüfe die <span class="ci-ui" data-key="ExcludePatterns">Ausschlussmuster</span> des Ordners. |
| `.gitignore` | Mit <span class="ci-ui" data-key="RespectGitIgnore">.gitignore beachten</span> (standardmässig aktiviert) werden von Git ignorierte Dateien nicht indiziert. Von Git verfolgte Dateien werden auch dann indiziert, wenn sie auf `.gitignore` zutreffen. | Schalte die Einstellung für den Ordner aus, wenn du ignorierte Dateien benötigst. |
| Zu gross | Dateien, die grösser als die geltende <span class="ci-ui" data-key="MaxFileSizeKb">Maximale Dateigrösse (KB)</span> sind (die des Ordners, sonst die des Projekts, sonst der Serverstandard von 256 MB; höchstens 4 GB), werden übersprungen und gemeldet: eine Warndiagnose *Skipped: … is larger than the maximum file size of …* und ein Eintrag unter <span class="ci-ui" data-key="FileLimitsTitle">Übersprungene und begrenzte Dateien</span> auf der Seite des Laufs und auf dem Qualitäts-Tab des Projekts. Eine Datei, die über das Limit hinauswächst, wird beim nächsten Lauf aus dem Index entfernt. | <span class="ci-ui">Auf … erhöhen</span> neben dem Ordner (ein Klick, protokolliert) oder die Limits auf der Projektseite und unter Einstellungen. Siehe [Grosse Dateien](../user-guide/large-files.md). |
| Eine Datei mit Geheimnissen | `.env` und `.env.*` (ausser Vorlagen wie `.env.example`), Schlüssel und Zertifikate (`.pem`, `.key`, `.pfx`, `.p12`, …), Dateien mit Zugangsdaten (`credentials.json`, `.npmrc`, `.pypirc`, `nuget.config`, `kubeconfig`, …), alles unter `.ssh/ .gnupg/ .aws/ .azure/ .kube/ .m2/` sowie Konfigurationsdateien mit *secret* im Namen werden **nie** indiziert. | Absichtlich nicht konfigurierbar. |
| Binär oder generiert | *Skipped binary file.* (ein NUL-Byte oder viele Steuerzeichen am Anfang) und *Skipped generated file.* (Markierungen wie `<auto-generated`, `@generated`, `Code generated by`, `DO NOT EDIT`) sind Info-Diagnosen und werden mit ihrem Grund unter <span class="ci-ui" data-key="FileLimitsTitle">Übersprungene und begrenzte Dateien</span> aufgelistet. Der Typ wird am Inhalt erkannt, nie an der Grösse. | Nicht konfigurierbar. |
| Ein symbolischer Link | Links und Analysepunkte innerhalb eines Ordners werden nicht verfolgt. Git-Submodule werden übersprungen. | Registriere das Linkziel oder das Submodul als eigenen Ordner. |
| Noch nicht indiziert | Der Zeitplan ist <span class="ci-ui" data-key="IndexingModeManual">Manuell</span>, oder das nächste Intervall ist noch nicht erreicht. | <span class="ci-ui" data-key="IndexNow">Jetzt indizieren</span>. |

Textdateien, die kein gültiges UTF-8 enthalten, werden als Windows-1252 gelesen und mit dem Grund *Codierung* aufgelistet. Zu viele oder ungültige Muster werden als
`Invalid pattern '<pattern>': <reason>` gemeldet.

## Die semantische Suche findet nichts Neues {#semantic-search-finds-nothing-new}

Embeddings werden berechnet, nachdem die Dateien indiziert wurden. Probleme dabei lassen den Lauf nie fehlschlagen; die Stichwortsuche funktioniert, und die Chunks bleiben
*ausstehend*:

| Meldung (Diagnose oder Benachrichtigung) | Ursache | Lösung |
|---|---|---|
| `Semantic search is disabled for this project (no embedding profile).` | Das Projekt hat kein Embedding-Profil. | Wähle ein Profil für das Projekt. |
| `Embedding model unavailable: Model files for '<model>' are not installed. …` | Das Modell wurde nie heruntergeladen oder wurde gelöscht. | Lade es unter KI → Modelle & Embeddings herunter, oder mit `contextindex models download <model>`. Die Projekte werden nach dem Herunterladen automatisch erneut indiziert. |
| `Embedding failed: …` | Bei der Verarbeitung eines Stapels durch das Modell ist ein Fehler aufgetreten (zum Beispiel wegen unzureichenden Arbeitsspeichers). | Lies die Meldung; reduziere die sonstige Last; indiziere erneut. |
| `<endpoint> is not reachable or the model '<model>' is not available: …` | Ein externer Embedding-Server (Ollama oder OpenAI-kompatibel) ist ausgefallen. | Starte ihn, oder ändere das Profil. |
| <span class="ci-ui">Embedding-Modell „…“ nicht verfügbar</span>: *Die semantische Suche weicht auf die Stichwortsuche aus, und neue Chunks erhalten keine Embeddings.* | Dasselbe als Benachrichtigung. | Wie oben. |

Ein Wechsel des Modells oder Profils eines Projekts bettet das gesamte Projekt bei seinem nächsten Lauf neu ein (<span class="ci-ui" data-key="EmbeddingProfileHint">Ein Modellwechsel bettet das
Projekt beim nächsten Indizierungslauf neu ein.</span>); Vektoren verschiedener Modelle werden nie vermischt.

## Bleibt eingereiht {#stays-queued}

| Ursache | Woran du sie erkennst | Lösung |
|---|---|---|
| Ein anderer Prozess indiziert das Projekt | Die CLI (`contextindex index`) oder ein anderer Webhost mit demselben Datenverzeichnis hält die Sperre des Projekts. Der Lauf wartet und versucht es alle 15 s erneut (Protokoll: `Project … is being indexed by another process; run … waits`). | Warte auf den anderen Prozess, oder beende ihn. |
| Zu viele gleichzeitige Läufe | Nur eine begrenzte Anzahl von Projekten wird parallel indiziert (`ContextIndex:Monitoring:Budgets:MaxConcurrentIndexingRuns`). | Warte, oder erhöhe das Limit. |
| Der Ordner `locks` ist nicht beschreibbar | Der Lauf wartet endlos, als würde ein anderer Prozess die Sperre halten. | Gib dem Konto Schreibzugriff auf `<data>/locks`. |

Die Sperre ist eine Datei pro Projekt in `<data>/locks`. Das Betriebssystem gibt sie frei, wenn ein Prozess endet. Ein abgestürzter Prozess
hinterlässt daher nie eine verwaiste Sperre.

## Ein Lauf dauert sehr lange oder scheint zu hängen {#a-run-takes-very-long-or-seems-to-hang}

Für einen gesamten Lauf gibt es kein Zeitlimit, aber seine Teile sind begrenzt: Ein Analyzer wird nach 60 s pro Datei gestoppt
(`Analyzer '<id>' timed out after 60 s.`) und nach 25 aufeinanderfolgenden Fehlern für den Lauf pausiert
(`Analyzer '<id>' is disabled for this run after repeated failures.`, angezeigt als <span class="ci-ui" data-key="CircuitOpen">Pausiert (wiederholte Fehler)</span>);
Git-Befehle werden nach 5 oder 30 Minuten gestoppt.

- **Der erste Lauf eines grossen Repositorys** dauert Minuten (gemessen: etwa 3 Minuten für 5,500 Dateien ohne Embeddings), zuzüglich der Zeit für die
  Embeddings. Spätere Läufe lesen nur Änderungen.
- **Das CPU-Limit**: Die Indizierung verwendet höchstens das <span class="ci-ui" data-key="IndexingMaxCpuPercent">CPU-Limit für die Indizierung</span> (standardmässig 50 % der Prozessor-Threads,
  Administration → Einstellungen). Erhöhe es für eine schnellere Indizierung auf einem Rechner, an dem du nicht arbeitest.
- **Grosse C#-Solutions**: Sehr umfangreicher C#-Code wird nur syntaktisch analysiert (`C# corpus too large for semantic analysis …`), was schneller ist.
- **Brich einen Lauf ab**, indem du in der Laufhistorie <span class="ci-ui" data-key="CancelRun">Lauf abbrechen</span> wählst; er stoppt bei der nächsten Datei.

## Beziehungen zu einem verknüpften Projekt fehlen {#linked-project-relations}

Ein Analyzer-Plugin kann Beziehungen in ein verknüpftes Projekt erzeugen. Gelingt das nicht, nennt die Diagnose des Laufs den Grund
([verworfene Beziehungen](../developer-guide/analyzers#dropped-relations)):

| Diagnose | Ursache | Lösung |
|---|---|---|
| <span class="ci-msg" data-key="Svc_RelationTargetProjectRejected">Die Beziehung wurde übersprungen, weil die Zielprojekt-ID „…“ ungültig ist oder das Zielprojekt nicht direkt mit dem Quellprojekt verknüpft ist.</span> | Der Analyzer hat ein Projekt genannt, das nicht mit diesem verknüpft ist. | Verknüpfe das Projekt, oder korrigiere den Analyzer. |
| <span class="ci-msg" data-key="Svc_RelationsDroppedTargetMissing">… Beziehung(en) wurden verworfen: Der Zielschlüssel existiert im verknüpften Projekt nicht.</span> <span class="ci-msg" data-key="Svc_RelationsDroppedTargetMissingBy">… Beziehung(en) von „…“ wurden verworfen: Der Zielschlüssel existiert im verknüpften Projekt nicht.</span> | Das verknüpfte Projekt hat den Schlüssel nicht oder ist noch nicht indexiert. | Indexiere das verknüpfte Projekt und danach dieses erneut. |

## Datenbanken {#databases}

| Meldung | Ursache | Lösung |
|---|---|---|
| `SqliteException: SQLite Error 13: 'database or disk is full'.` | Das Laufwerk des Datenverzeichnisses ist voll. | Gib Speicherplatz frei (alte Backups in `<data>/backups` werden nie automatisch gelöscht). |
| `SQLite Error 5: 'database is locked'.` | Ein anderes Programm hält die Datenbankdatei gesperrt (Backup-Tool, Virenscanner, Synchronisationsclient). | Schliesse das Datenverzeichnis von solchen Programmen aus. |
| `The PostgreSQL knowledge database of project '<id>' is unavailable. It was not replaced by another database; check the database server and the connection profile.` | Der PostgreSQL-Server ist nicht erreichbar, oder die gespeicherte Verbindung ist falsch. | [PostgreSQL-Verbindungsprüfungen schlagen fehl](./postgresql-connection). |
| `The PostgreSQL database of project '<id>' cannot be opened: no PostgreSQL connection profile is configured.` | Die Verbindung unter Datenbankverbindungen wurde entfernt. | Speichere sie erneut. |
| `Too many PostgreSQL project databases are in use at the same time; try again shortly (ContextIndex:Storage:PostgresMaxOpenDatabases).` | Alle Datenbankplätze waren eine Minute lang belegt. | Versuche es erneut; erhöhe das Limit innerhalb des [Verbindungsbudgets](../installation/postgresql#the-connection-budget). |
| `The knowledge database <db> has schema version <n>, written by a newer ContextIndex version; …` | Die Projektdatenbank wurde von einer neueren Version aktualisiert. | Verwende wieder die neuere Version, oder stelle das Backup wieder her. |
| `… needs an upgrade to version <n>. This process does not upgrade databases: start the web host or run 'contextindex migrate'.` | Die CLI hat eine alte Projektdatenbank gefunden. | Starte den Webhost einmal, oder führe `contextindex migrate` aus. |

## Die CLI: `contextindex index` {#the-cli-contextindex-index}

| Ausgabe | Exitcode | Bedeutung |
|---|---|---|
| `Indexing <id>...` dann `<id>: Succeeded — …` | 0 | Fertig (`CompletedWithErrors` endet ebenfalls mit 0). |
| `<id>: the project is being indexed by another process (e.g. the ContextIndex web host); try again later.` | 1 | Der Webhost indiziert das Projekt gerade; die anderen Projekte werden weiterbearbeitet. |
| `<id>: Failed — …` oder `Cancelled` | 1 | Siehe die Meldung. |
| `error: No projects to index. Create one with 'contextindex projects add'.` | 2 | Kein (aktiviertes) Projekt in diesem Datenverzeichnis: Prüfe `--data` / `ContextIndex__DataDirectory`. |
| `error: …` | 2 | Ein Konfigurations- oder Datenbankfehler, zum Beispiel ein altes Schema (führe `contextindex migrate` aus). |

Läufe der CLI erscheinen in der Laufhistorie der Weboberfläche, jedoch ohne Live-Fortschritt. Wenn der Webhost startet, während ein CLI-Lauf
noch läuft, markiert er diesen Lauf als Unterbrochen.

## Der Überwachungsmodus reagiert nicht {#watch-mode-does-not-react}

- Nur Ordner mit dem Git-Modus Automatisch, Arbeitsverzeichnis oder Nur Dateisystem werden überwacht; **Git-Referenzen und Remote-Spiegel werden nie überwacht**
  (sie folgen dem Intervall).
- Änderungen unter `.git/` und Dateien mit nicht eingeschlossenen Endungen werden ignoriert.
- Ein Ordner, der nicht überwacht werden kann, wird auf der Projektseite angezeigt und löst eine Benachrichtigung aus, siehe [unten](#watch-failed).
- Netzlaufwerke und Docker-Bind-Mounts unter Windows und macOS liefern möglicherweise keine Änderungsereignisse. Verwende dort den Modus Intervall.

### Die Überwachung auf Änderungen ist fehlgeschlagen {#watch-failed}

Wenn ein Ordner eines Projekts im Überwachungsmodus nicht überwacht werden kann oder seine Überwachung mit einem Fehler stoppt, bleibt dies nicht mehr unbemerkt (frühere
Versionen schrieben dies nur ins Protokoll, und Änderungen wurden ohne weiteren Hinweis nicht mehr indiziert):

- Die **Projektseite** zeigt die Warnung <span class="ci-ui" data-key="WatchProblemTitle">Änderungen werden nicht überwacht.</span> mit dem Grund, zum Beispiel
  <span class="ci-msg">Der Ordner '…' kann nicht auf Änderungen überwacht werden: Das Limit des Betriebssystems für Dateiüberwachungen ist erreicht (Linux:
  fs.inotify.max_user_watches und fs.inotify.max_user_instances erhöhen). Bis er überwacht wird, werden Änderungen durch manuelle Läufe indiziert.</span>, oder
  <span class="ci-msg">Der Ordner '…' kann nicht auf Änderungen überwacht werden: …</span> und <span class="ci-msg">Die Überwachung des Ordners '…' auf
  Änderungen wurde beendet: …</span> mit dem Fehler des Betriebssystems.
- Die **Benachrichtigung** <span class="ci-ui">Überwachung von … auf Änderungen fehlgeschlagen</span> (Typ `indexing.watch_failed`, Warnung, an die Benutzer mit Lesezugriff auf
  das Projekt): <span class="ci-ui">… Das Projekt ist im Überwachungsmodus: Starte die Indizierung von Hand, um Änderungen zu übernehmen, bis die Überwachung wieder
  funktioniert.</span> Die Benachrichtigung wird automatisch erledigt, sobald der Ordner wieder überwacht wird.
- Eine gestoppte Überwachung wird beim nächsten Scheduler-Zyklus erneut eingerichtet, sodass sich ein vorübergehendes Problem von selbst erledigt.

Starte bis dahin Läufe von Hand (<span class="ci-ui" data-key="IndexNow">Jetzt indizieren</span>), oder wechsle das Projekt in den Modus *Intervall*. Unter **Linux** ist bei
grossen Repositorys meist das inotify-Limit des Kernels die Ursache: Jeder überwachte Ordner benötigt eine Überwachung und jeder überwachende Prozess eine
Instanz. Prüfe und erhöhe die Limits (als root):

```bash
sysctl fs.inotify.max_user_watches fs.inotify.max_user_instances      # the current values
sudo sysctl -w fs.inotify.max_user_watches=524288 fs.inotify.max_user_instances=512
printf 'fs.inotify.max_user_watches=524288\nfs.inotify.max_user_instances=512\n' | sudo tee /etc/sysctl.d/90-contextindex.conf
```

Die Limits gelten pro Benutzer. Der Dienstbenutzer und andere Programme desselben Benutzers (IDEs, Tools zur Dateisynchronisation) teilen sie sich daher. In einem Container
gelten die Limits des Hosts.

## Ein veralteter Index {#a-stale-index}

<span class="ci-ui">Index von … ist veraltet</span>: Seit mehr als 72 Stunden (konfigurierbar) gab es keinen erfolgreichen Lauf für ein Projekt, dessen Modus nicht
Manuell ist. Das Banner <span class="ci-ui">… ist möglicherweise veraltet</span> bedeutet, dass sich die Quellen nach der letzten erfolgreichen Indizierung geändert haben. Suche den
Grund in den letzten Läufen des Projekts.

## Verwandte Seiten {#related-pages}

- [Indizierungsjobs](../user-guide/indexing-jobs)
- [Projekte](../user-guide/projects)
- [Einstellungen](../administration/settings)
- [Die GPU wird nicht verwendet](./gpu-not-used), [PostgreSQL-Verbindungsprüfungen schlagen fehl](./postgresql-connection)
