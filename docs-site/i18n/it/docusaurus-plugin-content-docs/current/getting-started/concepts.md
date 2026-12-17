---
title: "Concetti e glossario"
description: "Progetti, cartelle sorgente, esecuzioni di indicizzazione, chunk, embedding, entità, relazioni e il loro grado di certezza, database di gestione e della conoscenza, modalità locale e centralizzata, MCP: il significato di ogni termine in ContextIndex."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Questa pagina spiega i termini usati in ContextIndex e in questa documentazione. Leggi una volta la prima sezione; usa il
[glossario](#glossary) per cercare un termine in seguito.

## Il quadro generale {#the-big-picture}

```text
Project "orders"
├── Source folder "api"     (code, Git working tree)     ─┐
├── Source folder "docs"    (documentation)               ├─ indexing run ─► knowledge database of "orders"
└── Source folder "db"      (code: SQL)                  ─┘                  ├── documents and chunks
                                                                            ├── embeddings (vectors)
Project link: "orders" depends on "billing"                                 └── entities and relationships

Management database: users, roles, permissions, projects, folders, settings, indexing runs, audit
```

1. Un **progetto** raggruppa le sorgenti correlate, ad esempio un'applicazione con il suo codice, gli script del database e la sua
   documentazione.
2. Ogni progetto ha una o più **cartelle sorgente**: cartelle sul server o repository Git. Vengono usate solo in lettura.
3. Un'**esecuzione di indicizzazione** legge le cartelle, suddivide ogni file in **chunk**, calcola un **embedding** per ogni chunk ed estrae
   le **entità** (classi, tabelle, endpoint, …) e le **relazioni** tra loro.
4. Tutto questo viene memorizzato nel **database della conoscenza** del progetto. Gli utenti, le impostazioni e l'elenco dei progetti si trovano nel
   **database di gestione**.
5. La **ricerca**, il **grafo della conoscenza**, l'**analisi dell'impatto**, la **Chat IA** e gli **strumenti MCP** leggono i database della conoscenza dei
   progetti per i quali hai accesso in lettura.

## Progetti e sorgenti {#projects-and-sources}

**Progetto.** L'unità di riferimento per l'indicizzazione, i permessi e la ricerca. Ha un ID (lettere minuscole, cifre, `-` e `_`; non può essere modificato
in seguito), un nome, una descrizione, una pianificazione dell'indicizzazione, un profilo di embedding e un database della conoscenza. L'accesso degli utenti viene concesso per
progetto.

**Cartella sorgente.** Una cartella che appartiene a un progetto, specificata tramite un **percorso assoluto così come lo vede il server** (su un server del team, un
percorso sul server, non sul tuo computer). Ogni cartella ha un **nome cartella** (un breve slug usato nei percorsi, ad esempio `docs`), un
**tipo** e regole proprie per i file:

| Tipo | Cosa viene indicizzato per impostazione predefinita |
|---|---|
| <span class="ci-ui" data-key="Documentation">Documentazione</span> | File Markdown, di testo, HTML, Mermaid e SVG, e script SQL |
| <span class="ci-ui" data-key="Code">Codice</span> | Codice sorgente e file di configurazione dei linguaggi supportati, oltre a file Markdown e di testo e file con nomi convenzionali come `Dockerfile` o `Makefile` |
| <span class="ci-ui" data-key="KindMixed">Misto</span> | Entrambi |

I tipi di file possono essere modificati per ogni cartella (<span class="ci-ui" data-key="IncludeExtensions">Estensioni incluse</span>, <span class="ci-ui" data-key="ExcludePatterns">Modelli di esclusione</span>,
<span class="ci-ui" data-key="MaxFileSizeKb">Dimensione massima del file (KB)</span>, <span class="ci-ui" data-key="RespectGitIgnore">Rispetta .gitignore</span>) e globalmente in
Amministrazione → Impostazioni. I file contenenti segreti (`.env`, chiavi, certificati, file di credenziali) non vengono mai indicizzati.
Per impostazione predefinita vengono indicizzati i file fino a 256 MB (progetti e cartelle possono aumentare il limite fino a 4 GB); i file
oltre 16 MB vengono letti come flusso, vedi [File di grandi dimensioni](../user-guide/large-files.md).

**Modalità Git.** Il modo in cui viene letta una cartella che è un repository Git:

| Modalità | Significato |
|---|---|
| <span class="ci-ui" data-key="GitModeAuto">Automatica</span> | Directory di lavoro tramite Git quando la cartella è un repository. |
| <span class="ci-ui" data-key="GitModeWorkingTree">Directory di lavoro</span> | Include le modifiche locali non sottoposte a commit (contrassegnate come tali). |
| <span class="ci-ui" data-key="GitModeRef">Branch / tag / commit</span> | Contenuto sottoposto a commit di un ref; la directory di lavoro non viene mai modificata. |
| <span class="ci-ui" data-key="GitModeRemoteMirror">Mirror remoto</span> | Mirror bare privato di un repository remoto nella directory dei dati. |
| <span class="ci-ui" data-key="GitModeNone">Solo file system</span> | Semplice enumerazione dei file, anche all'interno di un repository. |

**Ambito** (<span class="ci-ui" data-key="ScopeLocal">locale</span> o <span class="ci-ui" data-key="ScopeApproved">approvato</span>): il contenuto approvato costituisce la conoscenza centrale e revisionata,
ad esempio il branch principale di un repository. Le ricerche e gli strumenti MCP possono essere limitati al contenuto approvato.

**Collegamento tra progetti.** Una dipendenza documentata tra due progetti (<span class="ci-ui" data-key="LinkDependsOn">Dipende da</span>, <span class="ci-ui" data-key="LinkRelated">Correlato</span>,
<span class="ci-ui" data-key="LinkSharesDatabase">Condivide il database</span>). I collegamenti consentono la ricerca tra progetti e risolvono i riferimenti tra applicazioni, ad
esempio un client che chiama un backend.

**Sottoprogetto.** Un progetto individuato in un manifesto di compilazione all'interno di una cartella sorgente: un progetto .NET di una soluzione, un pacchetto di un workspace npm, un
modulo Go, un modulo Maven e così via. I sottoprogetti vengono riconosciuti durante l'indicizzazione; non vengono configurati. Una cartella sorgente non è un
sottoprogetto.

## Indicizzazione {#indexing}

**Esecuzione di indicizzazione.** Un passaggio sulle cartelle di un progetto. Individua i file nuovi, modificati, rinominati ed eliminati, legge e analizza quelli
modificati, collega le relazioni e calcola gli embedding mancanti. Il suo stato è <span class="ci-ui" data-key="JobQueued">In coda</span>,
<span class="ci-ui" data-key="DeletionRunning">In corso</span>, <span class="ci-ui" data-key="RunStatus_Succeeded">Riuscita</span>, <span class="ci-ui" data-key="RunStatus_CompletedWithErrors">Completata con errori</span> (i contenuti sono ricercabili,
ma l'elaborazione di alcuni file o cartelle non è riuscita), <span class="ci-ui" data-key="AccelerationState_failed">Non riuscito</span>, <span class="ci-ui" data-key="CloudDownloadStatus_cancelled">Annullato</span> o
<span class="ci-ui" data-key="ChatStatusInterrupted">Interrotta</span> (l'applicazione si è arrestata durante l'esecuzione).

**Indicizzazione incrementale.** Vengono letti e analizzati di nuovo solo i file il cui contenuto è cambiato (hash del contenuto, ID dei blob Git, rilevamento
delle ridenominazioni). <span class="ci-ui" data-key="FullRebuild">Ricostruzione completa</span> rilegge, rianalizza e ricalcola gli embedding di ogni file.

**Modalità di indicizzazione** (pianificazione):

| Modalità | Quando inizia un'esecuzione |
|---|---|
| <span class="ci-ui" data-key="IndexingModeManual">Manuale</span> | Solo quando viene avviata da un utente o tramite l'API. |
| <span class="ci-ui" data-key="IndexingModeInterval">Intervallo</span> | Esegue periodicamente la reindicizzazione dei file modificati (per impostazione predefinita ogni 30 minuti). |
| <span class="ci-ui" data-key="IndexingModeWatch">Monitoraggio</span> | Monitora le cartelle ed esegue la reindicizzazione poco dopo le modifiche. |
| <span class="ci-ui" data-key="EmbeddingChoiceDefaultProfile">Predefinito di sistema</span> | Usa il valore predefinito delle impostazioni di amministrazione. |

Le esecuzioni si avviano anche all'avvio dell'applicazione (<span class="ci-ui" data-key="IndexOnStartup">Indicizza all'avvio</span>), quando viene salvata la configurazione di un progetto
e dopo il download di un modello di embedding.

**Messaggio diagnostico.** Un messaggio di un'esecuzione di indicizzazione relativo a un file, una cartella o una fase, con un livello di gravità (informazione, avviso, errore). Viene visualizzato in
Monitoraggio → Processi di indicizzazione.

**Analizzatore.** Il componente che interpreta un tipo di file: Roslyn per C#, un parser T-SQL e DDL per SQL, un parser Dart, parser Markdown,
Mermaid e di diagrammi HTML/SVG, un analizzatore strutturale per oltre 25 altri linguaggi e un analizzatore che riconosce i percorsi delle chiavi nei file
di configurazione. I plugin possono aggiungere analizzatori.

## Documenti, chunk ed embedding {#documents-chunks-and-embeddings}

**Documento.** Un file indicizzato in una cartella (e, per i ref Git, in un branch).

**Chunk.** Una sezione di un documento che viene cercata e citata singolarmente: una sezione Markdown, la dichiarazione di una classe o di un metodo, un
percorso di chiavi di un file di configurazione. Ogni chunk conserva i numeri di riga, quindi ogni risultato può essere citato come `file:line`.

**Embedding.** Un vettore di numeri (ad esempio 384) che descrive il significato di un chunk. Due testi con significato simile hanno
vettori simili: è su questo che si basa la ricerca semantica. Gli embedding vengono calcolati localmente da un **modello di embedding**.

**Modello di embedding.** Una piccola rete neurale che trasforma il testo in vettori. Il modello predefinito è **multilingual-e5-small** (circa 135 MB,
veloce sulla CPU); i modelli più grandi del catalogo offrono una qualità migliore. I modelli vengono scaricati da IA → Modelli ed embedding.

**Profilo di embedding.** Il modello (o il server di embedding locale) usato da un progetto. I vettori di modelli diversi non vengono mai mescolati:
se cambi il modello di un progetto, gli embedding del progetto vengono ricalcolati alla successiva esecuzione di indicizzazione. Gli embedding di un testo invariato non vengono mai calcolati due volte.

**Embedding in sospeso.** Chunk indicizzati che non hanno ancora un vettore (il modello manca oppure il calcolo degli embedding è ancora in corso). La ricerca per parole chiave
li trova; la ricerca semantica non li trova finché non vengono calcolati i relativi embedding.

**Modalità di ricerca.**

| Modalità | Come trova i risultati |
|---|---|
| Per parole chiave | Parole e identificatori nel testo (ordinamento per rilevanza BM25). Trova i nomi esatti. |
| Semantica | Vettori vicini al vettore della tua domanda. Trova testi con lo stesso significato espresso con altre parole o in un'altra lingua. |
| Ibrida (predefinita) | Entrambe, combinate in un unico ordinamento per rilevanza (reciprocal-rank fusion). |

## Entità, relazioni ed evidenze {#entities-relationships-and-evidence}

**Entità.** Un elemento riconosciuto dagli analizzatori: un'applicazione, un servizio, una funzionalità, una classe, un metodo, un endpoint, una tabella, una
colonna, una chiave, un indice, un trigger, una procedura, un file. Le entità hanno una chiave come `table:sales.orders`.

**Relazione.** Un collegamento orientato tra due entità: una chiamata, un'ereditarietà, un'importazione, un riferimento, una chiave esterna, un
trigger su una tabella, un collegamento nella documentazione. Ogni relazione include la propria **evidenza** (il file e le righe in cui è stata individuata) e un
**grado di certezza**:

| Grado di certezza | Significato | Visualizzato per impostazione predefinita |
|---|---|---|
| **verificato** | Dimostrato da un parser o da un compilatore a partire da un artefatto sorgente (un vincolo DDL, un simbolo C# risolto). | sì |
| **documentato** | Dichiarato esplicitamente nella documentazione (tabelle strutturate, diagrammi, front matter, collegamenti). | sì |
| **dedotto** | Ricavato tramite euristiche (corrispondenze tra nomi, menzioni nel testo): indica solo una relazione *possibile*. | no, solo su richiesta |
| **sconosciuto** | Non è stato possibile determinare la destinazione o la natura della relazione (riferimento non risolto o ambiguo). | come riferimenti non risolti |

**Grafo della conoscenza.** Tutte le entità e le relazioni dei progetti per i quali hai accesso in lettura, anche tra progetti diversi tramite i collegamenti tra progetti.

**Analisi dell'impatto.** Segue le relazioni a partire da un'entità, a valle o a monte, per mostrare cosa potrebbe essere interessato da una sua modifica,
con risultati raggruppati per tipo, percorsi, cicli e una nota sulla completezza.

## Database e archiviazione {#databases-and-storage}

**Database di gestione.** Uno per installazione. Contiene utenti, ruoli, permessi, chiavi API, client OAuth, impostazioni, progetti e
relative cartelle, esecuzioni di indicizzazione, notifiche, monitoraggio e registro di audit. Può essere SQLite (`contextindex.db` nella directory dei dati) o un
database PostgreSQL. Viene scelto durante la [configurazione al primo avvio](./first-run-setup).

**Database della conoscenza** (database del progetto). Uno per progetto. Contiene documenti, chunk, vettori, entità e
relazioni del progetto. Può essere costituito da file SQLite nella directory dei dati (`projects/<project-id>-<hash>.db`) o da database PostgreSQL sul server configurato
(`ci_<project-id>_<hash>`). Ogni progetto può usare un provider diverso; la ricerca funziona su tutti.

**Database condiviso.** Una modalità di compatibilità: la conoscenza del progetto risiede in tabelle condivise del database di gestione anziché in un
database dedicato. Viene usata dai progetti creati prima dell'introduzione dei database per progetto.

**Connessione al database.** L'unico server PostgreSQL salvato (Amministrazione → Connessioni ai database) usato per creare e aprire i
database PostgreSQL dei progetti. Prevede un **utente di provisioning** (richiede `CREATEDB`; è proprietario dei database dei progetti e del relativo schema) e un
**utente di runtime** facoltativo (senza `CREATEDB`; legge e scrive).

**pgvector.** L'estensione PostgreSQL che memorizza i vettori ed esegue ricerche su di essi con un indice HNSW. Obbligatoria su PostgreSQL.

**Directory dei dati.** La cartella che contiene tutto ciò che ContextIndex memorizza localmente: i database SQLite, `database.json` (che indica quale database
di gestione viene usato), il **portachiavi** (`keys/`, le chiavi che crittografano password, cookie e chiavi OAuth), modelli, mirror Git, plugin e
backup. Vedi [La directory dei dati](../administration/data-directory).

## Distribuzione {#deployment}

**Modalità locale** (predefinita). Un'installazione personale: l'host web è in ascolto solo su `127.0.0.1:5184`, accetta solo i nomi host
`localhost`, `127.0.0.1` e `[::1]` e consente di indicizzare qualsiasi cartella locale.

**Modalità centralizzata.** Un server del team: HTTPS dietro un reverse proxy (cookie sicuri, HSTS, header inoltrati da proxy attendibili); è possibile indicizzare solo
le cartelle all'interno delle radici sorgente configurate (`ContextIndex:AllowedSourceRoots`). Vedi [Modalità di distribuzione](../administration/deployment-modes).

**Token di configurazione.** Un codice monouso visualizzato nella console e nel log del server finché non esiste alcun utente, valido per 30 minuti. È necessario per ogni configurazione al primo
avvio, anche sulla stessa macchina, in modo che solo chi ha accesso al server possa creare il primo amministratore.

**Host web e CLI.** L'host web (`ContextIndex.Web`) esegue l'interfaccia, l'API, l'endpoint MCP remoto e l'indicizzazione
in background. La CLI (`contextindex`) esegue le stesse funzioni in un terminale e il server MCP locale. Entrambi usano la stessa directory dei dati; un
file di blocco per progetto assicura che solo uno dei due indicizzi un progetto alla volta.

## Utenti e accesso {#users-and-access}

**Ruoli.**

| Ruolo | Significato |
|---|---|
| <span class="ci-ui" data-key="RoleAdministrator">Amministratore</span> | Accesso completo, inclusi utenti, impostazioni e tutti i progetti. |
| <span class="ci-ui" data-key="RoleMaintainer">Manutentore</span> | Gestisce i progetti con una concessione Gestione; legge i progetti per i quali dispone di una concessione. |
| <span class="ci-ui" data-key="RoleReader">Lettore</span> | Legge i progetti per i quali dispone di una concessione; non ottiene mai più dell'accesso in lettura: il ruolo limita ogni concessione, anche quelle assegnate ai suoi gruppi del provider di identità. |

**Permesso sul progetto** (concessione). Accesso in lettura o in gestione a un progetto (o `*` per tutti i progetti) per un utente, un ruolo o un gruppo del
provider di identità.

**Chiave API.** Una chiave (`cix_…`) per l'API HTTP e MCP remoto, appartenente a un utente e limitata ai suoi progetti. In sola lettura, a meno che non sia stato scelto l'accesso in scrittura o di amministrazione per l'API HTTP. Revocabile.

**Single sign-on (OIDC).** Accesso con il provider di identità aziendale tramite OpenID Connect, disponibile insieme agli account locali.

## IA {#ai}

**MCP (Model Context Protocol).** L'interfaccia standard usata dagli agenti di programmazione per chiamare strumenti. ContextIndex offre strumenti integrati di sola lettura (vedi il [riferimento degli strumenti](../mcp/tools.md)),
localmente tramite **stdio** (`contextindex mcp`, avviato dall'agente) e da remoto tramite **Streamable HTTP** su `/mcp` (chiave API o OAuth).

**Chat IA.** Facoltativa, attiva per impostazione predefinita; richiede un modello scaricato. Un modello linguistico locale risponde alle domande sui tuoi progetti basandosi sulle evidenze
trovate dalla ricerca, con citazioni validate.

**Modello di chat.** Un file di modello linguistico in formato GGUF, scaricato dal catalogo selezionato (Qwen3, Gemma 3, Phi-4-mini, IBM
Granite) ed eseguito da **llama.cpp** all'interno di ContextIndex, sulla CPU o su una GPU tramite **Vulkan**.

**Assegnazione fissa.** L'assegnazione di un modello di chat a un dispositivo (una GPU o solo la CPU) al posto del posizionamento automatico.

## Glossario {#glossary}

| Termine | Definizione breve | Sezione |
|---|---|---|
| Analizzatore | Interpreta un tipo di file ed estrae chunk ed entità | [Indicizzazione](#indexing) |
| Chiave API | Chiave `cix_…` per l'API e MCP remoto, in sola lettura per impostazione predefinita | [Utenti e accesso](#users-and-access) |
| Approvato (ambito) | Contenuto centrale di una cartella, sottoposto a revisione | [Progetti e sorgenti](#projects-and-sources) |
| Modalità centralizzata | Modalità server per il team, accessibile tramite HTTPS | [Distribuzione](#deployment) |
| Certezza | verificato, documentato, dedotto, sconosciuto | [Entità, relazioni ed evidenze](#entities-relationships-and-evidence) |
| Chunk | Sezione di un documento ricercabile e citabile | [Documenti, chunk ed embedding](#documents-chunks-and-embeddings) |
| Directory dei dati | Cartella locale con database, chiavi e modelli | [Database e archiviazione](#databases-and-storage) |
| Messaggio diagnostico | Messaggio di un'esecuzione di indicizzazione | [Indicizzazione](#indexing) |
| Documento | Un file indicizzato | [Documenti, chunk ed embedding](#documents-chunks-and-embeddings) |
| Embedding | Vettore che descrive il significato di un chunk | [Documenti, chunk ed embedding](#documents-chunks-and-embeddings) |
| Profilo di embedding | Il modello da cui provengono i vettori di un progetto | [Documenti, chunk ed embedding](#documents-chunks-and-embeddings) |
| Entità | Elemento riconosciuto: classe, tabella, endpoint, … | [Entità, relazioni ed evidenze](#entities-relationships-and-evidence) |
| Evidenza | File e righe in cui è stata rilevata una relazione | [Entità, relazioni ed evidenze](#entities-relationships-and-evidence) |
| Modalità Git | Come viene letta una cartella di un repository | [Progetti e sorgenti](#projects-and-sources) |
| Ricerca ibrida | Combinazione di ricerca per parole chiave e ricerca semantica | [Documenti, chunk ed embedding](#documents-chunks-and-embeddings) |
| Analisi dell'impatto | Su cosa può influire una modifica | [Entità, relazioni ed evidenze](#entities-relationships-and-evidence) |
| Esecuzione di indicizzazione | Un passaggio sulle cartelle di un progetto | [Indicizzazione](#indexing) |
| Portachiavi | Chiavi in `keys/` che crittografano segreti e cookie | [Database e archiviazione](#databases-and-storage) |
| Database della conoscenza | Il database dedicato a un progetto | [Database e archiviazione](#databases-and-storage) |
| Modalità locale | Modalità personale, accessibile solo tramite loopback | [Distribuzione](#deployment) |
| Database di gestione | Utenti, impostazioni, progetti, esecuzioni | [Database e archiviazione](#databases-and-storage) |
| MCP | Interfaccia di strumenti per agenti di programmazione | [IA](#ai) |
| pgvector | Estensione di PostgreSQL per i vettori | [Database e archiviazione](#databases-and-storage) |
| Progetto | Unità di indicizzazione, permessi e ricerca | [Progetti e sorgenti](#projects-and-sources) |
| Collegamento tra progetti | Dipendenza documentata tra progetti | [Progetti e sorgenti](#projects-and-sources) |
| Utente di provisioning | Ruolo PostgreSQL con CREATEDB, proprietario dei database dei progetti | [Database e archiviazione](#databases-and-storage) |
| Relazione | Collegamento orientato tra due entità | [Entità, relazioni ed evidenze](#entities-relationships-and-evidence) |
| Utente di runtime | Ruolo PostgreSQL facoltativo senza CREATEDB per letture e scritture | [Database e archiviazione](#databases-and-storage) |
| Token di configurazione | Codice monouso sempre richiesto dalla configurazione al primo avvio | [Distribuzione](#deployment) |
| Cartella sorgente | Una cartella o un repository di un progetto | [Progetti e sorgenti](#projects-and-sources) |
| Sottoprogetto | Un progetto rilevato in un manifesto di compilazione | [Progetti e sorgenti](#projects-and-sources) |

## Pagine correlate {#related-pages}

- [Che cos'è ContextIndex?](./what-is-contextindex)
- [Come funziona l'indicizzazione](./how-indexing-works)
- [Progetti](../user-guide/projects) e [Cerca](../user-guide/search)
- [Modalità di distribuzione](../administration/deployment-modes)
- [La directory dei dati](../administration/data-directory)
