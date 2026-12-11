---
title: "contextindex backup"
description: "Verifizierte Online-Backups der SQLite-Datenbanken, des Schlüsselbunds und von database.json, das Manifest und die Prüfung eines Backups mit backup verify."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

`contextindex backup` erstellt eine **verifizierte, konsistente Kopie** aller Daten, die ContextIndex zur Wiederherstellung einer Installation benötigt: der SQLite-Verwaltungsdatenbank,
der SQLite-Projektdatenbanken, des Data-Protection-Schlüsselbunds und von `database.json`. `contextindex backup verify`
prüft ein solches Backup später.

```text
contextindex backup [--output <dir>] [--management-only]
contextindex backup verify <backup-directory>
```

| Option | Standardwert | Wirkung |
|---|---|---|
| `--output <dir>` | `ContextIndex:Database:Migrations:BackupDirectory`, sonst `<data>/backups` | Der Ordner, in dem der Backup-Ordner erstellt wird. |
| `--management-only` | aus | Lässt die SQLite-Projektdatenbanken (`<data>/projects/*.db`) aus. Die Verwaltungsdatenbank, `keys/` und `database.json` werden weiterhin kopiert. |

Die Web-App kann weiterlaufen: Die Datenbanken werden im laufenden Betrieb mit `VACUUM INTO` von SQLite kopiert, das einen konsistenten Snapshot schreibt.

## Was ein Backup enthält {#what-is-in-a-backup}

Ein Ordner `<timestamp>-manual` (zum Beispiel `20261122T211956Z-manual`; ein zweites Backup in derselben Sekunde erhält `-2`) mit:

| Pfad | Inhalt |
|---|---|
| `management/contextindex.db` | Die SQLite-Verwaltungsdatenbank (Benutzer, Berechtigungen, Projekte, Einstellungen, Audit, …). Nicht bei PostgreSQL. |
| `projects/*.db` | Die SQLite-Projektdatenbanken (nicht mit `--management-only`). |
| `keys/` | Der Data-Protection-Schlüsselbund. Er entschlüsselt `database.json`, Passwörter für Konnektoren und OAuth-Signaturschlüssel. |
| `database.json` | Die gespeicherte Datenbankauswahl, sofern vorhanden. |
| `manifest.json` | Formatversion, Zeitpunkt, Produktversion, Grund (`manual`), Anbieter, Angabe, ob die Verwaltungsdatenbank enthalten ist, die angewendeten Migrationen und jede Datei mit ihrem SHA-256-Hash und ihrer Grösse. Ausserdem die Hinweise. |

Nicht enthalten: Modelle, Plugins, Git-Spiegel und Berichte (erneut herunterladbar oder reproduzierbar), die Protokolle (`<data>/logs`) sowie **PostgreSQL-Datenbanken**.

So wird es erstellt: Das Backup wird nach `<name>.partial` geschrieben, der Zugriff auf den aktuellen Benutzer beschränkt und der Ordner erst umbenannt, nachdem jede Kopie
verifiziert wurde (`PRAGMA integrity_check` und Übereinstimmung des Migrationsverlaufs der Kopie mit dem der Datenbank). Ein unterbrochenes Backup wird daher
nie mit einem vollständigen verwechselt. Vor dem Start wird der freie Speicherplatz geprüft.

Ausgabe:

```text
Backup created and verified: /srv/contextindex/backups/20261122T211956Z-manual
  3 file(s); management database included: yes; SQLite project databases: 1
The backup contains the Data Protection key ring (secrets): store it as securely as the data directory.
```

Hinweise aus dem Manifest folgen als Zeilen im Format `note: …`:

| Hinweis | Wann |
|---|---|
| <span class="ci-msg">note: The PostgreSQL management database and PostgreSQL project databases are NOT included. Back them up with pg_dump.</span> | Die Verwaltungsdatenbank verwendet PostgreSQL. |
| <span class="ci-msg">note: No key ring (keys/) existed.</span> | Es gab noch keinen Ordner `keys/`. |

