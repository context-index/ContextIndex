---
title: "Datenbankmigrationen"
description: "Die beiden Schemas (Verwaltung und Wissen), EF-Core-Migrationen für SQLite und PostgreSQL, der erfasste Migrationsverlauf, Upgrade-Schritte des Wissensschemas, die Zuständigkeit für Migrationen und die Regeln für Schemaänderungen."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

ContextIndex hat **zwei Schemas**, und beide existieren für **zwei Provider** (SQLite und PostgreSQL). Diese Seite richtet sich an Mitwirkende, die
eines davon ändern. Wie Betreiber ein Upgrade durchführen, steht unter [Upgrade](../installation/upgrading.md) und [`contextindex migrate`](../cli/migrate.md).

| Schema | Speicherort | Versioniert durch | Code |
|---|---|---|---|
| **Verwaltungsschema** | Die Verwaltungsdatenbank (Benutzer, Projekte, Läufe, Einstellungen, OAuth, Audit, …) | EF-Core-Migrationen, ein Satz pro Provider | `src/ContextIndex.Infrastructure/Persistence` (`ContextIndexDbContext`), `src/ContextIndex.Infrastructure.Sqlite/Migrations`, `src/ContextIndex.Infrastructure.PostgreSql/Migrations` |
| **Wissensschema** | Jede Projektdatenbank und die gemeinsam genutzten `kn_*`-Tabellen der Verwaltungsdatenbank | `kn_meta.schema_version` und Upgrade-Schritte | `SqliteKnowledgeSchema`, `PostgresKnowledgeSchema`, ihre `…KnowledgeSchemaManager`, `KnowledgeSchemaVersion` (`src/ContextIndex.Infrastructure/Storage/ProjectStorageProvisioner.cs`) |

Das aktuelle Wissensschema ist Version 5. Diese Version ergänzt Beziehungen bei beiden Anbietern um eine optionale Zielprojekt-ID. Bestehende Beziehungen behalten ihre Auflösungsregeln. Der Schritt von Version 1 auf 2 fügt PostgreSQL den Stichwortindex mit der Tokenisierung und
BM25 des SQLite-Speichers hinzu (`kn_chunks.search_vector`); SQLite-Datenbanken vermerken nur die neue Version, ohne Backup, weil sich sonst
nichts ändert. Der Schritt von Version 2 auf 3 legt bei beiden Providern zwei abdeckende Indizes für die Projektstatistiken an; ein Schritt,
der nur Indizes anlegt, deklariert `RequiresBackup: false`, sodass SQLite keine Backup-Kopie erstellt und PostgreSQL dafür kein bestätigtes
Backup braucht. Der Schritt von Version 3 auf 4 legt Indizes für Suchen in grossen Projekten an: den gewichteten Entitätsnamen-Index bei
beiden Providern, den Chunk-Hash-Index von SQLite für gefilterte semantische Suchen und, wo die Erweiterung `pg_trgm` angelegt werden kann,
den Trigramm-Index der Entitätsnamen von PostgreSQL (ohne sie gelingt der Schritt trotzdem). Der Mechanismus wird ausserdem in Tests mit
einem Testschritt geprüft (`KnowledgeSchemaUpgradeTests`).

## Wer Migrationen anwendet {#who-applies-migrations}

`SchemaMigrator` (`src/ContextIndex.Infrastructure/Persistence/SchemaMigrator.cs`) ist für das Verwaltungsschema zuständig. Genau zwei zuständige Prozesse
ändern ein Schema:

