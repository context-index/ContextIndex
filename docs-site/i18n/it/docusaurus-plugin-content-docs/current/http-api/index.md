---
title: API HTTP
description: L'API HTTP con versionamento sotto /api/v1, il riferimento interattivo in /api/docs, il documento OpenAPI, i gruppi di endpoint, le convenzioni e gli esempi più comuni.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

ContextIndex dispone di un'API HTTP JSON sotto **`/api/v1`**. L'interfaccia web, gli script, i processi CI e gli altri strumenti usano la stessa API: ricerca,
documenti, grafo della conoscenza, analisi dell'impatto, informazioni sui progetti e stato dell'indicizzazione per chiunque abbia accesso in lettura; gestione
dei progetti, chat, monitoraggio, notifiche e amministrazione per gli utenti che hanno effettuato l'accesso.

Questa sezione spiega come usare l'API. Il riferimento per ogni endpoint, parametro e risposta è disponibile in due punti: il
[riferimento API](./http-api/reference) di questo sito, generato dal documento OpenAPI di questa versione, e il riferimento
interattivo sulla **tua istanza** in `/api/docs`, generato dal codice della versione esatta che usi.

| Pagina | Contenuto |
|---|---|
| Questa pagina | Dove trovare il riferimento, i gruppi di endpoint, le convenzioni, gli esempi |
| [Autenticazione](./authentication.md) | Sessione del browser, chiavi API, token di accesso OAuth, intestazione CSRF, ruoli richiesti dai vari endpoint |
| [Errori](./errors.md) | Il formato dei dettagli dei problemi e ogni problema, stato e codice con la relativa causa e soluzione |
| [Versionamento e limiti](./versioning.md) | Criteri di versionamento, limiti di frequenza, dimensioni delle pagine e limiti delle dimensioni delle richieste |
| [Riferimento API](./http-api/reference) | Ogni endpoint con le relative condizioni di accesso, i parametri, i corpi delle richieste e delle risposte, i codici di stato e un esempio `curl` |

## Il riferimento interattivo: /api/docs {#the-interactive-reference-apidocs}

Apri **`http(s)://<your host>/api/docs`** nel browser, ad esempio `http://127.0.0.1:5184/api/docs` per un'installazione locale. Nell'interfaccia
web, la voce <span class="ci-ui" data-key="NavApiDocs">Documentazione API</span> del menu laterale e il pulsante con lo stesso nome nella pagina
<span class="ci-ui" data-key="NavDevelopers">Sviluppatori</span> lo aprono in una nuova scheda.

