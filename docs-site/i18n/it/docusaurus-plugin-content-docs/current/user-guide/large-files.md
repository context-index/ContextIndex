---
title: File di grandi dimensioni
description: "Come ContextIndex indicizza file di centinaia di megabyte: la dimensione massima dei file (server, progetto, cartella), la lettura come flusso e la suddivisione in chunk secondo la struttura, JSON Pointer, il limite di embedding per file e come vengono riportati i file ignorati."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

import Screenshot from '@site/src/components/Screenshot';

# File di grandi dimensioni

Un progetto può contenere un manuale di 200 MB, un file di evidenze esportato di 45 MB in JSON, codice generato o file di dati. ContextIndex
li indicizza: sono ricercabili all'inizio, a metà e alla fine, leggibili per intervallo di righe, e i valori JSON sono indirizzabili tramite
JSON Pointer. Nulla viene ignorato in silenzio.

## La dimensione massima dei file {#the-maximum-file-size}

Per impostazione predefinita vengono indicizzati i file fino a **256 MB**. Il limite ha tre livelli; prevale il più specifico:

| Livello | Dove | Predefinito | Intervallo |
|---|---|---|---|
| Server | Amministrazione → Impostazioni → <span class="ci-ui" data-key="MaxFileSizeKb">Dimensione massima del file (KB)</span> | 262144 KB (256 MB) | da 1 KB a 4 GB |
| Progetto | Pagina del progetto → *Prestazioni dell'indicizzazione* → <span class="ci-ui" data-key="LargeFilesTitle">File di grandi dimensioni</span> | vuoto: il valore predefinito del server | da 1 KB a 4 GB |
| Cartella | La <span class="ci-ui" data-key="MaxFileSizeKb">Dimensione massima del file (KB)</span> della cartella | 0: il limite del progetto o del server | 0, oppure da 1 KB a 4 GB |

Perché 256 MB: copre con margine i manuali voluminosi, le evidenze esportate e i file di dati generati, mentre un singolo dump accidentale di
gigabyte (un'esportazione di database, un archivio di log) resta fuori dall'indice finché qualcuno non aumenta il limite per esso. La lettura
come flusso mantiene limitata la memoria, quindi un limite elevato costa tempo e spazio su disco, non memoria. Il tetto di 4 GB è quanto un
database di progetto contiene ancora comodamente.

Oltre **50 MB** le impostazioni mostrano un avviso: i file molto grandi richiedono più tempo per l'indicizzazione, più spazio su disco (circa
2,5 volte il loro testo) e producono molti più chunk di cui calcolare gli embedding.

Riga di comando e API: `contextindex projects file-size-limit <project> <size|inherit> [--folder <name>]` (ad esempio `512MB`),
`contextindex projects update <project> --max-file-size 1GB`, `contextindex projects folders update <project> <folder> --max-file-size inherit`;
`PUT /api/v1/manage/projects/{id}/file-size-limit`. Ogni modifica viene registrata nell'audit con il valore vecchio e quello nuovo
(`project.file-size-limit-changed`, `project.updated`, `settings.updated`).

Aggiornamento: le cartelle che avevano ancora il precedente valore predefinito di 2.048 KB non hanno mai scelto un limite; dopo
l'aggiornamento ereditano i nuovi limiti. Le impostazioni del server che avevano ancora 2.048 KB ricevono 256 MB. Un limite scelto da
qualcuno viene mantenuto.

## Come vengono indicizzati i file di grandi dimensioni {#how-large-files-are-indexed}

I file fino a 16 MB vengono letti per intero e analizzati da ogni analizzatore, come prima. I file oltre 16 MB vengono letti come
**flusso**: ContextIndex non tiene mai l'intero file in memoria. Misurato su SQLite (picco del working set dell'intero processo di
indicizzazione, cache del database inclusa): da 230 a 380 MB per un manuale di 50 MB, da 180 a 230 MB per un file JSON di 45 MB e circa
410 MB per un manuale di 200 MB; leggere per intero i file di 50 MB e 45 MB richiedeva 830 e 730 MB. Il testo viene suddiviso in chunk
secondo la struttura del suo formato:

| Formato | I chunk terminano in corrispondenza di |
|---|---|
| Markdown | titoli (fuori dai blocchi di codice); il percorso dei titoli è la sequenza dei titoli, ogni titolo è una sezione |
| JSON | valori: elementi di array grandi, membri di oggetti grandi; il percorso dei titoli è il JSON Pointer (`/cases/12 … /cases/14`) |
| YAML | documenti (`---`) e chiavi di primo e secondo livello |
| XML | gli elementi figli della radice (XML indentato) |
| CSV, TSV | righe; la riga di intestazione è il percorso dei titoli di ogni chunk |
| Codice sorgente | dichiarazioni di primo livello (classi, funzioni); dai file oltre 16 MB non vengono estratti simboli (riportato) |
| Testo, log | paragrafi e record di log che iniziano con un timestamp |

I chunk sono porzioni esatte e contigue del file, quindi il testo di un file letto come flusso è salvato solo nei suoi chunk e ogni
intervallo di righe viene ricostruito da essi (`get_document`, la pagina del documento). Una riga più lunga della dimensione massima del
chunk (JSON minimizzato) viene suddivisa. I file binari e generati vengono riconosciuti dai loro primi byte, mai dalla dimensione.

## JSON {#json}

