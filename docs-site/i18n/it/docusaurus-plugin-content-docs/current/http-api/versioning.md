---
title: Versionamento e limiti
description: La versione dell'API e le regole di compatibilità, i limiti di frequenza e la loro configurazione, le dimensioni delle pagine, i limiti di dimensione delle richieste e le operazioni di lunga durata.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

## Versioni {#versions}

La versione dell'API fa parte del percorso: **`/api/v1`**. È l'unica versione; il documento OpenAPI è `/openapi/v1.json`.

L'API segue lo stesso versionamento del prodotto. ContextIndex segue il [versionamento semantico](https://semver.org): una sola versione descrive
l'intero prodotto e l'interfaccia web, l'API HTTP, entrambi i trasporti MCP, la CLI e l'immagine del container di una build hanno la stessa
versione. `GET /api/v1/health` (anonimo) indica quale versione è in esecuzione su un server:

```json
{ "status": "ok", "product": "ContextIndex", "version": "0.9.0-beta.1" }
```

| Rilascio | Cosa può cambiare nell'API |
|---|---|
| **MAJOR** (`2.0.0`) | Modifiche incompatibili all'API HTTP, agli strumenti MCP, alla configurazione o all'API dei plugin |
| **MINOR** (`1.3.0`) | Nuove funzionalità: nuovi endpoint, nuovi parametri facoltativi, nuove proprietà nelle risposte |
| **PATCH** (`1.2.4`) | Solo correzioni |

:::warning[Beta pubblica: versioni 0.x]

