---
title: "Che cos'è ContextIndex?"
description: "Un motore della conoscenza progettato per funzionare offline, che indicizza il tuo codice e la tua documentazione e risponde ai tuoi agenti di programmazione con evidenze supportate dalle fonti."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

import ThemedImage from '@theme/ThemedImage';
import useBaseUrl from '@docusaurus/useBaseUrl';

ContextIndex è un **motore della conoscenza e del contesto per progetti software**. Legge il tuo codice sorgente, la documentazione e la configurazione
da cartelle e repository Git, ne ricava un indice consultabile e un grafo della conoscenza e risponde alle domande su questi contenuti:
nell'interfaccia web, tramite un'API HTTP, dalla riga di comando e attraverso il **Model Context Protocol (MCP)**, l'interfaccia che gli agenti di
programmazione come Claude Code, VS Code o Cursor usano per chiamare gli strumenti.

Anziché leggere migliaia di file, un agente può chiedere *«Quali applicazioni, servizi, tabelle e trigger potrebbero risentire di una
modifica alla tabella Orders?»* e ottenere una risposta raggruppata con i percorsi delle dipendenze, il grado di certezza di ogni relazione e il file e
la riga esatti da cui proviene.

Tutto viene eseguito sul tuo computer o sul tuo server. Non servono servizi cloud né account. La rete viene usata solo quando
scarichi un modello, usi la ricerca web facoltativa della Chat IA o invii le statistiche di utilizzo anonime, e per la verifica degli aggiornamenti (attivata per
impostazione predefinita, una richiesta al giorno a GitHub senza dati dell'installazione; gli amministratori possono disattivarla).

## Cosa fa {#what-it-does}

| Area | Cosa offre | Approfondimenti |
|---|---|---|
| **Indicizzazione** | Un numero illimitato di cartelle e repository Git in sola lettura per progetto: documentazione (Markdown, testo, HTML e diagrammi SVG, Mermaid), codice (C#, SQL e Dart/Flutter con analizzatori semantici; TypeScript, JavaScript, Python, Java, Kotlin, Go, Rust, PHP, Ruby, Swift, C/C++, shell, PowerShell e altri con un analizzatore strutturale) e configurazione (YAML, JSON, TOML, INI, Dockerfile, Makefile, manifest di compilazione). È incrementale: vengono riletti solo i file modificati. | [Progetti](../user-guide/projects), [Processi di indicizzazione](../user-guide/indexing-jobs) |
| **Ricerca** | Ricerca ibrida: ricerca per parole chiave (BM25) e ricerca semantica basata su embedding locali, combinate in un'unica classifica, con filtri per progetto, tipo, branch e percorso ed estratti con numeri di riga. | [Cerca](../user-guide/search) |
| **Grafo della conoscenza** | Applicazioni, servizi, classi, metodi, endpoint, tabelle, colonne, chiavi, trigger, procedure e le relative relazioni, ciascuna con un grado di certezza: *verificata*, *documentata*, *dedotta* o *sconosciuta*. | [Esplora conoscenza](../user-guide/knowledge-explorer), [Esplora grafo](../user-guide/graph-explorer) |
| **Analisi dell'impatto** | Cosa potrebbe risentire della modifica di un'entità, a monte e a valle, anche tra progetti diversi, con percorsi, cicli e un diagramma Mermaid. | [Analisi dell'impatto](../user-guide/impact-analysis) |
| **Chat IA** (facoltativa, attiva per impostazione predefinita; richiede un modello scaricato) | Risposte di un modello linguistico locale (llama.cpp, sulla CPU o su una GPU tramite Vulkan), basate sulle evidenze indicizzate, con citazioni validate. | [Chat IA](../user-guide/ai-chat), [Modelli IA locali](../user-guide/local-ai-models) |
| **Server MCP** | Strumenti in sola lettura per agenti di programmazione: ricerca, documenti, tabelle, entità, relazioni, dipendenze, impatto, architettura, struttura del progetto, stato dell'indicizzazione, uso dei token e dati dei plugin, con citazioni numerate e cliccabili. In locale tramite stdio, da remoto tramite HTTP con una chiave API o OAuth. | [MCP](../mcp/), [Collega un client](../mcp/connect-a-client) |
| **API HTTP e CLI** | Un'API REST con versionamento e documentazione interattiva disponibile in `/api/docs`, e lo strumento da riga di comando `contextindex` per indicizzazione, ricerca, utenti, modelli, backup e migrazioni. | [API HTTP](../http-api/), [Riferimento della CLI](../cli/) |
| **Server per il team** | Modalità centralizzata protetta da HTTPS, PostgreSQL con pgvector, accesso aziendale (OpenID Connect), ruoli e permessi di progetto, chiavi API, un registro di audit, monitoraggio e notifiche. | [Modalità di distribuzione](../administration/deployment-modes) |

L'interfaccia web è disponibile in nove lingue (inglese, tedesco, francese, spagnolo, italiano, portoghese, turco, greco e arabo)
con un tema chiaro; il tema scuro è il plugin [Dark Mode](../plugins/dark-mode.mdx), gratuito dal catalogo dei plugin.

## Cosa non fa {#what-it-does-not-do}

- **Non modifica mai i tuoi sorgenti.** Cartelle e repository vengono solo letti. ContextIndex scrive esclusivamente nei propri database e nella propria
  [directory dei dati](../administration/data-directory).
- **Non formula ipotesi senza segnalarlo.** Una relazione individuata da un parser o da un compilatore è *verificata*; una dichiarata nella documentazione è
  *documentata*; un'ipotesi basata sui nomi è *dedotta* e viene mostrata solo quando lo richiedi. I riferimenti che non possono essere risolti vengono
  segnalati come non risolti.
- **Non indicizza i segreti.** I file `.env`, le chiavi private, i certificati, i file di credenziali e altri file simili non vengono mai indicizzati,
  indipendentemente dalle impostazioni della cartella.
- **Non ha bisogno del cloud.** I modelli di embedding e i modelli di chat vengono eseguiti in locale. Ogni connessione in uscita viene avviata da te o può essere
  disattivata: il download dei modelli, la verifica degli aggiornamenti (attivata per impostazione predefinita; gli amministratori la disattivano in **Amministrazione → Aggiornamenti**), la ricerca web della Chat IA e le
  statistiche di utilizzo anonime (un'opzione della configurazione al primo avvio, successivamente disponibile in **Amministrazione → Statistiche d'uso**).

## Come si integrano i componenti {#how-the-parts-fit-together}

<ThemedImage
  alt="Come funziona ContextIndex: il tuo codice, la documentazione e gli schemi dei database vengono analizzati, incorporati e indicizzati in un grafo della conoscenza sul tuo computer; tu e gli agenti di programmazione IA (tramite MCP e l'API HTTP) ricevete risposte con le fonti citate fino al file e alla riga."
  sources={{
    light: useBaseUrl('/img/diagrams/how-it-works-light.svg'),
    dark: useBaseUrl('/img/diagrams/how-it-works-dark.svg'),
  }}
/>

ContextIndex è composto da due programmi:

- **L'host web** (`ContextIndex.Web`): l'interfaccia web, l'API HTTP, l'endpoint MCP remoto (`/mcp`) e l'indicizzazione
  in background. Per impostazione predefinita è in ascolto su `http://127.0.0.1:5184`, raggiungibile solo dallo stesso computer.
- **Lo strumento da riga di comando** (`contextindex`): indicizzazione, ricerca e amministrazione in un terminale, e il **server MCP locale**
  (`contextindex mcp`) che un agente di programmazione avvia autonomamente tramite stdio.

Entrambi usano la stessa directory dei dati e gli stessi database. I termini usati in questa documentazione sono spiegati in
[Concetti e glossario](./concepts).

## A chi si rivolge {#who-it-is-for}

| Chi sei | Configurazione tipica |
|---|---|
| Uno sviluppatore sul proprio computer | L'archivio di rilascio, SQLite, modalità locale. Il tuo agente di programmazione avvia `contextindex mcp`. |
| Un team | Un server centrale in modalità centralizzata protetto da HTTPS, PostgreSQL con pgvector, accesso aziendale, MCP remoto con chiavi API. |
| Stai valutando il prodotto | L'archivio di rilascio o Docker Compose con SQLite e uno o due dei tuoi repository. |

## Passi successivi {#next-steps}

- [Requisiti di sistema](./system-requirements): cosa serve al tuo computer.
- [Avvio rapido](./quick-start): dal download alla prima ricerca e al primo agente di programmazione collegato.
- [Installazione](../installation/): ogni piattaforma nel dettaglio.
