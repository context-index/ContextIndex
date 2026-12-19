---
title: "Test"
description: "Le quattro suite di test, come eseguirle e filtrarle, tutte le variabili d'ambiente per i test facoltativi, la politica sui test instabili, le convenzioni per test affidabili e dove trovare i test di regressione della sicurezza."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex ha quattro suite di test, tutte basate su **xUnit v3** con **Microsoft.Testing.Platform** (`global.json`). Ogni modifica supera tutte e quattro
prima di arrivare in `main` ([Contribuire](./contributing.md#workflow)). I primi passi (compilazione, installazione di Chromium, variabile
PostgreSQL) sono descritti in [Eseguire da Visual Studio](./visual-studio#tests); questa pagina è il riferimento.

## Le quattro suite {#the-four-suites}

| Suite | Cosa verifica | Note |
|---|---|---|
| `tests/ContextIndex.UnitTests` | Gli analizzatori (C#, SQL, Markdown, Mermaid, HTML, Dart, l'analizzatore strutturale del codice, configurazione, manifesti), la gestione delle versioni, piccole funzioni di supporto per la sicurezza | **Non deve fare riferimento a EF Core**: i test dell'analizzatore C# richiedono che i tipi di EF Core non siano risolvibili. I test rapidi dei moduli si trovano quindi nei test di integrazione (`Modules/`). |
| `tests/ContextIndex.IntegrationTests` | Moduli, ricerca e rilevanza, archivi della conoscenza su SQLite e PostgreSQL, MCP (anche il server stdio reale), Git, plugin, OAuth, sicurezza, documento OpenAPI, aggiornamenti e migrazioni, chat, notifiche, monitoraggio, statistiche di utilizzo | Avvia la CLI come processo figlio; l'app web viene eseguita nello stesso processo (`WebTestFactory`). Le cartelle prendono il nome dall'area (`Mcp/`, `Git/`, `Upgrades/`, `Relevance/`, `Performance/`, …). |
| `tests/ContextIndex.Web.Tests` | Componenti Blazor con bUnit, file di risorse di tutte e nove le lingue | Rapida, senza browser. |
| `tests/ContextIndex.E2ETests` | L'app web reale in Chromium senza interfaccia grafica con Playwright per .NET | Ogni classe di test avvia il proprio server (la composizione di produzione su una porta di loopback libera, una directory dei dati temporanea, embedding di test deterministici salvo quando un test richiede il modello reale); ogni test riceve un nuovo contesto del browser. Esegue le raccolte di test in parallelo con un massimo di 4 thread (`xunit.runner.json`). |

`tests/ContextIndex.TestIdentityProvider` è un provider OpenID Connect simulato, usato dai test di accesso e per provare il Single Sign-On
manualmente ([Eseguire da Visual Studio](./visual-studio#contextindextestidentityprovider)); non è una suite.

## Eseguire i test {#running-the-tests}

```bash
dotnet build ContextIndex.sln -c Release
dotnet test --project tests/ContextIndex.UnitTests -c Release --no-build
dotnet test --project tests/ContextIndex.IntegrationTests -c Release --no-build
dotnet test --project tests/ContextIndex.Web.Tests -c Release --no-build
dotnet test --project tests/ContextIndex.E2ETests -c Release --no-build
```

Per eseguire tutto insieme: `pwsh ./scripts/verify.ps1` (Windows PowerShell 5.1: `powershell -ExecutionPolicy Bypass -File scripts\verify.ps1`) oppure
`bash scripts/verify.sh`. Gli script ripristinano gli strumenti, compilano in Release ed eseguono le suite; si interrompono con un'indicazione se Chromium per
Playwright non è installato. `CONTEXTINDEX_SKIP_E2E=1` salta i test del browser.

I filtri sono opzioni di Microsoft.Testing.Platform e vanno inseriti dopo `--`:

```bash
dotnet test --project tests/ContextIndex.E2ETests -- --filter-class "*SearchTests"
dotnet test --project tests/ContextIndex.E2ETests -- --filter-method "*Folders*"
dotnet test --project tests/ContextIndex.IntegrationTests -- --filter-not-trait "Category=Performance"
```

I test delle prestazioni hanno il tratto `Category=Performance`; escludili se la macchina è sotto carico.

### Cosa esegue la CI {#what-ci-runs}

`.github/workflows/ci.yml` compila in Release ed esegue le quattro suite su `ubuntu-latest`, `windows-latest`, `macos-latest` (Apple Silicon)
e `ubuntu-24.04-arm`. Solo su `ubuntu-latest`, inoltre:

- avvia un servizio `pgvector/pgvector:pg17` e imposta `CONTEXTINDEX_TEST_POSTGRES` e `CONTEXTINDEX_TEST_POSTGRES_ADMIN`, così vengono
  eseguiti i test PostgreSQL;
- scarica il modello di embedding predefinito con `contextindex models download` e imposta `CONTEXTINDEX_TEST_MODEL_DIR`, così vengono eseguiti
  i test con il modello reale;
- verifica che nei commit non siano inclusi dati di esecuzione o segreti.

Se un test del browser fallisce, carica gli screenshot e le tracce come artefatto `playwright-artifacts-<os>`. GitHub Actions viene eseguito quando il
repository è pubblico; fino ad allora la stessa verifica viene eseguita localmente ([Contribuire](./contributing.md#workflow)).

## Test facoltativi e relative variabili {#opt-in-variables}

I test che richiedono qualcosa di non disponibile sulla macchina nella configurazione predefinita vengono **saltati con una motivazione** se la relativa variabile non è impostata (ad esempio
<span class="ci-msg">Set CONTEXTINDEX_TEST_POSTGRES to a PostgreSQL (with pgvector) connection string to run this test.</span>). Un
test saltato non è un test superato: indica nella pull request quali suite facoltative sono state eseguite.

### Test PostgreSQL {#postgresql-tests}

| Variabile | Effetto |
|---|---|
| `CONTEXTINDEX_TEST_POSTGRES` | Una stringa di connessione PostgreSQL (un utente con CREATEDB che possa abilitare pgvector). Esegue anche su PostgreSQL i test dell'archivio PostgreSQL, i test di aggiornamento PostgreSQL e l'intera pipeline (`EndToEndIndexingTests`, `CrossProjectImpactTests`, indicizzazione e ricerca concorrenti); nella suite E2E esegue il test di selezione del database. Ogni classe di test crea il proprio database `ci_test_<random>` e lo elimina al termine. |
| `CONTEXTINDEX_TEST_POSTGRES_ADMIN` | Una connessione da **superutente** a un server con autenticazione tramite password, per i test del connettore e dei ruoli (che creano ed eliminano i propri ruoli) e per `DockerInitScriptTests`. |
| `CONTEXTINDEX_TEST_POSTGRES_ROOT_CERT` | Facoltativa: il certificato radice per le verifiche TLS dei test del connettore. |
| `CONTEXTINDEX_TEST_EVAL_POSTGRES=1` | Esegue la valutazione della qualità del recupero anche su PostgreSQL (con `CONTEXTINDEX_TEST_MODEL_DIR`). |

Un server locale: `docker run -d -p 5432:5432 -e POSTGRES_PASSWORD=<password> pgvector/pgvector:pg17`. Non indirizzare mai queste variabili a un
database con dati reali.

### Modelli di embedding e rilevanza {#embedding-models-and-relevance}

| Variabile | Effetto |
|---|---|
| `CONTEXTINDEX_TEST_MODEL_DIR` | Una cartella con `model.onnx` e `tokenizer.json` di multilingual-e5-small. Esegue i test con il modello di embedding reale, le verifiche dei limiti di qualità del recupero e, nella suite E2E, il test di download del modello (servito da un mirror locale tramite `ContextIndex:Models:DownloadBaseUrl`, senza Internet). |
| `CONTEXTINDEX_TEST_MODELS_ROOT` | Una cartella con una sottocartella per ogni ID modello del catalogo: ID attesi del tokenizer e vettori di riferimento degli altri modelli del catalogo. |
| `CONTEXTINDEX_TEST_COMPARE_MODELS` | ID dei modelli del catalogo separati da virgole per il confronto dei modelli (`EmbeddingModelComparisonTests`); richiede `CONTEXTINDEX_TEST_MODELS_ROOT` e `CONTEXTINDEX_TEST_EFCORE_DIR`. Solo misurazioni, senza soglie; scrive `eval-<id>.json` e `throughput.txt` in `CONTEXTINDEX_TEST_EVAL_REPORT_DIR` (valore predefinito: la cartella temporanea). Esegui ogni metodo di test singolarmente per ottenere misurazioni significative della capacità di elaborazione. |
| `CONTEXTINDEX_TEST_EFCORE_DIR` | Un checkout di `https://github.com/dotnet/efcore` (i valori sono stati registrati al commit `f1dcd5a7bea8d821c39f3784fbd95e4e9a81a98c`): il corpus per il controllo di qualità del recupero (`RetrievalQualityTests`, con `CONTEXTINDEX_TEST_MODEL_DIR`; Recall@10 e MRR@10 devono rimanere entro un punto dai valori di `TestData/retrieval-eval/baseline.json`) e per il confronto dei modelli. L'indicizzazione richiede alcuni minuti. |
| `CONTEXTINDEX_TEST_EVAL_REPORT` | Un file per il rapporto per query della valutazione della qualità del recupero. |
| `CONTEXTINDEX_TEST_COMPARE_PRECISION=1` | Confronta le precisioni dei modelli (con `CONTEXTINDEX_TEST_FP16_MODEL_DIR` per il modello fp16). |
| `CONTEXTINDEX_TEST_EMBEDDINGS_ACCELERATION` | L'hardware del provider ONNX integrato nei test di rilevanza: `Auto` (predefinito), `Cpu` o `DirectML`. |
| `CONTEXTINDEX_MEASURE_SEARCH_QUALITY=1` | Esegue la misurazione della qualità della ricerca. |

### Modelli per la chat IA e GPU {#ai-chat-models-and-gpu}

| Variabile | Effetto |
|---|---|
| `CONTEXTINDEX_TEST_CHAT_MODEL` | Un file GGUF (ad esempio `qwen2.5-0.5b-instruct-q4_k_m.gguf` del catalogo): generazione locale reale nei test di integrazione ed E2E. `CONTEXTINDEX_TEST_CHAT_TRANSCRIPT` scrive la trascrizione in un file. |
| `CONTEXTINDEX_TEST_REASONING_MODELS_DIR` | Una cartella con modelli di chat del catalogo per i test con l'assistente reale; `CONTEXTINDEX_TEST_REASONING_MODEL` seleziona il modello (predefinito: `qwen3-4b-q4km`, `qwen3-1.7b-q8` per il test dello screenshot dello stato della GPU). |
| `CONTEXTINDEX_TEST_GPU=1` | Esegue i test con la GPU reale. `CONTEXTINDEX_TEST_GPU_MODE` (`auto` per impostazione predefinita, oppure `off`), `CONTEXTINDEX_TEST_GPU_LAYERS`, `CONTEXTINDEX_TEST_GPU_FORCE=1` e `CONTEXTINDEX_TEST_GPU_RESULTS` (un file per i risultati JSON) ne precisano la configurazione. |
| `CONTEXTINDEX_TEST_GPU_PLACEMENT=1` | Esegue i test di collocazione dei modelli; `CONTEXTINDEX_TEST_SECOND_MODEL` specifica il secondo modello (predefinito: `qwen3-4b-q4km`). |
| `CONTEXTINDEX_TEST_PINNED_MODELS_DIR` | Una cartella con i file del catalogo Qwen3 4B e Gemma 3 4B: assegnazione fissa del dispositivo per ciascun modello. |
| `CONTEXTINDEX_TEST_PARALLEL_MODELS_DIR` | Una cartella con i file del catalogo Qwen3 1.7B e Gemma 3 4B: due modelli e chat parallele. |
| `CONTEXTINDEX_TEST_VISION_MODELS_DIR` | Una cartella con i file del catalogo Qwen3-VL 2B (modello e proiettore); insieme a `CONTEXTINDEX_TEST_VISION_IMAGE` (un PNG che mostra il numero 4417): un modello reale legge un'immagine allegata. `CONTEXTINDEX_TEST_VISION_CPU=1` lo esegue senza GPU. |
| `CONTEXTINDEX_TEST_LOAD_PROGRESS=1` | I test di avanzamento del caricamento del modello (`CONTEXTINDEX_TEST_LOAD_PROGRESS_RESULTS` per i risultati). |

Questi test non scaricano nulla: inserisci tu i file dei modelli nelle rispettive cartelle (ad esempio con la CLI, [`contextindex models`](../cli/models.md), oppure
con la pagina *Modelli IA locali* di un'installazione di prova).

### Misurazioni, benchmark e screenshot {#measurements-benchmarks-and-screenshots}

| Variabile | Effetto |
|---|---|
| `CONTEXTINDEX_BENCHMARK` | Numero di progetti per il benchmark multiprogetto, ad esempio `1,10,30`; `CONTEXTINDEX_BENCHMARK_STORAGE`, `…_LAYOUT`, `…_DATABASE`, `…_CONNECTOR` e `…_OUT` selezionano la configurazione e il file del rapporto. |
| `CONTEXTINDEX_TEST_VECTOR_DB`, `CONTEXTINDEX_TEST_VECTOR_PROJECT` | Misurazione della memoria dei vettori su un database SQLite di progetto esistente. |
| `CONTEXTINDEX_STRESS_PLUGIN_CONTEXTS=1` | Esegue i test di stress dei contesti di caricamento dei plugin (`PluginLoadContextStressTests`: 200 attivazioni e sei host di test in un unico processo); `CONTEXTINDEX_STRESS_PLUGIN_CONTEXTS_ROUNDS` cambia il numero di attivazioni. |
| `CONTEXTINDEX_OVERHEAD_REPORT` | Un file per il rapporto sul sovraccarico del monitoraggio. |
| `CONTEXTINDEX_PERF_REPORT` | Un file per il rapporto sulle prestazioni dell'esploratore del grafo. |
| `CONTEXTINDEX_API_EXAMPLES` | Un file per gli esempi registrati dell'API di archiviazione. |
| `CONTEXTINDEX_E2E_SCREENSHOTS` | Una cartella: esegue i test degli screenshot della suite E2E. `CONTEXTINDEX_GS_SCREENSHOTS` fa lo stesso per la ricerca globale. |
| `CONTEXTINDEX_E2E_HEADED=1` | Mostra il browser durante l'esecuzione dei test E2E. |
| `CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1` | Registra gli hash delle migrazioni ([Migrazioni del database](./database-migrations.md#the-recorded-migration-history)). |

Gli screenshot della documentazione non sono test: provengono dal generatore in `tools/showcase` ([Documentazione e
screenshot](./documentation.md)).

## Scrivere test affidabili {#writing-reliable-tests}

- **Isolamento.** Ogni test ha i propri dati: una directory dei dati temporanea, un database PostgreSQL dedicato (`ci_test_<random>`), un server dedicato
  nella suite E2E. Non dipendere mai dall'ordine dei test o dalla directory dei dati dello sviluppatore. Elimina ciò che crei (database, ruoli,
  file), anche quando il test fallisce.
- **Nessuna attesa fissa.** Nei test del browser attendi usando le asserzioni di Playwright (`Expect(…).ToHaveTextAsync`), mai con `Task.Delay`.
  `GotoAsync` dell'infrastruttura E2E attende l'interattività di Blazor (`#ci-interactive[data-interactive=true]`). Nei test di integrazione
  attendi una condizione con un timeout, non un intervallo di tempo.
- **Selettori.** Preferisci i selettori per ruolo ed etichetta (`GetByRole`, `GetByLabel`) con i testi dell'interfaccia in inglese; aggiungi attributi `data-testid` per
  gli elementi strutturali che non hanno un nome accessibile.
- **La suite E2E fallisce in presenza di errori imprevisti nella console, richieste fallite o del banner di errore di Blazor.** Correggi la causa invece di filtrare
  il messaggio.
- **Embedding deterministici.** I test E2E e la maggior parte dei test di integrazione usano embedding di test deterministici; solo i test contrassegnati per il modello reale
  richiedono `CONTEXTINDEX_TEST_MODEL_DIR`.
- **I limiti delle asserzioni sui tempi** sono ampi (per le macchine CI sotto carico); i valori misurati vanno in una variabile di rapporto, non
  nell'asserzione.
- **I test degli analizzatori** verificano i numeri di riga esatti e il grado di certezza; quando un analizzatore cambia, incrementa la sua `Version` ([Analizzatori e
  linguaggi](./analyzers.md#where-the-code-is)).
- **Quando un test del browser fallisce**, salva uno screenshot dell'intera pagina e una traccia Playwright in
  `tests/ContextIndex.E2ETests/bin/<Configuration>/net11.0/playwright-artifacts/`; apri una traccia con
  `pwsh tests/ContextIndex.E2ETests/bin/<Configuration>/net11.0/playwright.ps1 show-trace <file>.trace.zip`.

## Test instabili {#flaky-tests}

Un test che a volte fallisce senza modifiche al codice è un bug, nel test o nel prodotto. La politica:

1. **Considera inizialmente ogni errore come reale.** Esamina l'errore, lo screenshot e la traccia prima di eseguire di nuovo qualsiasi cosa.
2. **Esegui di nuovo il solo test fallito** (`--filter-class` / `--filter-method`). Se passa da solo e fallisce solo insieme ad altri o
   sotto carico, è instabile: un'ipotesi sui tempi, uno stato condiviso o un'attesa mancante.
3. **Segnalalo.** La descrizione della pull request elenca le riesecuzioni dei test instabili noti con i relativi conteggi (il modello lo richiede nella sezione
   *Verifica*). Apri una segnalazione per ogni nuovo test instabile.
4. **Correggi la causa** (un'attesa mancante, una risorsa condivisa, una condizione di competizione nel prodotto). Non aggiungere nuovi tentativi, attese fisse più lunghe o
   esclusioni indiscriminate; un test che non può essere corretto subito viene saltato solo con una motivazione esplicita che indichi la segnalazione.
5. Un errore che si riproduce eseguendo il test da solo è un errore reale: blocca il merge.

## Test di regressione per la sicurezza {#security-regression-tests}

I test di integrazione si trovano in `tests/ContextIndex.IntegrationTests`, salvo diversa indicazione della suite:

| Area | Classi di test |
|---|---|
| Account locali, criteri per le password, blocco dell'account, recupero tramite CLI | `AuthenticationSecurityTests`, `CentralModeAuthenticationTests`, `CliAccountRecoveryTests` |
| Configurazione al primo avvio | `SetupSecurityTests` |
| Sessioni, cookie, CSRF, protezione antifalsificazione | `SessionSecurityTests`, `HttpHardeningTests`, `CentralModeHardeningTests`, `AuthenticationSecurityTests` |
| Autorizzazione, isolamento dei progetti, ulteriori verifiche dei privilegi di amministratore | `ProjectIsolationTests`, `AuthorizationMatrixTests`, `WebSecurityTests`, `LinkAndPathExposureTests`, `Reports/ReportTests`, UnitTests `Security/AccessScopeTests` |
| Chiavi API | `ApiKeySecurityTests`, `WebSecurityTests` |
| Server OAuth, OpenID Connect esterno | `OAuth/OAuthAuthorizationServerTests`, `OAuth/OAuthDynamicRegistrationTests`, `OAuth/ExternalOidcSignInTests` |
| Intestazioni, CSP, HSTS, filtro degli host, intestazioni inoltrate | `HttpHardeningTests`, `CentralModeHardeningTests`, `ExplicitAllowedHostsTests`, `SetupSecurityTests`, E2E `ContentSecurityPolicyTests` |
| Limitazione della frequenza, limiti delle richieste | `RateLimitingTests`, `AnonymousRateLimitingTests`, `HttpHardeningTests`, `ProjectIsolationTests` |
| Rimozione delle informazioni sensibili dagli errori | `ErrorSanitizingTests`, UnitTests `Security/SafeErrorsTests` |
| Criteri per le sorgenti, rafforzamento della sicurezza di Git, sorgenti in sola lettura, file aperti | `SourcePolicyTests`, `Git/GitHardeningTests`, `Git/GitSourceTests`, `IndexingRobustnessTests`, `Indexing/IndexingLeaseAndReadOnlyTests`, UnitTests `Security/OpenedFilesTests` |
| Strumenti MCP in sola lettura | `Mcp/McpHttpProtocolTests`, `Mcp/McpStdioProtocolTests` |
| Plugin | `PluginLoaderTests`, `PluginIntegrityTests`, `Indexing/SecureDefaultsTests` |
| Protezione del portachiavi, segreti nei log, audit | `DataProtectionKeyTests`, `OAuth/SecretLoggingTests`, `Audit/AuditCoverageTests`, `Audit/ConfigurationAuditTests` |
| Connessioni in uscita (modelli, embedding) | `OutboundConnectionTests`, `Indexing/SecureDefaultsTests` |
| Chat IA: isolamento, autorizzazione, citazioni, prompt injection, oscuramento dei dati sensibili, download, consenso per gli endpoint remoti | `Chat/ChatPipelineTests`, `Chat/ChatDownloadTests`, `Chat/ChatRagUnitTests`, `Chat/ChatConcurrencyTests`, `OpenApi/OpenApiDocumentTests`, Web.Tests `ChatUiTests` |
| Chat IA: modalità di risposta, attribuzione, ricerca sul web, memoria | `Chat/ChatModesTests`, `Chat/ChatWebSearchTests`, `Chat/ChatAttributionTests`, `OutboundConnectionTests` |
| Script dei ruoli PostgreSQL per Docker | `PostgreSql/DockerInitScriptTests` |
| File inclusi nei commit (nessun dato di runtime, segreto o nota dell'IA; il flusso di lavoro CCA indica la versione e l'hash dell'accordo) | `RepositoryHygieneTests` |

Quando modifichi una di queste aree, aggiungi o estendi un test nelle classi elencate.

## Pagine correlate {#related-pages}

- [Esecuzione da Visual Studio: test](./visual-studio#tests)
- [Migrazioni del database: test degli aggiornamenti](./database-migrations.md#testing-upgrades)
- [Contributi e rilasci](./contributing.md)
- [Localizzazione](./localization.md): i test delle risorse
