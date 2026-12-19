---
title: "Installazione"
description: "Scegli come installare ContextIndex: archivio di rilascio per piattaforma, Docker, SQLite o PostgreSQL; cosa viene installato e dove."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex si installa con un pacchetto di installazione nativo (Windows, macOS, Debian, Ubuntu, Fedora, RHEL), estraendo un archivio o
avviando un container. L'archivio non richiede un programma di installazione, voci di registro né modifiche a livello di sistema: il programma è una cartella e
tutto ciò che salva si trova nella sua **directory dei dati**.

## Scegli la tua installazione {#choose-your-installation}

| Situazione | Installazione | Database | Modalità |
|---|---|---|---|
| Il tuo PC Windows | [Windows](./installation/windows) | [SQLite](./installation/sqlite) | Locale |
| La tua workstation Linux | [Linux](./installation/linux) | SQLite | Locale |
| Un Mac con Apple Silicon | [macOS](./installation/macos) | SQLite | Locale |
| Una prova rapida, oppure usi abitualmente i container | [Docker](./installation/docker) | SQLite | Locale |
| Un server per un team | [Linux](./installation/linux) con un servizio systemd, oppure [Docker](./installation/docker) con l'overlay PostgreSQL | [PostgreSQL con pgvector](./installation/postgresql) | [Centrale](./administration/deployment-modes) |

