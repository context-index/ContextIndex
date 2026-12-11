---
title: "Risoluzione dei problemi"
description: "Trova la soluzione in base al messaggio, alla schermata o al sintomo e raccogli le informazioni giuste prima di chiedere aiuto."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Ogni messaggio mostrato da ContextIndex ha una causa e una soluzione in questa documentazione. Cerca il testo esatto del messaggio con la
casella di ricerca in cima alla pagina, oppure parti da uno dei sintomi qui sotto.

## Per sintomo {#by-symptom}

| Sintomo | Pagina |
|---|---|
| ContextIndex si chiude all'avvio, la pagina non è raggiungibile, *400 Richiesta non valida*, un aggiornamento viene rifiutato | [ContextIndex non si avvia](./troubleshooting/startup-problems) |
| Password errata, account bloccato, *Accesso esterno non riuscito*, sessione disconnessa, token di configurazione | [Problemi di accesso](./troubleshooting/sign-in-problems) |
| Un test della connessione PostgreSQL non riesce (connettività, autenticazione, TLS, CREATEDB, ruolo di runtime) | [I controlli della connessione PostgreSQL non riescono](./troubleshooting/postgresql-connection) |
| Il controllo *pgvector disponibile* o *pgvector nei nuovi database* non riesce | [pgvector non è disponibile](./troubleshooting/pgvector-not-available) |
| Un'esecuzione di indicizzazione non riesce, termina con errori, rimane in coda oppure mancano file o cartelle | [Problemi di indicizzazione](./troubleshooting/indexing-problems) |
| La chat IA locale viene eseguita sulla CPU anche se è presente una GPU | [La GPU non viene utilizzata](./troubleshooting/gpu-not-used) |
| Un agente di programmazione non riesce ad avviare o a raggiungere ContextIndex, non vede progetti o riceve un errore 401 | [L'agente di programmazione non riesce a usare ContextIndex](./troubleshooting/mcp-connection) |

## Per schermata {#by-screen}

| Schermata | Dove sono spiegati i problemi |
|---|---|
| Configurazione al primo avvio | [Configurazione al primo avvio → Messaggi e soluzioni](./getting-started/first-run-setup#messages-and-solutions) |
| Accedi | [Problemi di accesso](./troubleshooting/sign-in-problems#the-messages) |
| Monitoraggio → Processi di indicizzazione | [Problemi di indicizzazione](./troubleshooting/indexing-problems) |
| IA → Modelli IA locali | [Modelli IA locali](./user-guide/local-ai-models), [La GPU non viene utilizzata](./troubleshooting/gpu-not-used) |
| Amministrazione → Connessioni ai database | [I controlli della connessione PostgreSQL non riescono](./troubleshooting/postgresql-connection) |
| Amministrazione → Database | [I controlli della connessione PostgreSQL non riescono → Amministrazione → Database](./troubleshooting/postgresql-connection#administration--database-the-management-database) |
| Amministrazione → Diagnostica → Criteri per le cartelle sorgente | [Problemi di indicizzazione → I criteri per le cartelle sorgente](./troubleshooting/indexing-problems#the-source-policy) |

## Raccogli le informazioni prima di chiedere aiuto {#collect-information-before-asking-for-help}

1. **Il messaggio esatto**, copiato come testo (non solo uno screenshot), e dove è apparso.
2. **La versione**: `contextindex version` (versione, runtime, piattaforma).
3. **L'installazione**: archivio di rilascio, Docker o compilazione dal codice sorgente; piattaforma; modalità locale o centralizzata; SQLite o PostgreSQL.
4. **Il log** relativo al momento in cui si è verificato il problema: la console, `journalctl -u contextindex` o `docker compose logs contextindex`.
5. **`contextindex info`**: versione, directory dei dati, database e modelli in formato JSON (la stringa di connessione è oscurata).
6. Per l'indicizzazione: la diagnostica dell'esecuzione (Monitoraggio → Processi di indicizzazione, seleziona l'esecuzione). Per la GPU: il motivo e il dettaglio tecnico
   del pannello GPU.

Gli amministratori possono anche scaricare un pacchetto di diagnostica da **Amministrazione → Diagnostica** (vedi
[Diagnostica](./administration/diagnostics)).

:::danger[Non condividere mai segreti]

Prima di pubblicare un log, una configurazione o un messaggio, rimuovi password, stringhe di connessione contenenti password, chiavi API (`cix_…`), token,
il token di configurazione e i nomi degli host privati. I backup e la cartella `keys` contengono segreti: non allegarli mai.

:::

## Pagine correlate {#related-pages}

- [Installazione](./installation)
- [Amministrazione e configurazione](./administration)
