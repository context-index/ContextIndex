---
title: "Backup e ripristino"
description: "Cosa includere nel backup, contextindex backup e backup verify, dump PostgreSQL, volumi Docker, backup pianificati e ripristino sulla stessa macchina o su un'altra."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

La conoscenza di ContextIndex può sempre essere ricostruita dalle sorgenti con una nuova indicizzazione. Ciò che non può essere ricostruito sono **utenti, permessi,
chiavi API, impostazioni, definizioni dei progetti, registro di audit** e le **chiavi** che crittografano le password. Eseguine il backup.

## Cosa includere nel backup {#what-to-back-up}

| Componente | Posizione | Incluso in `contextindex backup` |
|---|---|---|
| Database di gestione (utenti, permessi, progetti, impostazioni, audit, …) | SQLite `<data>/contextindex.db`, oppure un database PostgreSQL | SQLite: **sì**. PostgreSQL: **no**, usa `pg_dump` |
| Database della conoscenza dei progetti | SQLite `<data>/projects/*.db`, oppure database PostgreSQL `ci_<project>_<hash>` | SQLite: **sì**. PostgreSQL: **no** |
| Portachiavi | `<data>/keys/` | **sì**. Decrittografa `database.json`, le password dei database salvate, le chiavi di firma OAuth e i cookie di accesso. |
| Selezione del database | `<data>/database.json` (stringa di connessione crittografata) | **sì** |
| Modelli di embedding e di chat | `<data>/models`, `<data>/chat-models` | no: possono essere scaricati di nuovo |
| Allegati della chat | `<data>/chat-attachments` | no: copia tu la cartella se devi conservarli |
| Plugin, mirror Git, report | `<data>/plugins`, `git-mirrors`, `reports` | no: riproducibili |
| Dati dei plugin (orologio della licenza e altri valori dei plugin; una seconda copia si trova nel database di gestione) | `<data>/plugin-data` | no |
| Log ([archivio dei log](../administration/observability#local-log-store)) | `<data>/logs`, o la cartella scelta in Osservabilità | no: copiali tu se devi conservarli |
| Il certificato PFX del portachiavi, se ne hai configurato uno (Linux, macOS) | Nel percorso indicato da `ContextIndex:DataProtection:CertificatePath` | no: conservalo insieme ai backup |
| La tua configurazione (variabili d'ambiente, `appsettings.json`, `.env`) | Fuori dalla directory dei dati | no |

:::danger[Conserva il portachiavi insieme ai database]

Un backup senza la cartella `keys/` corrispondente non consente di decrittografare `database.json`, le password dei database salvate o le chiavi OAuth. Un backup
**con** il portachiavi è sensibile quanto la directory dei dati stessa: conservalo crittografato e con accesso limitato. I backup non vengono mai
inclusi nei pacchetti di diagnostica.

:::

## `contextindex backup` {#contextindex-backup}

```bash
contextindex backup [--output <folder>] [--management-only]
```

Crea una **copia coerente a sistema attivo**: l'host web può continuare a funzionare. I database SQLite vengono copiati con `VACUUM INTO` (una copia pulita di un
database in uso), il portachiavi e `database.json` vengono copiati e ogni file viene registrato con il relativo hash SHA-256 e la dimensione in `manifest.json`,
insieme alla versione del prodotto, alle migrazioni applicate e a note come *I database PostgreSQL NON sono inclusi*. Il backup viene
scritto come `<name>.partial` e rinominato solo dopo la verifica.

```text
$ contextindex backup
Backup created and verified: /home/me/.local/share/contextindex/backups/20261122T081500Z-manual
  14 file(s); management database included: yes; SQLite project databases: 6
The backup contains the Data Protection key ring (secrets): store it as securely as the data directory.
```

| Opzione | Effetto |
|---|---|
| `--output <folder>` | Dove viene creata la cartella del backup. Valore predefinito: `<data>/backups` (oppure `ContextIndex:Database:Migrations:BackupDirectory`). |
| `--management-only` | Solo il database di gestione, il portachiavi e `database.json`, senza i database di progetto. Con PostgreSQL: il portachiavi e `database.json`, con una nota che indica che i dati PostgreSQL non sono inclusi. |

Una cartella di backup ha questo aspetto:

```text
20261122T081500Z-manual/
├── management/contextindex.db
├── projects/<project-id>-<hash>.db   (one per SQLite project database)
├── keys/
├── database.json                      (if present)
└── manifest.json
```

I backup precedenti a un aggiornamento vengono creati automaticamente e si chiamano `<timestamp>-pre-upgrade-<version>`. I backup **non vengono mai eliminati
automaticamente**: rimuovi tu quelli vecchi da `<data>/backups` e `<data>/projects/backups`.

Esegui la CLI con la **stessa directory dei dati e lo stesso account** dell'host web (vedi [Linux](./linux#3-install-as-a-server-systemd-system-service)
e [Windows](./windows#run-as-a-windows-service)); altrimenti verrà eseguito il backup di un'altra directory dei dati, magari vuota.

### Verificare un backup {#verify-a-backup}

```bash
contextindex backup verify <backup-folder>
# Backup verified: 14 file(s), created 2026-11-22 08:15:00Z by ContextIndex <version> (manual).
```

Controlla tutti gli hash, l'integrità dei file SQLite e la cronologia delle migrazioni registrata. Verifica le copie dopo averle trasferite su
un altro supporto di archiviazione.

### Backup pianificati {#scheduled-backups}

**Linux (cron, con l'utente del servizio):**

```bash
# /etc/cron.d/contextindex-backup: every night at 02:30
30 2 * * * contextindex env ContextIndex__DataDirectory=/var/lib/contextindex /opt/contextindex/current/cli/contextindex backup --output /srv/backups/contextindex
```

**Windows (Utilità di pianificazione, con l'utente che esegue ContextIndex):**

```powershell
$cli = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\cli\contextindex.exe"
$action  = New-ScheduledTaskAction -Execute $cli -Argument 'backup --output C:\Backups\ContextIndex'
$trigger = New-ScheduledTaskTrigger -Daily -At 2:30am
Register-ScheduledTask -TaskName 'ContextIndex backup' -Action $action -Trigger $trigger
```

Elimina le vecchie cartelle di backup secondo i tuoi consueti criteri di conservazione e copiale su un'altra macchina o un altro supporto.

## PostgreSQL {#postgresql}

ContextIndex non esegue il backup dei database PostgreSQL. Esegui il backup del database di gestione **e di ogni database di progetto** con `pg_dump`, oppure
usa i backup della tua piattaforma o il ripristino a un punto nel tempo:

```bash
# the databases of this installation
psql -U contextindex -d postgres -Atc "select datname from pg_database where datname = 'contextindex' or datname like 'ci_%'"
# one dump per database (custom format)
for db in $(psql -U contextindex -d postgres -Atc "select datname from pg_database where datname = 'contextindex' or datname like 'ci_%'"); do
  pg_dump -U contextindex -Fc -f "$db.dump" "$db"
done
# and the key ring and database.json of the data directory
contextindex backup --management-only
```

I nomi dei database di progetto sono elencati anche in Amministrazione → Connessioni ai database → Database di progetto.

## Docker {#docker}

**SQLite** (`compose.release.yaml`): il backup viene scritto nel volume dei dati; copialo all'esterno:

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup
docker compose -f compose.release.yaml cp contextindex:/data/backups ./contextindex-backups
```

**Overlay PostgreSQL:** esegui il dump dei database dal container `postgres` (il superutente è `postgres` sui volumi creati con i
file attuali, `contextindex` su quelli più vecchi) ed esegui il backup del portachiavi del volume dei dati:

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F exec -T postgres pg_dump -U postgres -Fc contextindex > contextindex.dump    # and every ci_* database
docker compose $F exec contextindex contextindex backup --management-only
docker compose $F cp contextindex:/data/backups ./contextindex-backups
```

**Volumi interi** (ad esempio prima di una modifica rischiosa), con i container arrestati:

```bash
docker compose -f compose.release.yaml stop
docker run --rm -v <project>_contextindex-data:/data -v "$PWD":/backup alpine tar -czf /backup/contextindex-data.tgz -C /data .
docker compose -f compose.release.yaml start
```

`docker volume ls` mostra i nomi esatti dei volumi (Compose aggiunge come prefisso il nome del progetto, di solito il nome della cartella).

## Ripristino {#restore}

### Sulla stessa macchina (SQLite) {#on-the-same-machine-sqlite}

1. Arresta tutti i processi ContextIndex (host web, CLI, server MCP dei tuoi agenti di programmazione).
2. Verifica il backup: `contextindex backup verify <backup-folder>`.
3. Copia i file nelle posizioni originali e rimuovi i vecchi file WAL:

   ```bash
   cp <backup-folder>/management/contextindex.db <data>/contextindex.db
   rm -f <data>/contextindex.db-wal <data>/contextindex.db-shm
   cp <backup-folder>/projects/*.db <data>/projects/          # remove their -wal and -shm files in <data>/projects as well
   cp -r <backup-folder>/keys/. <data>/keys/
   cp <backup-folder>/database.json <data>/                    # if present
   ```

4. Avvia la **stessa versione** che ha creato il backup (o una più recente; una versione precedente rifiuta un database più recente).

Le modifiche apportate dopo il backup vanno perse. I progetti modificati da allora vengono aggiornati alla successiva esecuzione di indicizzazione.

### PostgreSQL {#postgresql-restore}

Arresta tutti i processi, quindi ripristina ciascun dump, ad esempio:

```bash
pg_restore -U contextindex --clean --if-exists -d contextindex contextindex.dump
pg_restore -U contextindex --clean --if-exists -d ci_orders_3f2a9c1b07 ci_orders_3f2a9c1b07.dump
```

Se un database non esiste più, crealo prima assegnandone la proprietà all'utente di provisioning:
`createdb -U contextindex ci_orders_3f2a9c1b07` (pgvector viene ereditato da `template1`). Se necessario, ripristina `keys/` e `database.json` dal
backup `--management-only`, quindi avvia ContextIndex.

### Su un'altra macchina {#restore-on-another-machine}

1. Installa la stessa versione di ContextIndex (o una più recente).
2. Ripristina la directory dei dati come descritto sopra, nella directory dei dati della nuova macchina (oppure imposta `ContextIndex__DataDirectory` sulla
   cartella ripristinata).
3. Ripristina la tua configurazione (variabili d'ambiente, `.env`) e, su Linux e macOS, il certificato PFX del portachiavi.
4. Controlla le **cartelle sorgenti**: i percorsi sono memorizzati così com'erano sulla vecchia macchina. Se ora le sorgenti si trovano altrove, modifica i
   percorsi delle cartelle nei progetti (solo gli amministratori possono farlo), quindi esegui l'indicizzazione.

:::warning[Windows: il portachiavi appartiene all'account]

Su Windows il portachiavi è protetto con DPAPI per l'account utente che esegue ContextIndex. Su un'altra macchina o con un altro
account non può essere decrittografato: tutti devono accedere di nuovo e le password dei database salvate e un eventuale `database.json` crittografato (un
database di gestione PostgreSQL scelto durante la configurazione iniziale) non possono essere letti. In questo caso, inserisci di nuovo la connessione PostgreSQL (oppure impostala tramite
configurazione) e salva di nuovo la password in Connessioni ai database. Su Linux e macOS, usa un certificato PFX
(`ContextIndex:DataProtection:CertificatePath`) per rendere il portachiavi portabile e crittografato.

:::

## Metti alla prova i tuoi backup {#test-your-backups}

Di tanto in tanto, ripristina un backup su una macchina di prova (o in una directory dei dati temporanea con `--data`) e accedi. Un backup che
non è mai stato ripristinato è una speranza, non un backup.

```bash
contextindex info --data /tmp/ci-restore-test     # after copying a backup into /tmp/ci-restore-test
```

## Pagine correlate {#related-pages}

- [Aggiornamento](./upgrading)
- [contextindex backup](../cli/backup)
- [La directory dei dati](../administration/data-directory)
- [Disinstallazione](./uninstall)
