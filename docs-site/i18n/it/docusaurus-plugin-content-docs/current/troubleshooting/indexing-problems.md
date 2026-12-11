---
title: "Problemi di indicizzazione"
description: "Esecuzioni di indicizzazione che non riescono, terminano con errori, si bloccano, restano in coda o tralasciano file: dove trovare le cause, tutti i messaggi relativi ai criteri per le cartelle sorgente, a Git, alla lettura dei file, agli embedding e ai database, e come intervenire."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Un'esecuzione di indicizzazione legge le cartelle sorgente di un progetto, analizza i file modificati, collega le relazioni e calcola gli embedding. Questa
pagina spiega come capire perché un'esecuzione non ha prodotto il risultato previsto e cosa significa ciascun messaggio.

## Dove cercare {#where-to-look}

| Dove | Cosa mostra |
|---|---|
| **Monitoraggio → Processi di indicizzazione** | <span class="ci-ui" data-key="IndexingNow">Indicizzazione in corso</span> (avanzamento in tempo reale: file, embedding, errori), <span class="ci-ui" data-key="ProjectStatus">Stato del progetto</span>, <span class="ci-ui" data-key="RunHistory">Coda e cronologia delle esecuzioni</span> (<span class="ci-ui" data-key="RunHistoryHint">Fare clic su un'esecuzione per mostrarne la diagnostica.</span>) e <span class="ci-ui" data-key="DiagnosticsTitle">Diagnostica dell'indicizzazione</span>. |
| La pagina del progetto | <span class="ci-ui" data-key="RecentRuns">Esecuzioni recenti</span>, <span class="ci-ui" data-key="IndexNow">Indicizza ora</span>, <span class="ci-ui" data-key="FullRebuild">Ricostruzione completa</span>, avvisi sulle cartelle. |
| La Panoramica | Elementi che richiedono attenzione, come <span class="ci-ui">Ultima esecuzione di indicizzazione non riuscita · …</span>, <span class="ci-ui">… file non riusciti · …</span>, <span class="ci-ui">… non è ancora stato indicizzato</span>, <span class="ci-ui">… chunk in attesa di embedding</span>, con <span class="ci-ui" data-key="OpenJobAndRetry">Apri processo e riprova</span>. |
| Le notifiche | <span class="ci-ui">Indicizzazione di … non riuscita</span>, <span class="ci-ui">… file di … non riusciti</span>, <span class="ci-ui">L'indice di … è obsoleto</span>, <span class="ci-ui">Modello di embedding '…' non disponibile</span>. |
| Il log del server | Problemi di monitoraggio dei file, disponibilità di Git e tutto ciò che non è legato a una singola esecuzione. |

:::tip[La diagnostica di livello Info è nascosta per impostazione predefinita]

L'elenco della diagnostica parte da <span class="ci-ui" data-key="MinimumSeverity">Gravità minima</span> = avviso. I file ignorati (binari, generati) producono messaggi di diagnostica di livello *info*:
seleziona un'esecuzione nella cronologia (l'elenco passa quindi al livello info), oppure imposta la gravità minima su
<span class="ci-ui" data-key="SeverityInfo">Info</span>.

:::

## Stati delle esecuzioni {#run-statuses}