:::danger[Ein Backup ist genauso sensibel wie das Datenverzeichnis]

Der Schlüsselbund entschlüsselt gespeicherte Geheimnisse. Schütze Backups genauso wie das Datenverzeichnis selbst und bewahre sie immer zusammen mit den Datenbankkopien
auf: Eine Datenbank ohne den zugehörigen Ordner `keys/` kann `database.json`, Passwörter für Konnektoren oder OAuth-Schlüssel nicht entschlüsseln. Backups werden
nie automatisch gelöscht; entferne alte Backups selbst (`<data>/backups`, `<data>/projects/backups`).

:::

### Mit PostgreSQL {#with-postgresql}

ContextIndex kann PostgreSQL nicht selbst sichern. Verwende `pg_dump` (oder die Backups und die Wiederherstellung zu einem bestimmten Zeitpunkt deiner Plattform) für die
Verwaltungsdatenbank und jede Projektdatenbank und führe `contextindex backup --management-only` für `keys/` und `database.json` aus:

```bash
pg_dump -Fc -f contextindex.dump contextindex
contextindex backup --management-only
```

## backup verify {#backup-verify}

Prüft ein Backup anhand seines Manifests: Jede Datei ist vorhanden und hat den aufgezeichneten SHA-256-Hash, jede SQLite-Kopie besteht die Integritätsprüfung
und die Kopie der Verwaltungsdatenbank hat den im Manifest aufgezeichneten Migrationsverlauf. Der Befehl funktioniert mit der Version, die das
Backup erstellt hat, und mit neueren Versionen. So kannst du ein Backup vor der Wiederherstellung prüfen.

```text
Backup verified: 3 file(s), created 2026-11-22 21:19:56Z by ContextIndex 0.9.0 (manual).
```

| Meldung | Exitcode | Ursache |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex backup verify &lt;backup-directory&gt;</span> | `2` | Kein Ordner angegeben. |
| <span class="ci-msg">error: &lt;dir&gt; is not a ContextIndex backup (no manifest.json).</span> | `2` | Falscher Ordner (gib den Backup-Ordner selbst an, nicht `backups/`) oder ein unvollständiger `.partial`-Ordner. |
| <span class="ci-msg">error: The backup manifest is empty.</span> | `2` | Beschädigtes Manifest. |
| <span class="ci-msg">error: The backup is incomplete: &lt;file&gt; is missing.</span> | `2` | Eine Datei wurde gelöscht. |
| <span class="ci-msg">error: &lt;file&gt; was modified after the backup was made.</span> | `2` | Der Hash weicht ab. |
| <span class="ci-msg">error: The management database copy does not match the migration history recorded in the manifest.</span> | `2` | Die Datenbankkopie wurde ersetzt oder beschädigt. |

## Fehler beim Backup {#backup-errors}

| Meldung | Lösung |
|---|---|
| <span class="ci-msg">error: Not enough free disk space for the backup in &lt;dir&gt;: &lt;n&gt; MB needed, &lt;m&gt; MB available. Free space or set ContextIndex:Database:Migrations:BackupDirectory.</span> | Gib Speicherplatz frei oder verwende `--output` auf einem anderen Datenträger. |
| <span class="ci-msg">error: The backup copy does not contain the same migration history as the database.</span> | Die Kopie konnte nicht verifiziert werden; nichts wurde aufbewahrt. Führe den Befehl erneut aus; prüfe den Datenträger. |

## Beispiele {#examples}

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

Docker (das Backup wird im Daten-Volume abgelegt):

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup
```

Die Wiederherstellung erfolgt durch Kopieren der Dateien, während alle Prozesse gestoppt sind; die Schritte findest du unter [Sicherung und Wiederherstellung](../installation/backup-and-restore.md).

## Verwandte Seiten {#related-pages}

- [Sicherung und Wiederherstellung](../installation/backup-and-restore.md) und [Upgrade](../installation/upgrading.md).
- [contextindex migrate](./migrate.md): das automatische Backup vor einem Upgrade.
- [Das Datenverzeichnis](../administration/data-directory.md).
