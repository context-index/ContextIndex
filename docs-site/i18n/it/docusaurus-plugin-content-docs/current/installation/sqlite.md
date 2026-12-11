---
title: "SQLite (database predefinito)"
description: "Il database integrato: dove si trovano i file, quanto spazio occupano, come vengono salvati i backup mentre ContextIndex è in esecuzione e quando spostare un progetto o l'intera installazione su PostgreSQL."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

SQLite è il database predefinito di ContextIndex. È integrato: non devi installare né configurare nulla e non serve una password. Ogni installazione
lo usa inizialmente, a meno che tu non scelga PostgreSQL nella [configurazione iniziale](../getting-started/first-run-setup).

## I file {#the-files}

Tutti i file SQLite si trovano nella [directory dei dati](../administration/data-directory):

| File | Contenuto |
|---|---|
| `contextindex.db` | Il **database di gestione**: utenti, ruoli, permessi, chiavi API, impostazioni, progetti e cartelle, esecuzioni di indicizzazione, notifiche, monitoraggio, registro di audit |
| `contextindex.db-wal`, `contextindex.db-shm` | Il log write-ahead di SQLite e il relativo indice. Fanno parte del database: non eliminarli mai mentre ContextIndex è in esecuzione. |
| `projects/<project-id>-<hash>.db` | Un **database della conoscenza per ogni progetto**: documenti, chunk, vettori, entità e relazioni (ciascuno con i propri file `-wal` e `-shm`) |
| `projects/backups/` | Una copia del database di un progetto prima dell'aggiornamento del relativo schema |
| `backups/` | Backup creati da `contextindex backup` e prima di ogni aggiornamento del database di gestione |
| `contextindex.db.schema.lock` | È presente mentre un processo aggiorna lo schema |

Puoi spostare la cartella dei database dei progetti con `ContextIndex:Storage:SqliteDirectory` (variabile d'ambiente
`ContextIndex__Storage__SqliteDirectory`), ad esempio su un'unità più veloce o più capiente.

## Come viene usato SQLite {#how-sqlite-is-used}

| Funzionalità | Su SQLite |
|---|---|
| Ricerca per parole chiave | Indice full-text FTS5 (BM25), con riconoscimento degli identificatori |
| Ricerca semantica | Ricerca esatta su tutti i vettori del progetto, in memoria, con istruzioni SIMD |
| Concorrenza | Modalità WAL: più lettori, un solo scrittore per file. Progetti diversi vengono indicizzati in parallelo perché ciascuno ha il proprio file. |
| Vettori in memoria | Caricati alla prima ricerca semantica di un progetto o dal precaricamento all'avvio (`ContextIndex:Search:WarmUp`), nel formato int8 (circa un quarto dello spazio occupato in formato float: ≈ 90 MB per 117.000 vettori a 768 dimensioni). Rimossi dalla memoria dopo 15 minuti senza ricerche semantiche (`ContextIndex:Storage:VectorCacheIdleMinutes`), o dopo un minuto in caso di memoria insufficiente. |