I file JSON di qualsiasi dimensione vengono analizzati dallo stesso analizzatore a flusso (nessun limite al numero di chiavi): i valori dei
primi tre livelli diventano **entità valore JSON** (tipo `json_value`) con il loro JSON Pointer, il tipo, l'intervallo di righe, la
dimensione, il numero di figli e un hash del valore che ignora la formattazione (valori uguali in file diversi hanno lo stesso hash). Ne
vengono registrati al massimo 10.000 per file, la metà a ogni livello più profondo, così i record di un array grande precedono i loro campi;
ogni valore resta ricercabile e leggibile.

Per leggere un valore senza l'intero file, gli agenti chiamano lo strumento MCP di sola lettura `get_json_value` con un puntatore come
`/cases/12/result`; l'API ha `GET /api/v1/documents/{id}/json?pointer=…` e `GET /api/v1/projects/{projectId}/document/json?path=…&pointer=…`,
la riga di comando `contextindex documents json <id> <pointer>`. La risposta contiene il testo JSON del valore (troncato per impostazione
predefinita a 20.000 caratteri), il tipo, le righe, la dimensione, l'hash e i puntatori dei primi membri o elementi.

## Costo degli embedding {#embedding-cost}

Un manuale di 200 MB ha circa 120.000 chunk. I chunk di un file oltre il **Limite di embedding per file (chunk)** (Amministrazione →
Impostazioni → *Prestazioni dell'indicizzazione*, predefinito 20.000, 0 = nessun limite) non ricevono un vettore: la ricerca per parole
chiave e quella ibrida trovano comunque il testo in tutto il file; la ricerca semantica ne copre la prima parte. Il riepilogo
dell'esecuzione li conta (*… solo per parole chiave per il limite di embedding per file*).

Non esiste un limite per modello di embedding: ciò che costa un file grande è il suo numero di chunk per la velocità del modello, che il
limite per file contiene per ogni modello; il limite di input proprio del modello è già rispettato dalla dimensione dei chunk. Un limite per
modello renderebbe inoltre l'indice dipendente dal modello, e cambiare modello cambierebbe ciò che è ricercabile semanticamente.

Prima di una ricostruzione completa di un progetto con file oltre 50 MB, la pagina del progetto e la conferma mostrano quanto costano:
*File oltre 50 MB: 3 (1.2 GB): circa 780.000 chunk, di cui 60.000 con vettori. Un'esecuzione completa richiede circa 7 min per questi file e
circa 20 min per calcolarne gli embedding.* Il limite CPU dell'indicizzazione e i limiti delle GPU si applicano come per ogni esecuzione.

## File ignorati e limitati {#skipped-and-limited-files}

Ogni file che un'esecuzione ha ignorato o indicizzato con un limite è una voce di diagnostica con il motivo e la dimensione, elencata in
<span class="ci-ui" data-key="FileLimitsTitle">File ignorati e limitati</span> nella pagina dell'esecuzione e nella scheda della qualità del progetto
(*Statistiche del progetto → Qualità della conoscenza*):

| Motivo | Significato |
|---|---|
| <span class="ci-ui" data-key="AiHfTooLarge">Troppo grande</span> | Più grande della dimensione massima dei file; <span class="ci-ui" data-key="FileLimitsRaise">Aumenta a …</span> accanto alla cartella imposta il limite della cartella alla successiva potenza di due che lo include |
| <span class="ci-ui" data-key="FileLimitReason_binary">Binario</span>, <span class="ci-ui" data-key="FileLimitReason_generated">Generato</span> | Escluso in base al contenuto |
| <span class="ci-ui" data-key="FileLimitReason_encoding">Codifica</span> | UTF-8 non valido; letto come Windows-1252 |
| <span class="ci-ui" data-key="FileLimitReason_analyzer">Limite dell'analizzatore</span> | Struttura registrata in parte (entità JSON, struttura dei titoli), oppure codice sorgente oltre 16 MB indicizzato come testo |
| <span class="ci-ui" data-key="FileLimitReason_embedding">Limite di embedding</span> | I chunk oltre il limite di embedding per file restano solo per parole chiave |
| <span class="ci-ui" data-key="FileLimitReason_streamed">File di grandi dimensioni</span> | Letto come flusso (informazione: dimensione, chunk, righe) |

<Screenshot
  name="projects/file-limits"
  pending
  alt="File ignorati e limitati nella scheda della qualità di un progetto: i conteggi per motivo e la dimensione massima dei file di ogni cartella"
  marks={[
    {n: 1, region: 'reasons'},
    {n: 2, region: 'folders'},
  ]}
/>

1. I file dell'ultima esecuzione contati per motivo, oppure <span class="ci-ui" data-key="FileLimitsNone">Nessun file è stato ignorato o limitato.</span>
2. <span class="ci-ui" data-key="FileLimitsFolders">Dimensione massima dei file per cartella</span>: il limite di ogni cartella e la sua
   provenienza, i file ignorati per la loro dimensione e <span class="ci-ui" data-key="FileLimitsRaise">Aumenta a …</span> quando un limite più alto li includerebbe.
   Sotto, i file stessi (25 per pagina) con cartella, percorso, motivo, dimensione e messaggio.

`contextindex projects file-limits <project> [--run <run>]` e `GET /api/v1/monitoring/projects/{projectId}/file-limits`
(`…/indexing/runs/{runId}/file-limits`) mostrano le stesse informazioni.
