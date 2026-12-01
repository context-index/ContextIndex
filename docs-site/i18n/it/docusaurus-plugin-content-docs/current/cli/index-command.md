---
title: "contextindex index"
description: "Indicizza i progetti dalla riga di comando: esecuzioni incrementali e complete, il blocco condiviso con l'app web, la riga di riepilogo e i codici di uscita."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex index` indicizza i progetti **in questo processo**, con la stessa pipeline di indicizzazione dell'app web: legge le cartelle
sorgente, analizza i file modificati, collega il grafo della conoscenza e genera gli embedding del nuovo testo quando il modello di embedding è installato. È pensato
per script, processi CI, server senza interfaccia grafica e prime esecuzioni di grandi dimensioni al di fuori dell'app web.

```text
contextindex index [project ...] [--full] [--data <data-directory>]
```

| Argomento / opzione | Valore predefinito | Effetto |
|---|---|---|
| `project ...` | tutti i progetti **abilitati** | Id dei progetti da indicizzare, uno dopo l'altro, nell'ordine indicato. Un progetto specificato viene indicizzato anche se è disabilitato. |
| `--full` | disattivato (incrementale) | Ricostruzione completa: ogni file viene analizzato di nuovo, non solo quelli modificati. |

## Cosa fa un'esecuzione {#what-a-run-does}

Per ogni progetto:

1. Acquisisce il **blocco di indicizzazione** del progetto (un file in `<data>/locks`). Se il blocco è già detenuto da un altro processo, ad esempio l'app web, il
   progetto viene saltato con il messaggio <span class="ci-msg">&lt;project&gt;: the project is being indexed by another process (e.g. the
   ContextIndex web host); try again later.</span>
2. Registra un'esecuzione di indicizzazione con origine **CLI** e richiedente `cli`. L'esecuzione compare nell'app web nella
   cronologia di indicizzazione del progetto come qualsiasi altra esecuzione.
3. Stampa `Indexing <project>...`, esegue la pipeline e stampa la **riga di riepilogo**:

   ```text
   shop: Succeeded — 4 added, 0 changed, 0 renamed, 0 deleted, 0 unchanged, 0 failed; 6 unresolved relations; 0 chunks embedded, 17 pending
   ```

   Lo stato è `Succeeded`, `CompletedWithErrors`, `Failed` o `Cancelled`; seguono il riepilogo dell'esecuzione o il relativo errore.

Le esecuzioni in modalità **Incrementale** (predefinita) usano gli hash del contenuto e gli id dei blob Git: i file invariati vengono saltati, quelli rinominati ed eliminati vengono
riconosciuti e gli embedding del testo invariato non vengono mai rigenerati. Una seconda esecuzione senza modifiche riporta quindi solo file `unchanged`. Usa
`--full` dopo aver modificato le impostazioni degli analizzatori o quando vuoi ricostruire da zero l'indice di un progetto.

**Embedding:** l'esecuzione genera gli embedding dei nuovi chunk con il modello di embedding del progetto, se il modello è installato nella directory dei dati.
Altrimenti i chunk restano in attesa (`… chunks embedded, N pending`) e la ricerca per parole chiave è già disponibile; installa il modello con
[`contextindex models download`](./models.md) ed esegui di nuovo l'indicizzazione.

La pianificazione di un progetto (*Manuale*, *Intervallo*, *Monitoraggio*) non influisce su questo comando: la CLI indicizza quando la richiami.

## Annullamento {#cancelling}

**Ctrl+C** annulla correttamente l'indicizzazione del progetto corrente: l'esecuzione viene registrata come `Cancelled` e la successiva prosegue in modalità incrementale. I
progetti rimanenti della stessa chiamata vengono comunque avviati; premi di nuovo Ctrl+C per ciascuno oppure arresta il processo.

## Codici di uscita {#exit-codes}

| Codice | Quando |
|---|---|
| `0` | Ogni progetto ha terminato con stato `Succeeded` o `CompletedWithErrors` (i problemi dei singoli file vengono registrati nella diagnostica dell'esecuzione). |
| `1` | Almeno un progetto ha terminato con stato `Failed` o `Cancelled`, oppure è stato saltato perché un altro processo lo stava indicizzando. Gli altri progetti sono stati comunque elaborati. |
| `2` | <span class="ci-msg">error: No projects to index. Create one with 'contextindex projects add'.</span>: nessun progetto è abilitato e non è stato specificato alcun id. Si applica anche a ogni [errore generale](./index.md#exit-codes), ad esempio uno schema obsoleto. |

## Messaggi {#messages}

| Output | Causa | Soluzione |
|---|---|---|
| <span class="ci-msg">&lt;project&gt;: the project is being indexed by another process (e.g. the ContextIndex web host); try again later.</span> | L'app web (o una seconda CLI) sta indicizzando questo progetto. | Attendi ed esegui di nuovo il comando oppure segui l'esecuzione nell'app web. |
| <span class="ci-msg">nope: Failed — Project 'nope' no longer exists.</span> (con una voce di log `fail:`) | L'id del progetto è errato. | `contextindex projects list` mostra gli id. |
| <span class="ci-msg">Failed — Skipped: the project mixes worktrees or branches of one Git repository, which this server blocks.</span> | Le cartelle del progetto combinano worktree o branch dello stesso repository, una configurazione vietata dai criteri del server. | Modifica le cartelle nell'app web (*Progetti → Modifica*). |
| Il messaggio diagnostico <span class="ci-msg">The project has no enabled source folders.</span> nell'esecuzione | Tutte le cartelle del progetto sono disabilitate. | Abilita una cartella nell'app web. |

I dettagli di un'esecuzione (diagnostica dei singoli file, tempi) si trovano nell'app web nella pagina del progetto e in [Processi di indicizzazione](../user-guide/indexing-jobs.mdx).
Per le esecuzioni lente o non riuscite, consulta [Problemi di indicizzazione](../troubleshooting/indexing-problems.md).

## Esempi {#examples}

```bash
contextindex index                      # all enabled projects, incremental
contextindex index shop billing         # two projects
contextindex index shop --full          # full rebuild of one project
```

Un processo notturno che segnala un errore quando l'indicizzazione non riesce (bash):

```bash
contextindex index --data /srv/contextindex || echo "indexing failed" >&2
```

PowerShell:

```powershell
contextindex index --data C:\ContextIndex
if ($LASTEXITCODE -ne 0) { Write-Error "indexing failed" }
```

:::tip[Prime esecuzioni di grandi dimensioni]

La prima esecuzione su un repository di grandi dimensioni è limitata dalla capacità di elaborazione della CPU. Eseguirla con la CLI mantiene reattiva l'app web e produce un semplice log testuale; aggiungi
`Logging__LogLevel__ContextIndex=Information` per vedere i tempi di ogni fase. Preferisci una build Release a una sessione di debug.

:::

## Pagine correlate {#related-pages}

- [contextindex projects](./projects.md): crea i progetti da indicizzare.
- [contextindex models](./models.md): il modello di embedding per la ricerca semantica.
- [Processi di indicizzazione](../user-guide/indexing-jobs.mdx) e [Progetti](../user-guide/projects.mdx) nella guida utente.
- [Riferimento CLI](./index.md): configurazione, directory dei dati, codici di uscita.