La prima ricerca semantica dopo l'avvio carica il modello di embedding e i vettori del progetto: servono alcuni secondi per un progetto grande; la
pagina di ricerca appare subito e indica che la ricerca è in corso. L'host web prepara entrambi in background subito dopo l'avvio,
quando la macchina ha abbastanza memoria libera (`ContextIndex:Search:WarmUp`, valore predefinito `Auto`; `Keyword` ne rinvia il caricamento in memoria fino alla
prima ricerca semantica, `Off` disattiva il precaricamento; vedi il [riferimento della configurazione](../administration/configuration-reference#search)). La prima ricerca semantica dopo un'esecuzione di indicizzazione ricostruisce una cache
dei filtri (circa 0,1 s su un indice grande).

## Quanto spazio occupa {#how-large-it-grows}

Le dimensioni dipendono dalle sorgenti e dal modello di embedding (più dimensioni, più byte per chunk). Valori misurati:

| Progetto | Documenti | Chunk | Vettori | Database |
|---|---|---|---|---|
| dotnet/efcore | 5.530 | 72.340 | 384 dimensioni (multilingual-e5-small) | 853 MB |
| Un repository grande con contenuti misti | 16.000 | 117.000 | 768 dimensioni (EmbeddingGemma) | 1,4 GB |

Prevedi spazio libero sufficiente per almeno un'altra copia dei database: l'aggiornamento di un database SQLite viene eseguito solo dopo un backup verificato e
viene rifiutato se il disco è troppo pieno (il messaggio indica quanto spazio serve).

## Quando usare PostgreSQL {#when-to-use-postgresql-instead}

SQLite è la scelta giusta per una singola macchina e per progetti piccoli e medi. ContextIndex consiglia PostgreSQL con pgvector quando un
progetto supera i **50.000 chunk** o il file del database supera **1 GB**:

- la pagina del progetto mostra <span class="ci-ui" data-key="LargeSqliteHintTitle">Progetto grande su SQLite</span>: <span class="ci-ui">Questo progetto ha … chunk in un database
  SQLite di … . Per progetti di queste dimensioni è consigliato PostgreSQL con pgvector: i vettori rimangono nel database con un indice HNSW
  anziché essere caricati in memoria per la ricerca semantica.</span>
- gli amministratori ricevono una sola notifica, <span class="ci-ui">Il progetto … è grande per SQLite</span>.

Le soglie sono `ContextIndex:Storage:LargeSqliteProjectChunks` (valore predefinito `50000`) e `LargeSqliteProjectSizeMb` (valore predefinito `1024`; `0`
disattiva il consiglio).

Altri motivi per scegliere PostgreSQL: un server per un team con molti utenti simultanei, più host web, backup centralizzati di un server di database.
La capacità di elaborazione di SQLite è limitata dalla CPU: il calcolo esatto dei punteggi dei vettori esamina ogni vettore del modello (≈ 5 ms per query per 72.000
vettori) e FTS5 calcola il punteggio di ogni chunk che corrisponde a un termine comune. Valori misurati sull'indice di efcore: circa 446 richieste al secondo con
20 utenti simultanei (95º percentile: 103 ms).

### Spostare un progetto {#move-one-project}

Nella pagina del progetto, il pannello <span class="ci-ui" data-key="KnowledgeDatabase">Database della conoscenza</span> contiene <span class="ci-ui" data-key="ChangeDatabase">Cambia database</span>:
<span class="ci-ui" data-key="ChangeDatabaseHint">Sposta la conoscenza del progetto in un nuovo database. Il database attuale resta in uso finché il nuovo non è convalidato e viene conservato in seguito.</span> Due metodi:

| Metodo | Cosa fa |
|---|---|
| <span class="ci-ui" data-key="MethodCopy">Migra i dati esistenti</span> | Copia documenti, chunk, fatti, relazioni, stato degli analizzatori e vettori; gli identificatori vengono mantenuti nel nuovo database. |
| <span class="ci-ui" data-key="MethodReindex">Reindicizza dalle sorgenti</span> | Ricostruisce tutto a partire dalle cartelle sorgenti. La conoscenza che le sorgenti attuali non possono riprodurre non viene trasferita. |

Devi prima salvare un server PostgreSQL in Amministrazione → Connessioni ai database ([PostgreSQL con pgvector](./postgresql)).

### Spostare il database di gestione {#move-the-management-database}

Il database di gestione viene scelto una sola volta, durante la configurazione iniziale. Puoi cambiarlo in seguito in Amministrazione → Database, ma questa
operazione **non è una migrazione**: ContextIndex si avvia quindi con un database di gestione **vuoto** (utenti, impostazioni e progetti non vengono copiati),
e devi aggiungere e indicizzare di nuovo tutti i progetti. Decidi fin dall'inizio.

## Backup mentre ContextIndex è in esecuzione {#backups-while-contextindex-runs}

Non copiare i file `.db` mentre ContextIndex è in esecuzione: senza il file WAL, la copia potrebbe essere incompleta o danneggiata. Usa il backup integrato,
che crea una copia coerente di un database in uso (`VACUUM INTO`) e la verifica:

```bash
contextindex backup
```

Copia il database di gestione, tutti i database SQLite dei progetti, il portachiavi e `database.json`. Vedi
[Backup e ripristino](./backup-and-restore).

## Problemi {#problems}

| Messaggio o sintomo | Causa | Soluzione |
|---|---|---|
| `SQLite Error 13: 'database or disk is full'` in un messaggio diagnostico di indicizzazione | L'unità che contiene la directory dei dati è piena. | Libera spazio o sposta i database dei progetti (`Storage:SqliteDirectory`). Rimuovi i vecchi backup in `backups/` e `projects/backups/` (non vengono mai eliminati automaticamente). |
| `SQLite Error 5: 'database is locked'` | Un altro programma tiene aperto il file, ad esempio uno strumento di backup, un antivirus o un client di sincronizzazione (OneDrive, Dropbox) che opera sulla directory dei dati. | Escludi la directory dei dati dai client di sincronizzazione e dalle scansioni in tempo reale; non aprire i file con altri strumenti mentre ContextIndex è in esecuzione. |
| Ricerche lente su un'unità di rete | SQLite sui file system di rete è lento e il blocco dei file è inaffidabile. | Mantieni la directory dei dati su un'unità locale. |
| La prima ricerca semantica richiede alcuni secondi | Il modello e i vettori vengono caricati su richiesta. | È normale una volta a ogni avvio (e dopo il periodo di inattività). Per progetti molto grandi usa PostgreSQL. |

## Pagine correlate {#related-pages}

- [PostgreSQL con pgvector](./postgresql)
- [Backup e ripristino](./backup-and-restore)
- [La directory dei dati](../administration/data-directory)
- [Database](../administration/database) e [Connessioni ai database](../administration/database-connections)
