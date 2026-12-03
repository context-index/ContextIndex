---
title: "L'agente di programmazione non riesce a usare ContextIndex"
description: "Il server MCP non si avvia, l'agente non vede strumenti o progetti oppure vede dati obsoleti, o la connessione MCP remota viene rifiutata: cause e soluzioni per stdio e HTTP."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Gli agenti di programmazione accedono a ContextIndex in due modi: avviano autonomamente il **server MCP locale** (`contextindex mcp`, stdio), oppure si
connettono all'**endpoint MCP remoto** di un host web in esecuzione (`http(s)://<host>/mcp`). Per la configurazione, vedi [Connettere un client](../mcp/connect-a-client).

## Locale (stdio) {#local-stdio}

| Sintomo o messaggio | Causa | Soluzione |
|---|---|---|
| L'agente segnala che il server non è riuscito ad avviarsi, *comando non trovato* o *ENOENT* | Il comando non si trova nel `PATH` del processo dell'agente. Negli archivi di rilascio, la CLI si trova in `cli/`, accanto a `web/`; gli esempi di configurazione in **Integrazioni e MCP** mostrano quindi il solo `contextindex`. | Usa il **percorso assoluto** di `cli/contextindex` (`cli\contextindex.exe` su Windows) nella configurazione. |
| Codex CLI: il server non si avvia in tempo (timeout di avvio nel registro di Codex o nell'elenco `/mcp`), anche se il comando funziona se eseguito manualmente | Codex attende 10 secondi per l'avvio di un server stdio. Il primo avvio della CLI su una macchina lenta, con un disco a freddo o tramite `dotnet run` da una copia dei sorgenti può richiedere più tempo. | Aggiungi `startup_timeout_sec = 30` alla tabella `[mcp_servers.contextindex]` in `~/.codex/config.toml`; se usi una copia dei sorgenti, compila o pubblica prima la CLI una volta. |
| `contextindex` è lo strumento .NET e rifiuta il database (schema precedente o successivo) | Lo strumento è stato aggiornato o installato con una versione diversa da quella dell'host web. | `dotnet tool update -g ContextIndex.Cli --version <web host version> --source <folder>` ([Strumento .NET](../cli/index.md#net-tool)). |
| macOS: il server viene terminato all'avvio | Attributo di quarantena dei file scaricati. | `xattr -dr com.apple.quarantine <folder>` ([macOS](../installation/macos#gatekeeper-and-quarantine)). |
| <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | Il server MCP usa una directory dei dati in cui ContextIndex non è mai stato eseguito, di solito perché l'host web ne usa un'altra (un altro account, un servizio, `ContextIndex__DataDirectory`). | Specifica la directory dei dati dell'host web: `--env ContextIndex__DataDirectory=<folder>` (Claude Code) oppure `"env": { "ContextIndex__DataDirectory": "<folder>" }`. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | L'agente avvia una CLI più recente dell'host web eseguito per ultimo. | Avvia una volta il nuovo host web (che aggiorna il database), oppure configura l'agente affinché usi la CLI della stessa versione. |
| <span class="ci-msg">The management database was upgraded by a newer ContextIndex version: …</span> | L'agente avvia una CLI meno recente. | Configura l'agente affinché usi la cartella `cli` della nuova versione. |
| Gli strumenti funzionano, ma non viene elencato alcun progetto | Viene usata un'altra directory dei dati (vedi sopra), oppure il database è impostato solo nella configurazione dell'host web (`appsettings.json`), che la CLI non legge. | Imposta il database tramite variabili d'ambiente (`ContextIndex__Database__Provider`, `ContextIndex__Database__ConnectionString`) anche nella configurazione MCP. |
| I risultati non sono aggiornati | Il server MCP legge soltanto; non esegue l'indicizzazione. | Mantieni l'host web in esecuzione (esegue l'indicizzazione secondo la pianificazione), oppure esegui `contextindex index`. |
| La ricerca semantica non restituisce risultati, mentre la ricerca per parole chiave funziona | Non è installato alcun modello di embedding, oppure gli embedding del progetto sono in attesa di elaborazione. | Scarica il modello (IA → Modelli ed embedding) e attendi che il progetto venga indicizzato. |

Prova a eseguire manualmente il comando, nello stesso ambiente dell'agente:

```bash
/path/to/cli/contextindex info          # shows the data directory, the database and the projects
```

## Remoto (HTTP) {#remote-http}

| Risposta | Causa | Soluzione |
|---|---|---|
| `401` con `WWW-Authenticate: Bearer resource_metadata="…"` | Credenziali assenti. I client che supportano OAuth avviano l'accesso a questo punto. | Invia una chiave API (`Authorization: Bearer cix_…`), oppure lascia che il client acceda tramite OAuth. |
| `401` *Autenticazione richiesta: …* | La chiave API è errata, scaduta o revocata, oppure il suo proprietario è disabilitato. | Crea una nuova chiave in **Sviluppatori → Accesso API**. |
| `invalid_token`: *Il token di accesso non è valido, è scaduto o è stato revocato.* | Il token OAuth è scaduto o è stato revocato (password, ruolo o account modificati). | Accedi di nuovo nel client. |
| `400` *È richiesto HTTPS.* | OAuth tramite HTTP non crittografato da un altro computer. | Usa HTTPS. |
| `503` *Il server di autorizzazione OAuth non è disponibile: in modalità centralizzata, l'emittente e la risorsa non devono essere ricavati dall'intestazione Host della richiesta. …* | Modalità centralizzata senza `PublicBaseUrl` o senza `AllowedHosts` espliciti. | Imposta `ContextIndex:PublicBaseUrl`. |
| `/mcp` non risponde come endpoint MCP (restituisce una pagina o *non trovato*) | MCP remoto è disattivato (`ContextIndex:RemoteMcp:Enabled=false`). | Attivalo, oppure usa il server locale. |
| <span class="ci-msg">The tool '…' changes data: the API key or token needs the scope 'mcp:write'.</span> | Uno strumento MCP di un plugin che modifica dati è stato chiamato senza questo ambito; gli ambiti `write` e `admin` non contano su `/mcp`. | Crea una chiave API con <span class="ci-ui" data-key="ApiKeyMcpWrite">Gli strumenti MCP dei plugin possono modificare i dati (mcp:write)</span>, oppure accedi di nuovo tramite OAuth e dai il consenso. |
| `429` *Troppe richieste. Attendi prima di riprovare.* | Limite per chiave (240 richieste al minuto per impostazione predefinita). | Riduci la frequenza delle richieste, oppure aumenta `ContextIndex:RateLimiting:ApiRequestsPerMinute`. |
| La connessione fallisce prima di ricevere una risposta | L'indirizzo è errato, il server è in modalità locale su un'altra macchina oppure un proxy blocca la connessione. | Verifica l'URL in un browser: `https://<host>/health`. |

Per saperne di più su chiavi, token e accesso: [Problemi di accesso](./sign-in-problems#api-keys-and-mcp-clients-are-refused).

## Pagine correlate {#related-pages}

- [Connettere un client](../mcp/connect-a-client), [MCP remoto](../mcp/remote-mcp)
- [Guida rapida → Connetti il tuo agente di programmazione](../getting-started/quick-start#7-connect-your-coding-agent-mcp)
