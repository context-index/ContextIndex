---
title: Collegare un agente di programmazione
description: La pagina Integrazioni e MCP e le configurazioni MCP pronte da copiare per Claude Code, Claude Desktop, Codex CLI, VS Code con GitHub Copilot, Cursor e altri client, in locale (stdio) e da remoto (HTTP), e come verificare la connessione.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Questa pagina spiega come collegare un client MCP a ContextIndex. L'interfaccia web genera la configurazione per te nella
pagina **Integrazioni e MCP**, compilata con l'indirizzo e la directory dei dati della tua installazione; questa pagina ne illustra il funzionamento
e riporta gli stessi frammenti di configurazione per ogni client, oltre a quelli per i client non elencati nell'interfaccia.

Prima di iniziare, scegli tra **locale (stdio)** e **remoto (HTTP)**; [MCP](./index.md#local-or-remote) mette a confronto le due opzioni.

## La pagina Integrazioni e MCP {#the-integrations-mcp-page}

Aprila dalla navigazione laterale sotto <span class="ci-ui" data-key="NavDevelopers">Sviluppatori</span> → <span class="ci-ui" data-key="NavIntegrations">Integrazioni e MCP</span>
(indirizzo `/developers`). Ogni utente che ha effettuato l'accesso può aprirla. Il titolo è <span class="ci-ui" data-key="ConnectAgentsTitle">Collegare i propri agenti di programmazione</span>.

| Sezione | Cosa mostra |
|---|---|
| Badge <span class="ci-ui" data-key="AllToolsReadOnly">Tutti gli strumenti sono in sola lettura per i repository</span> | Visualizzato quando tutti gli strumenti elencati hanno l'annotazione di sola lettura: sempre per gli strumenti integrati; nascosto finché un plugin attivato offre uno strumento che modifica i dati. |
| Schede <span class="ci-ui" data-key="LocalStdioTab">Locale · stdio</span> e <span class="ci-ui" data-key="RemoteHttpTab">Remoto · HTTP</span> | I due trasporti, ciascuno con tre passaggi numerati. |
| <span class="ci-ui" data-key="Client">Client</span> | Seleziona il client di cui i passaggi mostrano la configurazione. Locale: <span class="ci-ui">Claude Code</span>, <span class="ci-ui">Codex CLI</span>, <span class="ci-ui" data-key="AnyMcpClientJson">Qualsiasi client MCP (JSON)</span>, <span class="ci-ui" data-key="FromSource">Dal sorgente (dotnet run)</span>. Remoto: <span class="ci-ui">Claude Code</span>, <span class="ci-ui">Codex CLI</span>, <span class="ci-ui">VS Code</span>, <span class="ci-ui">Cursor</span>. |
| <span class="ci-ui" data-key="YourCredentials">Le tue credenziali</span> | Le tue chiavi API attive (fino a cinque, a partire da quella usata più di recente), con nome, prefisso pubblico, ambito dei progetti e ultimo utilizzo; link a <span class="ci-ui" data-key="ManageApiKeys">Gestisci chiavi API</span> e, per gli amministratori, a <span class="ci-ui" data-key="OAuthClients">Client OAuth</span>. I segreti non vengono mai mostrati qui. |
| <span class="ci-ui" data-key="AuditChannelApi">API HTTP</span> | L'<span class="ci-ui" data-key="DevApiBaseUrl">URL di base</span> dell'API REST (`…/api/v1`), la <span class="ci-ui" data-key="DevApiDocsUrl">Documentazione interattiva</span> (`…/api/docs`) e i pulsanti <span class="ci-ui" data-key="NavApiDocs">Documentazione API</span> e <span class="ci-ui">OpenAPI (JSON)</span>. |
| <span class="ci-ui" data-key="McpTools">Strumenti MCP</span> | Tutti gli strumenti registrati dal server, con una breve descrizione e il badge <span class="ci-ui" data-key="ReadOnly">sola lettura</span>, seguiti dalle istruzioni del server. L'elenco viene letto direttamente dal server, quindi corrisponde sempre a ciò che vedono gli agenti. |
| <span class="ci-ui" data-key="HttpApiExamples">Esempi di API HTTP</span> | Esempi in `curl` e C# per la ricerca, il recupero di un documento e l'analisi dell'impatto. |

Ogni frammento ha un pulsante per copiarlo. Gli indirizzi usano `ContextIndex:PublicBaseUrl` quando è impostato, altrimenti l'indirizzo con cui hai aperto la
pagina: aprila tramite l'URL che useranno i tuoi agenti (non `localhost` su un server).

### Locale · stdio {#local-stdio-tab}

<span class="ci-ui" data-key="LocalMcpHint">Esegue ContextIndex come server MCP stdio su questa macchina. Nessun accesso alla rete e nessuna chiave API richiesta.</span>

1. **<span class="ci-ui" data-key="StepUseCli">Usare la CLI di ContextIndex</span>**: <span class="ci-ui" data-key="StepUseCliHint">Il server MCP viene eseguito come comando "mcp" della CLI, sulla macchina su cui gira l'agente.</span> Il blocco di codice <span class="ci-ui" data-key="CliLocation">CLI di ContextIndex su questo server</span> mostra il
   percorso completo di `contextindex(.exe)` quando la CLI è installata insieme all'host web (accanto a esso, nella sua sottocartella `cli/` o nella cartella `cli/`
   accanto a `web/` nell'archivio di rilascio), altrimenti solo `contextindex` (il comando disponibile nel `PATH`, come fornito dallo strumento .NET e
   dall'immagine del container), con una nota che spiega come installare la CLI.
2. **<span class="ci-ui" data-key="StepRegisterServer">Registrare il server nel proprio client</span>**: la configurazione del client selezionato (qui sotto).
3. **<span class="ci-ui" data-key="AiVerify">Verifica</span>**: <span class="ci-ui" data-key="StepVerifyHint">Chiedere al proprio agente di elencare i progetti ContextIndex (get_project_information). La chiamata compare nelle statistiche delle richieste MCP.</span>

Sotto i passaggi: <span class="ci-ui">Il server locale legge l'indice in &lt;directory dei dati&gt; (sola lettura, tutti i progetti).</span> I
frammenti passano questa directory dei dati al server tramite `ContextIndex__DataDirectory`, così l'agente legge lo stesso indice dell'interfaccia
web.

### Remoto · HTTP {#remote-http-tab}

<span class="ci-ui" data-key="RemoteMcpHint">Endpoint Streamable HTTP per assistenti IA su altre macchine. Autenticazione con una chiave API personale.</span>

- <span class="ci-ui" data-key="Endpoint">Endpoint</span>: l'indirizzo MCP, `<base URL>/mcp`, con <span class="ci-ui" data-key="CopyUrl">Copia URL</span>.
- Quando l'endpoint è disattivato, un avviso riporta <span class="ci-msg" data-key="RemoteMcpDisabled">L'endpoint MCP remoto è disattivato (ContextIndex:RemoteMcp:Enabled = false).</span>

1. **<span class="ci-ui" data-key="GsActionCreateApiKey">Crea una chiave API</span>**: <span class="ci-ui" data-key="RemoteMcpKeyHint">Sostituire cix_YOUR_API_KEY con una chiave della pagina Chiavi API oppure conservarla in una variabile d'ambiente.</span> Il pulsante <span class="ci-ui" data-key="CreateApiKey">Crea chiave API</span> apre
   [Accesso API](../user-guide/api-access.mdx). Quando il server OAuth è attivo (impostazione predefinita), segue il suggerimento
   <span class="ci-ui" data-key="OAuthAlternative">I client che supportano OAuth possono accedere invece di usare una chiave.</span> Basta una chiave con accesso <span class="ci-ui" data-key="ApiKeyAccessRead">Sola lettura</span>: l'accesso in scrittura e di amministrazione non ha effetto tramite MCP.
2. **<span class="ci-ui" data-key="StepRegisterServer">Registrare il server nel proprio client</span>**: la configurazione del client selezionato (qui sotto).
3. **<span class="ci-ui" data-key="AiVerify">Verifica</span>**: come sopra.

## Claude Code {#claude-code}

**Locale.** La pagina genera questo comando (`<data directory>` è la tua directory dei dati; i percorsi con spazi sono racchiusi tra virgolette):

```bash
claude mcp add --transport stdio contextindex --env ContextIndex__DataDirectory=<data directory> -- contextindex mcp
```

Se `contextindex` non è nel `PATH`, usa il percorso completo della CLI (negli archivi di rilascio:
`<install folder>/cli/contextindex`, su Windows `cli\contextindex.exe`).

**Remoto con una chiave API.** La pagina genera un comando e il file di progetto equivalente:

```bash
claude mcp add --transport http contextindex https://contextindex.example.org/mcp --header "Authorization: Bearer cix_YOUR_API_KEY"
```

```json title=".mcp.json"
{
  "mcpServers": {
    "contextindex": {
      "type": "http",
      "url": "https://contextindex.example.org/mcp",
      "headers": {
        "Authorization": "Bearer ${CONTEXTINDEX_API_KEY}"
      }
    }
  }
}
```

La variante `.mcp.json` legge la chiave dalla variabile d'ambiente `CONTEXTINDEX_API_KEY`, così puoi includere il file in un commit nel
repository senza il segreto.

**Remoto con OAuth.** Ometti l'header:

```bash
claude mcp add --transport http contextindex https://contextindex.example.org/mcp
```

Poi esegui `/mcp` in Claude Code e scegli di autenticarti: il browser apre la pagina di accesso di ContextIndex e la
[pagina di consenso](./remote-mcp.md#consent). Serve un client OAuth registrato o la registrazione dinamica dei client; vedi
[MCP remoto tramite HTTP](./remote-mcp.md#oauth).

## Claude Desktop e altri client JSON {#json-clients}

Il client locale <span class="ci-ui" data-key="AnyMcpClientJson">Qualsiasi client MCP (JSON)</span> genera il formato `mcpServers` letto da Claude Desktop
(`claude_desktop_config.json`), Claude Code (`.mcp.json`), Cursor (`.cursor/mcp.json`), Windsurf e dalla maggior parte degli altri client:

```json title=".mcp.json · claude_desktop_config.json"
{
  "mcpServers": {
    "contextindex": {
      "command": "contextindex",
      "args": [
        "mcp"
      ],
      "env": {
        "ContextIndex__DataDirectory": "<data directory>"
      }
    }
  }
}
```

In JSON, le barre rovesciate dei percorsi Windows vanno raddoppiate: `"C:\\Users\\<you>\\AppData\\Local\\ContextIndex"`.

## Codex CLI {#codex-cli}

Codex CLI conserva i server MCP in `~/.codex/config.toml` (in un progetto attendibile anche in `.codex/config.toml`; l'estensione Codex per IDE
legge lo stesso file). La pagina Integrazioni e MCP offre una configurazione predefinita **Codex CLI** in entrambe le schede: un blocco <span class="ci-ui" data-key="CodexCommand">Codex CLI (riga di comando)</span> con il comando `codex mcp add`, che scrive la voce per te, e la stessa voce sotto forma di tabella `~/.codex/config.toml`
da incollare. <span class="ci-ui" data-key="CodexConfigHint">Codex legge ~/.codex/config.toml e, in un progetto attendibile, anche .codex/config.toml; l'estensione Codex per IDE usa lo stesso file. Aggiungere lì la tabella oppure eseguire il comando qui sopra, che la scrive automaticamente.</span>

**Locale (stdio).** Il comando corrisponde alla CLI installata insieme all'host web (anche in `cli/` accanto a `web/` nell'archivio di rilascio), oppure a `contextindex` nel `PATH` (la cartella `cli/` dell'archivio o lo
[strumento .NET](../cli/index.md#net-tool)); la directory dei dati è quella di questa installazione:

```bash
codex mcp add contextindex --env ContextIndex__DataDirectory=<data directory> -- contextindex mcp
```

```toml title="~/.codex/config.toml (local)"
[mcp_servers.contextindex]
command = "contextindex"
args = ["mcp"]

[mcp_servers.contextindex.env]
ContextIndex__DataDirectory = "<data directory>"
```

I percorsi Windows sono scritti come stringhe letterali TOML tra apici singoli, come fa `codex mcp add`:
`command = 'C:\ContextIndex\cli\contextindex.exe'`. Codex attende 10 secondi per l'avvio di un server stdio; su una macchina lenta aggiungi
`startup_timeout_sec = 30` alla voce (vedi [Problemi di connessione MCP](../troubleshooting/mcp-connection.md)).

**Remoto (Streamable HTTP).** Codex legge la chiave API da una variabile d'ambiente e la invia come token bearer:

```bash
codex mcp add contextindex --url https://contextindex.example.org/mcp --bearer-token-env-var CONTEXTINDEX_API_KEY
```

```toml title="~/.codex/config.toml (remote)"
[mcp_servers.contextindex]
url = "https://contextindex.example.org/mcp"
bearer_token_env_var = "CONTEXTINDEX_API_KEY"
```

<span class="ci-ui" data-key="CodexRemoteKeyHint">Codex legge la chiave API dalla variabile d'ambiente CONTEXTINDEX_API_KEY e la invia come token bearer, quindi la chiave non viene mai salvata in config.toml. Impostare la variabile nell'ambiente che avvia Codex.</span> La variabile contiene una chiave `cix_…` della pagina
[Accesso API](../user-guide/api-access.mdx).

I nomi delle opzioni possono cambiare tra le versioni di Codex; `codex mcp --help` elenca quelli della tua versione.

## VS Code e GitHub Copilot {#vs-code}

La modalità agente di GitHub Copilot in VS Code legge i server MCP da `.vscode/mcp.json` (formato `servers`, non `mcpServers`).

**Remoto.** La pagina genera una configurazione che richiede la chiave una sola volta e la salva nell'archivio dei segreti di VS Code:

```json title=".vscode/mcp.json"
{
  "inputs": [
    {
      "type": "promptString",
      "id": "contextindex-api-key",
      "description": "ContextIndex API key (cix_...)",
      "password": true
    }
  ],
  "servers": {
    "contextindex": {
      "type": "http",
      "url": "https://contextindex.example.org/mcp",
      "headers": {
        "Authorization": "Bearer ${input:contextindex-api-key}"
      }
    }
  }
}
```

Per OAuth, ometti `inputs` e `headers`; VS Code propone quindi di accedere.

**Locale** (nessuna configurazione predefinita nella pagina; lo stesso server nel formato di VS Code):

```json title=".vscode/mcp.json"
{
  "servers": {
    "contextindex": {
      "type": "stdio",
      "command": "contextindex",
      "args": ["mcp"],
      "env": { "ContextIndex__DataDirectory": "<data directory>" }
    }
  }
}
```

Dopo aver salvato, avvia il server dal file (VS Code mostra **Avvia** sopra la voce) o dall'elenco degli strumenti della chat di Copilot.

## Cursor {#cursor}

**Remoto.** Generato dalla pagina:

```json title=".cursor/mcp.json"
{
  "mcpServers": {
    "contextindex": {
      "url": "https://contextindex.example.org/mcp",
      "headers": {
        "Authorization": "Bearer cix_YOUR_API_KEY"
      }
    }
  }
}
```

Sostituisci `cix_YOUR_API_KEY` con la tua chiave. Non includere in un commit il file con una chiave reale; usa il file globale `~/.cursor/mcp.json` invece del
file di progetto se condividi il repository con altre persone.

**Locale:** il [formato JSON](#json-clients) riportato sopra, in `.cursor/mcp.json`.

## Da un checkout dei sorgenti {#from-source}

Il client locale <span class="ci-ui" data-key="FromSource">Dal sorgente (dotnet run)</span> esegue la CLI da un clone del repository; nella pagina
ha l'etichetta <span class="ci-ui" data-key="McpJsonFromSource">Da un checkout dei sorgenti</span>. Il percorso `src/ContextIndex.Cli` è relativo: avvia l'agente dalla
radice del repository oppure sostituiscilo con un percorso assoluto.

```json title=".mcp.json"
{
  "mcpServers": {
    "contextindex": {
      "command": "dotnet",
      "args": [
        "run",
        "--project",
        "src/ContextIndex.Cli",
        "--",
        "mcp"
      ],
      "env": {
        "ContextIndex__DataDirectory": "<data directory>"
      }
    }
  }
}
```

`dotnet run` compila prima la CLI, rendendo lento il primo avvio; gli agenti con un timeout di avvio breve potrebbero interrompere l'attesa. Pubblicala una volta
invece (`dotnet publish src/ContextIndex.Cli -c Release -o <dir>`) e usa `<dir>/contextindex mcp`. Vedi anche
[Eseguire ContextIndex da Visual Studio](../developer-guide/visual-studio#contextindexcli-and-the-mcp-stdio-server).

## ContextIndex in Docker {#docker}

L'immagine del container contiene la CLI (`contextindex` nel `PATH` all'interno del container). Un agente sull'host Docker ha due
opzioni:

- **Remoto (consigliato):** collegati a `http://<host>:<port>/mcp` con una chiave API, come sopra.
- **Locale tramite il container:** lascia che l'agente avvii il server stdio all'interno del container in esecuzione. `-T` disattiva il terminale,
  che corromperebbe il protocollo; esegui il comando nella cartella del file Compose:

  ```json
  {
    "mcpServers": {
      "contextindex": {
        "command": "docker",
        "args": ["compose", "exec", "-T", "contextindex", "contextindex", "mcp"]
      }
    }
  }
  ```

## Quale directory dei dati? {#data-directory}

Il server locale legge l'indice nella propria directory dei dati. Senza `ContextIndex__DataDirectory` usa la variabile
`CONTEXTINDEX_DATA` o il percorso predefinito della piattaforma:

| Piattaforma | Directory dei dati predefinita |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex`, altrimenti `~/.local/share/contextindex` |

Se l'host web usa PostgreSQL, il server locale richiede le stesse impostazioni del database (`ContextIndex__Database__Provider` e
`ContextIndex__Database__ConnectionString`, oppure il file `database.json` della directory dei dati). Vedi
[La directory dei dati](../administration/data-directory.md).

## Verifica la connessione {#test-the-connection}

1. **Chiedi all'agente** di elencare i progetti ContextIndex. Chiama `get_project_information` e risponde con i tuoi progetti. In
   Claude Code, `/mcp` mostra il server come connesso con i suoi strumenti (il [riferimento degli strumenti](./tools.md) li elenca); `claude mcp list` verifica tutti i server.
2. **Controlla le statistiche.** La chiamata compare sotto <span class="ci-ui" data-key="Monitoring">Monitoraggio</span> → <span class="ci-ui" data-key="NavMcpAnalytics">Analisi MCP</span> (amministratori), con il trasporto `stdio` o `http`; vedi [Analisi MCP](../user-guide/mcp-analytics.mdx).
3. **Verifica manualmente il server locale.** Deve avviarsi senza errori e attendere l'input:

   ```bash
   contextindex mcp
   ```

   In caso di errore, questo viene scritto su stderr e il comando termina (vedi [Problemi e soluzioni](#problems-and-solutions)). Arrestalo con Ctrl+C.
4. **Verifica l'endpoint remoto con curl.** Una singola richiesta senza l'header `MCP-Protocol-Version` funziona senza `initialize`. Uno script che invia quell'header deve prima inizializzarsi e conservare il suo `Mcp-Session-Id`; vedi [Client HTTP da script](./remote-mcp.md#scripted-clients):

   ```bash
   curl -s https://contextindex.example.org/mcp \
     -H "Authorization: Bearer cix_YOUR_API_KEY" \
     -H "Content-Type: application/json" \
     -H "Accept: application/json, text/event-stream" \
     -d '{"jsonrpc":"2.0","id":1,"method":"tools/list"}'
   ```

   La risposta è un flusso di eventi: `event: message`, poi `data: {"result":{"tools":[…]}, …}`.
5. **MCP Inspector**, lo strumento di test del protocollo, funziona anch'esso con entrambi i trasporti (`npx @modelcontextprotocol/inspector`): scegli
   *Streamable HTTP* con l'URL e un header `Authorization`, oppure *STDIO* con il comando `contextindex` e l'argomento `mcp`.

## Problemi e soluzioni {#problems-and-solutions}

| Problema | Causa | Soluzione |
|---|---|---|
| Il server locale termina subito con <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | La directory dei dati o il database è vuoto, oppure il server cerca in un'altra directory dei dati. | Controlla `ContextIndex__DataDirectory`. Avvia l'host web una volta oppure esegui `contextindex migrate`. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | La CLI è più recente del database (ad esempio dopo un aggiornamento della sola CLI). | Avvia una volta il nuovo host web (che aggiorna il database) oppure esegui `contextindex migrate`; vedi [contextindex migrate](../cli/migrate.md). |
| L'agente non elenca alcun progetto | I progetti sono disabilitati, non sono ancora stati indicizzati oppure il server legge un'altra directory dei dati (ad esempio `%LOCALAPPDATA%` di un altro utente). | Confronta il percorso in <span class="ci-ui">Il server locale legge l'indice in …</span> con `env` nella tua configurazione. |
| L'agente segnala un timeout all'avvio | `dotnet run` compila prima il progetto. | Usa una CLI pubblicata (vedi [Da un checkout dei sorgenti](#from-source)). |
| `command not found` / `'contextindex' is not recognized` | La CLI non è nel `PATH` dell'agente. | Usa il percorso completo di `contextindex(.exe)`. |
| Remoto: `401 Unauthorized` | La chiave API è mancante, errata, scaduta o revocata, oppure il token OAuth è scaduto. | Crea una nuova chiave; verifica che l'header sia esattamente `Authorization: Bearer cix_…` oppure `X-Api-Key: cix_…`. Vedi [MCP remoto tramite HTTP](./remote-mcp.md#errors). |
| Remoto: `429 Too Many Requests` | È stato raggiunto il limite di richieste della chiave o dell'utente. | Attendi il numero di secondi indicato da `Retry-After`; vedi [limiti di richieste](./remote-mcp.md#rate-limits). |
| Remoto: `404` su `/mcp` | L'endpoint è disattivato (`ContextIndex:RemoteMcp:Enabled=false`) oppure un proxy non inoltra il percorso. | Attivalo oppure correggi la route del proxy. |
| Remoto: `406 Not Acceptable` | Il client (o uno strumento di test) non accetta `text/event-stream`. | Invia `Accept: application/json, text/event-stream`. |
| Gli snippet contengono `http://localhost:…` su un server | La pagina è stata aperta tramite `localhost`. | Imposta `ContextIndex:PublicBaseUrl` oppure apri la pagina tramite l'indirizzo pubblico. |

## Pagine correlate {#related-pages}

- [MCP](./index.md): confronto tra locale e remoto, cosa il server non fa mai.
- [MCP remoto tramite HTTP](./remote-mcp.md): chiavi API, OAuth, limiti ed errori.
- [Riferimento degli strumenti](./tools.md).
- [Accesso API](../user-guide/api-access.mdx): creazione e revoca delle chiavi API.
- [contextindex mcp](../cli/mcp.md).