Finché la versione principale è `0` (`0.9.0`, `0.10.0`, …), ContextIndex è in beta pubblica: sono ancora possibili modifiche incompatibili in un rilascio
MINOR. Queste modifiche sono segnalate nel CHANGELOG (nell'app: <span class="ci-ui" data-key="ChatOriginReleaseNotes">Note di rilascio</span>). Le regole sopra si applicano dalla versione
`1.0.0` in poi.

:::

ContextIndex non invia intestazioni di deprecazione o dismissione. Per mantenere la compatibilità:

- leggi le note di rilascio prima di un aggiornamento e verifica la versione con `/api/v1/health`;
- genera i client a partire dal documento `/openapi/v1.json` della versione che usi (viene generato dal codice di quella versione);
- ignora le proprietà delle risposte che il tuo client non riconosce: nei rilasci MINOR possono comparire nuove proprietà e quelle il cui valore è
  `null` vengono omesse dalle risposte.

## Limiti di frequenza {#rate-limits}

I limiti di frequenza proteggono il server dagli script fuori controllo e dai tentativi di indovinare password e token. Una richiesta rifiutata riceve `429` con
`Retry-After` (secondi) e, per i client API, MCP e OAuth, una [risposta di errore strutturata](./errors.md#too-many-requests).

| Criterio | Si applica a | Partizione | Valore predefinito | Configurazione (`ContextIndex:RateLimiting:…`) |
|---|---|---|---|---|
| API | Ogni endpoint `/api/v1` tranne `/health` e quelli di amministrazione dei plugin; l'endpoint MCP `/mcp` | Chiave API, altrimenti utente, altrimenti indirizzo del client | Bucket di token: contiene **240** richieste (`ApiBurst`, per impostazione predefinita un intero minuto), viene rifornito con **240** token ogni minuto (`ApiRequestsPerMinute`) senza mai superare la capacità del bucket; fino a **20** richieste aggiuntive attendono in coda (`ApiQueueLimit`) | `ApiRequestsPerMinute` (valore predefinito: `ContextIndex:RemoteMcp:RequestsPerMinute`, pari a `240`), `ApiBurst` (valore predefinito: uguale a `ApiRequestsPerMinute`; un valore esplicito ha la precedenza), `ApiQueueLimit` (`20`) |
| Amministrazione dei plugin | `/api/v1/admin/plugins…` | Chiave API, altrimenti utente, altrimenti indirizzo del client | **30** richieste al minuto (finestra fissa, senza coda) | `PluginAdminRequestsPerMinute` |
| Accesso | Il modulo di accesso, la configurazione al primo avvio, la registrazione dinamica dei client (`/connect/register`) | Indirizzo del client | **10** tentativi ogni **5 minuti** (finestra fissa) | `AuthPermitLimit`, `AuthWindow` (`00:05:00`) |
| OAuth | `/connect/authorize`, `/connect/token`, `/connect/revoke` | Indirizzo del client | **60** richieste al minuto (finestra fissa) | – (fisso) |

- **Partizione.** Ogni chiave API ha la propria quota, indipendente dalle altre chiavi del proprietario e dalla sua sessione nel browser. Le richieste
  senza chiave vengono conteggiate per utente; quelle anonime per indirizzo del client. In modalità centralizzata dietro un reverse proxy, l'indirizzo del client viene
  ricavato da `X-Forwarded-For` solo per i proxy attendibili (`ContextIndex:TrustedProxies`, `ContextIndex:TrustedNetworks`).
- **Un intero minuto in una volta sola.** Per impostazione predefinita, un client può inviare tutte le 240 richieste di un minuto senza attendere. Le versioni precedenti impostavano la capacità del bucket
  alla metà del limite al minuto, quindi le richieste di un client venivano rifiutate dopo la numero 120; imposta `ApiBurst` esplicitamente se vuoi che le brevi raffiche di richieste siano
  inferiori al limite al minuto.
- **Le richieste in coda attendono.** Quando il bucket è vuoto, fino a `ApiQueueLimit` richieste dello stesso client attendono (prima le meno recenti) fino al
  rifornimento successivo, che può richiedere fino a un minuto. I client con timeout brevi le rilevano come timeout, non come `429`.
- **Senza limiti:** `GET /api/v1/health`, `/openapi/v1.json`, `/api/docs` e le pagine dell'interfaccia web. Le ricerche, le analisi dell'impatto
  e i report nell'interfaccia web vengono eseguiti all'interno della connessione del browser e hanno un limite proprio: al massimo 4 contemporaneamente per utente
  (`InteractiveConcurrency`); le operazioni aggiuntive vengono messe in coda e, quando anche la coda è piena, l'interfaccia mostra
  <span class="ci-msg">Too many operations are running for your account. Please wait and try again.</span>
- **Le modifiche** a queste impostazioni diventano effettive dopo un riavvio.
- Le richieste rifiutate vengono conteggiate nelle analisi delle richieste (`rateLimited`), vedi [Analisi API](../user-guide/api-analytics.mdx).

:::tip[Molte richieste da un solo script]

Assegna a ogni script o processo CI una chiave API dedicata: avrà la propria quota e le analisi mostreranno quale script o processo l'ha utilizzata. Leggi `Retry-After` e attendi
per il tempo indicato; non riprovare immediatamente. Se un singolo processo ha davvero bisogno di una quota maggiore, aumenta `ApiRequestsPerMinute`; `ApiBurst` si adegua, a meno che tu non lo imposti esplicitamente.

:::

Esempio di configurazione (variabili d'ambiente dell'host web):

```bash
ContextIndex__RateLimiting__ApiRequestsPerMinute=600
ContextIndex__RateLimiting__ApiBurst=300      # optional: by default the bucket holds 600, a whole minute
ContextIndex__RateLimiting__ApiQueueLimit=50
```

Tutte le chiavi di configurazione: [Riferimento della configurazione](../administration/configuration-reference.mdx).

## Dimensioni delle pagine {#page-sizes}

I valori inferiori al minimo producono un `400`; i valori superiori al massimo vengono ridotti al massimo senza generare un errore.

| Endpoint | Parametri | Valore predefinito | Massimo |
|---|---|---|---|
| `GET /api/v1/search` | `page` (da 1), `pageSize` | 10 per pagina (impostazione di sistema `SearchDefaultPageSize`) | 50 (impostazione di sistema `SearchMaxPageSize`) |
| `GET /api/v1/entities` | `page`, `pageSize` | 25 | 100 |
| `GET /api/v1/documents/{id}`, `GET /api/v1/projects/{projectId}/document` | `startLine`, `endLine`, `maxLines` | 400 righe | 2.000 righe |
| `GET /api/v1/projects/{projectId}/documents` | `offset`, `limit` | 100 | 500 |
| `GET /api/v1/projects/{projectId}/hierarchy` | `maxDepth`, `maxNodes` | 6 livelli, 500 sezioni | – |
| `GET /api/v1/entities/details` | `limit` (relazioni per direzione) | 50 | – |
| `GET /api/v1/graph/trace`, `/graph/impact`, `/graph/mermaid` | `depth`, `maxNodes` | 3 livelli (`GraphDefaultDepth`), 100 nodi (`GraphDefaultNodeLimit`) | 8 livelli (`GraphMaxDepth`), 1.000 nodi (`GraphMaxNodeLimit`) |
| `GET /api/v1/graph/explorer/…` | `maxNodes`, `maxEdges`, `depth`, `expand` | 1–2 livelli; quattro archi per nodo | i limiti del grafo definiti nelle impostazioni di sistema; al massimo 40 valori di `expand` |
| `GET /api/v1/indexing/status` | – | le 20 esecuzioni più recenti | – |
| `GET /api/v1/manage/runs` | `limit` | 50 | – |
| `GET /api/v1/manage/runs/diagnostics` | `offset`, `limit` | 100 | – |
| `GET /api/v1/monitoring/indexing/runs` | `offset`, `limit` | 50 | – |
| `GET /api/v1/monitoring/indexing/runs/{runId}/log` | `offset`, `limit` | 200 | – |
| `GET /api/v1/monitoring/notifications` | `limit` | 100 | – |
| `GET /api/v1/admin/audit` | `limit` | 200 | 2.000 |
| `GET /api/v1/admin/notifications/deliveries` | `limit`, `before` | 100 | – |
| `GET /api/v1/admin/storage/jobs` | `limit` | 50 | – |
| `GET /api/v1/admin/monitoring/resources/live` | `seconds` | 300 | 900 |
| `GET /api/v1/reports/statistics` e i report | `days` | 30 | 3.660 |

Puoi modificare le impostazioni di sistema in [Impostazioni](../administration/settings.mdx). I parametri di ogni endpoint, con i rispettivi valori predefiniti e
limiti, sono elencati anche in `/api/docs`.

## Limiti di dimensione delle richieste {#request-size-limits}

| Elemento | Limite |
|---|---|
| Parametri di query ripetuti (`project`, `kind`, `relationKind`, …) | 50 valori per parametro |
| Cerca testo `q` | 1.000 caratteri |
| Corpi JSON delle richieste di amministrazione dei plugin | 16.384 byte (16 KB) |
| File di licenza dei plugin | 64 KB |
| Pacchetti dei plugin (`.cipkg`) | `ContextIndex:Plugins:MaxPackageSizeMegabytes`, valore predefinito 64 MB (1–512) |
| Note della memoria della chat | 20.000 caratteri |
| Ogni altro corpo della richiesta | Il limite predefinito del server web (30.000.000 byte, circa 28,6 MB) |

Le richieste più grandi ricevono una risposta `413`, vedi [Errori](./errors.md#too-large).

## Operazioni di lunga durata e timeout {#long-running-operations}

L'API non imposta un proprio timeout per le richieste. Le operazioni di lunga durata non mantengono aperta la richiesta: avviano un processo in background e rispondono
con `202 Accepted` e i dati del processo, di cui puoi poi verificare periodicamente lo stato.

| Operazione | Avvio | Monitoraggio |
|---|---|---|
| Esecuzione di indicizzazione | `POST /api/v1/manage/projects/{id}/index` | `GET /api/v1/indexing/status?projectId=…`, `GET /api/v1/manage/runs` |
| Spostamento di un progetto in un altro database | `POST /api/v1/manage/projects/{projectId}/storage/change` | `GET /api/v1/admin/storage/jobs/{id}` (l'intestazione `Location`) |
| Download del modello di embedding | `POST /api/v1/admin/models/{id}/download` | `GET /api/v1/admin/models` |
| Download del modello di chat | `POST /api/v1/admin/chat/downloads` | `GET /api/v1/admin/chat/downloads` |
| Download dell'aggiornamento | `POST /api/v1/admin/updates/download` | `GET /api/v1/admin/updates/download` |

Una risposta della chat viene trasmessa in streaming sulla richiesta aperta (`text/event-stream`); la chiusura della connessione interrompe la generazione e salva la risposta
parziale come interrotta. Le query sul grafo sono vincolate dai limiti di nodi, archi e profondità indicati sopra, senza un limite di tempo; se un risultato raggiunge un limite, lo segnala
nelle informazioni sulla propria completezza (`truncated`, `depthLimitReached`).

## Pagine correlate {#related-pages}

- [API HTTP](./index.md), [Autenticazione](./authentication.md), [Errori](./errors.md).
- [Riferimento della configurazione](../administration/configuration-reference.mdx) e [Impostazioni](../administration/settings.mdx).
- [Analisi API](../user-guide/api-analytics.mdx): richieste, errori e chiamate soggette ai limiti di frequenza.
