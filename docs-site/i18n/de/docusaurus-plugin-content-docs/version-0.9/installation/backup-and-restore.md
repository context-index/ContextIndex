---
title: "Sicherung und Wiederherstellung"
description: "Was du sichern solltest, contextindex backup und backup verify, PostgreSQL-Dumps, Docker-Volumes, geplante Sicherungen und die Wiederherstellung auf demselben oder einem anderen Rechner."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Das Wissen von ContextIndex lässt sich jederzeit durch erneute Indizierung aus den Quellen wiederherstellen. Was sich nicht wiederherstellen lässt, sind die **Benutzer, Berechtigungen,
API-Schlüssel, Einstellungen, Projektdefinitionen, das Audit-Protokoll** und die **Schlüssel**, mit denen Passwörter verschlüsselt werden. Sichere diese Daten.

## Was du sichern solltest {#what-to-back-up}

| Bestandteil | Speicherort | In `contextindex backup` |
|---|---|---|
| Verwaltungsdatenbank (Benutzer, Berechtigungen, Projekte, Einstellungen, Audit, …) | SQLite `<data>/contextindex.db` oder eine PostgreSQL-Datenbank | SQLite: **ja**. PostgreSQL: **nein**, verwende `pg_dump` |
| Wissensdatenbanken der Projekte | SQLite `<data>/projects/*.db` oder PostgreSQL-Datenbanken `ci_<project>_<hash>` | SQLite: **ja**. PostgreSQL: **nein** |
| Schlüsselbund | `<data>/keys/` | **ja**. Er entschlüsselt `database.json`, die gespeicherten Datenbankpasswörter, die OAuth-Signaturschlüssel und die Anmelde-Cookies. |
| Datenbankauswahl | `<data>/database.json` (verschlüsselte Verbindungszeichenfolge) | **ja** |
| Embedding- und Chat-Modelle | `<data>/models`, `<data>/chat-models` | nein: können erneut heruntergeladen werden |
| Chat-Anhänge | `<data>/chat-attachments` | nein: kopiere den Ordner selbst, wenn du sie behalten musst |
| Plugins, Git-Spiegel, Berichte | `<data>/plugins`, `git-mirrors`, `reports` | nein: reproduzierbar |
| Plugin-Daten (Lizenzuhr und andere Plugin-Werte; eine zweite Kopie liegt in der Verwaltungsdatenbank) | `<data>/plugin-data` | nein |
| Protokolle ([Protokollspeicher](../administration/observability#local-log-store)) | `<data>/logs` oder der unter Beobachtbarkeit gewählte Ordner | nein: kopiere sie selbst, wenn du sie behalten musst |
| Das PFX-Zertifikat des Schlüsselbunds, falls du eines konfiguriert hast (Linux, macOS) | Dort, wo `ContextIndex:DataProtection:CertificatePath` hinzeigt | nein: bewahre es zusammen mit den Sicherungen auf |
| Deine Konfiguration (Umgebungsvariablen, `appsettings.json`, `.env`) | Ausserhalb des Datenverzeichnisses | nein |

:::danger[Bewahre den Schlüsselbund zusammen mit den Datenbanken auf]

Eine Sicherung ohne den zugehörigen Ordner `keys/` kann `database.json`, die gespeicherten Datenbankpasswörter oder die OAuth-Schlüssel nicht entschlüsseln. Eine Sicherung
**mit** dem Schlüsselbund ist genauso sensibel wie das Datenverzeichnis selbst: Speichere sie verschlüsselt und mit eingeschränktem Zugriff. Sicherungen sind nie
Teil von Diagnosepaketen.

:::

## `contextindex backup` {#contextindex-backup}

```bash
contextindex backup [--output <folder>] [--management-only]
```

Der Befehl erstellt eine **konsistente Kopie im laufenden Betrieb**: Der Webhost kann weiterlaufen. SQLite-Datenbanken werden mit `VACUUM INTO` kopiert (eine saubere Kopie einer
Datenbank, die gerade verwendet wird), der Schlüsselbund und `database.json` werden kopiert, und jede Datei wird mit ihrem SHA-256-Hash und ihrer Grösse in `manifest.json` erfasst,
zusammen mit der Produktversion, den angewendeten Migrationen und Hinweisen wie *PostgreSQL-Datenbanken sind NICHT enthalten*. Die Sicherung wird
als `<name>.partial` geschrieben und erst nach erfolgreicher Überprüfung umbenannt.

```text
$ contextindex backup
Backup created and verified: /home/me/.local/share/contextindex/backups/20261122T081500Z-manual
  14 file(s); management database included: yes; SQLite project databases: 6
The backup contains the Data Protection key ring (secrets): store it as securely as the data directory.
```

| Option | Wirkung |
|---|---|
| `--output <folder>` | Wo der Sicherungsordner erstellt wird. Standard: `<data>/backups` (oder `ContextIndex:Database:Migrations:BackupDirectory`). |
| `--management-only` | Nur die Verwaltungsdatenbank, der Schlüsselbund und `database.json`, keine Projektdatenbanken. Bei PostgreSQL: der Schlüsselbund und `database.json` mit dem Hinweis, dass die PostgreSQL-Daten nicht enthalten sind. |

Ein Sicherungsordner sieht so aus:

```text
20261122T081500Z-manual/
├── management/contextindex.db
├── projects/<project-id>-<hash>.db   (one per SQLite project database)
├── keys/
├── database.json                      (if present)
└── manifest.json
```

Sicherungen vor einem Upgrade werden automatisch erstellt und heissen `<timestamp>-pre-upgrade-<version>`. Sicherungen werden **nie automatisch
gelöscht**: Entferne alte Sicherungen in `<data>/backups` und `<data>/projects/backups` selbst.

Führe die CLI mit **demselben Datenverzeichnis und demselben Konto** wie den Webhost aus (siehe [Linux](./linux#3-install-as-a-server-systemd-system-service)
und [Windows](./windows#run-as-a-windows-service)); andernfalls sichert sie ein anderes, möglicherweise leeres Datenverzeichnis.

### Eine Sicherung überprüfen {#verify-a-backup}

```bash
contextindex backup verify <backup-folder>
# Backup verified: 14 file(s), created 2026-11-22 08:15:00Z by ContextIndex <version> (manual).
```

Der Befehl prüft jeden Hash, die Integrität der SQLite-Dateien und den erfassten Migrationsverlauf. Überprüfe Kopien, nachdem du sie auf
einen anderen Speicher verschoben hast.

### Geplante Sicherungen {#scheduled-backups}

**Linux (cron, als Dienstbenutzer):**

```bash
# /etc/cron.d/contextindex-backup: every night at 02:30
30 2 * * * contextindex env ContextIndex__DataDirectory=/var/lib/contextindex /opt/contextindex/current/cli/contextindex backup --output /srv/backups/contextindex
```

**Windows (Aufgabenplanung, als der Benutzer, unter dem ContextIndex läuft):**

```powershell
$cli = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\cli\contextindex.exe"
$action  = New-ScheduledTaskAction -Execute $cli -Argument 'backup --output C:\Backups\ContextIndex'
$trigger = New-ScheduledTaskTrigger -Daily -At 2:30am
Register-ScheduledTask -TaskName 'ContextIndex backup' -Action $action -Trigger $trigger
```

Lösche alte Sicherungsordner gemäss deiner üblichen Aufbewahrungsrichtlinie und kopiere die Sicherungen auf einen anderen Rechner oder ein anderes Medium.

## PostgreSQL {#postgresql}

ContextIndex sichert keine PostgreSQL-Datenbanken. Sichere die Verwaltungsdatenbank **und jede Projektdatenbank** mit `pg_dump` oder
verwende die Sicherungen oder die zeitpunktbezogene Wiederherstellung deiner Plattform:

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

Die Namen der Projektdatenbanken sind auch unter Administration → Datenbankverbindungen → Projektdatenbanken aufgeführt.

## Docker {#docker}

**SQLite** (`compose.release.yaml`): Die Sicherung wird in das Daten-Volume geschrieben; kopiere sie heraus:

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup
docker compose -f compose.release.yaml cp contextindex:/data/backups ./contextindex-backups
```

**PostgreSQL-Overlay:** Erstelle Dumps der Datenbanken aus dem Container `postgres` (der Superuser ist `postgres` bei Volumes, die mit den
aktuellen Dateien erstellt wurden, und `contextindex` bei älteren Volumes) und sichere den Schlüsselbund des Daten-Volumes:

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F exec -T postgres pg_dump -U postgres -Fc contextindex > contextindex.dump    # and every ci_* database
docker compose $F exec contextindex contextindex backup --management-only
docker compose $F cp contextindex:/data/backups ./contextindex-backups
```

**Ganze Volumes** (zum Beispiel vor einer riskanten Änderung), bei gestoppten Containern:

```bash
docker compose -f compose.release.yaml stop
docker run --rm -v <project>_contextindex-data:/data -v "$PWD":/backup alpine tar -czf /backup/contextindex-data.tgz -C /data .
docker compose -f compose.release.yaml start
```

`docker volume ls` zeigt die genauen Volume-Namen an (Compose stellt ihnen den Projektnamen voran, normalerweise den Ordnernamen).

## Wiederherstellung {#restore}

### Auf demselben Rechner (SQLite) {#on-the-same-machine-sqlite}

1. Stoppe alle ContextIndex-Prozesse (Webhost, CLI, die MCP-Server deiner Coding-Agenten).
2. Überprüfe die Sicherung: `contextindex backup verify <backup-folder>`.
3. Kopiere die Dateien zurück und entferne die alten WAL-Dateien:

   ```bash
   cp <backup-folder>/management/contextindex.db <data>/contextindex.db
   rm -f <data>/contextindex.db-wal <data>/contextindex.db-shm
   cp <backup-folder>/projects/*.db <data>/projects/          # remove their -wal and -shm files in <data>/projects as well
   cp -r <backup-folder>/keys/. <data>/keys/
   cp <backup-folder>/database.json <data>/                    # if present
   ```

4. Starte **dieselbe Version**, mit der die Sicherung erstellt wurde (oder eine neuere; eine ältere Version lehnt eine neuere Datenbank ab).

Änderungen nach der Sicherung gehen verloren. Projekte, die sich seitdem geändert haben, werden beim nächsten Indizierungslauf auf den aktuellen Stand gebracht.

### PostgreSQL {#postgresql-restore}

Stoppe alle Prozesse und stelle dann jeden Dump wieder her, zum Beispiel:

```bash
pg_restore -U contextindex --clean --if-exists -d contextindex contextindex.dump
pg_restore -U contextindex --clean --if-exists -d ci_orders_3f2a9c1b07 ci_orders_3f2a9c1b07.dump
```

Falls eine Datenbank nicht mehr existiert, erstelle sie zuerst mit dem Bereitstellungsbenutzer als Eigentümer:
`createdb -U contextindex ci_orders_3f2a9c1b07` (pgvector stammt aus `template1`). Stelle bei Bedarf `keys/` und `database.json` aus der
Sicherung mit `--management-only` wieder her und starte dann ContextIndex.

### Auf einem anderen Rechner {#restore-on-another-machine}

1. Installiere dieselbe Version von ContextIndex (oder eine neuere).
2. Stelle das Datenverzeichnis wie oben beschrieben im Datenverzeichnis des neuen Rechners wieder her (oder setze `ContextIndex__DataDirectory` auf den wiederhergestellten
   Ordner).
3. Stelle deine Konfiguration (Umgebungsvariablen, `.env`) und unter Linux und macOS das PFX-Zertifikat des Schlüsselbunds wieder her.
4. Prüfe die **Quellordner**: Deren Pfade sind so gespeichert, wie sie auf dem alten Rechner waren. Falls die Quellen jetzt woanders liegen, ändere die
   Ordnerpfade in den Projekten (nur für Administratoren) und indiziere anschliessend.

:::warning[Windows: Der Schlüsselbund gehört zum Konto]

Unter Windows wird der Schlüsselbund mit DPAPI für das Benutzerkonto geschützt, unter dem ContextIndex läuft. Auf einem anderen Rechner oder unter einem anderen
Konto lässt er sich nicht entschlüsseln: Alle müssen sich erneut anmelden, und die gespeicherten Datenbankpasswörter sowie eine verschlüsselte `database.json` (eine
bei der Einrichtung gewählte PostgreSQL-Verwaltungsdatenbank) können nicht gelesen werden. Gib dann die PostgreSQL-Verbindung erneut ein (oder lege sie per
Konfiguration fest) und speichere das Passwort unter Datenbankverbindungen erneut. Verwende unter Linux und macOS ein PFX-Zertifikat
(`ContextIndex:DataProtection:CertificatePath`), um den Schlüsselbund portabel und verschlüsselt zu halten.

:::

## Teste deine Sicherungen {#test-your-backups}

Stelle von Zeit zu Zeit eine Sicherung auf einem Testrechner (oder mit `--data` in einem temporären Datenverzeichnis) wieder her und melde dich an. Eine Sicherung, die
noch nie wiederhergestellt wurde, ist eine Hoffnung, keine Sicherung.

```bash
contextindex info --data /tmp/ci-restore-test     # after copying a backup into /tmp/ci-restore-test
```

## Verwandte Seiten {#related-pages}

- [Upgrade](./upgrading)
- [contextindex backup](../cli/backup)
- [Das Datenverzeichnis](../administration/data-directory)
- [Deinstallation](./uninstall)
