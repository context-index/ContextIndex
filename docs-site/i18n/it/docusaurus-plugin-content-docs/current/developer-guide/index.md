---
title: "Guida per sviluppatori"
description: "Compilare, eseguire, testare ed estendere ContextIndex: da dove iniziare come nuovo sviluppatore, le pagine di questa guida e dove trovare le precedenti note per sviluppatori di docs/."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

La guida per sviluppatori si rivolge a chi compila, modifica, testa o rilascia ContextIndex. Utenti e
amministratori trovano gli argomenti di loro interesse nella [guida utente](../user-guide/index.md) e in [Amministrazione](../administration/index.md); le sezioni di riferimento
([CLI](../cli/index.md), [MCP](../mcp/index.md), [API HTTP](../http-api/index.md)) sono utili a entrambi i gruppi.

## Da dove iniziare {#where-to-start}

1. **[Avvio da Visual Studio](developer-guide/visual-studio)**: da un repository appena clonato a un'istanza di ContextIndex in esecuzione, i progetti avviabili, le porte, la
   directory dei dati, Debug e Release.
2. **[Architettura](./architecture.md)**: i progetti e le loro dipendenze, l'instradamento verso i sistemi di archiviazione, la pipeline di indicizzazione, il runtime della chat,
   MCP, l'API e l'host dei plugin.
3. **[Test](./testing.md)**: le quattro suite, le variabili per attivarle esplicitamente e le regole per i test instabili.
4. **[Contributi e rilasci](./contributing.md)**: la licenza e l'accordo per i contributori, il flusso di lavoro, la gestione delle versioni e la pipeline
   Release.

## Le pagine di questa guida {#pages}

| Pagina | Leggila quando … |
|---|---|
| [Avvio da Visual Studio](developer-guide/visual-studio) | configuri la soluzione o avvii l'app web, l'AppHost di Aspire, la CLI o il provider di identità per i test. |
| [Architettura](./architecture.md) | ti serve una mappa del codice: moduli, host, servizi in background, archiviazione, pipeline, ricerca e grafo, chat, MCP, plugin, notifiche. |
| [Analizzatori e linguaggi](./analyzers.md) | lavori su un analizzatore o devi sapere quali informazioni ContextIndex estrae da un linguaggio. |
| [Test](./testing.md) | esegui, scrivi o analizzi test con il debugger oppure configuri PostgreSQL, i modelli o la GPU per le suite facoltative. |
| [Migrazioni del database](./database-migrations.md) | modifichi lo schema di gestione (EF Core, entrambi i provider) o lo schema della conoscenza. |
| [Protocollo di sincronizzazione dell'agente client](./client-agent-protocol.md) | lavori sull'agente client o sul suo lato server: sessioni, manifesti, pacchetti, caricamenti ripristinabili, subentro, quote, pulizia. |
| [Localizzazione](./localization.md) | aggiungi o modifichi un testo dell'interfaccia, una lingua o il comportamento della scrittura da destra a sinistra. |
| [Sistema di design](./design-system.md) | crei o modifichi componenti dell'interfaccia: token, componenti, temi, Content Security Policy. |
| [Documentazione e screenshot](./documentation.md) | scrivi pagine di questo sito o ne rigeneri gli screenshot e le immagini del README. |
| [Contributi e rilasci](./contributing.md) | apri una pull request, firmi l'accordo per i contributori o prepari una versione beta o stabile. |

## Dove trovare le precedenti note di `docs/` {#former-notes}

Le note in Markdown che si trovavano in `docs/` nella radice del repository sono state trasferite in questo sito. I file ancora citati nel codice, negli script, nei test o nei
testi del prodotto sono stati conservati come rimandi di una sola riga; gli altri sono stati rimossi.

| File precedente | Ora |
|---|---|
| `ARCHITECTURE.md`, `GRAPH.md` (dettagli interni) | [Architettura](./architecture.md) |
| `ANALYZERS.md` | [Analizzatori e linguaggi](./analyzers.md) |
| `LOCALIZATION.md` | [Localizzazione](./localization.md) |
| `design-system.md` | [Sistema di design](./design-system.md) |
| `RELEASING.md`, `VERSIONING.md` | [Contributi e rilasci](./contributing.md) |
| «Aggiungere una modifica allo schema» di `UPGRADING.md`, le parti sulle migrazioni di `DATABASE.md` | [Migrazioni del database](./database-migrations.md) |
| Copertura dei test di sicurezza di `SECURITY.md` | [Test](./testing.md#security-regression-tests) |
| «Per gli sviluppatori» di `NOTIFICATIONS.md` | [Architettura: notifiche per sviluppatori](./architecture.md#notifications-for-developers) |
| `MCP.md` | [MCP](../mcp/index.md), [Riferimento degli strumenti](../mcp/tools.md), [MCP remoto](../mcp/remote-mcp.md), [`contextindex mcp`](../cli/mcp.md) |
| `API.md` | [API HTTP](../http-api/index.md) e la documentazione di riferimento all'indirizzo `/api/docs` di un'istanza |
| `UPGRADING.md`, `DEPLOYMENT.md` | [Installazione](../installation/index.md) e [Aggiornamento](../installation/upgrading.md); i comandi in [`migrate`](../cli/migrate.md) e [`backup`](../cli/backup.md) |
| `CONFIGURATION.md`, `DATABASE.md`, `SECURITY.md`, `OBSERVABILITY.md`, `NOTIFICATIONS.md`, `UPDATES.md`, le parti per amministratori di `PLUGINS.md` | [Amministrazione](../administration/index.md) |
| `CHAT.md`, `EMBEDDINGS.md`, l'interfaccia utente di `GRAPH.md` | [Guida utente](../user-guide/index.md): [Chat IA](../user-guide/ai-chat.mdx), [Modelli IA locali](user-guide/local-ai-models), [Modelli ed embedding](../user-guide/models-and-embeddings.mdx), [Esplora grafo](../user-guide/graph-explorer.mdx) |

`docs/brand` (loghi) e `docs/images/showcase` (le immagini del README) rimangono dove sono.

## Pagine correlate {#related-pages}

- [Primi passi](../getting-started/index.md)
- [Riferimento della CLI](../cli/index.md)
- [Risoluzione dei problemi](../troubleshooting/index.md)