Tutte le installazioni offrono le stesse funzionalità. L'accelerazione GPU della chat IA locale è disponibile solo negli archivi di rilascio per
Windows x64 e Linux x64 (vedi [Requisiti di sistema](./getting-started/system-requirements#gpu-optional)); su Windows ARM64 viene eseguita
sulla CPU. I Mac Intel ricevono solo l'[agente client](./installation/client-agent), non il server
([Windows ARM64 e Mac Intel](./getting-started/system-requirements#windows-arm64-and-intel-macs)).

## Cosa viene installato e dove {#what-is-installed-where}

| Componente | Posizione | Sostituito durante un aggiornamento |
|---|---|---|
| Il programma: `web/` (host web) e `cli/` (strumento da riga di comando e server MCP locale) | La cartella in cui estrai l'archivio, oppure l'immagine del container | sì: una nuova cartella per ogni versione |
| I dati: database, portachiavi, modelli, mirror Git, plugin, backup | La [directory dei dati](./administration/data-directory) | no: vengono mantenuti e aggiornati sul posto |
| I database PostgreSQL (solo con PostgreSQL) | Il tuo server PostgreSQL | no: vengono aggiornati con `contextindex migrate --confirm-backup` |

La directory dei dati predefinita:

| Piattaforma | Directory dei dati |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex`, altrimenti `~/.local/share/contextindex` |
| Docker | `/data` nel container (il volume `contextindex-data`) |

La posizione predefinita dipende dall'**account utente** che esegue ContextIndex. Per usare un'altra cartella, imposta la variabile d'ambiente
`ContextIndex__DataDirectory` (o `CONTEXTINDEX_DATA`) per l'host web **e** per la CLI e il server MCP, oppure passa `--data <folder>`
alla CLI.

## Pacchetti di installazione {#installer-packages}

Per **una macchina su cui ContextIndex è sempre in esecuzione**, il pacchetto di installazione è il modo più semplice: installa il programma, aggiunge
il comando `contextindex` al `PATH` e registra e avvia il servizio (`contextindex service install`). Ogni versione contiene questi
pacchetti accanto agli archivi:

| File | Per | Si installa in |
|---|---|---|
| `contextindex-<version>-win-x64.msi`, `contextindex-<version>-win-arm64.msi` | Windows x64, Windows ARM64 | `C:\Program Files\ContextIndex` |
| `contextindex-<version>-osx-arm64.pkg` | macOS su Apple Silicon | `/usr/local/contextindex` |
| `contextindex-<version>-linux-x64.deb`, `contextindex-<version>-linux-arm64.deb` | Debian e Ubuntu | `/opt/contextindex` |
| `contextindex-<version>-linux-x64.rpm`, `contextindex-<version>-linux-arm64.rpm` | Fedora, RHEL e distribuzioni compatibili | `/opt/contextindex` |

Tutti i pacchetti sono elencati in `SHA256SUMS.txt` ([Verificare un download](./installation/verify-download)). I comandi e ciò che fa ogni pacchetto
sono nelle pagine delle singole piattaforme: [Windows](./installation/windows#installer-package), [macOS](./installation/macos#installer-package),
[Linux](./installation/linux#installer-package). Il servizio ha una **propria directory dei dati**, non quella del tuo account utente, e
la rimozione di un pacchetto non la elimina mai. Per l'uso personale con il tuo account, dove ContextIndex mantiene la tua directory dei dati (e, su
Windows, la GPU), l'archivio resta la scelta migliore. Le installazioni da pacchetto si aggiornano con il gestore di pacchetti o con un
programma di installazione più recente ([Aggiornamento](./installation/upgrading#installer-packages)); l'aggiornamento integrato nell'applicazione non le sostituisce.

## L'archivio di rilascio {#the-release-archive}

Ogni rilascio include questi file:

| File | Contenuto |
|---|---|
| `contextindex-<version>-win-x64.zip` | Windows x64 |
| `contextindex-<version>-win-arm64.zip` | Windows ARM64 |
| `contextindex-<version>-linux-x64.tar.gz` | Linux x64 (glibc) |
| `contextindex-<version>-linux-arm64.tar.gz` | Linux ARM64 |
| `contextindex-<version>-osx-arm64.tar.gz` | macOS su Apple Silicon |
| `contextindex-<version>-docker.zip` | I [file di avvio](./installation/docker#start-file) e i file Compose per Docker con PostgreSQL |
| `SHA256SUMS.txt` | Il checksum SHA-256 di ogni file del rilascio |
| `SHA256SUMS.txt.sigstore.json` | La firma Sigstore senza chiave di `SHA256SUMS.txt` |
| `*.spdx.json` | Distinte dei componenti software (SPDX 2.3) |
| `ContextIndex.Cli.<version>.nupkg`, `ContextIndex.Cli.<rid>.<version>.nupkg` | La CLI come strumento .NET: un pacchetto di riferimento più un pacchetto per ogni piattaforma (`win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-arm64`). Facoltativo, per le macchine con l'SDK .NET 11; vedi [Riferimento della CLI](../cli/index.md#net-tool) |

Un archivio contiene una cartella:

```text
contextindex-<version>-<platform>/
├── web/                    the web host: ContextIndex.Web(.exe), appsettings.json, the native libraries
├── cli/                    the CLI and local MCP server: contextindex(.exe)
├── LICENSE.md
├── THIRD-PARTY-NOTICES.md
├── README.md
├── CHANGELOG.md
└── VERSION
```

Gli archivi sono **autonomi** (includono il runtime .NET 11; non occorre installare altro) e **non sono distribuiti come file unico**: le
librerie native e i plugin vengono caricati dalla cartella, quindi mantienine insieme tutti i contenuti.

### Verificare il download {#verify-the-download}

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
```

`SHA256SUMS.txt` viene firmato senza chiave con Sigstore dalla pipeline di rilascio e ogni file dispone di un'attestazione di provenienza della build.
[Verificare un download](./installation/verify-download) contiene i comandi per Windows, macOS e Linux, la verifica della firma con cosign, lo
strumento .NET e l'immagine Docker:

```bash
gh attestation verify contextindex-<version>-linux-x64.tar.gz --repo context-index/ContextIndex
```

:::note[Firma del codice]

I binari macOS hanno una firma ad hoc e non sono autenticati tramite notarizzazione: macOS li blocca finché non rimuovi l'attributo di quarantena (vedi
[macOS](./installation/macos#gatekeeper-and-quarantine)). I binari Windows non hanno una firma Authenticode: Windows SmartScreen potrebbe mostrare un avviso quando li
avvii per la prima volta (vedi [Windows](./installation/windows#smartscreen)). Entrambi gli avvisi sono spiegati in
[Verificare un download](./installation/verify-download#windows-smartscreen).

:::

## I passaggi comuni a tutte le installazioni {#the-steps-of-every-installation}

1. Installa il programma (estrai l'archivio oppure scarica l'immagine).
2. Avvia l'host web e apri `http://127.0.0.1:5184`.
3. Completa la [configurazione iniziale](./getting-started/first-run-setup): scegli il database e crea l'amministratore.
4. Facoltativo: scarica il modello di embedding (IA → Modelli ed embedding) per la ricerca semantica.
5. Aggiungi progetti, indicizzali e collega i tuoi agenti di programmazione ([Avvio rapido](./getting-started/quick-start)).
6. Per un utilizzo continuativo: esegui ContextIndex [come servizio](./administration/running-as-a-service) (`contextindex service install` su
   Windows e Linux) oppure all'accesso e pianifica i [backup](./installation/backup-and-restore).

## Pagine di questa sezione {#pages-of-this-section}

- [Windows](./installation/windows), [Linux](./installation/linux), [macOS](./installation/macos): l'archivio di rilascio, l'avvio, l'esecuzione in background, il firewall,
  i driver GPU.
- [Docker e Docker Compose](./installation/docker): l'immagine, i file Compose, le variabili `.env`, l'overlay PostgreSQL.
- [Verificare un download](./installation/verify-download): checksum, firma senza chiave, provenienza della build, SmartScreen e Gatekeeper.
- [SQLite](./installation/sqlite) e [PostgreSQL con pgvector](./installation/postgresql): i database.
- [Aggiornamento](./installation/upgrading), [Backup e ripristino](./installation/backup-and-restore), [Disinstallazione](./installation/uninstall).