| Stato | Significato | Cosa fare |
|---|---|---|
| <span class="ci-ui" data-key="JobQueued">In coda</span> | In attesa: è in corso un'altra esecuzione dello stesso progetto, ci sono troppe esecuzioni contemporanee oppure un altro processo sta indicizzando il progetto. | Attendi. Vedi [Resta in coda](#stays-queued). |
| <span class="ci-ui" data-key="JobRunning">In esecuzione</span> | <span class="ci-ui" data-key="DeletionRunning">In corso</span>; la fase indica a che punto è: <span class="ci-ui" data-key="Phase_scanning">Scansione</span>, <span class="ci-ui" data-key="Phase_indexing">Indicizzazione dei file</span>, <span class="ci-ui" data-key="Phase_analyzing-corpus">Analisi del codice</span>, <span class="ci-ui" data-key="PhaseLinkMs">Collegamento</span>, <span class="ci-ui" data-key="LuEmbedding">Calcolo dei vettori</span>. | – |
| <span class="ci-ui" data-key="RunStatus_Succeeded">Riuscita</span> | Tutto è stato letto; possono comunque esserci avvisi. | – |
| <span class="ci-ui" data-key="RunStatus_CompletedWithErrors">Completata con errori</span> | Il progetto è disponibile per la ricerca, ma si sono verificati errori per almeno un file o una cartella. Anche una cartella rifiutata dai criteri per le cartelle sorgente o assente dal disco porta a questo stato, spesso con *0 failed*. | Apri la diagnostica dell'esecuzione; i file non riusciti vengono ritentati all'esecuzione successiva. |
| <span class="ci-ui" data-key="AccelerationState_failed">Non riuscito</span> | L'esecuzione si è interrotta con un errore (mostrato come errore dell'esecuzione e come messaggio di diagnostica della fase *run*). | Leggi l'errore; correggi il problema; seleziona <span class="ci-ui" data-key="IndexNow">Indicizza ora</span>. |
| <span class="ci-ui" data-key="CloudDownloadStatus_cancelled">Annullato</span> | Annullata da un utente (*Cancelled.* oppure *Cancelled before start.* per un'esecuzione in coda), o perché il progetto è stato eliminato. | – |
| <span class="ci-ui" data-key="ChatStatusInterrupted">Interrotta</span> | ContextIndex si è arrestato durante l'esecuzione (*Interrupted by an application restart.*). | Non devi fare nulla: l'esecuzione successiva prosegue in modo incrementale; con <span class="ci-ui" data-key="IndexOnStartup">Indicizza all'avvio</span> si avvia automaticamente. |

Il riepilogo di un'esecuzione riporta, ad esempio, `12 added, 3 changed, 0 renamed, 1 deleted, 5,402 unchanged, 0 failed; 17 unresolved
relations; 340 chunks embedded` (con `, … pending` quando mancano ancora degli embedding).

## Cartelle non indicizzate {#folders-that-are-not-indexed}

### I criteri per le cartelle sorgente {#the-source-policy}

Ogni esecuzione verifica che ciascuna cartella rispetti i criteri per le cartelle sorgente del server. Una cartella che li viola viene ignorata, il suo indice esistente viene conservato e
l'esecuzione segnala un errore:

`Folder '<name>' is not indexed: <reason>`

| Motivo | Causa | Soluzione |
|---|---|---|
| *the folder overlaps the ContextIndex data directory, which is never indexed.* | La cartella è la directory dei dati, si trova al suo interno oppure la contiene. | Scegli una cartella esterna alla directory dei dati. |
| *the folder overlaps a protected location of the ContextIndex installation, which is never indexed.* | La cartella del programma, un database esterno alla directory dei dati, backup o certificati. | Scegli un'altra cartella. |
| *central deployments index only folders under ContextIndex:AllowedSourceRoots, and no roots are configured.* | Modalità centralizzata senza radici sorgente. | Un amministratore configura `ContextIndex:AllowedSourceRoots` e riavvia il server. |
| *the folder is not inside an allowed source root (ContextIndex:AllowedSourceRoots).* | La cartella è esterna a tutte le radici configurate. | Aggiungi una radice (ad esempio `ContextIndex__AllowedSourceRoots__1=/srv/docs`) e riavvia, oppure sposta la cartella. |
| *the folder is a link whose target is outside the allowed source roots (ContextIndex:AllowedSourceRoots).* | Un collegamento simbolico o una giunzione punta all'esterno delle radici. | Registra la destinazione all'interno di una radice oppure aggiungi la destinazione come radice. |
| *network (UNC) paths are only accepted under an explicitly allowed UNC root (ContextIndex:AllowedSourceRoots).* | `\\server\share\…` senza una radice corrispondente. | Aggiungi la condivisione come radice (`ContextIndex__AllowedSourceRoots__2=\\fileserver\docs`). |
| *the folder is not on a local fixed drive and no source roots (ContextIndex:AllowedSourceRoots) are configured.* | Windows, modalità locale: un'unità di rete, ottica o sconosciuta. | Aggiungi l'unità o la cartella come radice, oppure copia i sorgenti su un'unità locale. |
| *the remote host is not allowed (ContextIndex:Git:AllowedRemoteHosts).* | Un mirror remoto su un host non presente nell'elenco. | Aggiungi l'host a `ContextIndex:Git:AllowedRemoteHosts`. |
| *device paths (\\?\…, \\.\…) are not accepted. …* | Un percorso di dispositivo Windows. | Inserisci un percorso di unità (`C:\…`) oppure un percorso UNC. |
| *the path cannot be resolved by the server: a symbolic link or junction in it is broken or not accessible. …* | Un collegamento non valido nel percorso. | Correggi il collegamento oppure registra direttamente la sua destinazione. |

Le radici vengono lette all'avvio: riavvia dopo averle modificate. **Amministrazione → Diagnostica → Criteri per le cartelle sorgente** elenca tutte le
cartelle registrate che violano i criteri (<span class="ci-ui">… cartelle registrate violano i criteri sulle sorgenti e non vengono indicizzate</span>), insieme alla voce di configurazione che le renderebbe consentite. Per le posizioni che nessuna configurazione può consentire viene mostrato
<span class="ci-ui" data-key="SourcePolicyNotFixable">La configurazione non può consentire questa posizione: modificare il percorso della cartella o rimuovere la cartella.</span>

### La cartella è assente o illeggibile {#the-folder-is-missing-or-unreadable}

| Messaggio | Causa | Soluzione |
|---|---|---|
| `No source connector can read folder '<name>'.` | La cartella non esiste più sul server (è stata eliminata o rinominata, un'unità o una condivisione non è montata, un volume Docker non è montato), oppure la sua modalità Git richiede Git e Git non è installato. | Ripristina o monta la cartella, correggi il percorso oppure installa Git. L'indice esistente della cartella viene conservato. |
| `Scanning '<name>' failed after <n> attempt(s): <message>` | Non è stato possibile elencare il contenuto della cartella dopo i tentativi previsti (3 per impostazione predefinita). | Leggi il messaggio interno (qui sotto). |
| `Cannot read directory '<path>': Access to the path '…' is denied.` (avviso) | Manca il permesso di lettura per una sottocartella. | Concedi l'accesso in lettura all'account che esegue ContextIndex. Finché una scansione è incompleta, i file mancanti **non** vengono rimossi dall'indice: `The scan was incomplete; <n> missing file(s) were kept in the index for safety.` |
| `Could not read file: …` (errore, con il numero di tentativi) | Non è stato possibile leggere un file, ad esempio perché bloccato da un altro programma o per mancanza di permessi. La versione precedente resta disponibile per la ricerca. | Correggi il permesso; l'esecuzione successiva riproverà a leggerlo. |
| `The project has no enabled source folders.` | Tutte le cartelle sono disabilitate oppure non ne esiste nessuna. | Aggiungi o abilita una cartella (<span class="ci-ui" data-key="NoFoldersHint">Aggiungere almeno una cartella sorgente per indicizzare questo progetto.</span>). |

Quando salvi una cartella, il percorso viene verificato: <span class="ci-msg" data-key="SourcePathDoesNotExist">La cartella non esiste o non è accessibile al server.</span>
Ricorda che il percorso è **sul server** (in Docker: il percorso nel container, `/sources/...`). ContextIndex non analizza la cartella
prima del salvataggio: <span class="ci-ui" data-key="NoDryRunHint">ContextIndex non analizza le cartelle prima del salvataggio: numero di file, file ignorati ed errori vengono riportati dalla prima esecuzione di indicizzazione.</span>

### Git {#git}

| Messaggio | Causa | Soluzione |
|---|---|---|
| `Git is not installed or not on PATH.`, oppure nel log `Git is not available; Git-aware indexing falls back to file-system enumeration.` | Git non è disponibile. Le cartelle della directory di lavoro vengono lette come normali cartelle; le cartelle con un ref Git o un mirror remoto non possono essere lette. | Installa Git e aggiungilo al `PATH` dell'account che esegue ContextIndex (anche per i servizi e i launch agent). |
| Nessuna indicazione di branch, commit o modifiche senza commit per un repository | Git rifiuta il repository perché appartiene a un altro utente (*dubious ownership*); la cartella viene letta come un normale insieme di file. | Esegui ContextIndex con l'account del proprietario oppure, per i repository attendibili, imposta `CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true`. |
| `Git ref '<ref>' was not found: …` | Il branch, il tag o il commit non esiste (oppure Git ha rifiutato il repository, vedi sopra). | Correggi il ref; recuperalo nel repository con un fetch. |
| `'<path>' is no longer a Git working tree.` | La cartella `.git` è stata rimossa o spostata. | Correggi il repository oppure imposta la modalità Git su <span class="ci-ui" data-key="GitModeNone">Solo file system</span>. |
| `Cloning the remote mirror failed: …` | URL errato, rete non disponibile o autenticazione non riuscita. ContextIndex non richiede mai credenziali (nessuna richiesta interattiva, nessun agente SSH). | Usa un URL senza credenziali incorporate, configura una chiave SSH con `ContextIndex:Git:SshCommand` (ad esempio `ssh -i /keys/deploy -o IdentitiesOnly=yes -o BatchMode=yes`) e consenti l'host. |
| `Fetching the remote mirror failed; indexing the last fetched state: …` (avviso) | Questa volta il repository remoto non era raggiungibile. | Viene indicizzato l'ultimo stato recuperato; correggi il problema di rete o le credenziali. |
| `git … exceeded <n> s.` | Git ha impiegato più di 5 minuti (elenco dei file) o 30 minuti (clone o fetch). | Controlla il repository e la rete; per i repository molto grandi potrebbe essere necessario eseguire manualmente la prima clonazione. |
| `Skipped: the project mixes worktrees or branches of one Git repository, which this server blocks.` | Due cartelle sono worktree o branch diversi dello stesso repository e l'impostazione <span class="ci-ui" data-key="WorktreeMixingPolicy">Combinazione di worktree/branch di un repository in un progetto</span> lo impedisce (impostazione predefinita in modalità centralizzata). | Inserisci ciascun worktree in un progetto separato, indicizza l'altro branch come istantanea (modalità Git <span class="ci-ui" data-key="GitModeRef">Branch / tag / commit</span>) oppure disabilita una cartella. |

## File mancanti dall'indice {#files-that-are-missing-from-the-index}

La maggior parte delle esclusioni è intenzionale e non genera messaggi. Verificale in quest'ordine:

| Motivo | Dettagli | Cosa modificare |
|---|---|---|
| L'estensione non è inclusa | Cartelle di documentazione: `.md .markdown .txt .html .htm .mmd .mermaid .svg` e `.sql`. Cartelle di codice: le estensioni del codice e della configurazione dei linguaggi supportati, più `.md .markdown .txt`. `.xml`, `.pdf`, `.docx`, `.rst` e `.adoc` non sono incluse per impostazione predefinita. L'elenco <span class="ci-ui" data-key="IncludeExtensions">Estensioni incluse</span> della cartella sostituisce completamente i valori predefiniti. | Amministrazione → Impostazioni: <span class="ci-ui" data-key="DocumentationExtensions">Estensioni dei file di documentazione</span>, <span class="ci-ui" data-key="CodeExtensions">Estensioni dei file di codice</span>; oppure l'elenco della cartella; oppure il tipo di cartella <span class="ci-ui" data-key="KindMixed">Misto</span>. |
| Un modello di esclusione corrisponde | I <span class="ci-ui" data-key="GlobalExcludePatterns">Modelli di esclusione globali</span> escludono `.git/ .vs/ .idea/ .vscode/ bin/ obj/ node_modules/ build/ dist/ out/ target/ coverage/ vendor/ .venv/ __pycache__/` e altro, oltre ai file generati e ai file di lock (`*.min.js`, `*.g.cs`, `*.Designer.cs`, `*.lock`, `package-lock.json`, `go.sum`, …). | Rimuovi il modello nelle Impostazioni oppure controlla i <span class="ci-ui" data-key="ExcludePatterns">Modelli di esclusione</span> della cartella. |
| `.gitignore` | Con <span class="ci-ui" data-key="RespectGitIgnore">Rispetta .gitignore</span> (attivo per impostazione predefinita), i file ignorati da Git non vengono indicizzati. I file tracciati vengono indicizzati anche quando corrispondono a `.gitignore`. | Disattiva l'impostazione per la cartella se ti servono i file ignorati. |
| Troppo grande | I file più grandi della <span class="ci-ui" data-key="MaxFileSizeKb">Dimensione massima del file (KB)</span> effettiva (quella della cartella, altrimenti quella del progetto, altrimenti il valore predefinito del server di 256 MB; al massimo 4 GB) vengono ignorati e riportati: un messaggio di diagnostica di avviso *Skipped: … is larger than the maximum file size of …* e una voce in <span class="ci-ui" data-key="FileLimitsTitle">File ignorati e limitati</span> nella pagina dell'esecuzione e nella scheda della qualità del progetto. Un file che supera il limite viene rimosso dall'indice all'esecuzione successiva. | <span class="ci-ui">Aumenta a …</span> accanto alla cartella (un clic, registrato nell'audit), oppure i limiti nella pagina del progetto e in Impostazioni. Vedi [File di grandi dimensioni](../user-guide/large-files.md). |
| Un file con segreti | `.env` e `.env.*` (tranne i modelli come `.env.example`), chiavi e certificati (`.pem`, `.key`, `.pfx`, `.p12`, …), file di credenziali (`credentials.json`, `.npmrc`, `.pypirc`, `nuget.config`, `kubeconfig`, …), qualsiasi file in `.ssh/ .gnupg/ .aws/ .azure/ .kube/ .m2/` e i file di configurazione con *secret* nel nome non vengono **mai** indicizzati. | Non configurabile, per scelta progettuale. |
| Binario o generato | *Skipped binary file.* (un byte NUL o molti caratteri di controllo all'inizio) e *Skipped generated file.* (marcatori come `<auto-generated`, `@generated`, `Code generated by`, `DO NOT EDIT`) sono messaggi di diagnostica di livello info, elencati con il loro motivo in <span class="ci-ui" data-key="FileLimitsTitle">File ignorati e limitati</span>. Il tipo viene rilevato dal contenuto, mai dalla dimensione. | Non configurabile. |
| Un collegamento simbolico | I collegamenti e i punti di analisi all'interno di una cartella non vengono seguiti. I sottomoduli Git vengono ignorati. | Registra la destinazione del collegamento o il sottomodulo come cartella separata. |
| Non ancora indicizzato | La pianificazione è <span class="ci-ui" data-key="IndexingModeManual">Manuale</span> oppure non è ancora trascorso l'intervallo previsto. | <span class="ci-ui" data-key="IndexNow">Indicizza ora</span>. |

I file di testo che non sono UTF-8 validi vengono letti come Windows-1252 ed elencati con il motivo *Codifica*. Un numero eccessivo di modelli o modelli non validi vengono segnalati con
`Invalid pattern '<pattern>': <reason>`.

## La ricerca semantica non trova nulla di nuovo {#semantic-search-finds-nothing-new}

Gli embedding vengono calcolati dopo l'indicizzazione dei file. Eventuali problemi in questa fase non causano mai il fallimento dell'esecuzione; la ricerca per parole chiave funziona e i chunk restano
*in attesa*:

| Messaggio (diagnostica o notifica) | Causa | Soluzione |
|---|---|---|
| `Semantic search is disabled for this project (no embedding profile).` | Il progetto non ha un profilo di embedding. | Scegli un profilo per il progetto. |
| `Embedding model unavailable: Model files for '<model>' are not installed. …` | Il modello non è mai stato scaricato oppure è stato eliminato. | Scaricalo da IA → Modelli ed embedding oppure con `contextindex models download <model>`. I progetti vengono indicizzati di nuovo automaticamente dopo il download. |
| `Embedding failed: …` | Il modello ha riscontrato un errore durante l'elaborazione di un gruppo di dati (ad esempio per memoria insufficiente). | Leggi il messaggio; riduci il carico delle altre attività; ripeti l'indicizzazione. |
| `<endpoint> is not reachable or the model '<model>' is not available: …` | Un server di embedding esterno (Ollama o compatibile con OpenAI) non è in funzione. | Avvialo oppure cambia il profilo. |
| <span class="ci-ui">Modello di embedding '…' non disponibile</span>: *La ricerca semantica ripiega sulla ricerca per parole chiave e per i nuovi chunk non vengono creati embedding.* | Lo stesso problema, segnalato come notifica. | Come sopra. |

La modifica del modello o del profilo di un progetto ricalcola gli embedding dell'intero progetto all'esecuzione successiva (<span class="ci-ui" data-key="EmbeddingProfileHint">La modifica del modello ricalcola gli embedding del progetto alla successiva esecuzione di indicizzazione.</span>); i vettori di modelli diversi non vengono mai mescolati.

## Rimane in coda {#stays-queued}

| Causa | Come riconoscerla | Soluzione |
|---|---|---|
| Un altro processo sta indicizzando il progetto | La CLI (`contextindex index`) o un altro host web con la stessa directory dei dati detiene il blocco del progetto. L'esecuzione attende e riprova ogni 15 s (nel log: `Project … is being indexed by another process; run … waits`). | Attendi che l'altro processo termini oppure arrestalo. |
| Troppe esecuzioni contemporanee | Viene indicizzato in parallelo solo un numero limitato di progetti (`ContextIndex:Monitoring:Budgets:MaxConcurrentIndexingRuns`). | Attendi oppure aumenta il limite. |
| La cartella `locks` non è scrivibile | L'esecuzione rimane in attesa indefinitamente, come se il blocco fosse detenuto da un altro processo. | Concedi all'account l'accesso in scrittura a `<data>/locks`. |

Il blocco è un file per progetto in `<data>/locks`. Il sistema operativo lo rilascia quando un processo termina, quindi un processo arrestato in modo anomalo non
lascia mai un blocco residuo.

## Un'esecuzione dura molto a lungo o sembra bloccarsi {#a-run-takes-very-long-or-seems-to-hang}

Non c'è un limite di tempo per un'intera esecuzione, ma le singole operazioni hanno dei limiti: un analizzatore si arresta dopo 60 s per file
(`Analyzer '<id>' timed out after 60 s.`) e viene messo in pausa per il resto dell'esecuzione dopo 25 errori consecutivi
(`Analyzer '<id>' is disabled for this run after repeated failures.`, visualizzato come <span class="ci-ui" data-key="CircuitOpen">In pausa (errori ripetuti)</span>);
i comandi Git si arrestano dopo 5 o 30 minuti.

- **La prima esecuzione su un repository di grandi dimensioni** richiede alcuni minuti (tempo misurato: circa 3 minuti per 5.500 file senza embedding), a cui si aggiunge il tempo per gli
  embedding. Le esecuzioni successive leggono solo le modifiche.
- **Il limite CPU**: l'indicizzazione usa al massimo il <span class="ci-ui" data-key="IndexingMaxCpuPercent">Limite CPU per l'indicizzazione</span> (per impostazione predefinita, il 50 % dei thread del processore,
  Amministrazione → Impostazioni). Aumentalo per velocizzare l'indicizzazione su una macchina su cui non lavori.
- **Soluzioni C# di grandi dimensioni**: quando il codice C# è molto esteso, viene eseguita solo l'analisi sintattica (`C# corpus too large for semantic analysis …`), che è più veloce.
- **Annulla** un'esecuzione con <span class="ci-ui" data-key="CancelRun">Annulla esecuzione</span> nella cronologia delle esecuzioni; si arresta al file successivo.

## Mancano relazioni verso un progetto collegato {#linked-project-relations}

Un plugin di analisi può creare relazioni verso un progetto collegato. Quando non ci riesce, la diagnostica dell'esecuzione ne indica il motivo
([relazioni scartate](../developer-guide/analyzers#dropped-relations)):

| Diagnostica | Causa | Soluzione |
|---|---|---|
| <span class="ci-msg" data-key="Svc_RelationTargetProjectRejected">La relazione è stata ignorata perché l’identificativo «…» del progetto di destinazione non è valido o il progetto non è collegato direttamente al progetto di origine.</span> | L'analizzatore ha indicato un progetto non collegato a questo. | Collega il progetto oppure correggi l'analizzatore. |
| <span class="ci-msg" data-key="Svc_RelationsDroppedTargetMissing">Scartate … relazione/i: la chiave di destinazione non esiste nel progetto collegato.</span> <span class="ci-msg" data-key="Svc_RelationsDroppedTargetMissingBy">Scartate … relazione/i di «…»: la chiave di destinazione non esiste nel progetto collegato.</span> | Il progetto collegato non ha la chiave o non è ancora indicizzato. | Indicizza il progetto collegato, poi di nuovo questo. |

## Database {#databases}

| Messaggio | Causa | Soluzione |
|---|---|---|
| `SqliteException: SQLite Error 13: 'database or disk is full'.` | L'unità che contiene la directory dei dati è piena. | Libera spazio (i vecchi backup in `<data>/backups` non vengono mai eliminati automaticamente). |
| `SQLite Error 5: 'database is locked'.` | Un altro programma tiene bloccato il file del database (strumento di backup, antivirus, client di sincronizzazione). | Escludi la directory dei dati da questi programmi. |
| `The PostgreSQL knowledge database of project '<id>' is unavailable. It was not replaced by another database; check the database server and the connection profile.` | Il server PostgreSQL non è raggiungibile oppure la connessione salvata non è corretta. | [I controlli della connessione PostgreSQL non riescono](./postgresql-connection). |
| `The PostgreSQL database of project '<id>' cannot be opened: no PostgreSQL connection profile is configured.` | La connessione in Connessioni ai database è stata rimossa. | Salvala di nuovo. |
| `Too many PostgreSQL project databases are in use at the same time; try again shortly (ContextIndex:Storage:PostgresMaxOpenDatabases).` | Tutti gli slot per i database sono rimasti occupati per un minuto. | Riprova; aumenta il limite rispettando il [budget delle connessioni](../installation/postgresql#the-connection-budget). |
| `The knowledge database <db> has schema version <n>, written by a newer ContextIndex version; …` | Il database del progetto è stato aggiornato da una versione più recente. | Torna a usare la versione più recente oppure ripristina il backup. |
| `… needs an upgrade to version <n>. This process does not upgrade databases: start the web host or run 'contextindex migrate'.` | La CLI ha trovato un database di progetto con una versione precedente dello schema. | Avvia una volta l'host web oppure esegui `contextindex migrate`. |

## La CLI: `contextindex index` {#the-cli-contextindex-index}

| Output | Codice di uscita | Significato |
|---|---|---|
| `Indexing <id>...` seguito da `<id>: Succeeded — …` | 0 | Operazione completata (anche `CompletedWithErrors` restituisce 0). |
| `<id>: the project is being indexed by another process (e.g. the ContextIndex web host); try again later.` | 1 | L'host web sta indicizzando il progetto; l'elaborazione degli altri progetti prosegue. |
| `<id>: Failed — …` oppure `Cancelled` | 1 | Consulta il messaggio. |
| `error: No projects to index. Create one with 'contextindex projects add'.` | 2 | Nessun progetto (abilitato) in questa directory dei dati: controlla `--data` / `ContextIndex__DataDirectory`. |
| `error: …` | 2 | Un errore di configurazione o del database, ad esempio una versione precedente dello schema (esegui `contextindex migrate`). |

Le esecuzioni della CLI compaiono nella cronologia delle esecuzioni dell'interfaccia web, ma senza l'avanzamento in tempo reale. Se l'host web si avvia mentre un'esecuzione della CLI è
ancora in corso, la contrassegna come Interrotta.

## La modalità di monitoraggio non reagisce {#watch-mode-does-not-react}

- Vengono monitorate solo le cartelle con la modalità Git Automatica, Directory di lavoro o Solo file system; **i ref Git e i mirror remoti non vengono mai monitorati**
  (seguono l'intervallo).
- Le modifiche in `.git/` e i file con estensioni non incluse vengono ignorati.
- Una cartella che non può essere monitorata viene segnalata nella pagina del progetto e genera una notifica, vedi [sotto](#watch-failed).
- Le unità di rete e i bind mount Docker su Windows e macOS potrebbero non generare eventi di modifica. In questi casi usa la modalità Intervallo.

### Monitoraggio delle modifiche non riuscito {#watch-failed}

Una cartella di un progetto in modalità di monitoraggio che non può essere monitorata, o il cui processo di monitoraggio si arresta con un errore, ora viene sempre segnalata (le versioni
precedenti si limitavano a registrare l'errore nel log e le modifiche smettevano di essere indicizzate senza alcuna segnalazione):

- La **pagina del progetto** mostra l'avviso <span class="ci-ui" data-key="WatchProblemTitle">Le modifiche non vengono monitorate.</span> con il motivo, ad esempio
  <span class="ci-msg">La cartella '…' non può essere monitorata: è stato raggiunto il limite di monitoraggi di file del sistema operativo (Linux: aumentare
  fs.inotify.max_user_watches e fs.inotify.max_user_instances). Finché non viene monitorata, le modifiche vengono indicizzate con esecuzioni manuali.</span>, oppure
  <span class="ci-msg">La cartella '…' non può essere monitorata: …</span> e <span class="ci-msg">Il monitoraggio delle modifiche della cartella '…' si è
  interrotto: …</span> con l'errore del sistema operativo.
- La **notifica** <span class="ci-ui">Monitoraggio delle modifiche di … non riuscito</span> (tipo `indexing.watch_failed`, avviso, per gli utenti con accesso in lettura
  al progetto): <span class="ci-ui">… Il progetto è in modalità di monitoraggio: avviare l'indicizzazione manualmente per acquisire le modifiche finché il monitoraggio non funziona
  di nuovo.</span> Si risolve automaticamente non appena la cartella viene nuovamente monitorata.
- Un processo di monitoraggio che si è arrestato viene riavviato al ciclo successivo dello scheduler, quindi un problema transitorio si risolve da solo.

Nel frattempo, avvia le esecuzioni manualmente (<span class="ci-ui" data-key="IndexNow">Indicizza ora</span>) oppure passa il progetto alla modalità *Intervallo*. Su **Linux**, nei repository di grandi dimensioni,
la causa abituale è il limite inotify del kernel: ogni cartella monitorata richiede un watch e ogni processo di monitoraggio richiede
un'istanza. Controlla e aumenta i limiti (come root):

```bash
sysctl fs.inotify.max_user_watches fs.inotify.max_user_instances      # the current values
sudo sysctl -w fs.inotify.max_user_watches=524288 fs.inotify.max_user_instances=512
printf 'fs.inotify.max_user_watches=524288\nfs.inotify.max_user_instances=512\n' | sudo tee /etc/sysctl.d/90-contextindex.conf
```

I limiti si applicano per utente, quindi l'utente del servizio e gli altri programmi dello stesso utente (IDE, strumenti di sincronizzazione dei file) li condividono. In un container
si applicano i limiti dell'host.

## Un indice non aggiornato {#a-stale-index}

<span class="ci-ui">L'indice di … è obsoleto</span>: nessuna esecuzione riuscita da oltre 72 ore (valore configurabile) per un progetto che non è in modalità
Manuale. Il banner <span class="ci-ui">… potrebbe essere obsoleto</span> indica che le sorgenti sono cambiate dopo l'ultima indicizzazione riuscita. Consulta le
ultime esecuzioni del progetto per individuarne il motivo.

## Pagine correlate {#related-pages}

- [Processi di indicizzazione](../user-guide/indexing-jobs)
- [Progetti](../user-guide/projects)
- [Impostazioni](../administration/settings)
- [La GPU non viene utilizzata](./gpu-not-used), [I controlli della connessione PostgreSQL non riescono](./postgresql-connection)
