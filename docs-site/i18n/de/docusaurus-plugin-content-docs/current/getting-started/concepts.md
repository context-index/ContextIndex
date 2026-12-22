---
title: "Konzepte und Glossar"
description: "Projekte, Quellordner, Indizierungsläufe, Chunks, Embeddings, Entitäten, Beziehungen und ihre Sicherheit, Verwaltungs- und Wissensdatenbanken, Local- und Central-Modus, MCP: Was die einzelnen Begriffe in ContextIndex bedeuten."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Diese Seite erklärt die Begriffe, die überall in ContextIndex und in dieser Dokumentation verwendet werden. Lies den ersten Abschnitt einmal durch; nutze das
[Glossar](#glossary), um später einen Begriff nachzuschlagen.

## Das Gesamtbild {#the-big-picture}

```text
Project "orders"
├── Source folder "api"     (code, Git working tree)     ─┐
├── Source folder "docs"    (documentation)               ├─ indexing run ─► knowledge database of "orders"
└── Source folder "db"      (code: SQL)                  ─┘                  ├── documents and chunks
                                                                            ├── embeddings (vectors)
Project link: "orders" depends on "billing"                                 └── entities and relationships

Management database: users, roles, permissions, projects, folders, settings, indexing runs, audit
```

1. Ein **Projekt** fasst zusammengehörige Quellen zusammen, zum Beispiel eine Anwendung mit ihrem Code, ihren Datenbankskripten und ihrer
   Dokumentation.
2. Jedes Projekt hat einen oder mehrere **Quellordner**: Ordner auf dem Server oder Git-Repositorys. Diese werden nur gelesen.
3. Ein **Indizierungslauf** liest die Ordner, zerlegt jede Datei in **Chunks**, berechnet für jeden Chunk ein **Embedding** und extrahiert
   **Entitäten** (Klassen, Tabellen, Endpunkte, …) sowie die **Beziehungen** zwischen ihnen.
4. All dies wird in der eigenen **Wissensdatenbank** des Projekts gespeichert. Benutzer, Einstellungen und die Projektliste befinden sich in der
   **Verwaltungsdatenbank**.
5. Die **Suche**, der **Wissensgraph**, die **Auswirkungsanalyse**, der **KI-Chat** und die **MCP-Tools** lesen die Wissensdatenbanken der
   Projekte, auf die du Lesezugriff hast.

## Projekte und Quellen {#projects-and-sources}

**Projekt.** Die Einheit für Indizierung, Berechtigungen und Suche. Es hat eine ID (Kleinbuchstaben, Ziffern, `-` und `_`; sie kann später nicht geändert
werden), einen Namen, eine Beschreibung, einen Indizierungszeitplan, ein Embedding-Profil und eine Wissensdatenbank. Benutzer erhalten Zugriff pro
Projekt.

**Quellordner.** Ein Ordner, der zu einem Projekt gehört und als **absoluter Pfad aus Sicht des Servers** angegeben wird (auf einem Teamserver ein
Pfad auf dem Server, nicht auf deinem Computer). Jeder Ordner hat einen **Ordnernamen** (eine kurze, in Pfaden verwendete Bezeichnung, zum Beispiel `docs`), eine
**Art** und eigene Dateiregeln:

| Art | Was standardmässig indiziert wird |
|---|---|
| <span class="ci-ui" data-key="Documentation">Dokumentation</span> | Markdown-, Text-, HTML-, Mermaid- und SVG-Dateien sowie SQL-Skripte |
| <span class="ci-ui" data-key="Code">Code</span> | Quellcode und Konfigurationsdateien der unterstützten Sprachen sowie Markdown- und Textdateien und bekannte Dateinamen wie `Dockerfile` oder `Makefile` |
| <span class="ci-ui" data-key="KindMixed">Gemischt</span> | Beides |

Die Dateitypen können pro Ordner (<span class="ci-ui" data-key="IncludeExtensions">Einzuschliessende Endungen</span>, <span class="ci-ui" data-key="ExcludePatterns">Ausschlussmuster</span>,
<span class="ci-ui" data-key="MaxFileSizeKb">Maximale Dateigrösse (KB)</span>, <span class="ci-ui" data-key="RespectGitIgnore">.gitignore beachten</span>) und global unter
Administration → Einstellungen geändert werden. Dateien mit Geheimnissen (`.env`, Schlüssel, Zertifikate, Dateien mit Zugangsdaten) werden nie indiziert. Dateien bis 256 MB werden
standardmässig indiziert (Projekte und Ordner können das auf 4 GB erhöhen); Dateien über 16 MB werden als Stream gelesen, siehe
[Grosse Dateien](../user-guide/large-files.md).

**Git-Modus.** Wie ein Ordner gelesen wird, der ein Git-Repository ist:

| Modus | Bedeutung |
|---|---|
| <span class="ci-ui" data-key="GitModeAuto">Automatisch</span> | Arbeitsverzeichnis über Git, wenn der Ordner ein Repository ist. |
| <span class="ci-ui" data-key="GitModeWorkingTree">Arbeitsverzeichnis</span> | Enthält lokale Änderungen ohne Commit (entsprechend gekennzeichnet). |
| <span class="ci-ui" data-key="GitModeRef">Branch / Tag / Commit</span> | Per Commit gespeicherter Inhalt einer Referenz; das Arbeitsverzeichnis bleibt immer unberührt. |
| <span class="ci-ui" data-key="GitModeRemoteMirror">Remote-Spiegel</span> | Privater Bare-Spiegel eines Remote-Repositorys im Datenverzeichnis. |
| <span class="ci-ui" data-key="GitModeNone">Nur Dateisystem</span> | Einfaches Auflisten der Dateien, auch innerhalb eines Repositorys. |

**Wissensbereich** (<span class="ci-ui" data-key="ScopeLocal">lokal</span> oder <span class="ci-ui" data-key="ScopeApproved">freigegeben</span>): Freigegebene Inhalte bilden das zentrale, geprüfte
Wissen, zum Beispiel der Hauptbranch eines Repositorys. Suchanfragen und MCP-Tools können auf freigegebene Inhalte beschränkt werden.

**Projektverknüpfung.** Eine dokumentierte Abhängigkeit zwischen zwei Projekten (<span class="ci-ui" data-key="LinkDependsOn">Hängt ab von</span>, <span class="ci-ui" data-key="LinkRelated">Verwandt</span>,
<span class="ci-ui" data-key="LinkSharesDatabase">Teilt Datenbank</span>). Verknüpfungen ermöglichen eine projektübergreifende Suche und lösen Referenzen zwischen Anwendungen auf, zum
Beispiel wenn ein Client ein Backend aufruft.

**Teilprojekt.** Ein Projekt, das in einem Build-Manifest innerhalb eines Quellordners gefunden wird: ein .NET-Projekt einer Projektmappe, ein npm-Workspace-Paket, ein
Go-Modul, ein Maven-Modul und so weiter. Teilprojekte werden bei der Indizierung erkannt; sie werden nicht konfiguriert. Ein Quellordner ist kein
Teilprojekt.

## Indizierung {#indexing}

**Indizierungslauf.** Ein Durchlauf durch die Ordner eines Projekts. Er findet neue, geänderte, umbenannte und gelöschte Dateien, liest und analysiert die geänderten
Dateien, verknüpft die Beziehungen und berechnet die fehlenden Embeddings. Sein Status ist <span class="ci-ui" data-key="JobQueued">Eingereiht</span>,
<span class="ci-ui" data-key="DeletionRunning">Läuft</span>, <span class="ci-ui" data-key="RunStatus_Succeeded">Erfolgreich</span>, <span class="ci-ui" data-key="RunStatus_CompletedWithErrors">Mit Fehlern abgeschlossen</span> (durchsuchbar,
aber bei einigen Dateien oder Ordnern sind Fehler aufgetreten), <span class="ci-ui" data-key="AccelerationState_failed">Fehlgeschlagen</span>, <span class="ci-ui" data-key="CloudDownloadStatus_cancelled">Abgebrochen</span> oder
<span class="ci-ui" data-key="ChatStatusInterrupted">Unterbrochen</span> (die Anwendung wurde während des Laufs beendet).

**Inkrementelle Indizierung.** Nur Dateien mit geändertem Inhalt werden erneut gelesen und analysiert (Inhaltshashes, Git-Blob-IDs,
Umbenennungserkennung). <span class="ci-ui" data-key="FullRebuild">Neuaufbau</span> liest und analysiert jede Datei erneut und berechnet ihre Embeddings neu.

**Indizierungsmodus** (Zeitplan):

| Modus | Wann ein Lauf startet |
|---|---|
| <span class="ci-ui" data-key="IndexingModeManual">Manuell</span> | Nur bei einem Start durch einen Benutzer oder die API. |
| <span class="ci-ui" data-key="IndexingModeInterval">Intervall</span> | Indiziert geänderte Dateien regelmässig neu (ab Werk alle 30 Minuten). |
| <span class="ci-ui" data-key="IndexingModeWatch">Überwachen</span> | Überwacht die Ordner und indiziert kurz nach Änderungen neu. |
| <span class="ci-ui" data-key="EmbeddingChoiceDefaultProfile">Systemstandard</span> | Verwendet den Standard aus den Administrationseinstellungen. |

Läufe starten auch beim Start der Anwendung (<span class="ci-ui" data-key="IndexOnStartup">Beim Start indizieren</span>), beim Speichern der Konfiguration eines Projekts
und nach dem Herunterladen eines Embedding-Modells.

**Diagnosemeldung.** Eine Meldung eines Indizierungslaufs zu einer Datei, einem Ordner oder einer Phase, mit einem Schweregrad (Information, Warnung, Fehler). Angezeigt unter
Überwachung → Indizierungsjobs.

**Analyzer.** Der Bestandteil, der eine bestimmte Dateiart versteht: Roslyn für C#, ein T-SQL- und DDL-Parser für SQL, ein Dart-Parser, Parser für Markdown,
Mermaid und HTML-/SVG-Diagramme, ein struktureller Analyzer für 25+ weitere Sprachen und ein Analyzer für Konfigurationsdateien, der
Schlüsselpfade berücksichtigt. Plugins können Analyzer hinzufügen.

## Dokumente, Chunks und Embeddings {#documents-chunks-and-embeddings}

**Dokument.** Eine indizierte Datei in einem Ordner (und bei Git-Referenzen in einem Branch).

**Chunk.** Ein Abschnitt eines Dokuments, der einzeln durchsucht und zitiert wird: ein Markdown-Abschnitt, die Deklaration einer Klasse oder Methode, ein
Schlüsselpfad einer Konfigurationsdatei. Jeder Chunk behält seine Zeilennummern, sodass jedes Ergebnis als `file:line` zitiert werden kann.

**Embedding.** Ein Vektor aus Zahlen (zum Beispiel 384), der die Bedeutung eines Chunks beschreibt. Zwei Texte mit ähnlicher Bedeutung haben
ähnliche Vektoren; darauf beruht die semantische Suche. Embeddings werden lokal von einem **Embedding-Modell** berechnet.

**Embedding-Modell.** Ein kleines neuronales Netz, das Text in Vektoren umwandelt. Der Standard ist **multilingual-e5-small** (etwa 135 MB,
schnell auf der CPU); grössere Modelle im Katalog liefern eine bessere Qualität. Modelle werden unter KI → Modelle & Embeddings heruntergeladen.

**Embedding-Profil.** Legt fest, welches Modell (oder welchen lokalen Embedding-Server) ein Projekt verwendet. Vektoren verschiedener Modelle werden nie gemischt:
Wenn du das Modell eines Projekts änderst, werden seine Embeddings beim nächsten Indizierungslauf neu berechnet. Unveränderter Text wird nie zweimal in Embeddings umgewandelt.

**Ausstehende Embeddings.** Chunks, die indiziert sind, aber noch keinen Vektor haben (das Modell fehlt oder die Embedding-Berechnung läuft noch). Die Stichwortsuche
findet sie; die semantische Suche erst, wenn ihre Embeddings berechnet wurden.

**Suchmodi.**

| Modus | Wie Ergebnisse gefunden werden |
|---|---|
| Stichwort | Wörter und Bezeichner im Text (BM25-Rangfolge). Findet exakte Namen. |
| Semantisch | Vektoren nahe am Vektor deiner Frage. Findet Text mit derselben Bedeutung in anderen Worten oder einer anderen Sprache. |
| Hybrid (Standard) | Beides, zu einer Rangfolge zusammengeführt (Reciprocal Rank Fusion). |

## Entitäten, Beziehungen und Belege {#entities-relationships-and-evidence}

**Entität.** Etwas, das die Analyzer erkannt haben: eine Anwendung, ein Dienst, eine Funktion, eine Klasse, eine Methode, ein Endpunkt, eine Tabelle, eine
Spalte, ein Schlüssel, ein Index, ein Trigger, eine Prozedur, eine Datei. Entitäten haben einen Schlüssel wie `table:sales.orders`.

**Beziehung.** Eine gerichtete Verbindung zwischen zwei Entitäten: ein Aufruf, eine Vererbung, ein Import, eine Referenz, ein Fremdschlüssel, ein
Trigger auf einer Tabelle, ein Dokumentationslink. Jede Beziehung enthält ihre **Belege** (die Datei und die Zeilen, in denen sie gefunden wurde) und eine
**Sicherheit**:

| Sicherheit | Bedeutung | Standardmässig angezeigt |
|---|---|---|
| **verifiziert** | Durch einen Parser oder Compiler anhand eines Quellartefakts nachgewiesen (eine DDL-Einschränkung, ein aufgelöstes C#-Symbol). | ja |
| **dokumentiert** | Explizit in der Dokumentation angegeben (strukturierte Tabellen, Diagramme, Frontmatter, Links). | ja |
| **abgeleitet** | Heuristisch abgeleitet (übereinstimmende Namen, Erwähnungen im Text): lediglich eine *mögliche* Beziehung. | nein, nur auf Anfrage |
| **unbekannt** | Das Ziel oder die Art konnte nicht bestimmt werden (nicht aufgelöste oder mehrdeutige Referenz). | als nicht aufgelöste Referenzen |

**Wissensgraph.** Alle Entitäten und Beziehungen der Projekte, auf die du Lesezugriff hast, über Projektverknüpfungen auch projektübergreifend.

**Auswirkungsanalyse.** Verfolgt die Beziehungen von einer Entität aus in nachgelagerter oder vorgelagerter Richtung, um zu zeigen, was von einer Änderung betroffen sein könnte,
gruppiert nach Art, mit den Pfaden, Zyklen und einem Hinweis zur Vollständigkeit.

## Datenbanken und Speicherung {#databases-and-storage}

**Verwaltungsdatenbank.** Eine pro Installation; sie enthält Benutzer, Rollen, Berechtigungen, API-Schlüssel, OAuth-Clients, Einstellungen, die Projekte und
ihre Ordner, Indizierungsläufe, Benachrichtigungen, Überwachung und das Audit-Protokoll. SQLite (`contextindex.db` im Datenverzeichnis) oder eine
PostgreSQL-Datenbank. Die Auswahl erfolgt bei der [Ersteinrichtung](./first-run-setup).

**Wissensdatenbank** (Projektdatenbank). Eine pro Projekt; sie enthält die Dokumente, Chunks, Vektoren, Entitäten und
Beziehungen des Projekts. SQLite-Dateien im Datenverzeichnis (`projects/<project-id>-<hash>.db`) oder PostgreSQL-Datenbanken auf dem konfigurierten Server
(`ci_<project-id>_<hash>`). Jedes Projekt kann einen anderen Anbieter verwenden; die Suche funktioniert über alle hinweg.

**Gemeinsame Datenbank.** Ein Kompatibilitätsmodus: Das Wissen des Projekts liegt in gemeinsamen Tabellen der Verwaltungsdatenbank statt in einer
eigenen Datenbank. Projekte, die vor der Einführung eigener Projektdatenbanken erstellt wurden, verwenden diesen Modus.

**Datenbankverbindung.** Der eine gespeicherte PostgreSQL-Server (Administration → Datenbankverbindungen), über den die
PostgreSQL-Projektdatenbanken erstellt und geöffnet werden. Die Verbindung hat einen **Bereitstellungsbenutzer** (benötigt `CREATEDB`; ist Eigentümer der Projektdatenbanken und ihrer Schemas) und einen
optionalen **Laufzeitbenutzer** (ohne `CREATEDB`; liest und schreibt).

**pgvector.** Die PostgreSQL-Erweiterung, die Vektoren speichert und mit einem HNSW-Index durchsucht. Für PostgreSQL erforderlich.

**Datenverzeichnis.** Der Ordner mit allem, was ContextIndex lokal speichert: die SQLite-Datenbanken, `database.json` (welche Verwaltungsdatenbank
verwendet wird), der **Schlüsselbund** (`keys/`, die Schlüssel zur Verschlüsselung von Passwörtern, Cookies und OAuth-Schlüsseln), Modelle, Git-Spiegel, Plugins und
Sicherungen. Siehe [Das Datenverzeichnis](../administration/data-directory).

## Bereitstellung {#deployment}

**Local-Modus** (Standard). Eine persönliche Installation: Der Webhost lauscht nur auf `127.0.0.1:5184`, akzeptiert nur die Hostnamen
`localhost`, `127.0.0.1` und `[::1]`, und jeder lokale Ordner kann indiziert werden.

**Central-Modus.** Ein Teamserver: HTTPS hinter einem Reverse Proxy (sichere Cookies, HSTS, weitergeleitete Header von vertrauenswürdigen Proxys); nur
Ordner unter den konfigurierten Quell-Stammordnern (`ContextIndex:AllowedSourceRoots`) können indiziert werden. Siehe [Betriebsmodi](../administration/deployment-modes).

**Einrichtungs-Token.** Ein einmaliger Code, der auf der Konsole und im Protokoll des Servers ausgegeben wird, solange kein Benutzer existiert, und 30 Minuten gültig ist. Jede
Ersteinrichtung benötigt ihn, auch auf demselben Rechner, damit nur jemand mit Zugriff auf den Server den ersten Administrator erstellen kann.

**Webhost und CLI.** Der Webhost (`ContextIndex.Web`) betreibt die Oberfläche, die API, den Remote-MCP-Endpunkt und die Indizierung im
Hintergrund. Die CLI (`contextindex`) führt dieselben Funktionen in einem Terminal aus und betreibt den lokalen MCP-Server. Beide verwenden dasselbe Datenverzeichnis; eine
Sperrdatei pro Projekt stellt sicher, dass jeweils nur einer von beiden ein Projekt indiziert.

## Benutzer und Zugriff {#users-and-access}

**Rollen.**

| Rolle | Bedeutung |
|---|---|
| <span class="ci-ui" data-key="RoleAdministrator">Administrator</span> | Vollzugriff, einschliesslich Benutzer, Einstellungen und aller Projekte. |
| <span class="ci-ui" data-key="RoleMaintainer">Maintainer</span> | Verwaltet Projekte mit einer Freigabe zum Verwalten; liest freigegebene Projekte. |
| <span class="ci-ui" data-key="RoleReader">Leser</span> | Liest freigegebene Projekte und verwaltet nie eines: Die Rolle begrenzt jede Freigabe, auch Freigaben zum Verwalten für seine Gruppen beim Identitätsanbieter. |

**Projektberechtigung** (Freigabe). Lese- oder Verwaltungszugriff auf ein Projekt (oder `*` für alle Projekte) für einen Benutzer, eine Rolle oder eine Gruppe des
Identitätsanbieters.

**API-Schlüssel.** Ein Schlüssel (`cix_…`) für die HTTP-API und Remote-MCP, der einem Benutzer gehört und auf dessen Projekte beschränkt ist. Schreibgeschützt, sofern nicht Schreib- oder Administrationszugriff für die HTTP-API gewählt wurde. Widerrufbar.

**Single Sign-on (OIDC).** Anmeldung über den Identitätsanbieter des Unternehmens mit OpenID Connect, zusätzlich zu den lokalen Konten.

## KI {#ai}

**MCP (Model Context Protocol).** Die Standardschnittstelle, über die Coding-Agenten Tools aufrufen. ContextIndex bietet schreibgeschützte eingebaute Tools (siehe die [Tool-Referenz](../mcp/tools.md)),
lokal über **stdio** (`contextindex mcp`, vom Agenten gestartet) und remote über **Streamable HTTP** unter `/mcp` (API-Schlüssel oder OAuth).

**KI-Chat.** Optional, standardmässig eingeschaltet; er braucht ein heruntergeladenes Modell. Ein lokales Sprachmodell beantwortet Fragen zu deinen Projekten anhand der Belege, die
die Suche findet, mit validierten Quellenangaben.

**Chat-Modell.** Eine Sprachmodelldatei im GGUF-Format, die aus dem kuratierten Katalog (Qwen3, Gemma 3, Phi-4-mini, IBM
Granite) heruntergeladen und von **llama.cpp** innerhalb von ContextIndex ausgeführt wird, auf der CPU oder über **Vulkan** auf einer GPU.

**Fixierung.** Zuweisung eines Chat-Modells zu einem Gerät (einer GPU oder ausschliesslich der CPU) anstelle der automatischen Platzierung.

## Glossar {#glossary}

| Begriff | Kurzdefinition | Abschnitt |
|---|---|---|
| Analyzer | Versteht eine Dateiart und extrahiert Chunks und Entitäten | [Indizierung](#indexing) |
| API-Schlüssel | `cix_…`-Schlüssel für die API und Remote-MCP, standardmässig schreibgeschützt | [Benutzer & Zugriff](#users-and-access) |
| Freigegeben (Wissensbereich) | Geprüfte, zentrale Inhalte eines Ordners | [Projekte und Quellen](#projects-and-sources) |
| Central-Modus | Teamserver-Modus hinter HTTPS | [Bereitstellung](#deployment) |
| Sicherheit | verifiziert, dokumentiert, abgeleitet, unbekannt | [Entitäten, Beziehungen und Belege](#entities-relationships-and-evidence) |
| Chunk | Durchsuchbarer, zitierbarer Abschnitt eines Dokuments | [Dokumente, Chunks und Embeddings](#documents-chunks-and-embeddings) |
| Datenverzeichnis | Lokaler Ordner mit Datenbanken, Schlüsseln und Modellen | [Datenbanken und Speicherung](#databases-and-storage) |
| Diagnosemeldung | Meldung eines Indizierungslaufs | [Indizierung](#indexing) |
| Dokument | Eine indizierte Datei | [Dokumente, Chunks und Embeddings](#documents-chunks-and-embeddings) |
| Embedding | Vektor, der die Bedeutung eines Chunks beschreibt | [Dokumente, Chunks und Embeddings](#documents-chunks-and-embeddings) |
| Embedding-Profil | Das Modell, aus dem die Vektoren eines Projekts stammen | [Dokumente, Chunks und Embeddings](#documents-chunks-and-embeddings) |
| Entität | Erkanntes Element: Klasse, Tabelle, Endpunkt, … | [Entitäten, Beziehungen und Belege](#entities-relationships-and-evidence) |
| Beleg | Datei und Zeilen, in denen eine Beziehung gefunden wurde | [Entitäten, Beziehungen und Belege](#entities-relationships-and-evidence) |
| Git-Modus | Wie ein Repository-Ordner gelesen wird | [Projekte und Quellen](#projects-and-sources) |
| Hybride Suche | Zusammenführung von Stichwortsuche und semantischer Suche | [Dokumente, Chunks und Embeddings](#documents-chunks-and-embeddings) |
| Auswirkungsanalyse | Worauf sich eine Änderung auswirken könnte | [Entitäten, Beziehungen und Belege](#entities-relationships-and-evidence) |
| Indizierungslauf | Ein Durchlauf durch die Ordner eines Projekts | [Indizierung](#indexing) |
| Schlüsselbund | Schlüssel in `keys/`, die Geheimnisse und Cookies verschlüsseln | [Datenbanken und Speicherung](#databases-and-storage) |
| Wissensdatenbank | Eigene Datenbank eines Projekts | [Datenbanken und Speicherung](#databases-and-storage) |
| Local-Modus | Persönlicher Modus, nur Loopback | [Bereitstellung](#deployment) |
| Verwaltungsdatenbank | Benutzer, Einstellungen, Projekte, Läufe | [Datenbanken und Speicherung](#databases-and-storage) |
| MCP | Tool-Schnittstelle für Coding-Agenten | [KI](#ai) |
| pgvector | PostgreSQL-Erweiterung für Vektoren | [Datenbanken und Speicherung](#databases-and-storage) |
| Projekt | Einheit für Indizierung, Berechtigungen und Suche | [Projekte und Quellen](#projects-and-sources) |
| Projektverknüpfung | Dokumentierte Abhängigkeit zwischen Projekten | [Projekte und Quellen](#projects-and-sources) |
| Bereitstellungsbenutzer | PostgreSQL-Rolle mit CREATEDB, die Eigentümerin der Projektdatenbanken ist | [Datenbanken und Speicherung](#databases-and-storage) |
| Beziehung | Gerichtete Verbindung zwischen zwei Entitäten | [Entitäten, Beziehungen und Belege](#entities-relationships-and-evidence) |
| Laufzeitbenutzer | Optionale PostgreSQL-Rolle ohne CREATEDB für Lese- und Schreibzugriffe | [Datenbanken und Speicherung](#databases-and-storage) |
| Einrichtungs-Token | Einmaliger Code, den die Ersteinrichtung immer abfragt | [Bereitstellung](#deployment) |
| Quellordner | Ein Ordner oder Repository eines Projekts | [Projekte und Quellen](#projects-and-sources) |
| Teilprojekt | Ein Projekt, das in einem Build-Manifest gefunden wird | [Projekte und Quellen](#projects-and-sources) |

## Verwandte Seiten {#related-pages}

- [Was ist ContextIndex?](./what-is-contextindex)
- [So funktioniert die Indizierung](./how-indexing-works)
- [Projekte](../user-guide/projects) und [Suche](../user-guide/search)
- [Betriebsmodi](../administration/deployment-modes)
- [Das Datenverzeichnis](../administration/data-directory)
