---
title: "Disinstallazione"
description: "Rimuovi ContextIndex: arrestalo, rimuovi il programma e decidi cosa fare della directory dei dati, dei modelli, dei backup, dei database PostgreSQL e dei volumi Docker."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

La disinstallazione di ContextIndex comprende due parti indipendenti: la rimozione del **programma** (una cartella o un contenitore) e, se vuoi, la rimozione dei
**dati** (la directory dei dati, i database PostgreSQL, i volumi Docker). Puoi rimuovere il programma in qualsiasi momento senza perdere dati: una
successiva installazione con la stessa directory dei dati riprende da dove ti eri fermato. **Le tue cartelle sorgente non vengono mai modificate**: ContextIndex
si limita a leggerle.

:::tip[Prima fai un backup se pensi di tornare a usarlo]

`contextindex backup` salva gli utenti, le impostazioni, i progetti e il portachiavi. Vedi [Backup e ripristino](./backup-and-restore).

:::

## 1. Arresta ContextIndex {#1-stop-contextindex}

| Installazione | Arresto e rimozione dell'avvio automatico |
|---|---|
| Avvio manuale | Chiudi la finestra della console o premi <kbd>Ctrl</kbd>+<kbd>C</kbd>. |
| Attività pianificata di Windows | `Stop-ScheduledTask ContextIndex; Unregister-ScheduledTask ContextIndex -Confirm:$false` (e `'ContextIndex backup'` se l'hai creata) |
| Servizio Windows | `contextindex service uninstall` in un terminale con privilegi elevati (arresta e rimuove il servizio; la directory dei dati `C:\ProgramData\ContextIndex` viene mantenuta). Per un servizio configurato con un wrapper: rimuovilo con gli strumenti del wrapper. |
| Servizio utente Linux | `systemctl --user disable --now contextindex; rm ~/.config/systemd/user/contextindex.service` |
| Servizio di sistema Linux | `sudo contextindex service uninstall`, oppure manualmente `sudo systemctl disable --now contextindex; sudo rm /etc/systemd/system/contextindex.service; sudo systemctl daemon-reload`. L'utente del servizio `contextindex` e `/var/lib/contextindex` vengono mantenuti: esegui `sudo userdel contextindex` ed elimina la directory dei dati come descritto di seguito. |
| Agente di avvio macOS | `launchctl bootout gui/$(id -u)/org.contextindex.web; rm ~/Library/LaunchAgents/org.contextindex.web.plist` |
| Daemon launchd macOS | `sudo contextindex service uninstall`, oppure manualmente `sudo launchctl bootout system/local.contextindex; sudo rm /Library/LaunchDaemons/local.contextindex.plist`. L'utente del servizio `_contextindex`, `/Library/Application Support/ContextIndex` e `/Library/Logs/ContextIndex` vengono mantenuti: esegui `sudo dscl . -delete /Users/_contextindex; sudo dscl . -delete /Groups/_contextindex` ed elimina la directory dei dati come descritto di seguito. |
| Docker | `docker compose -f compose.release.yaml down` (aggiungi il file overlay PostgreSQL se lo usi) |

Rimuovi ContextIndex anche dalla configurazione MCP dei tuoi agenti di programmazione (per Claude Code: `claude mcp remove contextindex`), altrimenti
tenteranno di avviare `contextindex mcp`.

## 2. Rimuovi il programma {#2-remove-the-program}

Elimina la cartella in cui hai estratto l'archivio (tutte le versioni):

| Piattaforma | Cartella tipica |
|---|---|
| Windows | `%LOCALAPPDATA%\Programs\ContextIndex\` |
| Linux | `~/.local/opt/contextindex-<version>-<platform>/`, oppure `/opt/contextindex/` per un server |
| macOS | `~/Applications/ContextIndex/` |

Poi rimuovi ciò che hai aggiunto per il programma: la voce della cartella `cli` in `PATH` (Windows: *Modifica le variabili di ambiente per l'account*), il
collegamento simbolico `~/.local/bin/contextindex`, le variabili d'ambiente `ContextIndex__*`, `/etc/contextindex/` e l'utente del servizio
(`sudo userdel contextindex`) su un server.

ContextIndex non scrive voci nel registro, non installa driver e non aggiunge autonomamente servizi di sistema. Per Docker, rimuovi l'immagine con
`docker image rm ghcr.io/context-index/contextindex:<version>`.

## 3. Rimuovi i dati (facoltativo) {#3-remove-the-data-optional}

:::danger[Questa operazione è irreversibile]

La rimozione della directory dei dati elimina tutti gli utenti, le chiavi API, le impostazioni, i progetti, gli indici, i modelli scaricati e i **backup** archiviati al suo
interno, oltre al portachiavi che li decrittografa. I backup archiviati altrove non possono essere decrittografati senza una copia di quel portachiavi.

:::

### La directory dei dati {#the-data-directory}

| Piattaforma | Directory dei dati predefinita |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex` oppure `~/.local/share/contextindex` (`/var/lib/contextindex` per la struttura di installazione server) |
| Altro percorso | Il percorso indicato da `ContextIndex__DataDirectory` o `CONTEXTINDEX_DATA` |

`contextindex info` mostra la directory dei dati prima che tu rimuova il programma. Ecco cosa contiene:

| Cartella o file | Contenuto | Dimensioni |
|---|---|---|
| `contextindex.db` (+ `-wal`, `-shm`) | Database di gestione (SQLite) | da piccole a medie |
| `projects/` | Database di progetto SQLite e relative copie precedenti all'aggiornamento | la parte più grande: fino a diversi GB per un progetto di grandi dimensioni |
| `models/`, `chat-models/` | Modelli di embedding (da 135 MB a 2,4 GB ciascuno) e modelli di chat (da 0,5 a 4,7 GB ciascuno) | grandi |
| `backups/` | Backup creati da `contextindex backup` e prima degli aggiornamenti | una copia dei database per ciascun backup |
| `keys/`, `database.json` | Portachiavi e selezione del database | minime |
| `logs/` | L'[archivio dei log](../administration/observability#local-log-store): log dell'applicazione e di sicurezza | cresce se non si impostano limiti |
| `git-mirrors/`, `plugins/`, `plugin-data/`, `plugin-native/`, `reports/`, `updates/`, `certificates/`, `locks/` | Mirror dei repository remoti, plugin, report, archivi di aggiornamento scaricati, certificati, file di blocco | variabili |

Alcuni percorsi possono essere configurati al di fuori della directory dei dati; controlla nella tua configurazione `ContextIndex:Chat:ModelsDirectory`,
`ContextIndex:Storage:SqliteDirectory`, `ContextIndex:Database:Migrations:BackupDirectory`, `ContextIndex:Updates:DownloadDirectory` e
`ContextIndex:Plugins:Directory`.

```powershell
# Windows
Remove-Item -Recurse -Force "$env:LOCALAPPDATA\ContextIndex"
```

```bash
# Linux (personal installation) / macOS
rm -rf ~/.local/share/contextindex
rm -rf ~/Library/Application\ Support/ContextIndex
```

**Solo i modelli:** per liberare spazio mantenendo tutto il resto, elimina i modelli in IA → Modelli ed embedding e IA → Modelli IA locali
(o con `contextindex models delete <model>`); puoi scaricarli di nuovo.

### Database PostgreSQL {#postgresql-databases}

Con PostgreSQL, i dati si trovano sul server, non nella directory dei dati. Elenca i database di questa installazione:

```sql
SELECT datname FROM pg_database WHERE datname = 'contextindex' OR datname LIKE 'ci\_%';
```

`contextindex` è il nome predefinito del database di gestione (il tuo potrebbe essere diverso); `ci_<project>_<hash>` sono i database dei progetti,
compresi quelli dei progetti eliminati, che ContextIndex mantiene finché un amministratore non li rimuove. Eliminali come superutente o
come proprietario, insieme ai ruoli se nessun altro li usa:

```sql
DROP DATABASE "ci_orders_3f2a9c1b07";     -- once per project database
DROP DATABASE contextindex;
DROP ROLE contextindex_runtime;           -- if you created a runtime role
DROP ROLE contextindex;
```

Verifica prima che i database `ci_` appartengano a questa installazione: più installazioni possono condividere lo stesso server.

### Volumi Docker {#docker-volumes}

```bash
docker compose -f compose.release.yaml down --volumes                                         # SQLite: data and models
docker compose -f compose.release.yaml -f compose.release.postgres.yaml down --volumes        # also the PostgreSQL volume
```

`--volumes` rimuove i volumi con nome del progetto Compose (`contextindex-data`, `contextindex-models`, `contextindex-postgres`).
Senza questa opzione, `down` li mantiene e un successivo `up` riprende con gli stessi dati.

## Altre tracce {#other-traces}

| Elemento | Dove | Rimozione |
|---|---|---|
| Cookie e impostazioni salvate dal browser per `127.0.0.1:5184` | Il tuo browser | Elimina i dati del sito nel browser, se vuoi. |
| Configurazione del client MCP | `.mcp.json`, `.vscode/mcp.json`, `.cursor/mcp.json`, `claude_desktop_config.json`, impostazioni di Claude Code | Rimuovi la voce `contextindex`. |
| Chiavi API e token OAuth forniti agli agenti su altre macchine | La loro configurazione | Rimuovili; senza il server non funzionano comunque più. |
| Log | `<data>/logs/` (rimosso con la directory dei dati, a meno che sia stata scelta un'altra cartella), la console, il journal di systemd, `~/Library/Logs/ContextIndex.log` (se l'hai configurato), il log di Docker | Elimina il file di log se ne hai creato uno. |

## Pagine correlate {#related-pages}

- [Backup e ripristino](./backup-and-restore)
- [La directory dei dati](../administration/data-directory)
