---
title: Amministrazione e configurazione
description: Chi amministra ContextIndex, cosa si imposta nell'applicazione e cosa nella configurazione, e tutte le pagine di amministrazione.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Questa sezione è rivolta a chi gestisce ContextIndex: su un portatile è l'utente stesso, su un server di team sono gli amministratori.

## Chi può amministrare {#who-may-administer}

Solo gli utenti con il ruolo **Amministratore** vedono le pagine di questa sezione e le pagine amministrative della guida utente (le
dashboard, i modelli, i plugin, i client OAuth). Il primo amministratore viene creato durante la
[configurazione al primo avvio](./getting-started/first-run-setup); gli altri amministratori vengono nominati in [Utenti e accessi](./administration/users-and-access) o tramite
un gruppo del provider di identità ([Single sign-on](./administration/single-sign-on)). Le pagine di amministrazione richiedono una sessione autenticata nel browser. Tramite
l'API HTTP può amministrare solo una chiave API con l'ambito `admin` il cui proprietario è un amministratore ([ambiti delle chiavi](./http-api/authentication#key-scopes));
le altre chiavi API e i token OAuth non possono mai.

## Nell'applicazione o nella configurazione? {#application-or-configuration}

| | Impostato nell'applicazione | Impostato nella configurazione |
|---|---|---|
| Dove | Nelle pagine di questa sezione, con salvataggio nel database di gestione | `appsettings.json`, variabili d'ambiente `ContextIndex__…`, riga di comando |
| Chi | Gli amministratori, mentre ContextIndex è in esecuzione; le modifiche vengono registrate nel registro di audit | Chi gestisce il sistema, prima dell'avvio del server |
| Cosa | Impostazioni predefinite di indicizzazione e ricerca, conservazione, utenti e permessi, canali di notifica, soglie di monitoraggio, connessioni ai database, approvazioni dei plugin, controllo degli aggiornamenti, interruttore delle statistiche di utilizzo, chat IA | Modalità di distribuzione, directory dei dati, database, indirizzo pubblico, proxy, single sign-on, cosa può essere scaricato o esposto, limiti di frequenza |
| Riferimento | La pagina di ciascuna schermata | [Riferimento della configurazione](./administration/configuration-reference) |

Quando un'impostazione è presente in entrambi, la configurazione definisce i vincoli e l'applicazione consente di scegliere entro quei limiti: `ContextIndex:Chat:Allowed=false` disabilita
l'interruttore della chat, `ContextIndex:Updates:Allowed=false` il controllo degli aggiornamenti, un valore configurato per `ContextIndex:Database:Provider` la scelta del database
nella pagina [Database](./administration/database).

## Le pagine {#the-pages}

{/* ContextIndex Cloud (administration/contextindex-cloud) is not listed here on purpose; see docs-site/sidebars.ts. */}

| Pagina | A cosa serve |
|---|---|
| [Modalità locale e centralizzata](./administration/deployment-modes) | Un singolo computer o un server di team. |
| [Esecuzione come servizio](./administration/running-as-a-service) | Avviare ContextIndex insieme al computer (servizio Windows, systemd, launchd). |
| [Utenti e accessi](./administration/users-and-access) | Account, ruoli e permessi sui progetti. |
| [Metodi di accesso](./administration/sign-in-methods) | Secondi fattori, passkey, link di accesso e SMS, e chi deve usarli. |
| [Recupero della password](./administration/password-recovery) | Codici di recupero, link di reimpostazione via e-mail e reimpostazioni da parte di un amministratore. |
| [Single sign-on](./administration/single-sign-on) | Accesso con il provider di identità aziendale (OpenID Connect). |
| [Client OAuth](./administration/oauth-clients) | Client MCP che accedono tramite OAuth. |
| [Sicurezza e audit](./administration/security-and-audit) | Il registro di audit. |
| [Diagnostica](./administration/diagnostics) | Stato di integrità, configurazione e pacchetto di diagnostica. |
| [Impostazioni di monitoraggio](./administration/monitoring) | Raccolta, conservazione, soglie di avviso e budget del monitoraggio. |
| [Osservabilità](./administration/observability) | Metriche, tracce e log per OpenTelemetry e Prometheus. |
| [Log](./administration/logs) | Il log del server: filtri, voci, esportazione ed eliminazione. |
| [Notifiche](./administration/notifications) | Canali e-mail, Telegram e webhook e gli eventi che trasmettono. |
| [Database](./administration/database) | Il database di gestione. |
| [Connessioni ai database](./administration/database-connections) | Il server PostgreSQL per i database dei progetti. |
| [Ricerca vettoriale](./administration/vector-search) | La ricerca vettoriale integrata e come scegliere il motore per progetto. |
| [Impostazioni](./administration/settings) | Impostazioni predefinite per indicizzazione, ricerca, tipi di file, allegati, grafi e conservazione. |
| [Prestazioni dell'indicizzazione](./administration/indexing-performance) | Worker, batch e scheduler di embedding delle esecuzioni di indicizzazione. |
| [Limiti delle risorse](./administration/resource-limits) | Quanto del processore, delle GPU e delle NPU ContextIndex può usare. |
| [Plugin](./administration/plugins) | Plugin approvati, editori, pacchetti, punti di estensione e accelerazione GPU. |
| [Sezione Plugin](./plugins) | I plugin di ContextIndex, una pagina ciascuno: pacchetti di accelerazione e Dark Mode. |
| [Aggiornamenti](./administration/updates) | Il controllo facoltativo degli aggiornamenti. |
| [Statistiche d'uso anonime](./administration/usage-statistics) | Cosa viene inviato, l'anteprima e l'interruttore. |
| [Riferimento della configurazione](./administration/configuration-reference) | Tutte le chiavi di configurazione. |
| [La directory dei dati](./administration/data-directory) | Dove risiedono i dati, il portachiavi, i backup. |
| [Rafforzamento della sicurezza](./administration/security-hardening) | La lista di controllo per un server di team. |
