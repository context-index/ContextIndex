---
title: "ContextIndex non si avvia"
description: "L'host web si chiude all'avvio o la pagina non è raggiungibile: porte, nomi host, aggiornamenti del database, errori di configurazione, directory dei dati e librerie di sistema mancanti."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Quando ContextIndex non si avvia, il motivo è nel **log** dell'host web: la finestra della console (avvialo da un terminale affinché la finestra
non si chiuda), il journal di systemd (`journalctl -u contextindex`), il file di log dell'agente di avvio oppure `docker compose logs contextindex`.
Un ContextIndex in esecuzione conserva il suo log anche in `<data>/logs` ([archivio locale dei log](../administration/observability#local-log-store)), ma un avvio che fallisce
presto può non lasciarvi nulla: guarda quindi prima gli output indicati sopra.

## Le prime righe di un avvio corretto {#the-first-lines-of-a-healthy-start}

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: <folder>; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
info: Microsoft.Hosting.Lifetime[0]
      Application started. Press Ctrl+C to shut down.
```

Controlla la directory dei dati e il database nella prima riga: molte segnalazioni di «dati persi» dipendono da un processo eseguito con un altro account o
un altro valore di `ContextIndex__DataDirectory`, che quindi vede un'altra installazione (vuota). `database:` indica il provider e l'origine della
scelta: `default`, `database.json` (scelto durante la configurazione iniziale) oppure `configuration`.

## Messaggi all'avvio {#messages-at-start}

| Messaggio nel log | Causa | Soluzione |
|---|---|---|
| *Impossibile associare l'indirizzo http://127.0.0.1:5184: indirizzo già in uso.* | Un altro programma, o una seconda istanza di ContextIndex, usa la porta. | Arrestalo oppure avvia ContextIndex con `--urls http://127.0.0.1:<port>` (o `ASPNETCORE_URLS`). |
| `The PostgreSQL management database needs an upgrade to this ContextIndex version (…)` | Una nuova versione usa un database PostgreSQL: l'host web non aggiorna PostgreSQL senza un backup. | [Esegui il backup e la migrazione](../installation/upgrading#postgresql-direct-installation-or-server). |
| `The management database was upgraded by a newer ContextIndex version: …` | È stata avviata una versione precedente con un database più recente. | Avvia la versione più recente oppure [ripristina la versione precedente](../installation/upgrading#rollback). |
| `The database schema needs an upgrade (…), and automatic migrations are disabled (ContextIndex:Database:Migrations:AutomaticUpgrade=Never). Run 'contextindex migrate' first.` | `AutomaticUpgrade=Never`. | `contextindex migrate`. |
| `The configured database contains tables but no ContextIndex migration history. …` | La stringa di connessione punta al database di un'altra applicazione. | Usa un database vuoto. |
| Un errore di aggiornamento che indica lo spazio mancante | Un aggiornamento di SQLite richiede un backup verificato e lo spazio libero su disco è insufficiente. | Libera spazio sull'unità che contiene la directory dei dati (o la cartella di backup), poi avvia di nuovo ContextIndex. |
| `ContextIndex:Oidc requires Authority and ClientId when enabled.` | L'accesso Single Sign-On è attivo, ma la configurazione è incompleta. | Completa `ContextIndex:Oidc` oppure disattivalo. |
| `ContextIndex:TrustedProxies: '…' is not an IP address.` / `ContextIndex:TrustedNetworks: '…' is not a CIDR network (e.g. 10.0.0.0/8).` | Una voce proxy non valida. | Correggila. |
| `Couldn't find a valid ICU package installed on the system.` | Linux senza ICU. | Installa il pacchetto ICU della distribuzione. |
| *La modalità centralizzata serve HTTP in chiaro su un indirizzo non di loopback. Usa HTTPS o un reverse proxy con terminazione TLS (e imposta ContextIndex:AllowInsecureHttp=true solo dietro un proxy di questo tipo).* (critico, l'avvio prosegue) | La modalità centralizzata è in ascolto su un indirizzo di rete tramite HTTP. | Anteponi un reverse proxy TLS; l'accesso non funziona tramite HTTP in chiaro in modalità centralizzata. |
| Un avviso che segnala che l'emittente OAuth verrebbe ricavato dall'intestazione Host della richiesta (modalità centralizzata) | Non è impostato né `PublicBaseUrl` né un valore esplicito per `AllowedHosts`. L'accesso MCP remoto (OAuth) risponde quindi con *503*. | Imposta `ContextIndex:PublicBaseUrl` (o `AllowedHosts`) e riavvia. |

Gli errori di permesso per la directory dei dati (*Accesso al percorso … negato*) indicano che l'account che esegue ContextIndex non può scrivere
nella propria directory dei dati: correggi il proprietario e i permessi oppure fai puntare `ContextIndex__DataDirectory` a una cartella di proprietà dell'account.

## È in esecuzione, ma la pagina non si apre {#it-runs-but-the-page-does-not-open}

| Sintomo | Causa | Soluzione |
|---|---|---|
| *Impossibile raggiungere il sito* da un altro computer | La modalità locale è in ascolto solo su `127.0.0.1`. | Usa il computer stesso, un tunnel SSH (`ssh -L 5184:127.0.0.1:5184 server`) oppure configura un server ([Modalità di distribuzione](../administration/deployment-modes)). |
| *400 Richiesta non valida* | La modalità locale accetta solo `localhost`, `127.0.0.1` e `[::1]` come nomi host. | Usa `http://127.0.0.1:5184` oppure imposta `AllowedHosts`. |
| Docker: la pagina non è raggiungibile | La porta è pubblicata su `127.0.0.1` dell'**host**; per scelta progettuale non è raggiungibile da un altro computer. Oppure il container non è ancora in stato integro. | `docker compose ps` (stato di integrità), `docker compose logs contextindex`. |
| La pagina si carica, ma non risponde alle interazioni dietro un proxy | Il proxy non inoltra le connessioni WebSocket. | Configura gli upgrade WebSocket (intestazioni `Upgrade` e `Connection`). Vedi [Linux](../installation/linux#a-team-server-central-mode-behind-a-reverse-proxy). |
| Ogni pagina mostra la configurazione iniziale | Non esiste alcun utente in **questa** directory dei dati e in questo database. | Controlla la prima riga del log; vedi [Problemi di accesso → La configurazione al primo avvio](./sign-in-problems#the-first-run-setup). |

`/health` risponde senza accesso ed è l'indirizzo adatto per il monitoraggio e i controlli di integrità dei container.

## Pagine correlate {#related-pages}

- [Aggiornamento](../installation/upgrading)
- [Installazione su Windows](../installation/windows), [Linux](../installation/linux), [macOS](../installation/macos), [Docker](../installation/docker)
- [La directory dei dati](../administration/data-directory)
