---
title: "contextindex mcp"
description: "Il server MCP locale di sola lettura su stdio: cosa fa, cosa richiede, come lo avvia un agente di programmazione e cosa significano i suoi messaggi."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

`contextindex mcp` esegue il **server MCP locale**: comunica tramite il Model Context Protocol su **stdin e stdout**, così un agente di programmazione
(Claude Code, Codex CLI, VS Code, Cursor e altri) può avviarlo come processo figlio e interrogare l'indice locale. Offre lo
stesso insieme di strumenti dell'endpoint remoto `/mcp` dell'app web, senza connessione di rete, chiave API o accesso.

```text
contextindex mcp [--data <data-directory>]
```

Il comando non ha opzioni proprie. Normalmente non devi eseguirlo tu in un terminale: è l'agente ad avviarlo e a comunicare con esso.

## Cosa fa {#what-it-does}

| Aspetto | Comportamento |
|---|---|
| Trasporto | stdio. **stdout trasporta solo il protocollo**; ogni riga di log viene inviata a stderr. |
| Nome del server | `contextindex`, con la versione del prodotto (la stessa di `contextindex --version`). |
| Strumenti | Gli strumenti integrati di sola lettura della [guida di riferimento degli strumenti](../mcp/tools.md): `search_documentation`, `search_knowledge`, `get_document`, `get_json_value`, `get_document_hierarchy`, `get_table_details`, `find_entities`, `get_entity_relationships`, `trace_dependencies`, `analyze_impact`, `get_impact_diagram`, `get_project_structure`, `get_project_information`, `get_indexing_status`, `get_architecture_map`, `get_file_dependencies`, `get_cross_project_map`, `get_token_usage_summary`, `get_build_state`, `list_ui_contributions`, `list_plugin_data`, `export_plugin_data`. Ogni strumento integrato è annotato come di sola lettura, non distruttivo, idempotente e a mondo chiuso. Vengono aggiunti gli strumenti di sola lettura dei plugin attivati; gli strumenti dei plugin che modificano i dati non vengono mai offerti tramite stdio. |
| Prompt e risorse | Il prompt `cite_sources` e il modello di risorsa dei passaggi citati (`contextindex://project/{projectId}/file/{+path}`); vedi [Prompt e risorse](../mcp/tools.md#prompt-and-resources). |
| Accesso | Un **lettore locale**: tutti i progetti nell'indice sono leggibili. I permessi sui progetti degli account utente non si applicano, perché chi può avviare il processo può comunque leggere la directory dei dati. |
| Database | Aperto **in sola lettura per quanto riguarda lo schema**: il server non crea, aggiorna né esegue mai migrazioni di un database. |
| Indicizzazione | Nessuna. Il server risponde usando l'indice esistente. Mantieni aggiornato l'indice con le pianificazioni dell'app web o con [`contextindex index`](./index-command.md). |
| Durata | Finché il client non chiude stdin o arresta il processo. |

All'avvio, il server invia al client anche delle **istruzioni**, che indicano all'agente da dove iniziare:

> ContextIndex fornisce conoscenze di sola lettura, supportate dalle fonti, sui progetti software indicizzati (documentazione, codice sorgente, schemi
> di database e relative relazioni). Per domande su ContextIndex stesso (la sua dashboard,
> le impostazioni e le funzionalità) chiama prima search_documentation e non inventare funzionalità che non descrive.
> Per i progetti indicizzati inizia con search_knowledge; apri il testo completo con get_document; usa get_table_details,
> get_entity_relationships, trace_dependencies e analyze_impact per le domande sulla struttura. Per sottoprogetti, soluzioni, workspace,
> moduli, livelli e organizzazione di un progetto, chiama get_project_structure (get_project_information elenca le cartelle sorgenti, non
> i sottoprogetti). Per un singolo valore di un file JSON di grandi dimensioni chiama get_json_value con il relativo JSON Pointer (ad es. /cases/12/result)
> invece di leggere l'intero documento. Cita le fonti numerate nell'ordine delle evidenze. Usa i collegamenti Markdown file:line cliccabili forniti,
> preferendo il file locale quando disponibile, poi il pannello di controllo indicizzato. Certezza della relazione: verificata (dimostrata da un parser/compilatore),
> documentata (dichiarata nella documentazione), inferita (potenziale; solo quando includeInferred=true).

## Requisiti {#requirements}

- Una directory dei dati **inizializzata**: l'app web vi è stata eseguita almeno una volta (configurazione iniziale), oppure `contextindex migrate` ha creato il
  database. Se la cartella è vuota, il server si arresta (vedi [Messaggi](#messages)).
- La **stessa directory dei dati e lo stesso database** dell'installazione che esegue l'indicizzazione: si applicano le [regole di configurazione](./index.md#configuration)
  della CLI. L'ambiente dell'agente determina quale cartella usa il server, quindi imposta `ContextIndex__DataDirectory` nella configurazione
  del client se l'indice non si trova nella cartella predefinita di quell'utente.
- La **stessa versione dello schema**: il comando `mcp` di una versione più recente di ContextIndex rifiuta un database precedente finché l'app web o `contextindex migrate`
  non lo aggiorna, e ogni versione rifiuta un database di una versione successiva.
- Per la ricerca semantica e ibrida, il modello di embedding dei progetti deve essere installato nella directory dei dati; altrimenti la ricerca
  usa come ripiego le parole chiave e lo segnala negli avvisi.

## Configurazione del client {#client-configuration}

La configurazione tipica, con `command` e `args`:

```json
{
  "mcpServers": {
    "contextindex": {
      "command": "contextindex",
      "args": ["mcp"],
      "env": { "ContextIndex__DataDirectory": "/path/to/data" }
    }
  }
}
```

- Con un archivio di una release, usa il percorso completo di `cli/contextindex` (Windows: `cli\\contextindex.exe` in JSON), a meno che la cartella non sia nel
  `PATH`. Ometti `env` se la directory dei dati predefinita è quella corretta.
- Da un checkout dei sorgenti: `"command": "dotnet"`, `"args": ["run", "--project", "<repo>/src/ContextIndex.Cli", "--", "mcp"]`. Il primo
  avvio compila il progetto e può richiedere più tempo di quanto il client attenda; compila prima il progetto una volta, oppure pubblica la CLI.
- Con lo [strumento .NET](./index.md#net-tool), `contextindex` è nel `PATH` dopo `dotnet tool install -g`; mantienilo alla stessa
  versione dell'app web (uno strumento di versione precedente o successiva rifiuta un database con una versione dello schema diversa).
- Claude Code: `claude mcp add contextindex -- contextindex mcp`.
- Codex CLI: `codex mcp add contextindex --env ContextIndex__DataDirectory=<data directory> -- contextindex mcp`, oppure la
  tabella `[mcp_servers.contextindex]` in `~/.codex/config.toml`; Codex attende 10 secondi per l'avvio del server
  (`startup_timeout_sec` aumenta questo limite).

Gli esempi di configurazione esatti per ciascun client (Claude Code, Codex CLI, VS Code e GitHub Copilot, Cursor e altri), sia per stdio sia per HTTP,
si trovano in [Collega un agente di programmazione](../mcp/connect-a-client.md).

## Prova manuale {#trying-it-by-hand}

Il server attende messaggi JSON-RPC su stdin. Per verificare che si avvii, eseguilo in un terminale: non scrive nulla su stdout finché un
client non invia `initialize` e termina quando chiudi stdin (Ctrl+Z seguito da Invio su Windows, Ctrl+D su Linux e macOS) o premi Ctrl+C.
Per eseguire test effettivi, usa un client MCP o MCP Inspector con il comando `contextindex` e l'argomento `mcp`.

## Messaggi {#messages}

| Messaggio (stderr) | Causa | Soluzione |
|---|---|---|
| <span class="ci-msg">error: ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | La directory dei dati (o il database configurato) è vuota. Spesso il client avvia il server con un utente o una directory dei dati diversi da quelli dell'app web. | Controlla la cartella con `contextindex info` nello stesso ambiente; imposta `ContextIndex__DataDirectory` nella configurazione del client. Per una nuova installazione, esegui l'app web una volta oppure `contextindex migrate`. |
| <span class="ci-msg">error: The database schema is older than this ContextIndex version (&lt;version&gt;; pending migrations: &lt;list&gt;). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | La CLI è stata aggiornata prima del database. | Avvia la nuova app web oppure esegui [`contextindex migrate`](./migrate.md). |
| <span class="ci-msg">error: The management database was upgraded by a newer ContextIndex version: …</span> | La CLI è precedente al database. | Usa la CLI della versione installata (aggiorna il percorso nella configurazione del client). |

Tutti e tre i messaggi terminano il processo con il codice di uscita `2`; il client di solito segnala che il server si è chiuso o non è riuscito ad avviarsi e mostra le
righe di stderr nel proprio log MCP.

:::tip[L'agente non vede alcun progetto]

Il server legge solo i progetti della **propria** directory dei dati e del proprio database. Se `get_project_information` non ne restituisce nessuno, il server
è in esecuzione con una directory dei dati diversa da quella dell'app web: confronta `dataDirectory` e `database` restituiti da `contextindex info`, eseguito nello stesso
ambiente del client, con quelli in *Amministrazione → Database* nell'app web.

:::

## Pagine correlate {#related-pages}

- [MCP](../mcp/index.md): confronto tra MCP locale e remoto.
- [Collega un agente di programmazione](../mcp/connect-a-client.md) e [Guida di riferimento degli strumenti](../mcp/tools.md).
- [MCP remoto tramite HTTP](../mcp/remote-mcp.md): l'endpoint `/mcp` dell'app web.
- [Guida di riferimento della CLI](./index.md): configurazione, directory dei dati, codici di uscita.
