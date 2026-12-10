---
title: "Protocollo di sincronizzazione dell'agente client"
description: "Come l'agente client sincronizza le cartelle nell'archivio dei contenuti di ciascun utente: sessioni, manifesti, contenuti mancanti, pacchetti, caricamenti riprendibili, conferma, subentro di un altro dispositivo, quote e contropressione, pulizia."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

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

## Quote e contropressione {#quotas-and-backpressure}

| Risposta | Quando |
|---|---|
| `507 quota-exceeded` | I contenuti mancanti di una sessione (o di un caricamento) supererebbero la quota del proprietario (byte non compressi; quella del criterio, 5 GB per impostazione predefinita, o un valore specifico per l'utente). La sessione viene annullata e la cartella contrassegnata come `quota-exceeded` finché una sincronizzazione non rientra di nuovo nella quota. |
| `507 insufficient-storage` | Il salvataggio del contenuto lascerebbe meno di `ContextIndex:ClientAgents:MinimumFreeSpaceMb` di spazio libero sul volume dell'archivio. |
| `503 server-busy` | Una nuova sessione quando lo spazio libero del volume è già sotto quella riserva (con `Retry-After`). |
| `429 server-busy` | Più di `ContextIndex:ClientAgents:MaxConcurrentUploads` caricamenti contemporanei (con `Retry-After`). |
| `413 too-large` | Una richiesta o un file che supera il proprio limite (la dimensione massima dei file del criterio, 50 MB per impostazione predefinita). |

Ogni rifiuto è una risposta problem details con un `code` (`ClientAgentErrorCodes`) e, dove è utile, `missing` e `Retry-After`.

## Audit e utilizzo {#audit-and-usage}

Ogni sessione viene registrata nell'audit con i totali, mai con i percorsi: `agent.sync-started`, `agent.sync-committed` (generazione, file, byte, file aggiunti,
modificati, eliminati e rinominati, byte caricati), `agent.sync-rejected` e `agent.sync-aborted`. Il trasferimento dei contenuti all'interno di una sessione
(manifesti, pacchetti, parti) non viene registrato nell'audit singolarmente. L'utilizzo viene conteggiato come `agent.sync.full`, `agent.sync.delta`, `agent.sync.conflict`,
`agent.sync.rejected.quota`, `agent.sync.rejected.policy` e `agent.source.taken-over`.

## Pulizia {#cleanup}

La manutenzione notturna fa scadere le sessioni rimaste senza attività per un giorno (liberando lo spazio riservato) e pulisce ogni area: dati di preparazione
e caricamenti incompleti più vecchi di un giorno, generazioni precedenti a quella corrente, a meno che un'esecuzione dell'indicizzazione non le stia ancora leggendo, e contenuti che nessun
manifesto usa più, una volta trascorse 48 ore. Se mancano il manifesto corrente o contenuti a cui fa riferimento (ad esempio dopo
il ripristino di un backup meno recente), la cartella viene contrassegnata come `resync-required` e la successiva sincronizzazione completa dell'agente carica ciò che manca. L'eliminazione
di un progetto personale rimuove i manifesti delle sue cartelle e i contenuti usati solo da questi. La pulizia viene registrata nell'audit come `agent.blobs-collected`.