| Prozess | Neue, leere Datenbank | Älteres Schema | Schema einer **neueren** Version |
|---|---|---|---|
| Webhost (`AutomaticUpgrade=Safe`, der Standardwert) | erstellt | SQLite: Upgrade nach einer verifizierten Sicherung; PostgreSQL: mit Anweisungen abgelehnt | abgelehnt |
| Webhost (`AutomaticUpgrade=Always`) | erstellt | Upgrade durchgeführt (PostgreSQL ohne ContextIndex-Sicherung, wird protokolliert) | abgelehnt |
| Webhost (`AutomaticUpgrade=Never`) | abgelehnt | abgelehnt | abgelehnt |
| `contextindex migrate` | erstellt | SQLite: nach einer verifizierten Sicherung (`--skip-backup` verzichtet darauf); PostgreSQL: erfordert `--confirm-backup` | abgelehnt |
| Andere CLI-Befehle | erstellt | abgelehnt („führe `contextindex migrate` aus“) | abgelehnt |
| `contextindex mcp` (stdio) | abgelehnt | abgelehnt | abgelehnt |

So läuft ein Upgrade ab:

1. Der Schemazustand wird gelesen: angewendete, ausstehende und **unbekannte** Migrationen. Unbekannte Migrationen (von einer neueren ContextIndex-Version geschrieben) stoppen
   jeden Prozess mit einer Meldung, die konkrete Handlungsschritte nennt; ein Downgrade wird nie versucht.
2. Eine prozessübergreifende Sperre wird gesetzt: bei SQLite eine exklusive Sperrdatei `<database file>.schema.lock`, bei PostgreSQL eine sitzungsgebundene Advisory-Sperre.
   Andere Prozesse warten (`LockTimeoutSeconds`, standardmässig 120) und finden danach ein aktuelles Schema vor. Das Betriebssystem oder der Server
   gibt die Sperre frei, wenn ein Prozess beendet wird.
3. SQLite: Eine konsistente Kopie wird mit `VACUUM INTO` zusammen mit `keys/` und `database.json` nach
   `<backups>/<timestamp>-pre-upgrade-<version>/` geschrieben (zunächst als `.partial`, nach der Verifizierung mit `PRAGMA integrity_check` und einem
   Vergleich des Migrationsverlaufs umbenannt). **Ohne verifizierte Sicherung wird das Upgrade nicht ausgeführt.**
4. Eine EF-Core-Migrationssperre, die eine abgebrochene Migration hinterlassen hat (`__EFMigrationsLock`), wird entfernt; das ist sicher, weil Schritt 2 nachweist, dass
   keine andere Migration läuft.
5. Die EF-Core-Migrationen werden angewendet, jede in einer eigenen Transaktion, und das Ergebnis wird geprüft.

Für Wissensdatenbanken gelten beim Öffnen dieselben Regeln: Eine neuere oder ungültige `kn_meta.schema_version` macht nur das betreffende Projekt
nicht verfügbar (Suchvorgänge führen es in `failedProjects` auf; die Datenbank wird nie verändert). Ein Upgrade einer älteren Version wird nur vom Webhost oder von
`contextindex migrate` durchgeführt: bei SQLite-Dateien nach einer verifizierten `VACUUM INTO`-Kopie in `<data>/projects/backups/`, bei PostgreSQL-Datenbanken nur nach
`--confirm-backup` (oder mit `AutomaticUpgrade=Always`). Jedes Upgrade des Wissensschemas läuft in einer einzigen Transaktion unter einer Sperre, sodass ein unterbrochenes Upgrade
die vorherige Version intakt lässt.

Die Konfigurationsschlüssel (`ContextIndex:Database:Migrations:AutomaticUpgrade`, `BackupDirectory`, `LockTimeoutSeconds`) sind in der
[Konfigurationsreferenz](../administration/configuration-reference.mdx) aufgeführt.

## Eine Migration zum Verwaltungsschema hinzufügen {#adding-a-migration}

Jede Änderung am EF-Core-Modell erfordert eine Migration für **beide** Provider. Jedes Provider-Projekt enthält seine eigene Factory für die Entwurfszeit
(`SqliteDesignTimeFactory`, `PostgreSqlDesignTimeFactory`), daher ist das Provider-Projekt auch das Startprojekt, und zum Erstellen einer Migration
wird keine Datenbank benötigt.

