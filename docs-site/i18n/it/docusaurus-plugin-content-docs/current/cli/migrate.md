---
title: "contextindex migrate"
description: "Visualizza e applica le migrazioni dello schema del database di gestione e dei database di progetto: stato, backup prima dell'aggiornamento, --confirm-backup per PostgreSQL e tutti i messaggi."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex migrate` è il comando con cui l'amministratore esegue esplicitamente l'aggiornamento. Porta il **database di gestione** e ogni
**database di progetto** attivo allo schema di questa versione di ContextIndex. `contextindex migrate status` mostra solo lo stato, senza modificare nulla.

```text
contextindex migrate status
contextindex migrate [--confirm-backup] [--skip-backup]
```

| Opzione | Effetto |
|---|---|
| `status` (o `--status`) | Mostra lo stato dello schema senza modificare nulla. |
| `--confirm-backup` | PostgreSQL: confermi di aver eseguito il backup del database di gestione e di ogni database di progetto PostgreSQL (`pg_dump -Fc`). Obbligatorio per aggiornare un database PostgreSQL esistente. |
| `--skip-backup` | SQLite: aggiorna il database di gestione **senza** il backup verificato prima dell'aggiornamento. Sconsigliato. |

## Chi modifica lo schema {#who-changes-the-schema}

Solo due processi possono modificare uno schema: l'**app web** (in base a `ContextIndex:Database:Migrations:AutomaticUpgrade`) e
**`contextindex migrate`**.

| Processo | Database nuovo e vuoto | Database esistente con schema precedente | Database di una versione più recente |
|---|---|---|---|
| App web, `AutomaticUpgrade=Safe` (predefinito) | creato | SQLite: aggiornato dopo un backup verificato. PostgreSQL: rifiutato con istruzioni | rifiutato |
| App web, `AutomaticUpgrade=Always` | creato | aggiornato; PostgreSQL senza backup da parte di ContextIndex (segnalato nel registro) | rifiutato |
| App web, `AutomaticUpgrade=Never` | rifiutato | rifiutato | rifiutato |
| `contextindex migrate` | creato | SQLite: aggiornato dopo un backup verificato (`--skip-backup` per saltarlo). PostgreSQL: richiede `--confirm-backup` | rifiutato |
| Altri comandi CLI | creato | rifiutato: esegui `contextindex migrate` | rifiutato |
| `contextindex mcp` | rifiutato | rifiutato | rifiutato |

Usa `migrate` quando l'app web non può aggiornare autonomamente lo schema: PostgreSQL con l'impostazione predefinita `Safe`, installazioni con
`AutomaticUpgrade=Never` e distribuzioni centralizzate in cui la migrazione viene eseguita una sola volta, come passaggio separato, prima dell'avvio dei nuovi host web.

## migrate status {#migrate-status}

```text
ContextIndex 0.9.0
Management database (Sqlite): up to date
  applied migrations: 20, latest known: 20261122170304_UsageBuckets
