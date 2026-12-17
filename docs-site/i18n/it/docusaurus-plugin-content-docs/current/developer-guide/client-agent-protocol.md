---
title: "Protocollo di sincronizzazione dell'agente client"
description: "Come l'agente client sincronizza le cartelle nell'archivio dei contenuti di ciascun utente: sessioni, manifesti, contenuti mancanti, pacchetti, caricamenti riprendibili, conferma, subentro di un altro dispositivo, quote e contropressione, pulizia."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

L'agente client sincronizza cartelle del computer di un dipendente nel suo progetto personale. Il server conserva i file in un **archivio dei contenuti**:
un'area per utente, in cui ogni file viene salvato una sola volta in base al suo hash SHA-256 e ogni conferma di una cartella scrive una nuova **generazione** del suo
manifesto (l'elenco dei percorsi con i relativi hash). L'indicizzazione legge la generazione confermata, mai il disco dell'agente.

Il protocollo si trova sotto `/api/agent/v1` (costanti in `ClientAgentProtocol`, record in `ContextIndex.Core.ClientAgents`). Vi accede solo un principal
di dispositivo: il token di un dispositivo registrato e non revocato il cui proprietario è autorizzato a usare l'agente client. Le altre credenziali (sessioni
di accesso, chiavi API, token OAuth) vengono rifiutate. Gli endpoint non fanno parte del documento OpenAPI pubblico.

## Una sincronizzazione, passo dopo passo {#one-sync}

| Passo | Richiesta | Cosa fa il server |
|---|---|---|
| 1. Aprire una sessione | `POST /sources/{sourceId}/sessions` con la generazione di base e la modalità (`full` o `delta`) | Controlla il criterio, il dispositivo e la cartella; rifiuta una seconda sessione aperta sulla stessa cartella (`409 session-open`) e una generazione di base non aggiornata (`409 generation-conflict`). Una sessione dura 24 ore e ogni richiesta ne rinnova la durata. |
| 2. Inviare il manifesto | `PUT /sessions/{id}/manifest` (completo) o `PUT /sessions/{id}/changes` (delta): NDJSON compresso con Brotli | Convalida ogni voce (regole sui percorsi, hash, dimensione massima, esclusioni come i segreti, duplicati, conflitti di maiuscole e di Unicode, numero massimo di file) e restituisce le voci rifiutate e gli hash che mancano nell'area del proprietario. |
| 3. Scorrere i contenuti mancanti pagina per pagina | `GET /sessions/{id}/missing?page=<cursor>` | 10.000 hash per pagina; `nextPage` è null nell'ultima pagina. |
| 4. Caricare | `POST /blobs/packs` (file piccoli) o un caricamento riprendibile (file grandi) | Verifica ogni hash rispetto al contenuto prima di salvarlo; un contenuto che non corrisponde viene segnalato come `invalid` e non viene mai salvato. |
| 5. Confermare | `POST /sessions/{id}/commit` | Rifiuta finché mancano contenuti (`409 missing-blobs` con l'elenco), scrive la nuova generazione e genera `ClientSourceCommitted`, che avvia l'indicizzazione. |

Un delta contiene righe `upsert`, `delete` e `rename` riferite alla generazione di base; un manifesto completo la sostituisce. Vengono controllati solo gli hash a cui
la generazione di base non fa riferimento, quindi un file invariato non viene mai trasferito di nuovo. `DELETE /sessions/{id}` annulla una sessione.

### Sincronizzazione consapevole di Git {#git-aware}

Una cartella che è una copia di lavoro Git con un remoto aggiunge `gitBase=<commit>` (fino a tre volte: HEAD, l'upstream del suo branch,
`origin/HEAD`) a `PUT …/manifest` e `PUT …/changes`. Quando un progetto aziendale ha una cartella mirror remoto dello stesso repository (i
remoti sono confrontati senza schema, credenziali e `.git`) che il proprietario della cartella può leggere, il server sceglie il primo di
questi commit presente sul branch indicizzato di quella cartella, altrimenti la punta del branch, e prende dal suo mirror bare ogni
contenuto mancante di cui quella cartella indicizza il percorso e il cui contenuto in quel commit ha l'hash indicato (anche con terminatori
di riga CRLF). `seeded` nella risposta li conta: non compaiono in `missing`, contano nella quota come il contenuto caricato e la voce di
audit del commit li riporta. I contenuti oltre 16 MB, e tutto quando Git non è installato sul server, vengono caricati come di consueto.
L'utilizzo è conteggiato come `agent.sync.git-seeded`.

### Pacchetti e caricamenti riprendibili {#packs-and-uploads}