1. Stelle die lokalen Tools einmalig wieder her: `dotnet tool restore` (installiert `dotnet-ef` 11.0.0 aus `dotnet-tools.json`).
2. Ändere das Modell (`ContextIndexDbContext` und seine Entitätskonfiguration in `ContextIndex.Infrastructure`).
3. Füge die Migration mit **demselben Namen** zu beiden Providern hinzu:

   ```bash
   dotnet ef migrations add <Name> --project src/ContextIndex.Infrastructure.Sqlite
   dotnet ef migrations add <Name> --project src/ContextIndex.Infrastructure.PostgreSql
   ```

   Die Dateien werden im Ordner `Migrations` des Provider-Projekts abgelegt (Migration, Designer-Datei und aktualisierter Modell-Snapshot). Die IDs unterscheiden sich
   zwischen den Providern um einige Sekunden (zum Beispiel `20261122170304_UsageBuckets` und `20261122170337_UsageBuckets`); das ist
   zu erwarten.
4. **Gib den erzeugten Dateien den Lizenzkopf.** `dotnet ef` schreibt die Migration, ihre Designer-Datei und den Modell-Snapshot ohne ihn, und die Lizenzprüfung (`LicenceHeaderTests` und CI) schlägt sonst fehl. Starte das Header-Skript im Repository-Stamm; es setzt den Kopf in die neuen Dateien und aktualisiert den Jahresbereich des geänderten Snapshots:

   ```bash
   pwsh scripts/licence-headers.ps1
   # or: python3 tools/release/licence_headers.py
   ```

5. Prüfe, ob beide Snapshots mit dem Modell übereinstimmen:

   ```bash
   dotnet ef migrations has-pending-model-changes --project src/ContextIndex.Infrastructure.Sqlite
   dotnet ef migrations has-pending-model-changes --project src/ContextIndex.Infrastructure.PostgreSql
   ```

   `dotnet ef migrations list --no-connect --project <provider project>` listet die Migrationen eines Providers ohne Datenbank auf.
