---
title: "Primi passi"
description: "Inizia da qui: cosa fa ContextIndex, quali requisiti deve soddisfare il tuo computer e come passare dal download alla prima ricerca e al primo agente di programmazione connesso."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Questa sezione ti accompagna da zero a un'installazione funzionante: hai indicizzato un progetto, hai eseguito una ricerca e il tuo agente di programmazione
interroga ContextIndex invece di leggere i tuoi file uno per uno.

## Il percorso {#the-path}

| Passaggio | Pagina | Tempo |
|---|---|---|
| 1. Scopri cos'è ContextIndex e cosa fa con i tuoi file | [Cos'è ContextIndex?](./getting-started/what-is-contextindex) | 3 minuti |
| 2. Verifica che il tuo computer sia adatto | [Requisiti di sistema](./getting-started/system-requirements) | 2 minuti |
| 3. Scarica, avvia, crea l'amministratore, indicizza un progetto, esegui una ricerca, connetti un agente | [Avvio rapido](./getting-started/quick-start) | Da 5 a 10 minuti più l'indicizzazione |
| 4. La pagina di configurazione in dettaglio: SQLite o PostgreSQL, il token di configurazione | [Configurazione al primo avvio](./getting-started/first-run-setup) | Quando serve |
| 5. Impara i termini usati in tutta la documentazione: progetti, cartelle sorgente, chunk, embedding, entità | [Concetti e glossario](./getting-started/concepts) | 5 minuti |

## Quale installazione scegliere? {#which-installation}

| Situazione | Installazione | Database |
|---|---|---|
| Il tuo PC Windows | [Windows](./installation/windows) | [SQLite](./installation/sqlite) (predefinito) |
| La tua workstation Linux | [Linux](./installation/linux) | SQLite |
| Un Mac con Apple Silicon | [macOS](./installation/macos) | SQLite |
| Container o una prova rapida senza installare nulla | [Docker](./installation/docker) | SQLite o PostgreSQL con l'overlay |
| Un server per un team | [Linux](./installation/linux) o [Docker](./installation/docker), modalità centralizzata | [PostgreSQL con pgvector](./installation/postgresql) |

Tutte le installazioni offrono le stesse funzionalità. Solo l'accelerazione GPU della chat IA locale dipende dalla piattaforma (Windows e Linux su
x64; vedi [Requisiti di sistema](./getting-started/system-requirements#gpu-optional)).

## Dopo l'avvio {#after-the-start}

- [La guida utente](./user-guide) spiega ogni schermata dell'interfaccia web.
- [Amministrazione e configurazione](./administration) tratta utenti, accesso, database, impostazioni e sicurezza.
- [Risoluzione dei problemi](./troubleshooting) elenca i problemi per messaggio e sintomo.
