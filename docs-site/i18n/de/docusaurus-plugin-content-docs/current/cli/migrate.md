---
title: "contextindex migrate"
description: "Schema-Migrationen der Verwaltungsdatenbank und der Projektdatenbanken anzeigen und anwenden: Status, Sicherung vor dem Upgrade, --confirm-backup für PostgreSQL und alle Meldungen."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex migrate` ist der explizite Upgrade-Befehl für Administratoren. Er bringt die **Verwaltungsdatenbank** und jede aktive
**Projektdatenbank** auf das Schema dieser ContextIndex-Version. `contextindex migrate status` zeigt nur Informationen an und ändert nichts.

```text
contextindex migrate status
contextindex migrate [--confirm-backup] [--skip-backup]
```

| Option | Wirkung |
|---|---|
| `status` (oder `--status`) | Schema-Status anzeigen; nichts ändern. |
| `--confirm-backup` | PostgreSQL: Du bestätigst, dass die Verwaltungsdatenbank und jede PostgreSQL-Projektdatenbank gesichert wurden (`pg_dump -Fc`). Für das Upgrade einer bestehenden PostgreSQL-Datenbank erforderlich. |
| `--skip-backup` | SQLite: Upgrade der Verwaltungsdatenbank **ohne** die verifizierte Sicherung vor dem Upgrade durchführen. Nicht empfohlen. |

## Wer das Schema ändert {#who-changes-the-schema}

Nur zwei Prozesse ändern jemals ein Schema: die **Web-App** (gemäss `ContextIndex:Database:Migrations:AutomaticUpgrade`) und
**`contextindex migrate`**.

| Prozess | Neue, leere Datenbank | Bestehende Datenbank, älteres Schema | Datenbank einer neueren Version |
|---|---|---|---|
| Web-App, `AutomaticUpgrade=Safe` (Standard) | erstellt | SQLite: Upgrade nach einer verifizierten Sicherung. PostgreSQL: mit Anweisungen abgelehnt | abgelehnt |
| Web-App, `AutomaticUpgrade=Always` | erstellt | Upgrade durchgeführt; PostgreSQL ohne Sicherung durch ContextIndex (protokolliert) | abgelehnt |
| Web-App, `AutomaticUpgrade=Never` | abgelehnt | abgelehnt | abgelehnt |
| `contextindex migrate` | erstellt | SQLite: Upgrade nach einer verifizierten Sicherung (mit `--skip-backup` überspringbar). PostgreSQL: erfordert `--confirm-backup` | abgelehnt |
| Andere CLI-Befehle | erstellt | abgelehnt: `contextindex migrate` ausführen | abgelehnt |
| `contextindex mcp` | abgelehnt | abgelehnt | abgelehnt |

Verwende `migrate`, wenn die Web-App das Upgrade nicht selbst durchführen darf: bei PostgreSQL mit der Standardeinstellung `Safe`, bei Installationen mit
`AutomaticUpgrade=Never` und bei zentralen Bereitstellungen, bei denen die Migration einmalig als eigener Schritt ausgeführt wird, bevor die neuen Webhosts starten.

## migrate status {#migrate-status}

```text
ContextIndex 0.9.0
Management database (Sqlite): up to date
  applied migrations: 20, latest known: 20261122170304_UsageBuckets
