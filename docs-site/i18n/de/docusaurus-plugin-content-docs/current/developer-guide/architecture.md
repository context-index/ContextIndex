---
title: "Architektur"
description: "Der modulare Monolith: die Projekte und ihre Abhängigkeiten, das Speicherrouting, die Indizierungspipeline, Suche und Graph, die Chat-Laufzeit, MCP, die HTTP-API und der Plugin-Host."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

ContextIndex ist ein **modularer Monolith** im Stil von Clean Architecture: ein Plugin-SDK und ein Domänenkern ohne Abhängigkeiten, Anwendungsmodule
mit klaren Grenzen, anbieterspezifische Infrastruktur und schlanke Hosts. Module rufen einander direkt auf und kommunizieren über
prozessinterne Domänenereignisse. Dadurch wird das Produkt als ein Prozess bereitgestellt, könnte aber später aufgeteilt werden.

Diese Seite dient dir als Orientierung beim Einstieg in die Entwicklung. Die Ansichten sind im [Benutzerhandbuch](../user-guide/index.md) beschrieben, die Einstellungen unter
[Administration](../administration/index.md); diese Seite erklärt, wie die Teile zusammenpassen und wo der Code liegt.

## Die Projekte {#the-projects}

Jedes Anwendungsprojekt zielt auf **.NET 11** (`net11.0`, `Directory.Build.props`; SDK durch `global.json` festgelegt). Das Plugin-SDK, die
Lizenzierungshelfer, das Plugin-Entwicklertool und die Beispiel-Plugins werden auch für `net10.0` gebaut, damit Plugins für die vorherige .NET-Version
weiterhin kompilieren.

