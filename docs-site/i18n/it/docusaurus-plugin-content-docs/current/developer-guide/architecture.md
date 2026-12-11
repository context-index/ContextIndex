---
title: "Architettura"
description: "Il monolite modulare: i progetti e le loro dipendenze, l'instradamento dello storage, la pipeline di indicizzazione, la ricerca e il grafo, il runtime della chat, MCP, l'API HTTP e l'host dei plugin."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

ContextIndex è un **monolite modulare** secondo i principi della Clean Architecture: un SDK per plugin e un nucleo di dominio privi di dipendenze, moduli
applicativi con confini chiari, un'infrastruttura specifica per provider e host leggeri. I moduli si chiamano direttamente e comunicano tramite
eventi di dominio all'interno del processo, quindi il prodotto viene distribuito come un unico processo, ma potrebbe essere suddiviso in seguito.

Questa pagina è una mappa per chi inizia a sviluppare sul progetto. Le schermate sono descritte nella [guida utente](../user-guide/index.md), le impostazioni in
[Amministrazione](../administration/index.md); questa pagina spiega come si integrano le varie parti e dove si trova il codice.

## I progetti {#the-projects}

Tutti i progetti applicativi hanno come destinazione **.NET 11** (`net11.0`, `Directory.Build.props`; la versione dell'SDK è fissata da `global.json`). L'SDK per plugin, le
utilità per le licenze, lo strumento per sviluppatori di plugin e i plugin di esempio vengono compilati anche per `net10.0`, in modo che i plugin per la versione precedente di .NET
continuino a compilarsi.

| Progetto | Livello | Responsabilità |
|---|---|---|
| `ContextIndex.Plugins.Sdk` | Contratti | Contratti dei plugin (analizzatori, parser di diagrammi, connettori sorgente, provider di embedding, collocazione dei modelli), modello di analisi, manifesto, SemVer. Nessuna dipendenza. |
| `ContextIndex.Plugins.Licensing` | Contratti | Utilità per plugin con licenza (file di licenza, firme, protezione dall'arretramento dell'orologio). |
| `ContextIndex.Core` | Dominio | Modello di dominio, porte (interfacce come `IKnowledgeIndexReader`), eventi di dominio, versione del prodotto (`ProductInfo`), parser del registro delle modifiche. Inoltra i contratti dei plugin all'SDK. |
| `ContextIndex.Analyzers` | Dominio | Gli analizzatori integrati: Markdown, testo, HTML/SVG, Mermaid, SQL, C# (Roslyn), Dart, l'analizzatore Tree-sitter e il relativo grafo delle chiamate, l'analizzatore strutturale del codice, configurazioni e manifesti di compilazione ([Analizzatori e linguaggi](./analyzers.md)). |
| `ContextIndex.Modules.Projects` | Modulo | Progetti, cartelle sorgente, collegamenti tra progetti: validazione, audit, eventi. |
| `ContextIndex.Modules.Indexing` | Modulo | Pipeline di indicizzazione, rilevamento delle modifiche, registro degli analizzatori, linker, embedding, coordinatore (coda e pianificatore). |
| `ContextIndex.Modules.Knowledge` | Modulo | Ricerca, documenti, gerarchia, attraversamento del grafo, analisi dell'impatto, tabelle, esploratore del grafo. |
| `ContextIndex.Modules.Identity` | Modulo | Utenti, ruoli, permessi sui progetti, chiavi API, ambiti di accesso, audit, configurazione al primo avvio. |
| `ContextIndex.Modules.Reports` | Modulo | Metriche di utilizzo, statistiche, report HTML e PDF. |
| `ContextIndex.Modules.Monitoring` | Modulo | Monitoraggio delle risorse, analisi delle richieste e MCP, log di indicizzazione, qualità della ricerca, avvisi, aggregazioni. |
| `ContextIndex.Modules.Chat` | Modulo | Chat IA: conversazioni, pipeline RAG, strumenti di progetto, ricerca sul web, runtime condiviso dei modelli, catalogo dei modelli. |
| `ContextIndex.Modules.Notifications` | Modulo | Catalogo degli eventi, sottoscrizioni e permessi, dispatcher della coda di uscita, canali e-mail, Telegram, webhook e interni all'app. |
| `ContextIndex.Modules.ClientSync` | Modulo | Agente client: dispositivi, codici di registrazione, progetti personali, origini client e sessioni di sincronizzazione (schema), il criterio dell'agente client e l'avviso agli amministratori. |
| `ContextIndex.Infrastructure` | Infrastruttura | Contesto EF Core e database di gestione, impostazioni, pubblicazione degli eventi, Git, connettori, provider di embedding, runtime dei plugin, instradamento dello storage, backend degli endpoint di chat, aggiornamenti, statistiche di utilizzo. |
| `ContextIndex.Infrastructure.Sqlite` | Infrastruttura | SQLite: archivio della conoscenza (FTS5, ricerca vettoriale SIMD all'interno del processo) e migrazioni EF Core del provider SQLite. |
| `ContextIndex.Infrastructure.PostgreSql` | Infrastruttura | PostgreSQL: archivio della conoscenza (`tsvector`, pgvector HNSW), connettore al server e migrazioni EF Core del provider PostgreSQL. |
| `ContextIndex.Infrastructure.LlamaCpp` | Infrastruttura | Modelli GGUF locali per la chat con llama.cpp tramite LLamaSharp; il runtime nativo viene caricato alla prima generazione, mai all'avvio. |
| `ContextIndex.Api` | Parte dell'host | API HTTP con versionamento (minimal API) e relativo documento OpenAPI ([API HTTP](../http-api/index.md)). |
| `ContextIndex.Mcp` | Parte dell'host | Strumenti MCP di sola lettura (`KnowledgeTools`), usati da entrambi i trasporti ([MCP](../mcp/index.md)). |
| `ContextIndex.Web` | Host | Interfaccia Blazor Server, API, endpoint MCP remoto, autenticazione, attività in background. |
| `ContextIndex.Cli` | Host | Strumento da riga di comando: server MCP stdio, indicizzazione senza interfaccia grafica, amministrazione ([Riferimento CLI](../cli/index.md)). |
| `ContextIndex.AppHost` | Host | Orchestrazione facoltativa con .NET Aspire ([Esecuzione da Visual Studio](./visual-studio#contextindexapphost-net-aspire)). |

### Dipendenze tra progetti {#project-dependencies}

Le frecce rappresentano i `ProjectReference`. I moduli dipendono solo da Core e dai moduli sottostanti; l'infrastruttura implementa le porte e
compone i moduli; gli host si limitano a comporre l'infrastruttura.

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

Le regole che mantengono questa struttura (anche in [Contribuire](./contributing.md#code-guidelines)):

- Core non ha dipendenze oltre all'SDK; i moduli dipendono dalle porte di Core; l'infrastruttura le implementa.
- `ContextIndex.UnitTests` contiene i test degli analizzatori e non deve fare riferimento a EF Core: i test dell'analizzatore C# richiedono che i tipi di EF Core
  non siano risolvibili ([Test](./testing.md#the-four-suites)).
- Le sorgenti indicizzate non vengono mai modificate: cambiano solo i database di ContextIndex.

## Host e composizione {#hosts-and-composition}

Tutti e tre gli host chiamano la stessa radice di composizione, `AddContextIndex` (`src/ContextIndex.Infrastructure/DependencyInjection.cs`), specificando un
tipo di host (`ContextIndexHostKind`):

| Tipo di host | Processo | Cosa compone |
|---|---|---|
| `Web` | `ContextIndex.Web` | Tutto, più i servizi in background (vedi sotto). |
| `Cli` | `contextindex <command>` | I moduli all'interno del processo, **senza** pianificazione in background: `contextindex index` esegue direttamente la pipeline. |
| `McpStdio` | `contextindex mcp` | Recupero dei dati in sola lettura. Il server MCP locale non crea né aggiorna mai uno schema ([Migrazioni del database](./database-migrations.md#who-applies-migrations)). |

### Attività in background nell'host web {#background-work-in-the-web-host}

Solo l'host web esegue servizi ospitati:

| Servizio | Scopo |
|---|---|
| `IndexingCoordinator` | Coda persistente di indicizzazione (salvata sotto forma di esecuzioni), accorpamento, pianificatore a intervalli, osservatori del file system con debounce, recupero delle esecuzioni interrotte all'avvio. Per impostazione predefinita esegue due esecuzioni di indicizzazione contemporaneamente (`ContextIndex:Monitoring:Budgets:MaxConcurrentIndexingRuns`, al massimo 16): i progetti hanno database propri, quindi progetti diversi vengono indicizzati in parallelo. |
| `StorageJobRunner` | Spostamento di un progetto in un altro database e processi di reindicizzazione. |
| `DatabaseConnectorHealthMonitor`, `FirstRunConnectorImport` | Verifica dello stato della connessione PostgreSQL salvata; importazione di una connessione fornita durante la configurazione al primo avvio. |
| `NotificationDispatcher` | Coda di uscita persistente `ci_notification_deliveries` con nuovi tentativi e attese progressive. |
| `ResourceMonitor`, `AlertEvaluator`, `MetricRollupService`, `TelemetryFlushService` | Risorse di sistema, avvisi, aggregazioni delle metriche e telemetria delle richieste/MCP. |
| `UsageFlushService`, `UsageStatisticsBackgroundService` | Metriche di utilizzo; statistiche di utilizzo anonime. |
| `ChatRuntimeMaintenanceService`, `ModelEventFlushService` | Risparmio energetico e manutenzione dei modelli di chat caricati; registro degli eventi dei modelli. |
| `UpdateCheckBackgroundService` | Controllo facoltativo degli aggiornamenti. |
| `MaintenanceService` | Manutenzione giornaliera della conservazione dei dati. |
| `PluginAuditFlushService`, `ServiceLifecycleNotifier` | Eventi dei plugin registrati prima che il database fosse pronto; notifiche di avvio e arresto del servizio. |

### Eventi di dominio {#domain-events}

`ContextIndex.Core.Events` definisce gli eventi interni al processo (`IndexRunQueued`, `IndexRunStarted`, `IndexRunProgressed`,
`IndexRunCompleted`, `ProjectChanged`, `SettingsChanged`, `ModelInstalled`) e il publisher `IDomainEventPublisher`. I gestori
implementano `IDomainEventHandler<TEvent>` e vengono registrati nel metodo `Add…Module` del modulo; gli errori dei gestori vengono registrati nei log e non
si propagano mai al publisher. Ad esempio, il coordinatore di indicizzazione gestisce `ProjectChanged` e `SettingsChanged` per ripianificare i progetti.

### Blazor Server e il dispatcher del circuito {#blazor-server-and-the-circuit-dispatcher}

L'interfaccia interattiva usa Blazor Server. Il dispatcher di un circuito gestisce eventi, rendering e navigazioni uno alla volta, e
Microsoft.Data.Sqlite, EF Core su SQLite e l'inferenza ONNX eseguono le operazioni «asincrone» in modo sincrono, quindi una query lenta sul dispatcher bloccherebbe
ogni clic di quell'utente. Per questo le pagine non eseguono mai il lavoro dei servizi sul dispatcher:

- Le pagine derivano da `AppComponentBase` e chiamano i servizi tramite `QueryAsync` / `ExecuteAsync` (con un limite di operazioni per utente) oppure
  `WithServicesAsync` / `InBackgroundAsync`. Eseguono il lavoro nel pool di thread (`CircuitWork`) e smettono di attenderne il completamento quando si lascia
  la pagina; i risultati vengono assegnati dopo l'`await`, di nuovo sul dispatcher.
- La ricerca globale della barra superiore (`ContextIndex.Web.QuickSearch`) esegue i propri gruppi allo stesso modo, con un token di annullamento per ogni
  pressione di tasto, così una query superata da una successiva si interrompe subito (su SQLite tramite `sqlite3_interrupt`).

## Storage: un database di gestione, un database per progetto {#storage}

Un **database di gestione** (SQLite o PostgreSQL, uno per installazione) contiene utenti, ruoli, permessi, chiavi API, dati OAuth
(OpenIddict), progetti, cartelle sorgente, collegamenti tra progetti, esecuzioni di indicizzazione, diagnostica, audit, utilizzo, impostazioni, approvazioni dei plugin, il
profilo del connettore al database, le assegnazioni dei database ai singoli progetti e i processi di storage. Il relativo schema è versionato tramite migrazioni EF Core
([Migrazioni del database](./database-migrations.md)).

La **conoscenza del progetto** (documenti, chunk, sezioni, entità, relazioni, vettori) risiede in un database per progetto: un file SQLite
gestito in `<data>/projects`, oppure un database PostgreSQL predisposto tramite l'unica connessione PostgreSQL salvata. I progetti creati
prima dell'introduzione dei database per progetto e le installazioni in modalità compatibilità (`ContextIndex:Storage:AllowSharedStorage`) usano le tabelle
della conoscenza condivise (`kn_*`) del database di gestione. Le tabelle della conoscenza hanno una versione dello schema propria (`kn_meta.schema_version`).

```mermaid
flowchart LR
    Modules["Modules<br/>(search, graph, chat, MCP, API)"] -->|IKnowledgeIndexReader / Writer| Router[KnowledgeStoreRouter]
    Router -->|project id: active database| Pool[KnowledgeStorePool]
    Router -->|id: storage slot| Pool
    Pool --> S1[("SQLite file<br/>data/projects/docs-8f4c1c76.db")]
    Pool --> P1[("PostgreSQL database<br/>ci_orders_3f2a9c1b07")]
    Pool --> Shared[("Shared kn_* tables<br/>in the management database")]
```

- **`KnowledgeStoreRouter`** è l'unico archivio logico visibile ai moduli (`IKnowledgeIndexReader` / `IKnowledgeIndexWriter`). Le chiamate relative a un progetto
  vengono indirizzate al database **attivo** del progetto; le chiamate per ID vengono instradate in base allo slot di storage codificato nell'ID; le letture su più progetti vengono distribuite
  tra i database dei progetti con un limite di concorrenza. Le righe vengono restituite esclusivamente dal database attivo di un progetto, quindi le
  copie obsolete rimaste in un altro database vengono nascoste.
- **Unione delle classifiche.** Gli elenchi con punteggi confrontabili (lo stesso motore di ricerca full-text, oppure la similarità del coseno dello stesso modello di embedding)
  vengono uniti in base al punteggio; i punteggi degli elenchi per parole chiave provenienti da più database dello stesso motore vengono prima ricalcolati usando statistiche dell'intero corpus (IDF dell'intero
  corpus, lunghezze dei chunk rinormalizzate). Entrambi i motori calcolano il BM25 di FTS5 sugli stessi token (versione 2 dello schema della conoscenza), quindi gli elenchi per parole chiave di SQLite e
  PostgreSQL producono lo stesso ordinamento; gli elenchi con scale diverse (ricerca per parole chiave rispetto a quella semantica, modelli di embedding diversi) vengono combinati in base alla
  posizione (reciprocal-rank fusion). I database che presentano errori o risultano lenti vengono segnalati per progetto (`failedProjects`) e ignorati.
- **`KnowledgeStorePool`** apre i database dei progetti al primo utilizzo (lo schema viene verificato una volta per processo), li condivide tra i chiamanti,
  li chiude dopo `ContextIndex:Storage:IdleCloseMinutes` (valore predefinito 10) di inutilizzo e chiude quelli usati meno di recente quando si supera
  `ContextIndex:Storage:MaxOpenDatabases` (valore predefinito 64). La chiusura libera le connessioni del pool, le cache e le istantanee vettoriali in memoria di SQLite; un database non viene mai chiuso
  mentre è concesso in uso. Per PostgreSQL, le connessioni inattive dei database inattivi vengono chiuse quando si supera il limite di connessioni.
- **Gli ID della conoscenza** contengono lo slot del database nei bit più significativi: `id = slot × 2^40 + local id`. Le tabelle condivise occupano lo slot 0 (gli ID delle
  installazioni precedenti non cambiano), i database dedicati usano gli slot 1–8191 e gli ID rimangono inferiori a 2^53 (rappresentabili esattamente in JavaScript e JSON).
  Dopo lo spostamento di un progetto in un altro database, i suoi ID cambiano; i percorsi e le chiavi delle entità rimangono invariati, quindi i client citano `project/source/path:lines` oppure
  le chiavi delle entità (`KnowledgeIds.cs`).
- **SQLite** usa WAL, `busy_timeout`, letture con mappatura in memoria e un unico writer interno al processo per file, quindi progetti diversi vengono indicizzati in parallelo.
  **PostgreSQL** usa un `tsvector` con i token di FTS5 (`kn_chunks.search_vector`, scritto da `PostgresFullText`, indice GIN) con ordinamento basato sul
  BM25 di FTS5, e pgvector con un indice HNSW per modello di embedding
  ([Ricerca per parole chiave su PostgreSQL](../administration/database.mdx#keyword-search-on-postgresql)).

La scelta tra i due, la connessione, la predisposizione dei database e lo spostamento dei progetti sono argomenti di amministrazione:
[Database](../administration/database.mdx) e [Connessioni ai database](../administration/database-connections.mdx).

## La pipeline di indicizzazione {#the-indexing-pipeline}

`IndexingPipeline` (`ContextIndex.Modules.Indexing/Pipeline`) trasforma in conoscenza i file delle cartelle sorgente di un progetto. Un
lease per progetto (`ProjectIndexLease`) assicura che ogni progetto venga indicizzato da una sola esecuzione alla volta, anche tra l'host web e la CLI.

```mermaid
flowchart LR
    A[Connector<br/>lists files] --> B[Change detection<br/>blob id, size and mtime, SHA-256]
    B --> C[Analyzers<br/>content, fragment, corpus]
    C --> D[Storage<br/>atomic replace per document]
    D --> E[Linker<br/>resolve relation targets]
    E --> F[Embeddings<br/>missing vectors per model]
    F --> G[(Project database)]
```

1. **Sorgenti.** Un connettore elenca i file di una cartella: una directory di lavoro Git (`git ls-files`, rispetta `.gitignore`, segnala i file
   con modifiche non sottoposte a commit, supporta i worktree collegati), un ref Git o un mirror privato di un repository remoto (legge i blob sottoposti a commit, mai l'albero
   di lavoro) oppure il normale file system (con analisi di `.gitignore`). La selezione dei file (`FileSelection/FileFilter.cs`) applica gli elenchi di estensioni, le
   esclusioni e le regole per i file contenenti segreti.
2. **Rilevamento delle modifiche.** Gli ID dei blob Git oppure le dimensioni e la data di modifica permettono di saltare i file invariati; un hash SHA-256 del contenuto conferma una modifica. I file
   eliminati vengono rimossi solo dopo una scansione completa; le rinomine vengono rilevate tramite l'hash del contenuto (i relativi embedding vengono riutilizzati).
3. **Analisi.** Gli analizzatori pertinenti vengono eseguiti in isolamento, con timeout e un circuit breaker. I blocchi di codice delimitati e i blocchi HTML nella
   documentazione vengono indirizzati agli analizzatori di frammenti (SQL, Mermaid, HTML). Gli analizzatori di corpus (C# con Roslyn, manifest di compilazione) esaminano un'intera
   cartella. Ogni analizzatore restituisce entità, relazioni con il relativo grado di certezza, sezioni e chunk con intervalli di righe esatti. I linguaggi con una
   grammatica Tree-sitter (TypeScript, Python, Java, Go, Rust, C/C++, ...) vengono gestiti dall'analizzatore `tree-sitter` e le relative chiamate tra
   file dall'analizzatore di corpus `tree-sitter-calls`; gli altri linguaggi (Kotlin, Swift, PowerShell, ...) dall'analizzatore strutturale `code`,
   che funge anche da ripiego per l'analizzatore Tree-sitter, e i formati di configurazione dall'analizzatore `config`. La versione
   dell'analizzatore fa parte dell'impronta di ogni documento, quindi una nuova versione dell'analizzatore analizza nuovamente i relativi file. Dettagli:
   [Analizzatori e linguaggi](./analyzers.md).
4. **Archiviazione.** Un documento, con i relativi chunk, sezioni e fatti, viene sostituito in modo atomico. I fatti sono suddivisi in base all'origine (`file`,
   `corpus:<analyzer>`, `linker:mentions`).
5. **Collegamento** (`KnowledgeLinker`, `EntityResolver`). Le destinazioni delle relazioni vengono risolte all'interno del progetto e dei progetti collegati: prima tramite
   chiave esatta, poi tramite nome univoco (`resolution: name`), altrimenti vengono classificate come `ambiguous`, `unresolved` o `external`. Le relazioni potenziali (menzioni nel testo,
   etichette dei diagrammi) vengono aggiunte come *inferite*.
6. **Embedding** (`EmbeddingIndexer`). I vettori mancanti vengono calcolati per coppia (modello, hash del testo); modelli diversi non condividono mai uno spazio
   vettoriale e l'embedding di un testo invariato non viene mai ricalcolato. Il provider ONNX integrato esegue l'inferenza su ogni testo senza padding (dimensione del batch 1), con
   operatori a thread singolo, ed elabora contemporaneamente un testo per core fisico in una sessione condivisa, così i vettori non dipendono dai
   testi presenti nella stessa chiamata e sono riproducibili; una query di ricerca durante l'indicizzazione non attende il batch di indicizzazione.

Tentativi successivi (`RetryPolicy`), annullamento, avanzamento (`IndexProgressTracker`, l'evento `IndexRunProgressed`) e diagnostica per file fanno parte
della pipeline; il budget CPU per l'indicizzazione ne limita il ritmo (`IIndexingThrottle`).

### L'analizzatore incrementale di corpus C# {#the-incremental-c-corpus-analyzer}

L'analizzatore di corpus C# è incrementale (`IIncrementalCorpusAnalyzer`). Continua a compilare tutti i file della cartella, ma dopo una modifica
estrae nuovamente i fatti solo per i file modificati e per quelli che citano il nome di una dichiarazione modificata:

- Confronta la **superficie delle dichiarazioni** precedente con quella attuale (firme, attributi, inizializzatori dei campi; esclude corpi, commenti e
  spazi bianchi). Una modifica limitata al corpo comporta una nuova analisi del solo file modificato; la rinomina, la modifica del tipo o la rimozione di un membro comporta anche una nuova analisi di ogni file che
  ne menziona il nome, in modo che le relazioni di chiamata dei chiamanti vengano rimosse o reindirizzate.
- Le modifiche il cui effetto non può essere ricostruito tramite i nomi attivano un'analisi completa: tipi base, operatori, indicizzatori e delegati, direttive using globali,
  membri associati tramite pattern del linguaggio (`GetEnumerator`, `Deconstruct`, operatori di query, …), modifiche alle intestazioni dei tipi da cui derivano altri
  tipi e modifiche che coinvolgono più della metà dei file.
- I fatti di EF Core (entità, mapping `ToTable` / `[Table]`) vengono conservati per file nello stato dell'analizzatore (`kn_meta`, chiave
  `corpus-state:<analyzer>:<folder>`); quando cambiano, i file che li dichiarano e tutti i DbContext vengono analizzati nuovamente. Lo stato viene cancellato
  durante la scrittura dei fatti e quando un'analisi fallisce, quindi un'esecuzione interrotta è seguita da un'analisi completa; una ricostruzione completa lo ignora.

La selezione basata sui nomi è un'approssimazione conservativa, verificata nei test confrontandola con analisi complete, e non costituisce una prova; una
ricostruzione completa ricava nuovamente tutto. La diagnostica dei file che non vengono analizzati nuovamente non viene riportata una seconda volta.

## Il modello della conoscenza {#the-knowledge-model}

- **Le chiavi delle entità** sono normalizzate e stabili per progetto: `table:sales.orders`, `column:sales.orders.customerid`,
  `type:myapp.orders.orderservice`, `method:myapp.orders.orderservice.save(order)`, `endpoint:get /api/orders/{id}`,
  `document:docs/orders.md`, `section:docs/orders.md#l12`. I riferimenti basati solo sul nome usano `any:<name>`.
- **La certezza** è associata a ogni definizione di entità e relazione e non viene mai innalzata: `verified` (parser o compilatore),
  `documented` (dichiarato nella documentazione), `inferred` (potenziale, basato sul nome; solo su richiesta), `unknown`. Il DDL in un file `.sql` di una
  cartella di codice è *verificato*; il DDL nella documentazione è *documentato*. Il recupero predefinito include i fatti verificati e documentati; i fatti inferiti
  richiedono `includeInferred=true` e sono contrassegnati come tali.
- **Provenienza**: progetto, cartella sorgente, percorso, intervallo di righe, branch e commit Git e presenza di modifiche non sottoposte a commit nel file.

## Ricerca e recupero {#search-and-retrieval}

La ricerca per parole chiave (FTS5 su SQLite, `tsvector` su PostgreSQL) e la ricerca semantica (una scansione SIMD esatta di snapshot vettoriali in memoria su
SQLite, pgvector su PostgreSQL) vengono eseguite sul database di ciascun progetto. La modalità ibrida combina i due elenchi tramite reciprocal-rank fusion. Quando la query
cita un simbolo definito da un file sorgente presente nei risultati (il nome del file o un'entità indicizzata), il punteggio delle corrispondenze nei file di test viene ridotto di una piccola
quota configurabile (*Impostazioni → Impostazioni predefinite di ricerca → Penalità dei file di test*, valore predefinito 10 %, 0 = disattivata), così la definizione si posiziona
prima dei relativi test; le query sui test non sono interessate (`TestFiles`, [Le definizioni prima dei relativi test](../user-guide/search.mdx#definitions-before-tests)).
I risultati vengono raggruppati per documento e paginati; tra progetti, il router unisce le classifiche dei singoli database come descritto [sopra](#storage). Le query
sul grafo (dipendenze, analisi dell'impatto, relazioni tra entità) attraversano le relazioni risolte con filtri di certezza, con una visita in ampiezza e
limiti di profondità e numero di nodi.

### Esplora grafo {#the-graph-explorer}

Esplora grafo (`/graph` nell'interfaccia, `/api/v1/graph/explorer/…`, gli strumenti MCP `get_architecture_map`, `get_file_dependencies` e
`get_cross_project_map`) è costruito esclusivamente a partire da fatti indicizzati e supportati dalle sorgenti. Le sue viste sono descritte nella guida utente
([Esplora grafo](../user-guide/graph-explorer.mdx)); i dettagli interni:

- **Gli ID dei nodi** sono qualificati dal progetto e stabili: `e:{project}|{entity key}` (entità), `f:{project}/{source}/{path}` (file), `d:…`
  (directory), `s:…` (cartelle sorgente), `m:…` (moduli), `p:{project}` (progetti). Le entità di progetti diversi non vengono mai unite,
  nemmeno quando condividono una chiave. Una relazione esce da un progetto solo quando il linker l'ha risolta tramite un collegamento tra progetti configurato;
  le relazioni risolte tra progetti **solo per nome** vengono riportate come inferite e gli endpoint con esattamente la stessa chiave in due progetti
  connessi da un collegamento *dipende da* appaiono come un arco `implemented_by` inferito (risoluzione `link-key`).
- **I ruoli architetturali** hanno una `roleCertainty`: *verificata* quando un tipo base risolto dal compilatore dimostra il ruolo (`BackgroundService`,
  `IHostedService`, `DbContext`, `ControllerBase`, `Hub` di SignalR) oppure il tipo espone un endpoint, *documentata* per le tipologie dichiarate nella
  documentazione, *inferita* per le convenzioni di denominazione (`…Service`, `…Repository`, `…Client`, `Program`, `main`). I confini dei moduli corrispondono alle
  cartelle di primo livello (inferiti).
- **Autorizzazione.** L'accesso a ogni progetto richiesto viene autorizzato singolarmente e i dati vengono letti dal relativo database; le relazioni verso progetti che il
  chiamante non può leggere appaiono come riferimenti non risolti. I progetti per cui si verifica un errore sono elencati in `failedProjects`; il resto viene comunque restituito.
- **Limiti.** `depth`, `maxNodes` (valore predefinito 150, al massimo il limite configurato per i nodi del grafo) e `maxEdges` (valore predefinito quattro per nodo) sono vincolati
  dai limiti del grafo definiti nelle impostazioni; vengono espansi al massimo 40 nodi per richiesta. Per ogni richiesta, il grafo dei file elenca al massimo 20.000 file e
  analizza le dipendenze di un massimo di 600; ogni vista legge al massimo 30.000 chiavi di entità e 60.000 righe di relazioni; la mappa dell'architettura
  mantiene al massimo 400 componenti per progetto. Quando viene raggiunto un limite, il risultato lo segnala (`truncated`, `omittedNodes`, `omittedEdges`,
  `scanLimitReached`, note).
- **Senza stato e con cache.** La richiesta contiene lo stato completo della vista (i link sono condivisibili). I cicli vengono rilevati nel grafo
  restituito (componenti fortemente connesse, fino a 20 elencate, archi contrassegnati con `inCycle`). I risultati completi vengono memorizzati nella cache per 90 secondi per
  chiamante, progetti leggibili, richiesta e generazione della conoscenza; i risultati parziali e la mappa tra progetti non vengono memorizzati nella cache.
- **Canvas.** Cytoscape.js (MIT), ospitato localmente in `wwwroot/lib/cytoscape`, con un layout deterministico. La vista tabellare è
  l'alternativa accessibile completa e sostituisce il canvas sotto i 720 px.

`tests/ContextIndex.IntegrationTests/Performance/GraphExplorerPerformanceTests.cs` verifica ogni vista su un progetto sintetico di
4.000 file (4.000 classi, 20.000 metodi, 40.000 chiamate).

## Il runtime della chat {#the-chat-runtime}

La chat IA facoltativa (disattivata per impostazione predefinita) si trova in `ContextIndex.Modules.Chat`. Il comportamento visibile all'utente è descritto in
[Chat IA](../user-guide/ai-chat.mdx) e [Modelli IA locali](../user-guide/local-ai-models).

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

- **Pipeline RAG** (`Rag/`): `QuestionAnalyzer` (lingua, query di recupero, identificatori), `EvidenceRetriever` (ricerca ibrida nei
  database dei progetti con un'espansione limitata delle relazioni, al massimo due passaggi per documento, bilanciati tra i progetti),
  `SecretRedactor`, `MemoryNotes`, `ReplyLanguage`, `PromptBuilder` (le sorgenti sono dati non attendibili: ciascuna viene racchiusa in un elemento `<source …>`
  il cui tag di chiusura contiene un nonce casuale per richiesta) e `AnswerAttribution` (ogni marcatore di citazione viene convalidato rispetto
  alle sorgenti fornite al modello; gli ID sconosciuti vengono segnalati come non verificati).
- **Strumenti di progetto** (`Tools/`): strumenti di sola lettura che il modello può chiamare, autorizzati per progetto e per chiamata; anche la struttura del progetto e le
  note di rilascio sono strumenti. Il modello non può eseguire codice, comandi o query, aprire link o modificare file.
- **`ChatModelRuntime`** (`Runtime/`) è l'unico runtime condiviso del processo. Mantiene lo stato per ogni modello: generazioni parallele per modello
  e un limite globale del server, una coda per modello, più modelli residenti entro un budget di memoria, caricamento automatico, scaricamento dalla memoria del modello
  inattivo usato meno di recente quando consentito, risparmio energetico, avanzamento del caricamento e registro degli eventi del modello. Prima di ogni caricamento viene
  determinata l'assegnazione (`ModelPlacementResolver`): la GPU fissata o la CPU, altrimenti la scelta automatica; un plugin `model-placement` può pianificare una
  suddivisione dei layer o più repliche.
- **Backend** che implementano `IChatBackend`: `LlamaCppChatBackend` (`ContextIndex.Infrastructure.LlamaCpp`, file GGUF nello stesso processo, CPU oppure
  backend Vulkan di llama.cpp, un autotest GPU per dispositivo) e i backend per endpoint `OllamaChatBackend` e
  `OpenAiCompatibleChatBackend` (`ContextIndex.Infrastructure/Chat`). L'assembly LLamaSharp e la libreria nativa vengono caricati alla
  prima generazione di una chat abilitata, mai all'avvio.
- **Risposte in background** (`Background/ChatAnswerManager`): la generazione delle risposte prosegue quando lasci la pagina e le risposte vengono recuperate dopo un
  riavvio (`ChatAnswerRecovery`). Lo streaming raggiunge la pagina tramite SignalR e l'API sotto forma di eventi inviati dal server.

Solo le sessioni del browser con accesso effettuato e, tramite l'API HTTP, le chiavi API con ambito `write` o `admin` possono usare la chat (non le chiavi in sola lettura né i token OAuth), le conversazioni sono private per il loro proprietario e ogni
domanda comporta una nuova verifica dei permessi sui progetti.

## MCP {#mcp}

`ContextIndex.Mcp` contiene gli strumenti (`KnowledgeTools`, tutti di sola lettura), le istruzioni del server e la telemetria
(`McpTelemetry`). Entrambi i trasporti usano la stessa classe di strumenti:

| Trasporto | Host | Accesso |
|---|---|---|
| stdio | `contextindex mcp` (`AddContextIndexMcpStdio`) | Il lettore locale: l'indice su questa macchina, di sola lettura, non modifica mai lo schema. |
| Streamable HTTP | `/mcp` nell'host web | Chiavi API o token di accesso OAuth; si applicano i permessi del chiamante sui progetti. |

Gli strumenti, i relativi parametri e risultati: [Riferimento degli strumenti](../mcp/tools.md); connessione dei client: [Collega un agente di programmazione](../mcp/connect-a-client.md).

## L'API HTTP {#the-http-api}

`ContextIndex.Api` mappa l'API con controllo delle versioni sotto `/api/v1` come API minime (`ApiEndpoints.cs` e un file per area), convalida i
parametri, restituisce gli errori nel formato Problem Details (`ApiProblems.cs`) e si descrive tramite un documento OpenAPI (`/openapi/v1.json`, il
riferimento localizzato in `/api/docs`). L'autenticazione (cookie di sessione, chiave API, token bearer OAuth) e la regola CSRF sono gestite dall'host
web (`src/ContextIndex.Web/Security`). Vedi [API HTTP](../http-api/index.md).

## L'host dei plugin {#the-plugin-host}

I plugin sono disabilitati per impostazione predefinita. Il codice lato host si trova in `ContextIndex.Infrastructure/Plugins`:

| Tipo | Ruolo |
|---|---|
| `PluginPackageScanner` | Individua i pacchetti e ne legge i metadati; non viene eseguito alcun codice dei plugin. |
| `PluginApproval`, `PluginApprovalBootstrap`, `PluginTrustStore` | Approvazione tramite SHA-256 dell'intero pacchetto (configurazione o *Amministrazione → Plugin*), chiavi degli editori attendibili e firme. |
| `PluginLoader` | Carica un plugin approvato a partire da byte verificati nel proprio contesto di caricamento (non scaricabile: una versione sostituita resta in memoria fino a un riavvio). |
| `PluginRuntime` | Gestisce i plugin caricati. I contributi degli analizzatori (analizzatori di contenuto, corpus e frammenti, parser di diagrammi) vengono pubblicati in `AnalyzerRegistry` come snapshot immutabili e possono essere attivati e disattivati a runtime; i connettori delle sorgenti e i provider di embedding diventano servizi di dependency injection all'avvio, quindi i plugin che li forniscono hanno effetto dopo un riavvio. |
| `PluginPackageInstaller`, `PluginLicenseService`, `PluginAdministrationService` | Installazione, aggiornamento e rimozione dei pacchetti, licenze dei plugin soggetti a licenza, API di amministrazione. |
| `PluginPlacementStrategySource` | Strategie di assegnazione dei modelli fornite dai plugin attivi per il runtime della chat. |

ContextIndex accetta solo i plugin firmati da ContextIndex. Un amministratore verifica i permessi richiesti e approva l’installazione o l’aggiornamento prima che il plugin venga eseguito.

## Notifiche per sviluppatori {#notifications-for-developers}

Genera un evento tramite `INotificationPublisher` (`ContextIndex.Core.Notifications`). I nuovi tipi di evento vengono aggiunti a
`NotificationEventTypes`, `NotificationCatalog` e alle risorse `NtfType_` / `NtfTitle_` / `NtfBody_` in tutte e nove le lingue
([Localizzazione](./localization.md)). La pubblicazione non genera mai eccezioni.

Il runtime dei modelli di IA usa `IAiModelNotifications` (registrato in ogni host; non esegue alcuna operazione al di fuori dell'host web):

| Metodo | Tipo di evento |
|---|---|
| `ModelLoadedAsync(model, device)` | `ai.model.loaded` |
| `ModelUnloadedAsync(model, reason?)` | `ai.model.unloaded` |
| `ModelLoadFailedAsync(model, reason)` | `ai.model.load_failed` |
| `OutOfMemoryAsync(model, device, requiredBytes?, availableBytes?)` | `ai.model.out_of_memory` |
| `EnergySaveUnloadAsync(model, idle)` | `ai.model.energy_save_unload` |
| `DownloadFinishedAsync(model, bytes, userId?)` | `ai.model.download_finished` |
| `DownloadFailedAsync(model, reason, userId?)` | `ai.model.download_failed` |
| `InstanceLoadedAsync`, `InstanceUnloadedAsync`, `InstanceLoadFailedAsync`, `InstanceEnergySaveUnloadAsync` | gli stessi tipi, per istanza del modello |

- I metodi che gestiscono le istanze inseriscono l'ID dell'istanza del modello in `NotificationEvent.Data` (`model`, `instance`). Il nucleo ha una sola istanza per
  modello (`0`); le repliche di un plugin di posizionamento aggiungono «(istanza N)» al testo e vengono deduplicate per istanza.
- Passa gli ID o i nomi visualizzati dei modelli, i nomi dei dispositivi e brevi motivazioni senza percorsi di file, prompt o segreti; i testi vengono limitati a una sola riga di
  120 caratteri. La chiave di deduplicazione è tipo + modello, quindi un modello che riscontra errori ripetuti viene segnalato una sola volta per intervallo.
- Il runtime invia le notifiche in background: una notifica lenta o non riuscita non ritarda né fa fallire un caricamento, uno scaricamento dalla memoria o una
  risposta. I modelli accessibili tramite endpoint (Ollama, compatibili con OpenAI) non occupano memoria sul server e non generano notifiche.

I canali, i permessi e le impostazioni di consegna sono argomenti di amministrazione: [Notifiche](../administration/notifications.mdx).

## Pagine correlate {#related-pages}

- [Analizzatori e linguaggi](./analyzers.md)
- [Migrazioni del database](./database-migrations.md)
- [Test](./testing.md)
- [Esegui da Visual Studio](./visual-studio)
- [Riferimento degli strumenti MCP](../mcp/tools.md) e [API HTTP](../http-api/index.md)