Un pacchetto è un flusso di frame compresso con Brotli: 32 byte di hash, una lunghezza di 8 byte in big-endian e il contenuto. Un pacchetto è limitato a
32 MB dopo la decompressione, perciò una bomba di decompressione termina con `413 too-large`. I file a partire da 8 MB usano un caricamento riprendibile:
`POST /blobs/uploads` con hash e dimensione lo avvia (lo stesso hash ritrova lo stesso caricamento), `PUT /blobs/uploads/{id}/parts/{n}`
invia la parte `n` (8 MB, numerate a partire da 0, l'ultima più corta), `GET /blobs/uploads/{id}` elenca le parti già ricevute e
`POST /blobs/uploads/{id}/complete` assembla e verifica il file. Dopo un'interruzione, l'agente chiede quali parti sono presenti e invia
le restanti.

## Isolamento {#isolation}

Ogni utente ha la propria area, il cui nome è un HMAC dell'ID utente calcolato con un segreto dell'archivio (`v1/owner-key`), quindi né il nome utente né
l'ID compaiono sul disco. Tutte le ricerche riguardano l'area del chiamante: il server non rivela mai se un altro utente possiede un certo contenuto (nessun oracolo
degli hash), quindi lo stesso file di due utenti viene caricato e salvato due volte. Una sessione, un caricamento o una cartella di un altro utente restituisce `404`. Metti
l'archivio su un volume cifrato: contiene lo stesso codice sorgente degli indici.

## Un solo dispositivo per cartella {#takeover}

Una cartella viene sincronizzata da un solo dispositivo alla volta. Un altro dispositivo dello stesso proprietario riceve `409 source-taken-over` finché non chiama
`POST /sources/{sourceId}/takeover`: da quel momento sincronizza lui la cartella, la sessione aperta del dispositivo precedente viene annullata e il dispositivo precedente
riceve `409 source-taken-over`. Il subentro (la cartella rilevata da un altro dispositivo) viene registrato nell'audit come `agent.source-taken-over`.

## Cartelle {#folders}

| Richiesta | Cosa fa il server |
|---|---|
| `POST /sources` con `rootId` (l'id stabile che l'agente assegna alla cartella locale), `displayName` e facoltativamente `gitRemote`, `projectName` e `existingProjectId` | Crea un progetto personale (id `u-` casuale, un proprio database della conoscenza: SQLite per impostazione predefinita, anche con PostgreSQL) con la cartella, oppure aggiunge la cartella a `existingProjectId`, che deve essere un progetto personale dello stesso proprietario (altrimenti `404`). Risponde `201` con la cartella, o `200` se il dispositivo ha già registrato questo `rootId` (una cartella fermata riprende la sincronizzazione). Se le cartelle superano il numero consentito dal criterio, la risposta è `409 limit`. |
| `GET /sources` | Le cartelle sincronizzate del proprietario, con il relativo progetto, lo stato, la generazione corrente e il tipo (codice, documenti o misto, rilevato alla prima conferma). |
| `DELETE /sources/{sourceId}` | Il dispositivo smette di sincronizzare la cartella; può farlo solo il dispositivo che la sincronizza (altrimenti `409 source-taken-over`). La copia sul server viene **conservata** e il proprietario può ancora cercarvi. Con `?deleteProject=true` vengono eliminati l'indice della cartella, i suoi manifesti e i contenuti usati solo da essa, e l'intero progetto personale se era la sua ultima cartella. |
| `GET /sources/{sourceId}/status` | Lo stato di sincronizzazione della cartella e la sua ultima esecuzione dell'indicizzazione: `runState` (`queued`, `running`, `succeeded`, `failed`, …), `runFinishedAt`, `filesIndexed` e `diagnosticCount`. |

L'agente invia solo il nome visualizzato della cartella e un indirizzo Git remoto ripulito, mai un percorso locale. La cartella viene salvata come cartella
sorgente con la modalità Git `ClientSync` e senza percorso sul server; né la dashboard né l'API possono aggiungerle un percorso sul server, un link o una
modifica dell'archiviazione.

## Indicizzazione {#indexing}

Una conferma genera `ClientSourceCommitted`. Dopo un debounce (i secondi del criterio, 60 per impostazione predefinita; più conferme in questo intervallo avviano una sola
esecuzione), il progetto viene messo in coda con il trigger `ClientSync` nella propria **corsia personale** del coordinatore dell'indicizzazione: le esecuzioni personali
non prendono mai il posto dei progetti aziendali, al massimo il numero di esecuzioni stabilito dal criterio viene eseguito contemporaneamente (1 per impostazione
predefinita) e ognuna è limitata alla percentuale di CPU del criterio (50 per impostazione predefinita). Il connettore `client-sync` legge la generazione confermata
dall'archivio dei contenuti, mai dal disco dell'agente; la generazione resta bloccata fino al termine dell'esecuzione, quindi la pulizia notturna non la rimuove.

L'indicizzazione è incrementale: l'hash del contenuto fa da token di modifica, quindi un file invariato viene saltato, un file modificato viene reindicizzato da solo, un
file rinominato mantiene i suoi chunk e un file rimosso dal manifesto esce dall'indice. Un manifesto mancante fa fallire l'esecuzione e mantiene l'indice
precedente. Ricerca, documenti, chat IA e MCP restituiscono un progetto personale solo al suo proprietario ([Progetti
personali](../administration/users-and-access#personal-projects)).

## Quote e contropressione {#quotas-and-backpressure}

| Risposta | Quando |
|---|---|
| `507 quota-exceeded` | I contenuti mancanti di una sessione (o di un caricamento) supererebbero la quota del proprietario (byte non compressi; quella del criterio, 5 GB per impostazione predefinita, o un valore specifico per l'utente). La sessione viene annullata e la cartella contrassegnata come `quota-exceeded` finché una sincronizzazione non rientra di nuovo nella quota. |
| `507 insufficient-storage` | Il salvataggio del contenuto lascerebbe meno di `ContextIndex:ClientAgents:MinimumFreeSpaceMb` di spazio libero sul volume dell'archivio. |
| `503 server-busy` | Una nuova sessione quando lo spazio libero del volume è già sotto quella riserva (con `Retry-After`). |
| `429 server-busy` | Più di `ContextIndex:ClientAgents:MaxConcurrentUploads` caricamenti contemporanei (con `Retry-After`). |
| `413 too-large` | Una richiesta o un file che supera il proprio limite (la dimensione massima dei file del criterio, 50 MB per impostazione predefinita). |

Ogni rifiuto è una risposta problem details con un `code` (`ClientAgentErrorCodes`) e, dove è utile, `missing` e `Retry-After`.

## Registrazione nel browser {#browser-connect}

Oltre a `POST /enroll` con un codice monouso, un agente può registrarsi tramite il browser (sul modello dell'OAuth device authorization grant):

| Passo | Richiesta | Cosa fa il server |
|---|---|---|
| 1. Avvio | `POST /connect` (anonima, limitata per indirizzo) con il nome del dispositivo, la piattaforma e la versione dell'agente | Memorizza la richiesta con gli hash di un segreto di interrogazione (`deviceCode`) e di un codice utente breve (`XXXX-XXXX`), e risponde con entrambi, la pagina di approvazione (`/account/agent/connect?code=…`), la scadenza e l'intervallo di interrogazione. |
| 2. Approvazione | L'utente apre la pagina in una sessione del browser autenticata e approva o rifiuta | Verifica il criterio, l'autorizzazione dell'utente e il limite di dispositivi; una decisione per richiesta. |
| 3. Interrogazione | `POST /connect/poll` con il `deviceCode` | `pending`, `slow-down` (interrogazione troppo anticipata: l'intervallo aumenta di 5 secondi), `denied` o `expired`; dopo l'approvazione la prima interrogazione riceve `approved` con il token di dispositivo, una sola volta, e ogni interrogazione successiva `expired`. |

La richiesta dura quanto un codice di registrazione (minuti del criterio). Il token viene creato alla consegna, mai memorizzato nella richiesta.

## Audit e utilizzo {#audit-and-usage}

Ogni sessione viene registrata nell'audit con i totali, mai con i percorsi: `agent.sync-started`, `agent.sync-committed` (generazione, file, byte, file aggiunti,
modificati, eliminati e rinominati, byte caricati), `agent.sync-rejected` e `agent.sync-aborted`. L'aggiunta e la rimozione di una cartella vengono
registrate nell'audit come `agent.source-added` e `agent.source-removed`, solo con gli id. Il trasferimento dei contenuti all'interno di una sessione
(manifesti, pacchetti, parti) non viene registrato nell'audit singolarmente. L'utilizzo viene conteggiato come `agent.sync.full`, `agent.sync.delta`, `agent.sync.conflict`,
`agent.sync.rejected.quota`, `agent.sync.rejected.policy`, `agent.source.taken-over`, `agent.source.added` e `agent.source.removed`.

## Pulizia {#cleanup}

La manutenzione notturna fa scadere le sessioni rimaste senza attività per un giorno (liberando lo spazio riservato) e pulisce ogni area: dati di preparazione
e caricamenti incompleti più vecchi di un giorno, generazioni precedenti a quella corrente, a meno che un'esecuzione dell'indicizzazione non le stia ancora leggendo, e contenuti che nessun
manifesto usa più, una volta trascorse 48 ore. Se mancano il manifesto corrente o contenuti a cui fa riferimento (ad esempio dopo
il ripristino di un backup meno recente), la cartella viene contrassegnata come `resync-required` e la successiva sincronizzazione completa dell'agente carica ciò che manca. L'eliminazione
di un progetto personale rimuove i manifesti delle sue cartelle e i contenuti usati solo da questi. La pulizia viene registrata nell'audit come `agent.blobs-collected`.