| Projekt | Schicht | Zuständigkeit |
|---|---|---|
| `ContextIndex.Plugins.Sdk` | Verträge | Plugin-Verträge (Analyzer, Diagrammparser, Quellkonnektoren, Embedding-Anbieter, Modellplatzierung), das Analysemodell, das Manifest, SemVer. Keine Abhängigkeiten. |
| `ContextIndex.Plugins.Licensing` | Verträge | Helfer für lizenzierte Plugins (Lizenzdateien, Signaturen, Schutz vor dem Zurückstellen der Uhr). |
| `ContextIndex.Core` | Domäne | Domänenmodell, Ports (Schnittstellen wie `IKnowledgeIndexReader`), Domänenereignisse, Produktversion (`ProductInfo`), der Changelog-Parser. Leitet die Plugin-Verträge an das SDK weiter. |
| `ContextIndex.Analyzers` | Domäne | Die integrierten Analyzer: Markdown, Text, HTML/SVG, Mermaid, SQL, C# (Roslyn), Dart, der Tree-sitter-Analyzer und sein Aufrufgraph, der strukturelle Codeanalyzer, Konfigurations- und Build-Manifeste ([Analyzer und Sprachen](./analyzers.md)). |
| `ContextIndex.Modules.Projects` | Modul | Projekte, Quellordner, Projektverknüpfungen: Validierung, Audit, Ereignisse. |
| `ContextIndex.Modules.Indexing` | Modul | Die Indizierungspipeline, Änderungserkennung, die Analyzer-Registrierung, der Linker, Embeddings, der Koordinator (Warteschlange und Zeitplanung). |
| `ContextIndex.Modules.Knowledge` | Modul | Suche, Dokumente, Hierarchie, Graphtraversierung, Auswirkungsanalyse, Tabellen, der Graph-Explorer. |
| `ContextIndex.Modules.Identity` | Modul | Benutzer, Rollen, Projektberechtigungen, API-Schlüssel, Zugriffsumfänge, Audit, Ersteinrichtung. |
| `ContextIndex.Modules.Reports` | Modul | Nutzungsmetriken, Statistiken, HTML- und PDF-Berichte. |
| `ContextIndex.Modules.Monitoring` | Modul | Ressourcenüberwachung, Anfrage- und MCP-Analyse, Indizierungsprotokolle, Suchqualität, Alarme, Aggregationen. |
| `ContextIndex.Modules.Chat` | Modul | KI-Chat: Unterhaltungen, die RAG-Pipeline, Projekt-Tools, Websuche, die gemeinsame Modelllaufzeit, der Modellkatalog. |
| `ContextIndex.Modules.Notifications` | Modul | Ereigniskatalog, Abonnements und Berechtigungen, der Outbox-Dispatcher, Kanäle für E-Mail, Telegram, Webhooks und In-App-Benachrichtigungen. |
| `ContextIndex.Modules.ClientSync` | Modul | Client-Agent: Geräte, Registrierungscodes, persönliche Projekte, Client-Quellen und Synchronisierungssitzungen (Schema), die Client-Agent-Richtlinie und der Hinweis an die Administratoren. |
| `ContextIndex.Infrastructure` | Infrastruktur | Der EF-Core-Kontext und die Verwaltungsdatenbank, Einstellungen, der Ereignis-Publisher, Git, Konnektoren, Embedding-Anbieter, die Plugin-Laufzeit, Speicherrouting, die Backends der Chat-Endpunkte, Updates, Nutzungsstatistik. |
| `ContextIndex.Infrastructure.Sqlite` | Infrastruktur | SQLite: der Wissensspeicher (FTS5, prozessinterne SIMD-Vektorsuche) und die EF-Core-Migrationen des SQLite-Anbieters. |
| `ContextIndex.Infrastructure.PostgreSql` | Infrastruktur | PostgreSQL: der Wissensspeicher (`tsvector`, pgvector HNSW), der Serverkonnektor und die EF-Core-Migrationen des PostgreSQL-Anbieters. |
| `ContextIndex.Infrastructure.LlamaCpp` | Infrastruktur | Lokale GGUF-Chat-Modelle mit llama.cpp über LLamaSharp; die native Laufzeit wird bei der ersten Generierung geladen, niemals beim Start. |
| `ContextIndex.Api` | Host-Teil | Die versionierte HTTP-API (Minimal APIs) und ihr OpenAPI-Dokument ([HTTP-API](../http-api/index.md)). |
| `ContextIndex.Mcp` | Host-Teil | Die schreibgeschützten MCP-Tools (`KnowledgeTools`), die von beiden Transportarten verwendet werden ([MCP](../mcp/index.md)). |
| `ContextIndex.Web` | Host | Blazor-Server-Oberfläche, die API, der Remote-MCP-Endpunkt, Authentifizierung, Hintergrundarbeit. |
| `ContextIndex.Cli` | Host | Das Befehlszeilentool: der stdio-MCP-Server, Indizierung ohne Benutzeroberfläche, Administration ([CLI-Referenz](../cli/index.md)). |
| `ContextIndex.AppHost` | Host | Optionale .NET-Aspire-Orchestrierung ([Aus Visual Studio starten](./visual-studio#contextindexapphost-net-aspire)). |

### Projektabhängigkeiten {#project-dependencies}

Die Pfeile stellen `ProjectReference`s dar. Module hängen nur von Core und von darunterliegenden Modulen ab; die Infrastruktur implementiert die Ports und
setzt die Module zusammen; Hosts setzen nur die Infrastruktur zusammen.

```mermaid
flowchart TD
    Web[ContextIndex.Web] --> Api[ContextIndex.Api]
    Web --> Mcp[ContextIndex.Mcp]
    Web --> Llama[Infrastructure.LlamaCpp]
    Web --> Sqlite[Infrastructure.Sqlite]
    Web --> Pg[Infrastructure.PostgreSql]
    Web --> Analyzers[ContextIndex.Analyzers]
    Cli[ContextIndex.Cli] --> Mcp
    Cli --> Sqlite
    Cli --> Pg
    Cli --> Analyzers
    Api --> Infra[ContextIndex.Infrastructure]
    Mcp --> Infra
    Sqlite --> Infra
    Pg --> Infra
    Llama --> Chat
    Infra --> Projects[Modules.Projects]
    Infra --> Indexing[Modules.Indexing]
    Infra --> Knowledge[Modules.Knowledge]
    Infra --> Identity[Modules.Identity]
    Infra --> Reports[Modules.Reports]
    Infra --> Monitoring[Modules.Monitoring]
    Infra --> Chat[Modules.Chat]
    Infra --> Notifications[Modules.Notifications]
    Infra --> ClientSync[Modules.ClientSync]
    Infra --> Licensing[Plugins.Licensing]
    Chat --> Knowledge
    Knowledge --> Indexing
    Monitoring --> Knowledge
    Monitoring --> Reports
    Reports --> Indexing
    Notifications --> Identity
    Indexing --> Projects
    Identity --> Projects
    ClientSync --> Projects
    Projects --> Core[ContextIndex.Core]
    Analyzers --> Core
    Core --> Sdk[ContextIndex.Plugins.Sdk]
    Licensing --> Sdk
```

Regeln, die diese Struktur erhalten (auch unter [Mitwirken](./contributing.md#code-guidelines)):

- Core hat ausser dem SDK keine Abhängigkeiten; Module hängen von den Ports in Core ab; die Infrastruktur implementiert diese.
- `ContextIndex.UnitTests` enthält die Analyzer-Tests und darf EF Core nicht referenzieren: Die Tests des C#-Analyzers setzen voraus, dass EF-Core-Typen
  nicht aufgelöst werden können ([Tests](./testing.md#the-four-suites)).
- In indizierte Quellen wird niemals geschrieben: Nur die eigenen Datenbanken von ContextIndex ändern sich.

## Hosts und Zusammensetzung {#hosts-and-composition}

Alle drei Hosts rufen denselben zentralen Einstiegspunkt zur Zusammensetzung auf, `AddContextIndex` (`src/ContextIndex.Infrastructure/DependencyInjection.cs`), und übergeben eine
Host-Art (`ContextIndexHostKind`):

| Host-Art | Prozess | Was er zusammensetzt |
|---|---|---|
| `Web` | `ContextIndex.Web` | Alles, dazu die Hintergrunddienste (siehe unten). |
| `Cli` | `contextindex <command>` | Die Module innerhalb des Prozesses, **ohne** Zeitplanung im Hintergrund: `contextindex index` führt die Pipeline direkt aus. |
| `McpStdio` | `contextindex mcp` | Schreibgeschützter Abruf. Der lokale MCP-Server erstellt oder aktualisiert niemals ein Schema ([Datenbankmigrationen](./database-migrations.md#who-applies-migrations)). |

### Hintergrundarbeit im Webhost {#background-work-in-the-web-host}

Nur der Webhost führt gehostete Dienste aus:

| Dienst | Zweck |
|---|---|
| `IndexingCoordinator` | Dauerhafte Indizierungswarteschlange (als Läufe gespeichert), Zusammenfassung von Anforderungen, Intervallzeitplanung, entprellte Dateisystemüberwachung, Wiederaufnahme unterbrochener Läufe beim Start. Führt standardmässig zwei Indizierungsläufe gleichzeitig aus (`ContextIndex:Monitoring:Budgets:MaxConcurrentIndexingRuns`, höchstens 16): Projekte haben eigene Datenbanken, sodass verschiedene Projekte parallel indiziert werden. |
| `StorageJobRunner` | Verschieben eines Projekts in eine andere Datenbank und Jobs zur Neuindizierung. |
| `DatabaseConnectorHealthMonitor`, `FirstRunConnectorImport` | Zustand der gespeicherten PostgreSQL-Verbindung; Import einer bei der Ersteinrichtung angegebenen Verbindung. |
| `NotificationDispatcher` | Die dauerhafte Outbox `ci_notification_deliveries` mit Wiederholungsversuchen und zunehmenden Wartezeiten. |
| `ResourceMonitor`, `AlertEvaluator`, `MetricRollupService`, `TelemetryFlushService` | Systemressourcen, Alarme, Metrikaggregationen und Anfrage-/MCP-Telemetrie. |
| `UsageFlushService`, `UsageStatisticsBackgroundService` | Nutzungsmetriken; die anonyme Nutzungsstatistik. |
| `ChatRuntimeMaintenanceService`, `ModelEventFlushService` | Energiesparen und Wartung geladener Chat-Modelle; das Modellereignisprotokoll. |
| `UpdateCheckBackgroundService` | Die optionale Update-Prüfung. |
| `MaintenanceService` | Tägliche Wartung zur Aufbewahrung. |
| `PluginAuditFlushService`, `ServiceLifecycleNotifier` | Plugin-Ereignisse, die vor der Bereitschaft der Datenbank aufgezeichnet wurden; Benachrichtigungen zum Starten und Beenden des Dienstes. |

### Domänenereignisse {#domain-events}

`ContextIndex.Core.Events` definiert die prozessinternen Ereignisse (`IndexRunQueued`, `IndexRunStarted`, `IndexRunProgressed`,
`IndexRunCompleted`, `ProjectChanged`, `SettingsChanged`, `ModelInstalled`) und den Publisher `IDomainEventPublisher`. Handler
implementieren `IDomainEventHandler<TEvent>` und werden in der Methode `Add…Module` des Moduls registriert; Fehler in Handlern werden protokolliert und
erreichen niemals den Publisher. Beispielsweise verarbeitet der Indizierungskoordinator `ProjectChanged` und `SettingsChanged`, um Projekte neu einzuplanen.

### Blazor Server und der Circuit-Dispatcher {#blazor-server-and-the-circuit-dispatcher}

Die interaktive Oberfläche verwendet Blazor Server. Der Dispatcher eines Circuits verarbeitet dessen Ereignisse, Rendervorgänge und Navigationen nacheinander, und
Microsoft.Data.Sqlite, EF Core auf SQLite und die ONNX-Inferenz führen „asynchrone“ Arbeit synchron aus. Eine langsame Abfrage auf dem Dispatcher würde daher
jeden Klick dieses Benutzers aufhalten. Deshalb führen Seiten niemals Dienstarbeit auf dem Dispatcher aus:

- Seiten erben von `AppComponentBase` und rufen Dienste über `QueryAsync` / `ExecuteAsync` (mit einem Vorgangslimit pro Benutzer) oder
  `WithServicesAsync` / `InBackgroundAsync` auf. Diese führen die Arbeit im Threadpool aus (`CircuitWork`) und warten beim Verlassen der Seite
  nicht mehr darauf; Ergebnisse werden nach dem `await` wieder auf dem Dispatcher zugewiesen.
- Die globale Suche in der oberen Leiste (`ContextIndex.Web.QuickSearch`) führt ihre Gruppen auf dieselbe Weise aus, mit einem Abbruchtoken pro
  Tastendruck. Dadurch stoppt eine überholte Abfrage sofort (bei SQLite über `sqlite3_interrupt`).

## Speicherung: eine Verwaltungsdatenbank, eine Datenbank pro Projekt {#storage}

Eine **Verwaltungsdatenbank** (SQLite oder PostgreSQL, eine pro Installation) enthält Benutzer, Rollen, Berechtigungen, API-Schlüssel, OAuth-Daten
(OpenIddict), Projekte, Quellordner, Projektverknüpfungen, Indizierungsläufe, Diagnosedaten, Audit-Daten, Nutzungsdaten, Einstellungen, Plugin-Freigaben, das
Datenbankkonnektorprofil, die Datenbankzuordnungen pro Projekt und Speicherjobs. Das Schema der Verwaltungsdatenbank wird durch EF-Core-Migrationen versioniert
([Datenbankmigrationen](./database-migrations.md)).

**Projektwissen** (Dokumente, Chunks, Abschnitte, Entitäten, Beziehungen, Vektoren) liegt in einer Datenbank pro Projekt: einer verwalteten SQLite-Datei
in `<data>/projects` oder einer PostgreSQL-Datenbank, die über die einzige gespeicherte PostgreSQL-Verbindung bereitgestellt wird. Projekte, die
vor der Einführung projektspezifischer Datenbanken erstellt wurden, und Installationen im Kompatibilitätsmodus (`ContextIndex:Storage:AllowSharedStorage`) verwenden die gemeinsamen
Wissenstabellen (`kn_*`) der Verwaltungsdatenbank. Die Wissenstabellen haben eine eigene Schemaversion (`kn_meta.schema_version`).

```mermaid
flowchart LR
    Modules["Modules<br/>(search, graph, chat, MCP, API)"] -->|IKnowledgeIndexReader / Writer| Router[KnowledgeStoreRouter]
    Router -->|project id: active database| Pool[KnowledgeStorePool]
    Router -->|id: storage slot| Pool
    Pool --> S1[("SQLite file<br/>data/projects/docs-8f4c1c76.db")]
    Pool --> P1[("PostgreSQL database<br/>ci_orders_3f2a9c1b07")]
    Pool --> Shared[("Shared kn_* tables<br/>in the management database")]
```

- **`KnowledgeStoreRouter`** ist der einzige logische Speicher, den die Module sehen (`IKnowledgeIndexReader` / `IKnowledgeIndexWriter`). Projektbezogene
  Aufrufe gehen an die **aktive** Datenbank des Projekts; ID-bezogene Aufrufe werden anhand des in der ID codierten Speicher-Slots weitergeleitet; projektübergreifende Lesezugriffe verteilen sich
  mit begrenzter Parallelität auf die Datenbanken der Projekte. Zeilen werden ausschliesslich aus der aktiven Datenbank eines Projekts zurückgegeben, sodass veraltete
  Kopien in einer anderen Datenbank verborgen bleiben.
- **Ranglisten zusammenführen.** Listen mit vergleichbaren Bewertungen (dieselbe Volltextsuchmaschine oder Kosinusähnlichkeit desselben Embedding-Modells)
  werden anhand ihrer Bewertung zusammengeführt; Stichwortlisten mehrerer Datenbanken derselben Suchmaschine werden zunächst mit korpusweiten Statistiken neu bewertet (korpusweite
  IDF, neu normalisierte Chunk-Längen). Beide Suchmaschinen berechnen FTS5s BM25 auf denselben Tokens (Wissensschema-Version 2), sodass die Stichwortlisten von SQLite und
  PostgreSQL dieselbe Rangfolge ergeben; Listen mit unterschiedlichen Skalen (Stichwortsuche gegenüber semantischer Suche, unterschiedliche Embedding-Modelle) werden anhand
  des Rangs zusammengeführt (Reciprocal Rank Fusion). Ausgefallene oder langsame Datenbanken werden pro Projekt gemeldet (`failedProjects`) und übersprungen.
- **`KnowledgeStorePool`** öffnet Projektdatenbanken bei Bedarf (das Schema wird einmal pro Prozess geprüft), teilt sie zwischen Aufrufern,
  schliesst sie nach `ContextIndex:Storage:IdleCloseMinutes` (Standardwert 10) ohne Nutzung und schliesst bei Überschreitung von
  `ContextIndex:Storage:MaxOpenDatabases` (Standardwert 64) die am längsten nicht verwendeten Datenbanken. Das Schliessen gibt Verbindungen aus dem Pool, Caches und die SQLite-Vektorsnapshots im Arbeitsspeicher frei; eine Datenbank wird niemals geschlossen,
  solange sie ausgeliehen ist. Bei PostgreSQL werden bei Überschreitung des Verbindungsbudgets die inaktiven Verbindungen inaktiver Datenbanken geschlossen.
- **Wissens-IDs** tragen den Slot der Datenbank in den höherwertigen Bits: `id = slot × 2^40 + local id`. Die gemeinsamen Tabellen belegen Slot 0 (IDs
  älterer Installationen ändern sich nicht), dedizierte Datenbanken verwenden die Slots 1–8191, und IDs bleiben unter 2^53 (in JavaScript und JSON exakt darstellbar).
  Nach dem Verschieben eines Projekts in eine andere Datenbank ändern sich seine IDs; Pfade und Entitätsschlüssel bleiben gleich. Clients verwenden daher `project/source/path:lines` oder
  Entitätsschlüssel als Quellenverweise (`KnowledgeIds.cs`).
- **SQLite** verwendet WAL, `busy_timeout`, speicherabgebildete Lesezugriffe und einen prozessinternen Schreiber pro Datei, sodass verschiedene Projekte parallel indiziert werden.
  **PostgreSQL** verwendet einen `tsvector` mit FTS5s Tokens (`kn_chunks.search_vector`, geschrieben von `PostgresFullText`, GIN-Index), dessen Rangfolge mit
  FTS5s BM25 berechnet wird, sowie pgvector mit einem HNSW-Index pro Embedding-Modell
  ([Stichwortsuche auf PostgreSQL](../administration/database.mdx#keyword-search-on-postgresql)).

Die Auswahl zwischen beiden, die Verbindung, die Bereitstellung und das Verschieben von Projekten sind Administrationsthemen:
[Datenbank](../administration/database.mdx) und [Datenbankverbindungen](../administration/database-connections.mdx).

## Die Indizierungspipeline {#the-indexing-pipeline}

`IndexingPipeline` (`ContextIndex.Modules.Indexing/Pipeline`) wandelt die Dateien der Quellordner eines Projekts in Wissen um. Eine
Lease pro Projekt (`ProjectIndexLease`) stellt sicher, dass ein Projekt jeweils nur durch einen Lauf indiziert wird, auch über den Webhost und die CLI hinweg.

```mermaid
flowchart LR
    A[Connector<br/>lists files] --> B[Change detection<br/>blob id, size and mtime, SHA-256]
    B --> C[Analyzers<br/>content, fragment, corpus]
    C --> D[Storage<br/>atomic replace per document]
    D --> E[Linker<br/>resolve relation targets]
    E --> F[Embeddings<br/>missing vectors per model]
    F --> G[(Project database)]
```

1. **Quellen.** Ein Konnektor listet die Dateien eines Ordners auf: ein Git-Arbeitsbaum (`git ls-files`, berücksichtigt `.gitignore`, kennzeichnet nicht committete
   Dateien, unterstützt verknüpfte Worktrees), eine Git-Referenz oder ein privater Spiegel eines entfernten Repositorys (liest committete Blobs, niemals den
   Arbeitsbaum) oder das einfache Dateisystem (`.gitignore` wird geparst). Die Dateiauswahl (`FileSelection/FileFilter.cs`) wendet die Dateiendungslisten, die
   Ausschlüsse und die Regeln für Dateien mit Geheimnissen an.
2. **Änderungserkennung.** Git-Blob-IDs oder Grösse und Änderungszeit ermöglichen das Überspringen unveränderter Dateien; ein SHA-256-Hash des Inhalts bestätigt eine Änderung. Gelöschte
   Dateien werden erst nach einem vollständigen Scan entfernt; Umbenennungen werden anhand des Inhaltshashs erkannt (ihre Embeddings werden wiederverwendet).
3. **Analyse.** Die zutreffenden Analyzer laufen isoliert, mit Zeitlimits und einem Circuit Breaker. Eingezäunte Codeblöcke und HTML-Blöcke in
   der Dokumentation werden an Fragmentanalyzer weitergeleitet (SQL, Mermaid, HTML). Korpusanalyzer (C# mit Roslyn, Build-Manifeste) sehen einen ganzen
   Ordner. Jeder Analyzer meldet Entitäten, Beziehungen mit ihrer Sicherheit, Abschnitte und Chunks mit exakten Zeilenbereichen. Sprachen mit einer
   Tree-sitter-Grammatik (TypeScript, Python, Java, Go, Rust, C/C++, ...) werden vom Analyzer `tree-sitter` verarbeitet, ihre dateiübergreifenden Aufrufe
   vom Korpusanalyzer `tree-sitter-calls`; die übrigen Sprachen (Kotlin, Swift, PowerShell, ...) vom strukturellen Analyzer `code`,
   der auch als Rückfalloption für den Tree-sitter-Analyzer dient, und Konfigurationsformate vom Analyzer `config`. Die Analyzer-Version
   ist Teil des Fingerabdrucks jedes Dokuments, sodass eine neue Analyzer-Version dessen Dateien erneut analysiert. Details:
   [Analyzer und Sprachen](./analyzers.md).
4. **Speicherung.** Ein Dokument wird zusammen mit seinen Chunks, Abschnitten und Fakten atomar ersetzt. Fakten werden nach Ursprung abgegrenzt (`file`,
   `corpus:<analyzer>`, `linker:mentions`).
5. **Verknüpfen** (`KnowledgeLinker`, `EntityResolver`). Beziehungsziele werden innerhalb des Projekts und seiner verknüpften Projekte aufgelöst: zuerst anhand des exakten
   Schlüssels, dann anhand eines eindeutigen Namens (`resolution: name`), andernfalls als `ambiguous`, `unresolved` oder `external`. Mögliche Beziehungen (Erwähnungen im Text,
   Diagrammbeschriftungen) werden als *abgeleitet* hinzugefügt.
6. **Embeddings** (`EmbeddingIndexer`). Fehlende Vektoren werden pro (Modell, Texthash) berechnet; unterschiedliche Modelle teilen niemals einen
   Vektorraum, und für unveränderten Text wird niemals erneut ein Embedding berechnet. Der integrierte ONNX-Anbieter führt die Inferenz für jeden Text ohne Padding (Batchgrösse 1) mit
   Ein-Thread-Operatoren aus und verarbeitet auf einer gemeinsamen Sitzung gleichzeitig einen Text pro physischem Kern. Dadurch hängen Vektoren nicht davon ab, welche
   Texte gemeinsam in einem Aufruf verarbeitet werden, und sind reproduzierbar; eine Suchabfrage während der Indizierung wartet nicht auf den Indizierungsbatch.

Wiederholungsversuche (`RetryPolicy`), Abbruch, Fortschritt (`IndexProgressTracker`, das Ereignis `IndexRunProgressed`) und Diagnosedaten pro Datei sind Teil
der Pipeline; das CPU-Budget für die Indizierung drosselt sie (`IIndexingThrottle`).

### Der inkrementelle C#-Korpusanalyzer {#the-incremental-c-corpus-analyzer}

Der C#-Korpusanalyzer arbeitet inkrementell (`IIncrementalCorpusAnalyzer`). Er kompiliert weiterhin jede Datei des Ordners, extrahiert nach einer Änderung
Fakten aber nur für die geänderten Dateien und die Dateien erneut, die eine geänderte Deklaration namentlich referenzieren:

- Er vergleicht die vorherige und die aktuelle **Deklarationsoberfläche** (Signaturen, Attribute, Feldinitialisierer; keine Implementierungsrümpfe, Kommentare oder
  Leerraum). Eine Änderung nur im Implementierungsrumpf analysiert lediglich die bearbeitete Datei erneut; bei einem umbenannten oder entfernten Member oder einem Member mit geändertem Typ wird auch jede Datei erneut analysiert,
  die dessen Namen erwähnt, sodass Aufrufer ihre Aufrufbeziehungen verlieren oder diese verschoben werden.
- Änderungen, deren Wirkung sich nicht anhand des Namens verfolgen lässt, lösen eine vollständige Analyse aus: Basistypen, Operatoren, Indexer und Delegaten, globale Usings,
  über Sprachmuster gebundene Member (`GetEnumerator`, `Deconstruct`, Abfrageoperatoren, …), Änderungen am Deklarationskopf von Typen, von denen andere Typen erben,
  sowie Änderungen, die mehr als die Hälfte der Dateien betreffen.
- EF-Core-Fakten (Entitäten, `ToTable`- / `[Table]`-Zuordnungen) werden pro Datei im Analyzer-Zustand gespeichert (`kn_meta`, Schlüssel
  `corpus-state:<analyzer>:<folder>`); wenn sie sich ändern, werden die deklarierenden Dateien und alle DbContexts erneut analysiert. Der Zustand wird
  während des Schreibens von Fakten und bei einer fehlgeschlagenen Analyse gelöscht, sodass auf einen unterbrochenen Lauf eine vollständige Analyse folgt; ein Neuaufbau ignoriert ihn.

Die namensbasierte Auswahl ist eine konservative Annäherung, die in Tests mit vollständigen Analysen abgeglichen wird, kein Beweis; ein
Neuaufbau leitet alles erneut ab. Diagnosedaten von Dateien, die nicht erneut analysiert werden, werden nicht erneut gemeldet.

## Das Wissensmodell {#the-knowledge-model}

- **Entitätsschlüssel** sind pro Projekt normalisiert und stabil: `table:sales.orders`, `column:sales.orders.customerid`,
  `type:myapp.orders.orderservice`, `method:myapp.orders.orderservice.save(order)`, `endpoint:get /api/orders/{id}`,
  `document:docs/orders.md`, `section:docs/orders.md#l12`. Referenzen nur anhand des Namens verwenden `any:<name>`.
- **Sicherheit** ist jeder Entitätsdefinition und Beziehung zugeordnet und wird niemals hochgestuft: `verified` (Parser oder Compiler),
  `documented` (in der Dokumentation angegeben), `inferred` (möglich, namensbasiert; nur auf Anfrage), `unknown`. DDL in einer `.sql`-Datei eines
  Codeordners ist *verifiziert*; DDL in der Dokumentation ist *dokumentiert*. Der standardmässige Abruf umfasst verifizierte und dokumentierte Fakten; abgeleitete
  Fakten erfordern `includeInferred=true` und werden gekennzeichnet.
- **Herkunft**: Projekt, Quellordner, Pfad, Zeilenbereich, Git-Branch und Commit sowie die Angabe, ob die Datei nicht committete Änderungen enthielt.

## Suche und Abruf {#search-and-retrieval}

Die Stichwortsuche (FTS5 auf SQLite, `tsvector` auf PostgreSQL) und die semantische Suche (ein exakter SIMD-Scan der Vektor-Snapshots im Arbeitsspeicher auf
SQLite, pgvector auf PostgreSQL) werden pro Projektdatenbank ausgeführt. Der Hybridmodus führt die beiden Listen mit Reciprocal Rank Fusion zusammen. Wenn die Abfrage
ein Symbol nennt, das eine Quelldatei unter den Ergebnissen definiert (deren Dateiname oder eine indizierte Entität), verlieren Treffer in Testdateien einen kleinen,
konfigurierbaren Anteil ihres Werts (*Einstellungen → Suchstandards → Abwertung von Testdateien*, standardmässig 10 %, 0 = aus), damit die Definition
vor ihren Tests erscheint; Abfragen zu Tests sind nicht betroffen (`TestFiles`, [Definitionen vor ihren Tests](../user-guide/search.mdx#definitions-before-tests)).
Ergebnisse werden pro Dokument gruppiert und seitenweise angezeigt; projektübergreifend führt der Router die Ranglisten der einzelnen Datenbanken wie [oben](#storage) beschrieben zusammen. Graphabfragen
(Abhängigkeiten, Auswirkungsanalyse, Beziehungen zwischen Entitäten) durchlaufen aufgelöste Beziehungen mit Sicherheitsfiltern per Breitensuche und mit
Grenzen für Tiefe und Knotenzahl.

### Der Graph-Explorer {#the-graph-explorer}

Der Explorer (`/graph` in der Benutzeroberfläche, `/api/v1/graph/explorer/…`, die MCP-Tools `get_architecture_map`, `get_file_dependencies` und
`get_cross_project_map`) basiert ausschliesslich auf indizierten, durch Quellen belegten Fakten. Seine Ansichten sind im Benutzerhandbuch beschrieben
([Graph-Explorer](../user-guide/graph-explorer.mdx)); die internen Details:

- **Knoten-IDs** sind projektqualifiziert und stabil: `e:{project}|{entity key}` (Entitäten), `f:{project}/{source}/{path}` (Dateien), `d:…`
  (Verzeichnisse), `s:…` (Quellordner), `m:…` (Module), `p:{project}` (Projekte). Entitäten verschiedener Projekte werden niemals zusammengeführt,
  auch dann nicht, wenn sie denselben Schlüssel haben. Eine Beziehung verlässt ein Projekt nur, wenn der Linker sie über eine konfigurierte Projektverknüpfung aufgelöst hat;
  projektübergreifend **nur anhand des Namens** aufgelöste Beziehungen werden als abgeleitet ausgewiesen, und Endpunkte mit genau demselben Schlüssel in zwei Projekten,
  die durch eine Verknüpfung vom Typ *hängt ab von* verbunden sind, erscheinen als abgeleitete `implemented_by`-Kante (Auflösung `link-key`).
- **Architekturrollen** tragen eine `roleCertainty`: *verifiziert*, wenn ein vom Compiler aufgelöster Basistyp die Rolle belegt (`BackgroundService`,
  `IHostedService`, `DbContext`, `ControllerBase`, SignalR-`Hub`) oder der Typ einen Endpunkt bereitstellt, *dokumentiert* für in der
  Dokumentation angegebene Arten, *abgeleitet* für Namenskonventionen (`…Service`, `…Repository`, `…Client`, `Program`, `main`). Modulgrenzen sind
  Ordner auf der obersten Ebene (abgeleitet).
- **Autorisierung.** Für jedes angeforderte Projekt wird die Berechtigung einzeln geprüft; die Daten werden aus seiner eigenen Datenbank gelesen. Beziehungen zu Projekten, die der
  Aufrufer nicht lesen darf, erscheinen als nicht aufgelöste Referenzen. Projekte, bei denen ein Fehler auftritt, werden in `failedProjects` aufgeführt; der Rest wird trotzdem zurückgegeben.
- **Grenzen.** `depth`, `maxNodes` (standardmässig 150, höchstens die konfigurierte Grenze für Graphknoten) und `maxEdges` (standardmässig vier pro Knoten) werden
  durch die Graphgrenzen in den Einstellungen begrenzt; pro Anfrage werden höchstens 40 Knoten erweitert. Pro Anfrage listet der Dateigraph höchstens 20,000 Dateien auf und
  analysiert die Abhängigkeiten von höchstens 600 Dateien; jede Ansicht liest höchstens 30,000 Entitätsschlüssel und 60,000 Beziehungszeilen; die Architekturkarte
  behält höchstens 400 Komponenten pro Projekt. Wird eine Grenze erreicht, weist das Ergebnis darauf hin (`truncated`, `omittedNodes`, `omittedEdges`,
  `scanLimitReached`, Hinweise).
- **Zustandslos und zwischengespeichert.** Die Anfrage enthält den vollständigen Ansichtszustand (Links können geteilt werden). Zyklen werden im zurückgegebenen
  Graphen erkannt (stark zusammenhängende Komponenten, bis zu 20 werden aufgelistet, Kanten werden mit `inCycle` markiert). Vollständige Ergebnisse werden pro
  Aufrufer, lesbaren Projekten, Anfrage und Wissensgeneration für 90 Sekunden zwischengespeichert; Teilergebnisse und die projektübergreifende Karte werden nicht zwischengespeichert.
- **Zeichenfläche.** Cytoscape.js (MIT), selbst gehostet unter `wwwroot/lib/cytoscape`, mit einem deterministischen Layout. Die Tabellenansicht ist die
  vollständige barrierefreie Alternative und ersetzt die Zeichenfläche unterhalb von 720 px.

`tests/ContextIndex.IntegrationTests/Performance/GraphExplorerPerformanceTests.cs` prüft jede Ansicht anhand eines synthetischen Projekts mit
4,000 Dateien (4,000 Klassen, 20,000 Methoden, 40,000 Aufrufe).

## Die Chat-Laufzeit {#the-chat-runtime}

Der optionale KI-Chat (standardmässig ausgeschaltet) befindet sich in `ContextIndex.Modules.Chat`. Das für Benutzer sichtbare Verhalten ist unter
[KI-Chat](../user-guide/ai-chat.mdx) und [Lokale KI-Modelle](../user-guide/local-ai-models) beschrieben.

```mermaid
flowchart LR
    Q[Question] --> Scope[Scope and model<br/>permissions re-checked]
    Scope --> Ev[EvidenceRetriever<br/>hybrid search, P1 ...]
    Scope --> Tools[Project tools<br/>D1, D2 ...]
    Scope --> Web[Web search<br/>W1 ..., optional]
    Ev --> Prompt[PromptBuilder]
    Tools --> Prompt
    Web --> Prompt
    Prompt --> Rt[ChatModelRuntime<br/>slots, queues, residency]
    Rt --> L[LlamaCppChatBackend]
    Rt --> O[Ollama and OpenAI-compatible<br/>endpoint backends]
    Rt --> Att[AnswerAttribution<br/>citations validated]
```

- **RAG-Pipeline** (`Rag/`): `QuestionAnalyzer` (Sprache, Abrufabfrage, Bezeichner), `EvidenceRetriever` (hybride Suche in den
  eigenen Datenbanken der Projekte mit einer begrenzten Erweiterung über Beziehungen, höchstens zwei Textstellen pro Dokument, ausgewogen über die Projekte verteilt),
  `SecretRedactor`, `MemoryNotes`, `ReplyLanguage`, `PromptBuilder` (Quellen sind nicht vertrauenswürdige Daten: jede wird in ein `<source …>`-Element
  eingeschlossen, dessen schliessendes Tag eine zufällige Nonce pro Anfrage trägt) und `AnswerAttribution` (jede Quellenmarkierung wird anhand
  der dem Modell übergebenen Quellen validiert; unbekannte IDs werden als nicht verifiziert markiert).
- **Projekt-Tools** (`Tools/`): schreibgeschützte Tools, die das Modell aufrufen darf, mit Autorisierung pro Projekt und Aufruf; auch die Projektstruktur und die
  Versionshinweise stehen als Tools zur Verfügung. Das Modell kann weder Code, Befehle oder Abfragen ausführen noch Links öffnen oder Dateien ändern.
- **`ChatModelRuntime`** (`Runtime/`) ist die einzige gemeinsam genutzte Laufzeit des Prozesses. Die Laufzeit verwaltet den Zustand pro Modell: parallele Generierungen pro Modell
  und eine serverweite Grenze, eine Warteschlange pro Modell, mehrere im Arbeitsspeicher gehaltene Modelle innerhalb eines Speicherbudgets, automatisches Laden, Entladen des am längsten
  nicht mehr verwendeten inaktiven Modells, sofern erlaubt, Energiesparen, Ladefortschritt und das Modellereignisprotokoll. Vor jedem Laden wird die Platzierung
  bestimmt (`ModelPlacementResolver`): die festgelegte GPU oder die CPU, andernfalls die automatische Auswahl; ein `model-placement`-Plugin kann eine
  Aufteilung der Schichten oder mehrere Replikate planen.
- **Backends** implementieren `IChatBackend`: `LlamaCppChatBackend` (`ContextIndex.Infrastructure.LlamaCpp`, GGUF-Dateien im Prozess, CPU oder
  das Vulkan-Backend von llama.cpp, ein GPU-Selbsttest pro Gerät) und die Endpunkt-Backends `OllamaChatBackend` und
  `OpenAiCompatibleChatBackend` (`ContextIndex.Infrastructure/Chat`). Die LLamaSharp-Assembly und die native Bibliothek werden bei der
  ersten Generierung eines aktivierten Chats geladen, niemals beim Start.
- **Antworten im Hintergrund** (`Background/ChatAnswerManager`): Antworten werden auch nach dem Verlassen der Seite weiter generiert und nach einem
  Neustart wiederhergestellt (`ChatAnswerRecovery`). Das Streaming erfolgt über SignalR zur Seite und als Server-Sent Events zur API.

Nur angemeldete Browsersitzungen und, über die HTTP-API, API-Schlüssel mit dem Scope `write` oder `admin` können den Chat nutzen (schreibgeschützte Schlüssel und OAuth-Token nicht), Unterhaltungen sind nur für ihren Besitzer zugänglich, und bei jeder
Frage werden die Projektberechtigungen erneut geprüft.

## MCP {#mcp}

`ContextIndex.Mcp` enthält die Tools (`KnowledgeTools`, jedes Tool ist schreibgeschützt), die Serveranweisungen und die Telemetrie
(`McpTelemetry`). Beide Transportarten verwenden dieselbe Tool-Klasse:

| Transport | Host | Zugriff |
|---|---|---|
| stdio | `contextindex mcp` (`AddContextIndexMcpStdio`) | Der lokale Lesezugriff: der Index auf diesem Rechner, schreibgeschützt, ändert niemals das Schema. |
| Streamable HTTP | `/mcp` im Webhost | API-Schlüssel oder OAuth-Zugriffstoken; die Projektberechtigungen des Aufrufers gelten. |

Die Tools, ihre Parameter und Ergebnisse: [Tool-Referenz](../mcp/tools.md); Clients verbinden: [Einen Coding-Agenten verbinden](../mcp/connect-a-client.md).

## Die HTTP-API {#the-http-api}

`ContextIndex.Api` stellt die versionierte API unter `/api/v1` als Minimal APIs bereit (`ApiEndpoints.cs` und eine Datei pro Bereich), validiert
Parameter, beantwortet Fehler als Problem Details (`ApiProblems.cs`) und beschreibt sich selbst als OpenAPI-Dokument (`/openapi/v1.json`, die
lokalisierte Referenz unter `/api/docs`). Die Authentifizierung (Sitzungscookie, API-Schlüssel, OAuth-Bearer-Token) und die CSRF-Regel werden vom Webhost
behandelt (`src/ContextIndex.Web/Security`). Siehe [HTTP-API](../http-api/index.md).

## Der Plugin-Host {#the-plugin-host}

Plugins sind standardmässig deaktiviert. Die Hostseite befindet sich in `ContextIndex.Infrastructure/Plugins`:

| Typ | Rolle |
|---|---|
| `PluginPackageScanner` | Erkennt Pakete und liest deren Metadaten; es wird kein Plugin-Code ausgeführt. |
| `PluginApproval`, `PluginApprovalBootstrap`, `PluginTrustStore` | Freigabe anhand des SHA-256 des gesamten Pakets (Konfiguration oder *Administration → Plugins*), vertrauenswürdige Herausgeberschlüssel und Signaturen. |
| `PluginLoader` | Lädt ein freigegebenes Plugin aus verifizierten Bytes in seinen eigenen Ladekontext (nicht entladbar: eine ersetzte Version bleibt bis zu einem Neustart im Speicher). |
| `PluginRuntime` | Verwaltet die geladenen Plugins. Beiträge von Analyzern (Inhalts-, Korpus- und Fragment-Analyzer, Diagrammparser) werden als unveränderliche Snapshots in der `AnalyzerRegistry` veröffentlicht und können zur Laufzeit aktiviert und deaktiviert werden; Quellkonnektoren und Embedding-Anbieter werden beim Start als Dienste für die Dependency Injection registriert, sodass Plugins, die diese beitragen, nach einem Neustart wirksam werden. |
| `PluginPackageInstaller`, `PluginLicenseService`, `PluginAdministrationService` | Installieren, Aktualisieren und Entfernen von Paketen, Lizenzen lizenzierter Plugins, die Administrations-API. |
| `PluginPlacementStrategySource` | Strategien aktiver Plugins zur Modellplatzierung für die Chat-Laufzeit. |

ContextIndex akzeptiert nur Plugins, die von ContextIndex signiert wurden. Bevor das Plugin startet, prüft ein Administrator die angeforderten Berechtigungen und gibt die Installation oder das Update frei.

## Benachrichtigungen für Entwickler {#notifications-for-developers}

Löse ein Ereignis über `INotificationPublisher` aus (`ContextIndex.Core.Notifications`). Neue Ereignistypen werden zu
`NotificationEventTypes`, `NotificationCatalog` und den Ressourcen `NtfType_` / `NtfTitle_` / `NtfBody_` in allen neun Sprachen hinzugefügt
([Lokalisierung](./localization.md)). Die Veröffentlichung löst niemals eine Ausnahme aus.

Die KI-Modelllaufzeit verwendet `IAiModelNotifications` (in jedem Host registriert; ausserhalb des Webhosts ohne Wirkung):

| Methode | Ereignistyp |
|---|---|
| `ModelLoadedAsync(model, device)` | `ai.model.loaded` |
| `ModelUnloadedAsync(model, reason?)` | `ai.model.unloaded` |
| `ModelLoadFailedAsync(model, reason)` | `ai.model.load_failed` |
| `OutOfMemoryAsync(model, device, requiredBytes?, availableBytes?)` | `ai.model.out_of_memory` |
| `EnergySaveUnloadAsync(model, idle)` | `ai.model.energy_save_unload` |
| `DownloadFinishedAsync(model, bytes, userId?)` | `ai.model.download_finished` |
| `DownloadFailedAsync(model, reason, userId?)` | `ai.model.download_failed` |
| `InstanceLoadedAsync`, `InstanceUnloadedAsync`, `InstanceLoadFailedAsync`, `InstanceEnergySaveUnloadAsync` | dieselben Typen, pro Modellinstanz |

- Die instanzbezogenen Methoden schreiben die Instanz-ID des Modells in `NotificationEvent.Data` (`model`, `instance`). Der Kern hat eine Instanz pro
  Modell (`0`); Replikate eines Platzierungs-Plugins fügen dem Text „(instance N)“ hinzu und werden pro Instanz dedupliziert.
- Übergib Modell-IDs oder Anzeigenamen, Gerätenamen und kurze Gründe ohne Dateipfade, Prompts oder Geheimnisse; Texte werden auf eine Zeile mit
  120 Zeichen gekürzt. Der Deduplizierungsschlüssel ist Typ + Modell, sodass ein Modell, bei dem wiederholt Fehler auftreten, einmal pro Zeitfenster gemeldet wird.
- Die Laufzeit sendet ihre Benachrichtigungen im Hintergrund: Eine langsame oder fehlschlagende Benachrichtigung verzögert weder das Laden, Entladen oder eine
  Antwort noch lässt sie diese fehlschlagen. Endpunktmodelle (Ollama, OpenAI-kompatibel) belegen keinen Speicher auf dem Server und lösen keine Benachrichtigungen aus.

Die Kanäle, Berechtigungen und Zustelleinstellungen sind Administrationsthemen: [Benachrichtigungen](../administration/notifications.mdx).

## Verwandte Seiten {#related-pages}

- [Analyzer und Sprachen](./analyzers.md)
- [Datenbankmigrationen](./database-migrations.md)
- [Tests](./testing.md)
- [Aus Visual Studio starten](./visual-studio)
- [Tool-Referenz](../mcp/tools.md) und [HTTP-API](../http-api/index.md)
