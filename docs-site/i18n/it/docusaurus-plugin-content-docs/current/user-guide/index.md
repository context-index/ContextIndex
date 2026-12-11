---
title: "Guida utente"
description: "Ogni schermata di ContextIndex, componente per componente."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

La guida utente spiega ogni schermata di ContextIndex, una pagina per schermata, nell'ordine della navigazione. Ogni pagina mostra la
schermata reale con contrassegni numerati e spiega ogni parte, i suoi stati e messaggi, e come appare la stessa azione nell'API HTTP e
nella CLI.

## Chi vede cosa {#roles}

Ciò che vedi dipende dal tuo ruolo. I **lettori** cercano, esplorano e usano la chat nei progetti che possono leggere; i **manutentori**
aggiungono e modificano anche i progetti e avviano l'indicizzazione; gli **amministratori** vedono tutto, comprese le dashboard, i modelli,
i plugin e le [pagine di amministrazione](../administration/index.md). Una pagina o una sezione che un ruolo non può aprire non compare
nella navigazione.

## Le pagine {#the-pages}

| Pagina | A cosa serve |
|---|---|
| [L'interfaccia](./interface.mdx) | La barra laterale, la barra superiore, la ricerca globale (Ctrl K), le notifiche, la lingua, il tema e il menu utente. |
| [Accesso e sicurezza dell'account](./signing-in.mdx) | La pagina di accesso, le password dimenticate, i codici di recupero, la verifica in due passaggi, i link di accesso e il tuo profilo. |
| [Panoramica](./overview.mdx) | La dashboard dopo l'accesso. |
| [Progetti](./projects.mdx) | L'elenco dei progetti, la procedura guidata Aggiungi un progetto e la pagina del progetto. |
| [File di grandi dimensioni](./large-files.md) | File di centinaia di megabyte: limiti, streaming, JSON Pointer e file ignorati. |
| [Allegati](./attachments.md) | File PDF, Word, PowerPoint ed Excel e immagini: ricerca, anteprime e link di download. |
| [Cerca](./search.mdx) | La pagina di ricerca: modalità, filtri, risultati e citazioni. |
| [Esplora conoscenza](./knowledge-explorer.mdx) | Le entità con le loro relazioni, definizioni e utilizzi. |
| [Analisi d'impatto](./impact-analysis.mdx) | Cosa si rompe se cambia una tabella, una classe o una funzionalità. |
| [Esplora architettura e grafi](./graph-explorer.mdx) | La mappa dell'architettura, il grafo dei file, il grafo della conoscenza e la mappa tra progetti. |
| [Chat IA](./ai-chat.mdx) | Domande sui tuoi progetti o su qualsiasi altra cosa, con risposte di un modello locale e citazioni. |
| [Sostieni ContextIndex](./support.mdx) | I modi per sostenere il progetto. |
| [Note di rilascio](./release-notes.mdx) | Le novità, versione per versione. |
| [Processi di indicizzazione](./indexing-jobs.mdx) | Processi in esecuzione, la coda, la cronologia delle esecuzioni e il log di un'esecuzione. |
| [Report](./reports.mdx) | Statistiche di conoscenza, indicizzazione e utilizzo, e il report HTML e PDF. |
| [Integrazioni e MCP](./integrations.mdx) | Collegare gli agenti di programmazione (MCP locale e remoto). |
| [Documentazione API](./api-docs.mdx) | Il riferimento interattivo dell'API HTTP. |
| [Accesso API](./api-access.mdx) | Le chiavi API personali. |
| [Il mio utilizzo](./my-usage.mdx) | Il tuo utilizzo della chat e le tue chiamate MCP. |
| [Le mie notifiche](./my-notifications.mdx) | Quali eventi ti raggiungono e su quale canale. |
| [Modelli IA locali](./local-ai-models.mdx) | Caricare, osservare e regolare i modelli di chat locali; annullare un caricamento. |
| [Modelli ed embedding](./models-and-embeddings.mdx) | I modelli di embedding della ricerca semantica, il loro hardware e l'utilizzo in tempo reale. |
| [Prestazioni dei modelli](./model-performance.mdx) | Copertura, throughput e latenza di ogni profilo di embedding. |

### Monitoraggio {#monitoring}

| Pagina | A cosa serve |
|---|---|
| [Dashboard operativa](./operations-dashboard.mdx) | Progetti, stato dell'indice, attività, risorse, stato dei servizi e avvisi dell'installazione. |
| [Monitor di sistema](./system-monitor.mdx) | CPU, memoria, dischi, rete, GPU, NPU e temperature del computer. |
| [Analisi MCP](./mcp-analytics.mdx) | Le chiamate agli strumenti MCP degli agenti di programmazione. |
| [Analisi della chat IA](./chat-analytics.mdx) | Come tutti usano la chat IA. |
| [Analisi API](./api-analytics.mdx) | Ogni richiesta all'API HTTP, all'endpoint MCP e al server OAuth. |
| [Qualità della ricerca](./search-quality.mdx) | Quanto bene le ricerche trovano ciò che gli utenti cercano. |