Project databases: 1 active, knowledge schema version of this build: 1
```

| Riga | Significato |
|---|---|
| `Management database (<provider>): …` | `up to date`, `upgrade required`, `new (not initialized)` o `NEWER than this version`. |
| `applied migrations: n, latest known: <id>` | Quante migrazioni sono presenti nel database e qual è la più recente conosciuta da questa versione. |
| `pending: …` | Migrazioni che questa versione applicherebbe. |
| `unknown (from a newer version): …` | Migrazioni applicate da una versione più recente di ContextIndex. Questa versione rifiuta il database. |
| `Project databases: n active, knowledge schema version of this build: v` | Visualizzata quando il database di gestione è aggiornato. Sotto sono elencati tutti i database di progetto la cui versione registrata dello schema della conoscenza è diversa: `<project> (<provider>): recorded schema version <v>`. |

Codice di uscita: `0`, oppure **`2`** quando il database proviene da una versione più recente, così uno script di distribuzione può interrompersi prima di avviare una vecchia
versione su un nuovo database.

## migrate {#migrate}

Cosa fa un'esecuzione:

1. **Controlla** lo schema: migrazioni applicate, in sospeso e sconosciute. Le migrazioni sconosciute interrompono l'esecuzione: il downgrade non viene mai tentato.
2. Acquisisce il **blocco dello schema**: per SQLite, un file di blocco esclusivo `<database file>.schema.lock`; per PostgreSQL, un advisory lock di sessione. Se un altro
   processo sta modificando lo schema, ne attende il completamento fino a `ContextIndex:Database:Migrations:LockTimeoutSeconds`
   (valore predefinito `120`); al termine dell'attesa, di solito lo schema è già aggiornato e non resta nulla da fare.
3. **SQLite: crea un backup verificato** del database di gestione, di `keys/` e di `database.json` in
   `<backups>/<timestamp>-pre-upgrade-<version>/`, salvo se specifichi `--skip-backup`. Senza un backup verificato, l'aggiornamento non viene eseguito (anche
   quando lo spazio su disco è insufficiente; il messaggio indica quanto spazio serve). **PostgreSQL** richiede invece `--confirm-backup`.
4. Rimuove un **blocco di migrazione EF Core residuo** lasciato da un aggiornamento interrotto (operazione sicura, perché il passaggio 2 garantisce che non sia in corso un'altra
   migrazione).
5. **Applica le migrazioni**, ciascuna nella propria transazione, e verifica il risultato.
6. **Database di progetto**: controlla ogni database di progetto attivo e aggiorna quelli con uno schema della conoscenza precedente (i file SQLite
   dopo una copia verificata in `<data>/projects/backups/`, i database PostgreSQL solo con `--confirm-backup`). Ogni aggiornamento viene eseguito in un'unica
   transazione protetta da un blocco.

Output:

```text
Verified backup: /srv/contextindex/backups/20261122T211956Z-pre-upgrade-0.9.0
Applied 2 migration(s): 20261122005153_SearchQualityDays, 20261122170304_UsageBuckets
All project databases are at knowledge schema version 4.
```

oppure, quando non ci sono migrazioni in sospeso, <span class="ci-msg">The management database is up to date.</span> Gli avvisi vengono scritti su stderr come
`warning: …`, ad esempio <span class="ci-msg">warning: The pre-upgrade backup was skipped (--skip-backup).</span>,
<span class="ci-msg">warning: ContextIndex did not back up the PostgreSQL database before upgrading it (backup confirmed by the
operator).</span> e <span class="ci-msg">warning: Removed a stale EF Core migration lock left behind by an interrupted
upgrade.</span>

Codici di uscita: `0` quando tutto è aggiornato; `1` quando non è stato possibile controllare o aggiornare un database di progetto; `2` quando il database
di gestione è stato rifiutato o non è stato possibile aggiornarlo.

## Messaggi {#messages}

| Messaggio | Causa | Soluzione |
|---|---|---|
| <span class="ci-msg">error: Pending migrations: &lt;list&gt;. ContextIndex cannot back up PostgreSQL databases. Back up the management database and the project databases (pg_dump -Fc), then repeat with --confirm-backup.</span> | Aggiornamento di PostgreSQL senza `--confirm-backup`. | Esegui il backup di ogni database, poi esegui `contextindex migrate --confirm-backup`. |
| <span class="ci-msg">error: The management database was upgraded by a newer ContextIndex version: it contains migrations this version (&lt;version&gt;) does not know (&lt;list&gt;). Downgrading is not supported. Install the newer version again, or restore the backup made before the upgrade (see docs/UPGRADING.md, 'Rollback').</span> | Una versione precedente viene eseguita su un database già migrato. | Usa la versione più recente oppure ripristina il backup precedente all'aggiornamento ([Backup e ripristino](../installation/backup-and-restore.md)). |
| <span class="ci-msg">error: The configured database contains tables but no ContextIndex migration history. Use an empty database or the database of a ContextIndex installation.</span> | La connessione punta al database di un'altra applicazione. | Controlla `ContextIndex__Database__ConnectionString`. |
| <span class="ci-msg">error: Not enough free disk space for the backup in &lt;dir&gt;: &lt;n&gt; MB needed, &lt;m&gt; MB available. Free space or set ContextIndex:Database:Migrations:BackupDirectory.</span> | Lo spazio non basta per il backup di SQLite. | Libera spazio oppure imposta `ContextIndex__Database__Migrations__BackupDirectory` su una cartella in un altro disco. |
| <span class="ci-msg">error: project '&lt;id&gt;' (&lt;provider&gt;): &lt;reason&gt;</span> e <span class="ci-msg">&lt;n&gt; project database(s) could not be checked or upgraded; the projects stay unavailable until this is fixed.</span> | Un database di progetto è irraggiungibile, proviene da una versione più recente, è danneggiato oppure usa PostgreSQL senza `--confirm-backup`. | Risolvi la causa (connessione, conferma del backup) ed esegui di nuovo `migrate`. Gli altri progetti funzionano. |

## Procedure tipiche {#typical-procedures}

**SQLite, installazione diretta.** L'app web esegue l'aggiornamento autonomamente all'avvio. Per eseguirlo in anticipo, arresta l'app web, poi:

```bash
contextindex migrate status
contextindex migrate
```

**PostgreSQL.** Arresta tutti i processi ContextIndex, esegui il backup del database di gestione e di ogni database di progetto, poi esegui migrate della nuova
versione:

```bash
pg_dump -Fc -f contextindex.dump contextindex
pg_dump -Fc -f ci_orders_3f2a9c1b07.dump ci_orders_3f2a9c1b07      # every project database
contextindex backup --management-only                               # keys/ and database.json
contextindex migrate --confirm-backup
```

**Docker con PostgreSQL** (la CLI dell'immagine, usando la nuova immagine):

```bash
docker compose -f compose.release.yaml -f compose.release.postgres.yaml run --rm --entrypoint contextindex contextindex migrate --confirm-backup
```

**Distribuzioni centralizzate**: esegui `contextindex migrate --confirm-backup` una sola volta, come passaggio separato (un processo Kubernetes, un passaggio di distribuzione
con la nuova immagine), e imposta `ContextIndex__Database__Migrations__AutomaticUpgrade=Never` sugli host web, in modo che nessuna istanza
modifichi lo schema durante un aggiornamento progressivo.

Le procedure complete, il rollback e le regole per gli aggiornamenti interrotti sono nella pagina [Aggiornamento](../installation/upgrading.md).

:::warning[Il rollback non annulla le migrazioni]

Una versione precedente rifiuta un database già migrato. Per tornare indietro, devi ripristinare il backup eseguito prima dell'aggiornamento e poi avviare la vecchia
versione.

:::

## Pagine correlate {#related-pages}

- [Aggiornamento](../installation/upgrading.md) e [Backup e ripristino](../installation/backup-and-restore.md).
- [contextindex backup](./backup.md).
- [Migrazioni del database](../developer-guide/database-migrations.md): aggiungere una migrazione (per chi contribuisce al progetto).
- [Riferimento CLI](./index.md#schema-rules): le regole dello schema per gli altri comandi.
