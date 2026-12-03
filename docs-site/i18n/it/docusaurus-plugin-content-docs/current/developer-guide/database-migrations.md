---
title: "Migrazioni del database"
description: "I due schemi (gestione e conoscenza), le migrazioni EF Core per SQLite e PostgreSQL, la cronologia delle migrazioni registrata, i passaggi dello schema della conoscenza, chi applica le migrazioni e le regole per modificare uno schema."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

ContextIndex ha **due schemi**, entrambi disponibili per **due provider** (SQLite e PostgreSQL). Questa pagina è rivolta a chi contribuisce modificando
uno dei due. Le istruzioni per applicare un aggiornamento sono in [Aggiornamento](../installation/upgrading.md) e [`contextindex migrate`](../cli/migrate.md).

| Schema | Dove | Versionamento | Codice |
|---|---|---|---|
| **Schema di gestione** | Il database di gestione (utenti, progetti, esecuzioni, impostazioni, OAuth, audit, …) | Migrazioni EF Core, un insieme per provider | `src/ContextIndex.Infrastructure/Persistence` (`ContextIndexDbContext`), `src/ContextIndex.Infrastructure.Sqlite/Migrations`, `src/ContextIndex.Infrastructure.PostgreSql/Migrations` |
| **Schema della conoscenza** | Ogni database di progetto e le tabelle `kn_*` condivise del database di gestione | `kn_meta.schema_version` e passaggi di aggiornamento | `SqliteKnowledgeSchema`, `PostgresKnowledgeSchema`, i rispettivi `…KnowledgeSchemaManager`, `KnowledgeSchemaVersion` (`src/ContextIndex.Infrastructure/Storage/ProjectStorageProvisioner.cs`) |