Project databases: 1 active, knowledge schema version of this build: 1
```

| Zeile | Bedeutung |
|---|---|
| `Management database (<provider>): …` | `up to date`, `upgrade required`, `new (not initialized)` oder `NEWER than this version`. |
| `applied migrations: n, latest known: <id>` | Wie viele Migrationen die Datenbank enthält und welche Migration die neueste ist, die diese Version kennt. |
| `pending: …` | Migrationen, die diese Version anwenden würde. |
| `unknown (from a newer version): …` | Migrationen, die eine neuere ContextIndex-Version angewendet hat. Diese Version lehnt die Datenbank ab. |
| `Project databases: n active, knowledge schema version of this build: v` | Wird angezeigt, wenn die Verwaltungsdatenbank auf dem aktuellen Stand ist. Darunter steht jede Projektdatenbank, deren erfasste Wissensschema-Version abweicht: `<project> (<provider>): recorded schema version <v>`. |

Exitcode: `0` oder **`2`**, wenn die Datenbank von einer neueren Version stammt. So kann ein Bereitstellungsskript abbrechen, bevor es eine alte
Version mit einer neuen Datenbank startet.

## migrate {#migrate}

Was ein Lauf ausführt:

1. **Prüft** das Schema: angewendete, ausstehende und unbekannte Migrationen. Unbekannte Migrationen stoppen den Lauf: Ein Downgrade wird niemals versucht.
2. Erwirbt die **Schema-Sperre**: bei SQLite eine exklusive Sperrdatei `<database file>.schema.lock`, bei PostgreSQL einen Advisory Lock auf Sitzungsebene. Auf einen anderen
   Prozess, der gleichzeitig das Schema ändert, wird bis zu `ContextIndex:Database:Migrations:LockTimeoutSeconds` gewartet
   (Standard `120`); danach ist das Schema normalerweise aktuell und es bleibt nichts mehr zu tun.
3. **SQLite: Erstellt eine verifizierte Sicherung** der Verwaltungsdatenbank, von `keys/` und `database.json` in
   `<backups>/<timestamp>-pre-upgrade-<version>/`, sofern `--skip-backup` nicht angegeben ist. Ohne verifizierte Sicherung wird das Upgrade nicht ausgeführt (auch
   wenn der Datenträger zu voll ist; die Meldung gibt an, wie viel Speicherplatz benötigt wird). **PostgreSQL** erfordert stattdessen `--confirm-backup`.
4. Entfernt eine **verwaiste EF-Core-Migrationssperre**, die ein unterbrochenes Upgrade hinterlassen hat (sicher, weil Schritt 2 nachweist, dass keine andere
   Migration läuft).
5. **Wendet die Migrationen an**, jede in einer eigenen Transaktion, und prüft das Ergebnis.
6. **Projektdatenbanken**: Prüft jede aktive Projektdatenbank und aktualisiert diejenigen mit einem älteren Wissensschema (SQLite-Dateien
   nach einer verifizierten Kopie in `<data>/projects/backups/`, PostgreSQL-Datenbanken nur mit `--confirm-backup`). Jedes Upgrade läuft in einer
   Transaktion unter einer Sperre.

Ausgabe:

```text
Verified backup: /srv/contextindex/backups/20261122T211956Z-pre-upgrade-0.9.0
Applied 2 migration(s): 20261122005153_SearchQualityDays, 20261122170304_UsageBuckets
All project databases are at knowledge schema version 4.
```

oder, wenn nichts aussteht, <span class="ci-msg">The management database is up to date.</span> Warnungen werden als
`warning: …` auf stderr ausgegeben, zum Beispiel <span class="ci-msg">warning: The pre-upgrade backup was skipped (--skip-backup).</span>,
<span class="ci-msg">warning: ContextIndex did not back up the PostgreSQL database before upgrading it (backup confirmed by the
operator).</span> und <span class="ci-msg">warning: Removed a stale EF Core migration lock left behind by an interrupted
upgrade.</span>

Exitcodes: `0`, wenn alles aktuell ist; `1`, wenn eine Projektdatenbank nicht geprüft oder aktualisiert werden konnte; `2`, wenn die Verwaltungsdatenbank
abgelehnt wurde oder nicht aktualisiert werden konnte.

## Meldungen {#messages}

| Meldung | Ursache | Lösung |
|---|---|---|
| <span class="ci-msg">error: Pending migrations: &lt;list&gt;. ContextIndex cannot back up PostgreSQL databases. Back up the management database and the project databases (pg_dump -Fc), then repeat with --confirm-backup.</span> | PostgreSQL-Upgrade ohne `--confirm-backup`. | Sichere jede Datenbank und führe dann `contextindex migrate --confirm-backup` aus. |
| <span class="ci-msg">error: The management database was upgraded by a newer ContextIndex version: it contains migrations this version (&lt;version&gt;) does not know (&lt;list&gt;). Downgrading is not supported. Install the newer version again, or restore the backup made before the upgrade (see docs/UPGRADING.md, 'Rollback').</span> | Eine ältere Version greift auf eine migrierte Datenbank zu. | Verwende die neuere Version oder stelle die Sicherung von vor dem Upgrade wieder her ([Sicherung und Wiederherstellung](../installation/backup-and-restore.md)). |
| <span class="ci-msg">error: The configured database contains tables but no ContextIndex migration history. Use an empty database or the database of a ContextIndex installation.</span> | Die Verbindung verweist auf die Datenbank einer anderen Anwendung. | Prüfe `ContextIndex__Database__ConnectionString`. |
| <span class="ci-msg">error: Not enough free disk space for the backup in &lt;dir&gt;: &lt;n&gt; MB needed, &lt;m&gt; MB available. Free space or set ContextIndex:Database:Migrations:BackupDirectory.</span> | Für die SQLite-Sicherung ist nicht genug Speicherplatz vorhanden. | Gib Speicherplatz frei oder setze `ContextIndex__Database__Migrations__BackupDirectory` auf einen Pfad auf einem anderen Datenträger. |
| <span class="ci-msg">error: project '&lt;id&gt;' (&lt;provider&gt;): &lt;reason&gt;</span> und <span class="ci-msg">&lt;n&gt; project database(s) could not be checked or upgraded; the projects stay unavailable until this is fixed.</span> | Eine Projektdatenbank ist nicht erreichbar, neuer, beschädigt oder verwendet PostgreSQL ohne `--confirm-backup`. | Behebe die Ursache (Verbindung, Sicherungsbestätigung) und führe `migrate` erneut aus. Die anderen Projekte funktionieren. |

## Typische Abläufe {#typical-procedures}

**SQLite, direkte Installation.** Die Web-App führt das Upgrade beim Start selbst durch. Um es vorher durchzuführen, stoppe die Web-App und führe dann Folgendes aus:

```bash
contextindex migrate status
contextindex migrate
```

**PostgreSQL.** Stoppe jeden ContextIndex-Prozess, sichere die Verwaltungsdatenbank und jede Projektdatenbank und führe dann
migrate mit der neuen Version aus:

```bash
pg_dump -Fc -f contextindex.dump contextindex
pg_dump -Fc -f ci_orders_3f2a9c1b07.dump ci_orders_3f2a9c1b07      # every project database
contextindex backup --management-only                               # keys/ and database.json
contextindex migrate --confirm-backup
```

**Docker mit PostgreSQL** (die CLI des Images, mit dem neuen Image):

```bash
docker compose -f compose.release.yaml -f compose.release.postgres.yaml run --rm --entrypoint contextindex contextindex migrate --confirm-backup
```

**Zentrale Bereitstellungen**: Führe `contextindex migrate --confirm-backup` einmalig als separaten Schritt aus (ein Kubernetes Job, ein Bereitstellungsschritt
mit dem neuen Image) und setze auf den Webhosts `ContextIndex__Database__Migrations__AutomaticUpgrade=Never`, damit keine Instanz
das Schema während eines Rolling Updates ändert.

Die vollständigen Abläufe, das Rollback und die Regeln für unterbrochene Upgrades findest du unter [Upgrade](../installation/upgrading.md).

:::warning[Ein Rollback macht Migrationen nicht rückgängig]

Eine ältere Version lehnt eine migrierte Datenbank ab. Für die Rückkehr musst du die vor dem Upgrade erstellte Sicherung wiederherstellen und dann die alte
Version starten.

:::

## Verwandte Seiten {#related-pages}

- [Upgrade](../installation/upgrading.md) und [Sicherung und Wiederherstellung](../installation/backup-and-restore.md).
- [contextindex backup](./backup.md).
- [Datenbankmigrationen](../developer-guide/database-migrations.md): eine Migration hinzufügen (für Mitwirkende).
- [CLI-Referenz](./index.md#schema-rules): die Schema-Regeln der anderen Befehle.