6. **Erfasse den Migrationsverlauf** (nächster Abschnitt) und committe die Datei `migration-history.json` zusammen mit den Migrationen.
7. Führe die Upgrade-Tests aus (siehe unten), auch für PostgreSQL (`CONTEXTINDEX_TEST_POSTGRES`, siehe [Tests](./testing.md#postgresql-tests)).

### Der erfasste Migrationsverlauf {#the-recorded-migration-history}

Bestehende Datenbanken wurden mit genau dem SQL der veröffentlichten Migrationen erstellt, daher darf sich dieses SQL nie ändern. `MigrationHistoryTests`
(`tests/ContextIndex.IntegrationTests/Upgrades`) erzeugt das SQL-Skript jeder Migration beider Provider, berechnet dessen Hash (SHA-256,
Zeilenenden normalisiert) und vergleicht ihn mit `tests/ContextIndex.IntegrationTests/TestData/migration-history.json` (Schlüssel wie
`sqlite/20261118075619_InitialCreate` und `postgresql/20261118085251_InitialCreate`).

Eine neue Migration lässt den Test fehlschlagen, bis sie erfasst ist:

```bash
# PowerShell: $env:CONTEXTINDEX_RECORD_MIGRATION_HISTORY = "1"
CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1 dotnet test --project tests/ContextIndex.IntegrationTests -- --filter-class "*MigrationHistoryTests"
```

Wenn die Variable gesetzt ist, schreibt der Test die Hashes aller Migrationen in die Quelldatei
`tests/ContextIndex.IntegrationTests/TestData/migration-history.json` und wird mit
<span class="ci-msg">Recorded N migration hashes in …</span> als übersprungen gemeldet. Führe ihn erneut ohne die Variable aus: Er muss erfolgreich sein. Prüfe den Diff der
JSON-Datei: Nur die neuen Einträge dürfen darin erscheinen.

Die Meldungen des Tests und ihre Bedeutung:

| Meldung | Ursache | Lösung |
|---|---|---|
| <span class="ci-msg">New migrations must be recorded (run the test once with CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1 and commit TestData/migration-history.json): …</span> | Für eine Migration ist noch kein Hash erfasst. | Erfasse ihn wie oben beschrieben und committe die Datei. |
| <span class="ci-msg">The SQL of the released migration … changed. Released migrations must never change; add a new migration instead (an EF Core update that changes SQL generation needs a review, then re-record with CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1).</span> | Eine veröffentlichte Migration wurde bearbeitet, oder ein EF-Core-Update erzeugt anderes SQL. | Mache die Bearbeitung rückgängig und füge eine neue Migration hinzu. Prüfe nach einem EF-Core-Update den SQL-Unterschied, bevor du den Verlauf erneut erfasst. |
| <span class="ci-msg">The released migration … no longer exists. Released migrations must never be removed.</span> | Eine veröffentlichte Migration wurde gelöscht oder umbenannt. | Stelle sie wieder her. |

Die interne Verwaltung von EF Core ist nicht Teil des Vergleichs: Das Skript, das `__EFMigrationsHistory` erstellt, und die in die Verlaufszeile geschriebene EF-Core-Version
werden auf die Form normalisiert, mit der die Einträge erfasst wurden (EF Core 10.0.15). Dadurch bleiben die
Einträge bei einem EF-Core-Update gültig, während jede Änderung am eigenen SQL einer Migration weiterhin zum Fehlschlag führt. (Npgsql 11 sichert die Anweisung für die Verlaufstabelle mit einem `DO`-Block ab;
bestehende Datenbanken haben die Tabelle bereits.)

Dieselbe Testklasse prüft, ob die unveränderlich festgeschriebene Wissens-DDL der Version 1 (`SqliteKnowledgeSchema.V1`, `PostgresKnowledgeSchema.V1`,
`PostgresKnowledgeSchema.DropV1`) byteidentisch mit dem veröffentlichten Text ist, ob die `KnowledgeSchemaV1`-Migrationen dieselbe festgeschriebene
Kopie enthalten und ob beide Provider bei `KnowledgeSchemaVersion.Current` und der Anzahl der Schritte übereinstimmen.

## Das Wissensschema ändern {#changing-the-knowledge-schema}

Das Wissensschema besteht aus reinem providerspezifischem SQL und ist kein EF-Core-Modell:

1. Ändere niemals `SqliteKnowledgeSchema.V1` oder `PostgresKnowledgeSchema.V1` (unveränderlich festgeschrieben, durch Hash-Tests geprüft).
2. Füge einen `KnowledgeSchemaStep(FromVersion, Sql)` zu `SqliteKnowledgeSchema.Steps` **und** zu `PostgresKnowledgeSchema.Steps` hinzu (der Schritt am
   Index *i* führt ein Upgrade von Version *i*+1 auf *i*+2 durch).
3. Erhöhe `KnowledgeSchemaVersion.Current`.

Die Schritte laufen in einer einzigen Transaktion pro Datenbank, nach der oben beschriebenen verifizierten Sicherung. Die gemeinsam genutzten Wissenstabellen der Verwaltungsdatenbank
werden mit denselben Schritten aktualisiert. Teste das Upgrade mit `KnowledgeSchemaUpgradeTests` (prüft den Mechanismus bereits mit einem
Testschritt: Ablehnung neuerer und ungültiger Versionen, die zuständigen Prozesse, die Sicherung, Nebenläufigkeit, Atomarität).

## Die Richtlinie für Schemaänderungen {#policy}

- **Veröffentlichte Migrationen werden niemals bearbeitet, umbenannt, umsortiert oder gelöscht.** Füge eine neue hinzu.
- **Migrationen dürfen nicht auf Code verweisen, der sich später ändern kann.** Kopiere SQL in die Migration, wie es `KnowledgeSchemaV1` mit seiner
  Konstante `FrozenV1` tut; rufe aus einer Migration weder die aktuellen Schemaklassen noch das aktuelle EF-Modell auf.
- **Bevorzuge additive, abwärtskompatible Änderungen** (neue Tabellen, Spalten, die NULL zulassen), damit ein schrittweises Update (alte und neue Instanzen kurzzeitig an derselben
  Datenbank) und ein schnelles Zurücksetzen anhand einer Sicherung möglich bleiben. Bei einer Version, deren Migration nicht abwärtskompatibel ist, wird dies in
  den Versionshinweisen angegeben ([CHANGELOG](https://github.com/context-index/ContextIndex/blob/main/CHANGELOG.md)).
- **Datenmigrationen müssen idempotent sein** und dürfen nicht vom aktuellen EF-Modell abhängen.
- **Beide Provider, immer.** Eine Änderung nur für einen Provider ist ein Fehler; die PostgreSQL-Tests laufen in CI.
- **Versionsregeln.** Neue Migrationen sind in einer MINOR-Version zulässig; eine PATCH-Version darf nur dann eine Migration enthalten, wenn sie Daten- oder
  Schemaprobleme behebt ([Mitwirken und Releases](./contributing.md#versioning)).
- **Keine Downgrades.** Jeder Host lehnt eine Datenbank mit Migrationen oder einer Version des Wissensschemas ab, die er nicht kennt. Ein Zurücksetzen bedeutet,
  die vor dem Upgrade erstellte Sicherung wiederherzustellen ([Upgrade](../installation/upgrading.md)).

## Upgrades testen {#testing-upgrades}

| Testklasse | Was sie nachweist |
|---|---|
| `MigrationHistoryTests` | Das SQL veröffentlichter Migrationen und die festgeschriebene Wissens-DDL ändern sich nie; neue Migrationen werden erfasst. |
| `ManagementSchemaUpgradeTests` | Eine mit Daten gefüllte SQLite-Datenbank lässt sich von **jeder** früheren Migration aus aktualisieren; ein zweimaliges Upgrade ändert nichts; die für die Richtlinie zuständigen Prozesse (Webhost, `migrate`, andere Befehle, stdio-MCP); `AutomaticUpgrade=Never`; Ablehnung einer neueren Datenbank; nebenläufige Prozesse wenden die Migrationen genau einmal an; eine gehaltene Sperre lässt andere warten und abbrechen; nach einem unterbrochenen Upgrade ist eine Wiederherstellung möglich; kein Upgrade ohne beschreibbare Sicherung; eine Sicherung stellt Datenbank, Schlüsselbund und `database.json` wieder her und erkennt Manipulationen. |
| `PostgresManagementUpgradeTests` | Die Upgrade-Regeln unter PostgreSQL (erfordert `CONTEXTINDEX_TEST_POSTGRES`). |
| `KnowledgeSchemaUpgradeTests` | Die Versionen des Wissensschemas von Projektdatenbanken und den gemeinsam genutzten Tabellen (mit einem Testschritt). |

Wenn eine neue Tabelle Daten über Upgrades hinweg erhalten soll, erweitere `UpgradeTestHost.PopulateAsync`
(`tests/ContextIndex.IntegrationTests/Upgrades/UpgradeTestHost.cs`): Die Upgrade-Tests füllen sie dann bei jeder früheren Migration und prüfen
sie anschliessend.

## Verwandte Seiten {#related-pages}

- [`contextindex migrate`](../cli/migrate.md) und [`contextindex backup`](../cli/backup.md)
- [Upgrade](../installation/upgrading.md)
- [Architektur: Speicherung](./architecture.md#storage)
- [Tests](./testing.md)