| Proprietà | Comportamento |
|---|---|
| Chi può aprirlo | Solo le sessioni del browser autenticate. Una richiesta con una chiave API o un token OAuth riceve `403`. |
| Cosa mostra | Ogni operazione di `/api/v1`, raggruppata per tag, con descrizioni, valori predefiniti, valori consentiti, limiti, risposte di errore ed esempi realistici con nome per i parametri e i corpi JSON (il selettore degli esempi compila la richiesta). |
| Prova delle richieste | Le richieste vengono inviate dalla pagina stessa. Mentre hai effettuato l'accesso, il browser allega automaticamente il cookie della tua sessione: lo schema *Cookie* non richiede alcun inserimento. Per provare una richiesta con una chiave API, scegli **Bearer** nel pannello di autenticazione (è preselezionato) e incolla `cix_…`; se lasci vuoto il campo Bearer, la richiesta usa la tua sessione come ripiego. Nessun dato inserito viene memorizzato nel browser. |
| Operazioni che modificano lo stato | Elencano l'intestazione obbligatoria `X-Requested-With: ContextIndex`, precompilata (vedi [l'intestazione CSRF](./authentication.md#the-csrf-header)). |
| Offline | La pagina non carica nulla dall'esterno del tuo server: nessuna telemetria, nessun agente IA, nessuna integrazione MCP e nessun font web. |

### Lingua del riferimento {#language-of-the-reference}

Il riferimento usa la **lingua dell'interfaccia** che hai scelto in ContextIndex (il selettore della lingua la memorizza nel cookie delle impostazioni locali):

- l'interfaccia del riferimento stesso (pulsanti, pannelli) viene mostrata in quella lingua, da destra a sinistra per l'arabo;
- le descrizioni dell'API (introduzione, nomi dei gruppi, riepiloghi, descrizioni dei parametri e degli schemi, titoli degli esempi) sono tradotte:
  la pagina carica il documento come `/openapi/v1.json?lang=<code>` (`de`, `fr`, `es`, `it`, `pt`, `tr`, `el`, `ar`).

Le parti destinate all'elaborazione automatica non vengono mai tradotte: percorsi, ID delle operazioni, nomi dei tag, nomi degli schemi, valori delle enumerazioni, nomi dei parametri ed esempi
JSON sono identici in ogni lingua. Senza `lang` (oppure con `lang=en` o un codice sconosciuto) il documento è in inglese, quindi i generatori
di codice ricevono sempre lo stesso file.

:::note[I messaggi di errore sono in inglese]

I messaggi nelle risposte di errore API e MCP sono in inglese in tutte le lingue; non dipendono da `Accept-Language`. L'interfaccia web
mostra gli stessi messaggi del servizio tradotti.

:::

## Il documento OpenAPI {#the-openapi-document}

| | |
|---|---|
| URL | `/openapi/v1.json` (facoltativamente `?lang=<code>` per le descrizioni tradotte) |
| Formato | OpenAPI **3.1** |
| Accesso | Qualsiasi chiamante autenticato: sessione del browser, chiave API o token di accesso OAuth. Le richieste anonime ricevono `401`. |
| Ambito | Solo l'API HTTP sotto `/api/v1`. Gli endpoint dei moduli del browser sotto `/account` e `/culture`, l'endpoint MCP `/mcp` e gli endpoint OAuth sotto `/connect` non ne fanno parte. |

Nella pagina <span class="ci-ui" data-key="NavDevelopers">Sviluppatori</span>, il pulsante <span class="ci-ui">OpenAPI (JSON)</span> lo apre nel browser. Scaricalo
per usarlo con un generatore di client:

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" -o contextindex-openapi.json http://127.0.0.1:5184/openapi/v1.json
```

Il documento dichiara tre schemi di sicurezza e ogni operazione elenca gli schemi che accetta:

| Schema | Tipo | Accettato da |
|---|---|---|
| `ApiKey` | intestazione `X-Api-Key` | Endpoint della conoscenza e di Esplora grafo; endpoint di gestione e amministrazione con una chiave che ha l'ambito `write` o `admin` |
| `Bearer` | `Authorization: Bearer cix_…` (i token di accesso OAuth usano la stessa intestazione) | Endpoint della conoscenza e di Esplora grafo; endpoint di gestione e amministrazione con una chiave che ha l'ambito `write` o `admin` |
| `Cookie` | il cookie della sessione del browser `ContextIndex.Auth` | Ogni endpoint protetto; l'unico schema per gli endpoint che richiedono una sessione interattiva |

`GET /api/v1/health` non richiede autenticazione. Ogni operazione indica anche chi può chiamarla e il relativo limite di frequenza nelle estensioni
`x-contextindex-access` e `x-contextindex-rate-limit` (vedi [Accesso nel documento OpenAPI](./http-api/reference#openapi-extensions)).

## Gruppi di endpoint {#endpoint-groups}

I gruppi corrispondono ai tag del riferimento. «Lettura» indica qualsiasi chiamante autenticato con accesso in lettura al progetto (sessione del browser, chiave
API o token OAuth); «Sessione» indica una sessione del browser autenticata o una chiave API con l'ambito `write`. Dettagli per ruolo: [Autenticazione](./authentication.md#who-may-call-what).

| Gruppo (tag) | Percorsi | Accesso | A cosa serve |
|---|---|---|---|
| [Sistema](./http-api/reference/system) | `GET /api/v1/health` | Anonimo | Sonda di vitalità: `{"status": "ok", "product": "ContextIndex", "version": "…"}` |
| [Conoscenza](./http-api/reference/knowledge) | `/api/v1/search`, `/documents/{id}`, `/projects`, `/projects/{projectId}`, `/projects/{projectId}/document`, `/projects/{projectId}/documents`, `/projects/{projectId}/hierarchy`, `/entities`, `/entities/details`, `/tables/{name}`, `/graph/trace`, `/graph/impact`, `/graph/mermaid`, `/indexing/status` | Lettura | Ricerca, lettura dei documenti, ricerca delle entità, dettagli delle tabelle, tracce delle dipendenze, analisi dell'impatto, diagrammi Mermaid, statistiche dei progetti e stato dell'indicizzazione |
| [Esplora grafo](./http-api/reference/graph-explorer) | `/api/v1/graph/explorer/files`, `/architecture`, `/knowledge`, `/cross-project`, `/{view}/mermaid` | Lettura | I grafi ad ambito limitato di [Esplora grafo](../user-guide/graph-explorer.mdx) |
| [Gestione dei progetti](./http-api/reference/project-management) | `/api/v1/manage/projects…` | Sessione | Creazione, modifica ed eliminazione dei progetti, accodamento delle esecuzioni di indicizzazione, stato Git delle cartelle |
| [Indicizzazione](./http-api/reference/indexing) | `/api/v1/manage/runs…` | Sessione | Esecuzioni recenti, annullamento di un'esecuzione, diagnostica dell'indicizzazione |
| [Database di progetto](./http-api/reference/project-databases) | `/api/v1/manage/projects/{projectId}/storage…`, `/api/v1/admin/storage…` | Sessione | Il database di un progetto: stato, verifica della connessione, trasferimento a un altro database |
| [Chiavi API](./http-api/reference/api-keys) | `/api/v1/account/api-keys` | Sessione | Creazione, elenco e revoca delle tue chiavi API |
| [Report](./http-api/reference/reports) | `/api/v1/reports/statistics`, `/summary.html`, `/summary.pdf` | Sessione | Statistiche e report riepilogativo |
| [Chat](./http-api/reference/chat) | `/api/v1/chat…` | Sessione | Conversazioni della chat IA (le risposte vengono trasmesse in streaming come `text/event-stream`), memoria, il tuo utilizzo della chat |
| [Monitoraggio](./http-api/reference/monitoring) | `/api/v1/monitoring…` | Sessione | Avvisi, analisi dell'indicizzazione, qualità della conoscenza, log delle esecuzioni |
| [Le mie notifiche](./http-api/reference/my-notifications) | `/api/v1/account/notifications…` | Sessione | Le tue preferenze per le notifiche, Telegram e webhook personale |
| [Amministrazione](./http-api/reference/administration) | `/api/v1/admin/settings`, `/users`, `/permissions`, `/audit`, `/source-policy`, `/models`, `/embedding-profiles`, `/project-embeddings`, `/plugins`, `/updates`, `/usage-statistics`, `/oauth-clients` | Sessione di amministratore | Impostazioni di sistema, utenti e permessi, registro di audit, modelli di embedding, plugin, aggiornamenti, statistiche di utilizzo, client OAuth |
| [Amministrazione della chat](./http-api/reference/chat-administration) | `/api/v1/admin/chat…` | Sessione di amministratore | Modelli di chat, download, runtime, impostazioni, analisi |
| [Amministrazione del monitoraggio](./http-api/reference/monitoring-administration) | `/api/v1/admin/monitoring…` | Sessione di amministratore | Dashboard, risorse, analisi delle richieste e MCP, qualità della ricerca, pacchetto di diagnostica, conservazione |
| [Amministrazione delle notifiche](./http-api/reference/notification-administration) | `/api/v1/admin/notifications…` | Sessione di amministratore | Canali, webhook, invii |
| [Connettori di database](./http-api/reference/database-connectors) | `/api/v1/admin/database-connectors…` | Sessione di amministratore | La connessione PostgreSQL per i database di progetto |
| [Database di gestione](./http-api/reference/management-database) | `/api/v1/admin/database…` | Sessione di amministratore | Il database di utenti, impostazioni e progetti |
| [Plugin](./http-api/reference/plugins) | `/api/v1/ui-contributions…` | Lettura, Sessione | Pagine, sezioni, schede, elementi della barra superiore, impostazioni e temi dei plugin: contenuto, pulsanti e impostazioni |

Gli endpoint OAuth 2.1 (`/.well-known/…`, `/connect/authorize`, `/connect/token`, `/connect/revoke`, `/connect/register`) servono i client
MCP; sono descritti in [MCP remoto tramite HTTP](../mcp/remote-mcp.md).

## Convenzioni {#conventions}

- **JSON.** Richieste e risposte sono in formato JSON con nomi in `camelCase`; le enumerazioni sono stringhe (`"Queued"`, `"keyword"`); le proprietà il cui valore
  è `null` vengono omesse dalle risposte. Invia i corpi con `Content-Type: application/json` (altrimenti `415`).
- **Altri formati:** `/api/v1/graph/mermaid` e `/graph/explorer/{view}/mermaid` restituiscono `text/plain`, `/reports/summary.html` HTML,
  `/reports/summary.pdf` un PDF, gli endpoint `*.csv` CSV e la risposta della chat `text/event-stream`.
- **Gli errori** usano i dettagli dei problemi definiti da RFC 9457 (`application/problem+json`) in ogni ambiente: vedi [Errori](./errors.md).
- **Nessuna memorizzazione nella cache.** Le risposte di `/api`, `/mcp` e `/connect` includono `Cache-Control: no-store`.
- **Autorizzazione per progetto.** L'accesso a ogni progetto viene autorizzato separatamente e i dati vengono letti dal relativo database. Un progetto che non puoi leggere
  si comporta come uno che non esiste (`404`) e una ricerca su più progetti restituisce solo risultati dei progetti accessibili in lettura.
- **Le operazioni lunghe** (indicizzazione, trasferimenti di database, download di modelli) avviano un processo in background e restituiscono `202 Accepted`; segui il processo tramite
  il relativo endpoint di stato.
- **Parametri ripetuti.** I parametri come `project` e `kind` possono essere ripetuti (`project=shop&project=erp`), con un massimo di 50 valori ciascuno.

### Paginazione {#pagination}

Vengono usate tre modalità di paginazione. Tutte prevedono la convalida dei valori: quelli inferiori al minimo producono un `400`, quelli superiori al massimo documentato vengono
**ridotti** a tale massimo (senza errori).

| Modalità | Parametri | Usato da | Risposta |
|---|---|---|---|
| Pagine | `page` (da 1) e `pageSize` | `/search` (10 per pagina, al massimo il valore dell'impostazione di sistema `SearchMaxPageSize`, 50 per impostazione predefinita), `/entities` (25, al massimo 100) | `page`, `pageSize`, `totalResults`, `hasMore` (ricerca); `items`, `hasMore` (entità) |
| Offset | `offset` (da 0) e `limit` | `/projects/{projectId}/documents` (100, al massimo 500), `/manage/runs/diagnostics` (100), gli elenchi delle esecuzioni e i log del monitoraggio | gli elementi, con `total` quando l'endpoint lo prevede |
| Righe | `startLine`, `endLine`, `maxLines` | `/documents/{id}` e `/projects/{projectId}/document` (400 righe, al massimo 2.000) | `startLine`, `endLine`, `totalLines`, `truncated`, `nextStartLine` |

Tutti i valori predefiniti e massimi: [Versionamento e limiti](./versioning.md#page-sizes).

## Esempi {#examples}

Gli esempi usano una chiave API nella variabile d'ambiente `CONTEXTINDEX_KEY` e un'istanza locale su `http://127.0.0.1:5184`. Crea la
chiave in <span class="ci-ui" data-key="NavApiAccess">Accesso API</span> nell'interfaccia web (vedi [Accesso API](../user-guide/api-access.mdx)); il segreto viene mostrato
una sola volta.

### Ricerca {#example-search}

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" \
  "http://127.0.0.1:5184/api/v1/search?q=orders%20cancelled&project=shop-docs&pageSize=5"
```

```powershell
$headers = @{ "X-Api-Key" = $env:CONTEXTINDEX_KEY }
$r = Invoke-RestMethod -Headers $headers "http://127.0.0.1:5184/api/v1/search?q=orders%20cancelled&project=shop-docs&pageSize=5"
$r.results | Select-Object citation, excerpt
```

La risposta (abbreviata):

```json
{
  "query": "orders cancelled", "modeRequested": "hybrid", "modeUsed": "keyword", "page": 1, "pageSize": 5,
  "totalResults": 2, "hasMore": false, "projectsSearched": ["shop-docs"],
  "results": [
    { "documentId": 1099511627777, "projectId": "shop-docs", "projectName": "Shop documentation", "storage": "sqlite",
      "source": "docs", "path": "orders.md", "title": "Orders", "kind": "markdown", "headingPath": "Orders > Cancellation",
      "startLine": 5, "endLine": 7, "excerpt": "An order can be cancelled until it is shipped.", "score": 0.6811,
      "matchedBy": "keyword", "citation": "shop-docs/docs/orders.md:5-7", "alsoFoundIn": [] }
  ],
  "relatedEntities": [ { "key": "table:sales.orders", "kind": "table", "name": "orders", "projectId": "shop-docs" } ],
  "warnings": [], "projects": [ { "id": "shop-docs", "name": "Shop documentation", "storage": "sqlite", "status": "searched" } ],
  "failedProjects": [], "partial": false
}
```

- `mode` può essere `hybrid` (valore predefinito), `keyword` o `semantic`. `modeUsed` indica la modalità effettivamente usata: senza un modello di embedding, la ricerca
  ibrida usa la ricerca per parole chiave come ripiego.
- Senza `project`, la ricerca viene eseguita in tutti i progetti accessibili in lettura, ciascuno nel proprio database. Quando il database di un progetto non può essere letto, la
  ricerca restituisce comunque una risposta: il progetto è elencato in `failedProjects`, la relativa voce in `projects` ha `"status": "failed"` e `partial` è
  `true`.
- Altri filtri: `kind` (tipi di documento, ripetibile), `branch`, `pathPrefix`, `approvedOnly`, `committedOnly`, `includeLinked`,
  `collapseDuplicates`.
- Quando per i progetti è selezionato un plugin di riordinamento della ricerca, `reranking` indica se ha riordinato i primi risultati (`status`
  `applied`, `fallback` o `skipped`, con `reranker`, `name`, `candidates`, `durationMs` e `reason`); i risultati riordinati riportano
  `reranked` e `rerankScore`. Vedi [Riordinamento](./user-guide/search#reranking).

### Leggi un documento {#example-document}

Tramite ID (da un risultato di ricerca) oppure tramite progetto e percorso:

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/documents/1099511627777?startLine=1&maxLines=200"
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/projects/shop-docs/document?path=docs/orders.md"
```

`path` è `<source folder name>/<relative path>` oppure il solo percorso relativo. La risposta contiene `document` (metadati), `content` e i
campi di paginazione; quando `truncated` è `true`, richiedi la parte successiva con `startLine=<nextStartLine>`. `outline=true` restituisce la struttura
del documento.

### Analisi dell'impatto {#example-impact}

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/graph/impact?key=table:sales.orders&diagram=true"
```

```powershell
Invoke-RestMethod -Headers $headers "http://127.0.0.1:5184/api/v1/graph/impact?key=table:sales.orders&depth=3"
```

`key` è una chiave di entità (`table:sales.orders`) oppure un nome; trova le chiavi con `GET /api/v1/entities?name=orders`. Un nome che corrisponde a più
entità produce un `409` con i `candidates` tra cui scegliere (vedi [Errori](./errors.md#ambiguous-entity)). Per impostazione predefinita vengono usate le relazioni
verificate e documentate; `minimumCertainty=inferred` (oppure `includeInferred=true`) aggiunge quelle dedotte. `diagram=true` aggiunge un diagramma
Mermaid.

### Avviare l'indicizzazione {#example-indexing}

Mettere in coda un'esecuzione di indicizzazione è un'operazione di **gestione**: richiede il permesso di gestione del progetto, con una sessione del browser autenticata
e l'header CSRF oppure con una chiave API che ha l'ambito `write` (una chiave di sola lettura riceve `403`). Per l'indicizzazione automatica, usa una chiave di questo tipo, la pianificazione dell'indicizzazione del progetto o la riga di comando
([contextindex index](../cli/index-command.md)).

Uno script può accedere come fa il browser (con un account locale; non è possibile con il Single Sign-On):

```powershell
$base = "http://127.0.0.1:5184"
$login = Invoke-WebRequest "$base/account/login" -SessionVariable session
$token = ($login.InputFields | Where-Object name -eq "__RequestVerificationToken").value
Invoke-WebRequest "$base/account/login" -WebSession $session -Method Post -Body @{
  "__RequestVerificationToken" = $token; userName = "admin"; password = $env:CONTEXTINDEX_PASSWORD } | Out-Null

$run = Invoke-RestMethod "$base/api/v1/manage/projects/shop-docs/index" -WebSession $session -Method Post `
  -Headers @{ "X-Requested-With" = "ContextIndex" } -ContentType "application/json" -Body '{"fullRebuild": false}'
$run.status   # Queued
```

La risposta è `202 Accepted` e include l'esecuzione (`id`, `status` `Queued`, `trigger` `Api`). `{"fullRebuild": true}` ricostruisce l'intero
indice. Segui l'esecuzione con `GET /api/v1/indexing/status?projectId=shop-docs` (anche con una chiave API) oppure
`GET /api/v1/manage/runs?projectId=shop-docs`.

L'header `Location` della risposta rimanda a `GET /api/v1/monitoring/indexing/runs/{runId}`: stato, tempi e avanzamento in tempo reale
dell'esecuzione, accessibili con una sessione del browser o una chiave con l'ambito `write` (come per *Riprova i file con errori*). La creazione di un progetto (`POST /api/v1/manage/projects`) restituisce
`Location` con `GET /api/v1/manage/projects/{id}`, quella di una query di riferimento con `GET /api/v1/admin/monitoring/reference-queries/{id}` e quella di un
webhook di sistema con `GET /api/v1/admin/notifications/webhooks/{id}`; tutti questi endpoint restituiscono una risposta.

### C# {#example-csharp}

```csharp
using var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:5184") };
http.DefaultRequestHeaders.Add("X-Api-Key", Environment.GetEnvironmentVariable("CONTEXTINDEX_KEY"));
var search = await http.GetFromJsonAsync<JsonElement>("/api/v1/search?q=Orders&mode=hybrid&pageSize=5");
foreach (var hit in search.GetProperty("results").EnumerateArray())
    Console.WriteLine($"{hit.GetProperty("citation")}  {hit.GetProperty("excerpt")}");
```

## Pagine correlate {#related-pages}

- [Autenticazione](./authentication.md), [Errori](./errors.md), [Versionamento e limiti](./versioning.md).
- [Accesso API](../user-guide/api-access.mdx): creazione di chiavi API nell'interfaccia web.
- [MCP](../mcp/index.md): le stesse conoscenze per gli agenti di programmazione tramite il Model Context Protocol.
- [Riferimento CLI](../cli/index.md): indicizzazione e ricerca dalla riga di comando.