La versione corrente dello schema della conoscenza è la 5. Questa versione aggiunge alle relazioni un identificativo facoltativo del progetto di destinazione in entrambi i provider. Le relazioni esistenti conservano le proprie regole di risoluzione.search_vector`); i database SQLite registrano solo la nuova versione, senza backup, perché non cambia nient'altro. Quello dalla 2 alla 3 aggiunge per entrambi i provider due indici di copertura per le statistiche dei progetti. Un passaggio che aggiunge solo indici dichiara `RequiresBackup: false`: SQLite non crea una copia di backup e PostgreSQL non richiede un backup confermato. Il passaggio dalla 3 alla 4 aggiunge indici per le ricerche nei progetti di grandi dimensioni: l'indice ordinato dei nomi delle entità per entrambi i provider, l'indice degli hash dei chunk di SQLite per le ricerche semantiche filtrate e, dove è possibile creare l'estensione `pg_trgm`, l'indice dei trigrammi dei nomi delle entità di PostgreSQL (senza di essa il passaggio riesce comunque). Il meccanismo viene verificato dai test con un passaggio di prova
(`KnowledgeSchemaUpgradeTests`).

## Chi applica le migrazioni {#who-applies-migrations}

`SchemaMigrator` (`src/ContextIndex.Infrastructure/Persistence/SchemaMigrator.cs`) è responsabile dello schema di gestione. Solo due componenti
possono modificare uno schema:

| Processo | Database nuovo e vuoto | Schema precedente | Schema di una versione **più recente** |
|---|---|---|---|
| Host web (`AutomaticUpgrade=Safe`, il valore predefinito) | creato | SQLite: aggiornato dopo un backup verificato; PostgreSQL: rifiutato con istruzioni | rifiutato |
| Host web (`AutomaticUpgrade=Always`) | creato | aggiornato (PostgreSQL senza un backup di ContextIndex, con registrazione nel log) | rifiutato |
| Host web (`AutomaticUpgrade=Never`) | rifiutato | rifiutato | rifiutato |
| `contextindex migrate` | creato | SQLite: dopo un backup verificato (`--skip-backup` lo disabilita); PostgreSQL: richiede `--confirm-backup` | rifiutato |
| Altri comandi CLI | creato | rifiutato («esegui `contextindex migrate`») | rifiutato |
| `contextindex mcp` (stdio) | rifiutato | rifiutato | rifiutato |

Come avviene un aggiornamento:

1. Viene letto lo stato dello schema: migrazioni applicate, in attesa e **sconosciute**. Le migrazioni sconosciute (scritte da una versione più recente di ContextIndex) bloccano
   ogni processo con un messaggio che indica come procedere; non viene mai tentato un downgrade.
2. Viene acquisito un lock tra processi: su SQLite un file di lock esclusivo `<database file>.schema.lock`, su PostgreSQL un advisory lock di sessione.
   Gli altri processi attendono (`LockTimeoutSeconds`, valore predefinito 120) e poi trovano lo schema aggiornato. Il sistema operativo o il server
   rilascia il lock quando un processo termina in modo anomalo.
3. SQLite: viene scritta una copia coerente con `VACUUM INTO`, insieme a `keys/` e `database.json`, in
   `<backups>/<timestamp>-pre-upgrade-<version>/` (inizialmente come `.partial`, rinominata dopo la verifica con `PRAGMA integrity_check` e il
   confronto della cronologia delle migrazioni). **Senza un backup verificato, l'aggiornamento non viene eseguito.**
4. Viene rimosso un eventuale lock di migrazione EF Core lasciato da una migrazione terminata forzatamente (`__EFMigrationsLock`); l'operazione è sicura perché il passaggio 2 garantisce che
   non siano in corso altre migrazioni.
5. Vengono applicate le migrazioni EF Core, ciascuna nella propria transazione, e viene verificato il risultato.

I database della conoscenza seguono le stesse regole all'apertura: un valore di `kn_meta.schema_version` più recente o non valido rende indisponibile solo quel progetto
(le ricerche lo elencano in `failedProjects`; il database non viene mai modificato). Una versione precedente viene aggiornata solo dall'host web o da
`contextindex migrate`: i file SQLite dopo una copia verificata con `VACUUM INTO` in `<data>/projects/backups/`, i database PostgreSQL solo dopo
`--confirm-backup` (o con `AutomaticUpgrade=Always`). Ogni aggiornamento della conoscenza viene eseguito in un'unica transazione protetta da un lock, quindi un aggiornamento interrotto
lascia intatta la versione precedente.

Le chiavi di configurazione (`ContextIndex:Database:Migrations:AutomaticUpgrade`, `BackupDirectory`, `LockTimeoutSeconds`) sono elencate nel
[riferimento della configurazione](../administration/configuration-reference.mdx).

## Aggiungere una migrazione allo schema di gestione {#adding-a-migration}

Ogni modifica al modello EF Core richiede una migrazione per **entrambi** i provider. Ogni progetto del provider contiene la propria factory in fase di progettazione
(`SqliteDesignTimeFactory`, `PostgreSqlDesignTimeFactory`), quindi il progetto del provider è anche il progetto di avvio e non serve alcun database
per creare una migrazione.

1. Ripristina gli strumenti locali una sola volta: `dotnet tool restore` (installa `dotnet-ef` 11.0.0 da `dotnet-tools.json`).
2. Modifica il modello (`ContextIndexDbContext` e la configurazione delle sue entità in `ContextIndex.Infrastructure`).
3. Aggiungi la migrazione con **lo stesso nome** a entrambi i provider:

   ```bash
   dotnet ef migrations add <Name> --project src/ContextIndex.Infrastructure.Sqlite
   dotnet ef migrations add <Name> --project src/ContextIndex.Infrastructure.PostgreSql
   ```

   I file vengono creati nella cartella `Migrations` del progetto del provider (migrazione, file designer e snapshot del modello aggiornato). Gli ID differiscono
   di qualche secondo tra i provider (per esempio `20261122170304_UsageBuckets` e `20261122170337_UsageBuckets`); è
   normale.
4. **Aggiungi l'intestazione di licenza ai file generati.** `dotnet ef` scrive la migrazione, il relativo file designer e lo snapshot del modello senza di essa, e il controllo di licenza (`LicenceHeaderTests` e CI) altrimenti fallisce. Esegui lo script delle intestazioni dalla radice del repository; aggiunge l'intestazione ai file nuovi e aggiorna l'intervallo di anni dello snapshot modificato:

   ```bash
   pwsh scripts/licence-headers.ps1
   # or: python3 tools/release/licence_headers.py
   ```

5. Verifica che entrambi gli snapshot corrispondano al modello:

   ```bash
   dotnet ef migrations has-pending-model-changes --project src/ContextIndex.Infrastructure.Sqlite
   dotnet ef migrations has-pending-model-changes --project src/ContextIndex.Infrastructure.PostgreSql
   ```

   `dotnet ef migrations list --no-connect --project <provider project>` elenca le migrazioni di un provider senza un database.
6. **Registra la cronologia delle migrazioni** (sezione successiva) e includi il file `migration-history.json` nel commit insieme alle migrazioni.
7. Esegui i test di aggiornamento (più avanti), anche su PostgreSQL (`CONTEXTINDEX_TEST_POSTGRES`, vedi [Test](./testing.md#postgresql-tests)).

### La cronologia delle migrazioni registrata {#the-recorded-migration-history}

I database esistenti sono stati creati esattamente con l'SQL delle migrazioni rilasciate, quindi quell'SQL non deve mai cambiare. `MigrationHistoryTests`
(`tests/ContextIndex.IntegrationTests/Upgrades`) genera lo script SQL di ogni migrazione di entrambi i provider, ne calcola l'hash (SHA-256,
con le terminazioni di riga normalizzate) e lo confronta con `tests/ContextIndex.IntegrationTests/TestData/migration-history.json` (chiavi come
`sqlite/20261118075619_InitialCreate` e `postgresql/20261118085251_InitialCreate`).

Una nuova migrazione fa fallire il test finché non viene registrata:

```bash
# PowerShell: $env:CONTEXTINDEX_RECORD_MIGRATION_HISTORY = "1"
CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1 dotnet test --project tests/ContextIndex.IntegrationTests -- --filter-class "*MigrationHistoryTests"
```

Con la variabile impostata, il test scrive gli hash di tutte le migrazioni nel file sorgente
`tests/ContextIndex.IntegrationTests/TestData/migration-history.json` e viene segnalato come ignorato con
<span class="ci-msg">Recorded N migration hashes in …</span>. Eseguilo di nuovo senza la variabile: deve essere superato. Esamina il diff del
file JSON: devono comparire solo le nuove voci.

I messaggi del test e il loro significato:

| Messaggio | Causa | Soluzione |
|---|---|---|
| <span class="ci-msg">New migrations must be recorded (run the test once with CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1 and commit TestData/migration-history.json): …</span> | Una migrazione non ha ancora un hash registrato. | Registralo come descritto sopra e includi il file nel commit. |
| <span class="ci-msg">The SQL of the released migration … changed. Released migrations must never change; add a new migration instead (an EF Core update that changes SQL generation needs a review, then re-record with CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1).</span> | Una migrazione rilasciata è stata modificata oppure un aggiornamento di EF Core genera SQL diverso. | Annulla la modifica e aggiungi una nuova migrazione. Dopo un aggiornamento di EF Core, esamina le differenze nell'SQL prima di registrare nuovamente gli hash. |
| <span class="ci-msg">The released migration … no longer exists. Released migrations must never be removed.</span> | Una migrazione rilasciata è stata eliminata o rinominata. | Ripristinala. |

I dettagli di gestione interna di EF Core non fanno parte del confronto: lo script che crea `__EFMigrationsHistory` e la versione di EF Core scritta
nella riga della cronologia vengono normalizzati nella forma usata per registrare le voci (EF Core 10.0.15), quindi un aggiornamento di EF Core mantiene
valide le voci, mentre qualsiasi modifica all'SQL della migrazione continua a far fallire il test. (Npgsql 11 protegge l'istruzione relativa alla tabella della cronologia con un blocco `DO`;
i database esistenti hanno già la tabella.)

La stessa classe di test verifica che il DDL congelato della versione 1 dello schema della conoscenza (`SqliteKnowledgeSchema.V1`, `PostgresKnowledgeSchema.V1`,
`PostgresKnowledgeSchema.DropV1`) sia identico byte per byte al testo rilasciato, che le migrazioni `KnowledgeSchemaV1` contengano la stessa copia
congelata e che entrambi i provider concordino su `KnowledgeSchemaVersion.Current` e sul numero di passaggi.

## Modificare lo schema della conoscenza {#changing-the-knowledge-schema}

Lo schema della conoscenza è SQL puro specifico del provider, non un modello EF Core:

1. Non modificare mai `SqliteKnowledgeSchema.V1` o `PostgresKnowledgeSchema.V1` (congelati e verificati tramite hash).
2. Aggiungi un `KnowledgeSchemaStep(FromVersion, Sql)` a `SqliteKnowledgeSchema.Steps` **e** a `PostgresKnowledgeSchema.Steps` (il passaggio all'indice
   *i* aggiorna la versione *i*+1 alla versione *i*+2).
3. Incrementa `KnowledgeSchemaVersion.Current`.

I passaggi vengono eseguiti in un'unica transazione per database, dopo il backup verificato descritto sopra. Le tabelle della conoscenza condivise del database di gestione
vengono aggiornate dagli stessi passaggi. Verifica l'aggiornamento con `KnowledgeSchemaUpgradeTests` (che verifica già il meccanismo con un
passaggio di prova: rifiuto delle versioni più recenti e non valide, componenti autorizzati, backup, concorrenza, atomicità).

## Regole per le modifiche allo schema {#policy}

- **Non modificare, rinominare, riordinare o eliminare mai una migrazione rilasciata.** Aggiungine una nuova.
- **Le migrazioni non devono fare riferimento a codice che può cambiare in seguito.** Copia l'SQL nella migrazione, come fa `KnowledgeSchemaV1` con la sua
  costante `FrozenV1`; non richiamare le classi dello schema attuale o il modello EF attuale da una migrazione.
- **Preferisci modifiche additive e retrocompatibili** (nuove tabelle, colonne che ammettono valori null), in modo che restino possibili un aggiornamento progressivo (istanze vecchie e nuove sullo stesso
  database per un breve periodo) e un rapido ripristino da backup. Una versione la cui migrazione non è retrocompatibile lo dichiara nelle
  note di rilascio ([CHANGELOG](https://github.com/context-index/ContextIndex/blob/main/CHANGELOG.md)).
- **Le migrazioni dei dati devono essere idempotenti** e non devono dipendere dal modello EF attuale.
- **Entrambi i provider, sempre.** Una modifica per un solo provider è un bug; i test PostgreSQL vengono eseguiti in CI.
- **Regole di versionamento.** Le nuove migrazioni sono consentite in un rilascio MINOR; un rilascio PATCH può contenere una migrazione solo quando corregge problemi nei dati o
  nello schema ([Contribuire e rilasci](./contributing.md#versioning)).
- **Nessun downgrade.** Ogni host rifiuta un database con migrazioni o una versione dello schema della conoscenza che non conosce. Tornare indietro significa
  ripristinare il backup eseguito prima dell'aggiornamento ([Aggiornamento](../installation/upgrading.md)).

## Test degli aggiornamenti {#testing-upgrades}

| Classe di test | Cosa verifica |
|---|---|
| `MigrationHistoryTests` | L'SQL delle migrazioni rilasciate e il DDL congelato dello schema della conoscenza non cambiano mai; le nuove migrazioni sono registrate. |
| `ManagementSchemaUpgradeTests` | Un database SQLite popolato viene aggiornato da **ogni** migrazione precedente; eseguire l'aggiornamento due volte non cambia nulla; i componenti responsabili dell'applicazione delle regole (host web, `migrate`, altri comandi, MCP stdio); `AutomaticUpgrade=Never`; il rifiuto di un database più recente; i processi concorrenti applicano le migrazioni esattamente una volta; un lock già acquisito fa attendere gli altri processi, che poi rinunciano; il recupero dopo un aggiornamento interrotto; nessun aggiornamento senza la possibilità di scrivere un backup; un backup ripristina il database, il portachiavi e `database.json` e rileva le manomissioni. |
| `PostgresManagementUpgradeTests` | Le regole di aggiornamento su PostgreSQL (richiede `CONTEXTINDEX_TEST_POSTGRES`). |
| `KnowledgeSchemaUpgradeTests` | Le versioni dello schema della conoscenza dei database di progetto e delle tabelle condivise (con un passaggio di prova). |

Quando una nuova tabella deve conservare i dati durante gli aggiornamenti, estendi `UpgradeTestHost.PopulateAsync`
(`tests/ContextIndex.IntegrationTests/Upgrades/UpgradeTestHost.cs`): i test di aggiornamento la popoleranno a ogni migrazione precedente e ne verificheranno
poi il contenuto.

## Pagine correlate {#related-pages}

- [`contextindex migrate`](../cli/migrate.md) e [`contextindex backup`](../cli/backup.md)
- [Aggiornamento](../installation/upgrading.md)
- [Architettura: archiviazione](./architecture.md#storage)
- [Test](./testing.md)
