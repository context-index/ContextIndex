---
title: "contextindex backup"
description: "Backup online verificati dei database SQLite, del key ring e di database.json, il manifesto e la verifica di un backup con backup verify."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex backup` crea una **copia verificata e coerente** di ciò che serve a ContextIndex per ripristinare un'installazione: il database di gestione
SQLite, i database di progetto SQLite, il key ring di Data Protection e `database.json`. `contextindex backup verify`
verifica successivamente un backup di questo tipo.

```text
contextindex backup [--output <dir>] [--management-only]
contextindex backup verify <backup-directory>
```

| Opzione | Valore predefinito | Effetto |
|---|---|---|
| `--output <dir>` | `ContextIndex:Database:Migrations:BackupDirectory`, altrimenti `<data>/backups` | La cartella in cui viene creata la cartella del backup. |
| `--management-only` | disattivato | Esclude i database di progetto SQLite (`<data>/projects/*.db`). Il database di gestione, `keys/` e `database.json` vengono comunque copiati. |

L'app web può continuare a funzionare: i database vengono copiati online con `VACUUM INTO` di SQLite, che scrive un'istantanea coerente.

## Cosa contiene un backup {#what-is-in-a-backup}

Una cartella `<timestamp>-manual` (ad esempio `20261122T211956Z-manual`; un secondo backup nello stesso secondo riceve il suffisso `-2`) con:

| Percorso | Contenuto |
|---|---|
| `management/contextindex.db` | Il database di gestione SQLite (utenti, permessi, progetti, impostazioni, audit, …). Non presente con PostgreSQL. |
| `projects/*.db` | I database di progetto SQLite (esclusi con `--management-only`). |
| `keys/` | Il key ring di Data Protection. Decrittografa `database.json`, le password dei connettori e le chiavi di firma OAuth. |
| `database.json` | La selezione del database salvata, se presente. |
| `manifest.json` | Versione del formato, data e ora, versione del prodotto, motivo (`manual`), provider, indicazione dell'inclusione del database di gestione, migrazioni applicate e ogni file con il relativo SHA-256 e la dimensione. Contiene anche le note. |

Non inclusi: modelli, plugin, mirror Git e report (scaricabili di nuovo o riproducibili), i log (`<data>/logs`) e **database PostgreSQL**.

Come viene creato: il backup viene scritto in `<name>.partial`, con accesso limitato all'utente corrente, e rinominato solo dopo la verifica
di tutte le copie (`PRAGMA integrity_check` e corrispondenza della cronologia delle migrazioni della copia con quella del database). Un backup interrotto
non viene quindi mai scambiato per uno completo. Prima di iniziare, viene controllato lo spazio libero.

Output:

```text
Backup created and verified: /srv/contextindex/backups/20261122T211956Z-manual
  3 file(s); management database included: yes; SQLite project databases: 1
The backup contains the Data Protection key ring (secrets): store it as securely as the data directory.
```

Le note del manifesto seguono come righe `note: …`:

| Nota | Quando |
|---|---|
| <span class="ci-msg">note: The PostgreSQL management database and PostgreSQL project databases are NOT included. Back them up with pg_dump.</span> | Il database di gestione è PostgreSQL. |
| <span class="ci-msg">note: No key ring (keys/) existed.</span> | La cartella `keys/` non esisteva ancora. |

:::danger[Un backup contiene dati sensibili quanto la directory dei dati]

Il key ring decrittografa i segreti archiviati. Proteggi i backup quanto la directory dei dati stessa e conservali sempre insieme alle copie
dei database: un database senza la cartella `keys/` corrispondente non può decrittografare `database.json`, le password dei connettori o le chiavi OAuth. I backup
non vengono mai eliminati automaticamente; elimina tu quelli vecchi (`<data>/backups`, `<data>/projects/backups`).

:::

### Con PostgreSQL {#with-postgresql}

ContextIndex non può eseguire direttamente il backup di PostgreSQL. Usa `pg_dump` (oppure i backup e il ripristino a un punto nel tempo della tua piattaforma) per il
database di gestione e ogni database di progetto, ed esegui `contextindex backup --management-only` per `keys/` e `database.json`:

```bash
pg_dump -Fc -f contextindex.dump contextindex
contextindex backup --management-only
```

## backup verify {#backup-verify}

Verifica un backup confrontandolo con il suo manifesto: ogni file deve essere presente e avere lo SHA-256 registrato, ogni copia SQLite deve superare il controllo
di integrità e la copia del database di gestione deve avere la cronologia delle migrazioni registrata nel manifesto. Funziona con la versione che ha creato il
backup e con quelle successive, così puoi verificare un backup prima di ripristinarlo.

```text
Backup verified: 3 file(s), created 2026-11-22 21:19:56Z by ContextIndex 0.9.0 (manual).
```

| Messaggio | Codice di uscita | Causa |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex backup verify &lt;backup-directory&gt;</span> | `2` | Nessuna cartella specificata. |
| <span class="ci-msg">error: &lt;dir&gt; is not a ContextIndex backup (no manifest.json).</span> | `2` | Cartella errata (indica la cartella del backup stesso, non `backups/`), oppure una cartella `.partial` incompleta. |
| <span class="ci-msg">error: The backup manifest is empty.</span> | `2` | Manifesto danneggiato. |
| <span class="ci-msg">error: The backup is incomplete: &lt;file&gt; is missing.</span> | `2` | Un file è stato eliminato. |
| <span class="ci-msg">error: &lt;file&gt; was modified after the backup was made.</span> | `2` | L'hash è diverso. |
| <span class="ci-msg">error: The management database copy does not match the migration history recorded in the manifest.</span> | `2` | La copia del database è stata sostituita o danneggiata. |

## Errori di backup {#backup-errors}

| Messaggio | Soluzione |
|---|---|
| <span class="ci-msg">error: Not enough free disk space for the backup in &lt;dir&gt;: &lt;n&gt; MB needed, &lt;m&gt; MB available. Free space or set ContextIndex:Database:Migrations:BackupDirectory.</span> | Libera spazio oppure usa `--output` per scegliere un altro disco. |
| <span class="ci-msg">error: The backup copy does not contain the same migration history as the database.</span> | Non è stato possibile verificare la copia; non è stato conservato nulla. Esegui di nuovo il comando; controlla il disco. |

## Esempi {#examples}

```bash
contextindex backup
contextindex backup --output /mnt/backup/contextindex
contextindex backup verify /mnt/backup/contextindex/20261122T211956Z-manual
```

PowerShell:

```powershell
contextindex backup --output E:\Backups\ContextIndex
contextindex backup verify E:\Backups\ContextIndex\20261122T211956Z-manual
```

Docker (il backup viene salvato nel volume dei dati):

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup
```

Il ripristino consiste in una copia dei file con tutti i processi arrestati; trovi i passaggi in [Backup e ripristino](../installation/backup-and-restore.md).

## Pagine correlate {#related-pages}

- [Backup e ripristino](../installation/backup-and-restore.md) e [Aggiornamento](../installation/upgrading.md).
- [contextindex migrate](./migrate.md): il backup automatico prima dell'aggiornamento.
- [La directory dei dati](../administration/data-directory.md).
