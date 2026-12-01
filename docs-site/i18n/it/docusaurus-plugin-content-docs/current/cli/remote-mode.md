---
title: "Modalità remota e chiavi API"
description: "Eseguire contextindex sull'API HTTP di un server in esecuzione con una chiave API: --server, CONTEXTINDEX_API_KEY, ambiti delle chiavi, rilascio delle chiavi sul server e quali comandi richiedono un server in esecuzione."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

In **modalità remota** un comando chiama l'API HTTP di un server ContextIndex in esecuzione invece di operare direttamente sulla directory dei dati. Usala
da un'altra macchina, da pipeline CI e script, e per tutto ciò che un server in esecuzione mantiene in memoria: i dispositivi dei modelli
caricati, il runtime della chat, le esecuzioni di indicizzazione, l'archivio dei log, il criterio di accesso, i canali di notifica e il monitoraggio.

```bash
export CONTEXTINDEX_SERVER=https://contextindex.example.org
export CONTEXTINDEX_API_KEY=cix_...            # or: --api-key-file ~/.config/contextindex/key
contextindex projects list
contextindex embedding hardware pin multilingual-e5-small gpu:nvidia-0
contextindex runs show 3f2c... --watch
```

## Scelta della modalità {#choosing-the-mode}

| Cosa fornisci | Modalità |
|---|---|
| Niente | **Locale**: la directory dei dati (`--data`, `ContextIndex__DataDirectory` o il valore predefinito) e il relativo database. |
| `--server <url>` o `CONTEXTINDEX_SERVER` | **Remota** per ogni comando che dispone di una modalità remota. I comandi solo locali (`migrate`, `backup`, `setup-admin`, `setup-token`, `service`, `mcp`, `info`, `version`, `support`) ignorano `CONTEXTINDEX_SERVER` e rifiutano `--server`. |

`--server` e `--data` si escludono a vicenda. Un comando solo remoto senza un server si interrompe con
<span class="ci-msg">error: '&lt;command&gt;' changes or reads the live state of a running server: pass --server &lt;url&gt; (or set
CONTEXTINDEX_SERVER) and an API key (CONTEXTINDEX_API_KEY or --api-key-file &lt;file&gt;).</span> Il riferimento mostra la modalità di ogni
comando: [riferimento dei comandi](./reference.mdx).

## La chiave API {#the-api-key}

La chiave proviene da **`CONTEXTINDEX_API_KEY`** oppure da un file indicato con **`--api-key-file <file>`** (il file contiene solo la chiave). Non esiste
volutamente un'opzione con la chiave stessa: finirebbe nella cronologia della shell e nell'elenco dei processi. Rendi il file leggibile solo
da te (`chmod 600`). La CLI la invia come `Authorization: Bearer cix_…`; le richieste con una chiave non richiedono l'header CSRF.

La chiave decide cosa possono fare i comandi remoti, mai più di quanto il suo proprietario possa fare nell'interfaccia web:

| Ambito | Comandi remoti |
|---|---|
| `read` (ogni chiave) | `search`, `documents …`, `entities …`, `tables show`, `graph …`, `projects stats`, `projects structure`, `indexing status` |
| `write` | In aggiunta le azioni non amministrative del proprietario: `projects show/update/enable/disable/folders/links/git`, `index`, `runs …`, `chat …`, `account …`, `alerts …`, `reports …`, `monitoring project/quality/usage` |
| `admin` | In aggiunta l'amministrazione: `users …`, `permissions …`, `sign-in …`, `settings …`, `models …`, `embedding …`, `chat models …`, `monitoring …`, `logs …`, `audit …`, `notifications …`, `updates …`, `plugins …`, `projects add/remove`, `api-keys create` per altri utenti. Solo chiavi di amministratori. |

Gli ambiti sono spiegati in [Autenticazione](../http-api/authentication.md#key-scopes). Una chiave rifiutata termina il comando con il codice di uscita `4`:
<span class="ci-msg">error: Forbidden (403): … An API key needs the write scope for management and the admin scope for administration
(contextindex api-keys create --scope ...).</span>

## Rilascio delle chiavi {#api-keys}

| Dove | Come |
|---|---|
| Interfaccia web | *Accesso API* (il menu del tuo account): nome, progetti, scadenza e **Accesso**: sola lettura, lettura e scrittura, oppure amministrazione. |
| Sul server (modalità locale) | `contextindex api-keys create --name ci --user alice --scope write --expires-in-days 90`. La modalità locale può rilasciare una chiave per qualsiasi utente esistente, così come `reset-password` può reimpostare qualsiasi password: chi può eseguire la CLI sulla directory dei dati gode già di piena fiducia. Per questo la modalità locale richiede tutti e tre: `--user`, `--scope` e `--expires-in-days` (oppure `--no-expiry`). |
| Remota | `contextindex api-keys create --name ci --scope write` crea una chiave per il proprietario della chiave stessa; con l'ambito `admin` anche per altri utenti (`--user`), mai con più ambiti della chiave chiamante. |

Il segreto viene stampato **una sola volta**, da solo sullo standard output (il resto va sullo standard error), in modo da poterlo acquisire:

```bash
contextindex api-keys create --name ci --user alice --scope write --expires-in-days 90 > ci.key
chmod 600 ci.key
contextindex projects list --server https://contextindex.example.org --api-key-file ci.key
```

`api-keys list` mostra id, prefisso, proprietario, ambiti, progetti, scadenza e ultimo utilizzo; `api-keys revoke <id or prefix>` revoca subito una chiave.
Ogni creazione e revoca di una chiave compare nel registro di audit (`apikey.created` con ambiti, proprietario e scadenza; `apikey.revoked`).

## Chi è l'attore {#actor}

| Modalità | Attore dell'audit | Canale |
|---|---|---|
| Locale | `cli:<operating-system user>` | `cli` |
| Remota | Il proprietario della chiave API (con l'id della chiave) | `api` |

Ogni comando che modifica lo stato scrive la stessa voce di audit della stessa azione nell'interfaccia web; il riferimento le elenca per ogni comando.

## Errori e codici di uscita {#errors}

Le risposte di errore (problem) del server diventano una riga `error:` con il messaggio del server e i campi di un errore di convalida, ad esempio
<span class="ci-msg">error: Validation failed. name: A name of 1-100 characters is required. (400)</span>. Codici di uscita: `2` per le richieste
rifiutate (`400`, `404`, `409`), `3` quando il server non è raggiungibile o risponde `5xx` o `429`, `4` per `401` e `403`
([tutti i codici di uscita](./index.md#exit-codes)).

## Pagine correlate {#related-pages}

- [Riferimento CLI](./index.md) e il [riferimento dei comandi](./reference.mdx).
- [Autenticazione](../http-api/authentication.md): sessioni, chiavi API, ambiti e chi può chiamare cosa.
- `docs/CLI-API-PARITY.md` nel sorgente: ogni azione dell'interfaccia web con il relativo endpoint e comando.
