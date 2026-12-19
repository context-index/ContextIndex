---
title: Das Datenverzeichnis
description: Wo ContextIndex seine Datenbanken, Modelle, Schlüssel, Plugins und Protokolle speichert, was die einzelnen Dateien und Ordner enthalten, wie du das Verzeichnis verschiebst, welche Berechtigungen gelten und was du sichern solltest.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Das **Datenverzeichnis** enthält alles, was ContextIndex auf dem Datenträger speichert: die Verwaltungsdatenbank (bei SQLite), die Projektdatenbanken,
die heruntergeladenen Modelle, den Schlüsselbund zur Verschlüsselung gespeicherter Geheimnisse, Plugins, Git-Spiegel und Sicherungen. Der Programmordner enthält nur das
Programm; du kannst ihn bei einem Upgrade ersetzen, ohne deine Daten anzutasten.

Administratoren sehen den Pfad unter [Diagnose](./diagnostics) und [Datenbank](./database).

## Speicherort {#where-it-is}

ContextIndex verwendet den ersten dieser Werte, der gesetzt ist:

1. den Konfigurationsschlüssel `ContextIndex:DataDirectory` (Umgebungsvariable `ContextIndex__DataDirectory`; die CLI akzeptiert auch
   `--data <folder>`);
2. die Umgebungsvariable `CONTEXTINDEX_DATA`;
3. den Standardwert des Betriebssystems:

| System | Standardwert |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` (zum Beispiel `C:\Users\<you>\AppData\Local\ContextIndex`) |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex` oder `~/.local/share/contextindex`, wenn `XDG_DATA_HOME` nicht gesetzt ist |
| Docker-Image | `/data` (`ContextIndex__DataDirectory=/data`, ein Volume) |

Umgebungsvariablen in einem konfigurierten Pfad werden aufgelöst (`%ProgramData%\ContextIndex`). Der Ordner wird erstellt, wenn er nicht existiert.

:::warning[Ein Dienst hat ein eigenes Datenverzeichnis]

Der Standardwert ist ein Ordner des **Kontos**, unter dem der Prozess läuft. Ein Windows-Dienst (*LocalService*) oder ein systemd-Dienst (der Benutzer
`contextindex`) läuft unter einem anderen Konto als du und würde deshalb ohne Konfiguration eine neue, leere Installation im Ordner
dieses Kontos starten. `contextindex service install` und die Beispiele legen das Datenverzeichnis daher ausdrücklich fest:
`%ProgramData%\ContextIndex` unter Windows, `/var/lib/contextindex` unter Linux. Ein Dienst ohne konfiguriertes Datenverzeichnis protokolliert
bei jedem Start eine Warnung. Wie du die interaktiv erstellte Installation als Dienst bereitstellst, erfährst du unter
[Als Dienst ausführen](./running-as-a-service.md#data-directory-of-a-service).

:::

:::warning[Ein Datenverzeichnis für den Webserver, die CLI und den MCP-Server]

Das Befehlszeilen-Tool und ein von einem KI-Client gestarteter MCP-Server (`contextindex mcp`) lesen nur Umgebungsvariablen,
keine `appsettings.json`. Wenn du das Datenverzeichnis verschiebst, setze `ContextIndex__DataDirectory` oder `CONTEXTINDEX_DATA` als Umgebungsvariable
für das Benutzer- oder Dienstkonto, damit alle dieselben Daten verwenden. Eine CLI mit einem anderen Datenverzeichnis würde eine
leere Installation sehen.

:::

## Inhalt {#what-is-in-it}

| Datei oder Ordner | Inhalt |
|---|---|
| `contextindex.db` (mit `-wal` und `-shm`) | Die SQLite-Verwaltungsdatenbank: Benutzer, Projekte, Einstellungen, Indizierungsläufe, Audit-Protokoll, Überwachungsdaten, Chat-Unterhaltungen. Wird nicht verwendet, wenn die Verwaltungsdatenbank PostgreSQL nutzt. |
| `contextindex.db.schema.lock` | Wird gesperrt gehalten, während ein Prozess das Schema prüft oder aktualisiert, damit nie zwei Prozesse gleichzeitig ein Upgrade durchführen. |
| `database.json` | Die bei der Ersteinrichtung oder unter [Datenbank](./database) gewählte Datenbank (die PostgreSQL-Verbindung ist mit dem Schlüsselbund verschlüsselt). Die Konfiguration (`ContextIndex:Database:*`) hat Vorrang. |
| `setup-connector.json` | Nur zwischen der Ersteinrichtung und dem Neustart: die verschlüsselte PostgreSQL-Verbindung für Projektdatenbanken, die auf das Speichern wartet. |
| `projects/` | Eine SQLite-Datenbank pro Projekt (`ContextIndex:Storage:SqliteDirectory` ändert den Speicherort). Projekte mit PostgreSQL haben ihre Datenbank stattdessen auf dem Server. |
| `models/` | Die Embedding-Modelle, ein Ordner pro Modell (`model.onnx`, `tokenizer.json`, …). |
| `chat-models/` | Die lokalen Chat-Modelle (GGUF-Dateien), die Ergebnisse des GPU-Selbsttests (`.gpu-selftest.json`) und die mit dem NVIDIA-Beschleunigungspaket einmal kompilierten CUDA-Kernel (`.cuda-cache/`); `ContextIndex:Chat:ModelsDirectory` ändert den Speicherort. |
| `chat-attachments/` | An Chat-Fragen angehängte Bilder und Dateien, ein Ordner je Unterhaltung, mit der Unterhaltung gelöscht; `ContextIndex:Chat:AttachmentsDirectory` ändert den Speicherort. |
| `keys/` | Der Data-Protection-Schlüsselbund und die generierten OAuth-Signatur- und Verschlüsselungsschlüssel. **Geheim.** |
| `certificates/` | Stammzertifikate, auf die Datenbankverbindungen über den Dateinamen verweisen können ([Datenbankverbindungen](./database-connections), TLS). |
| `plugins/` | Installierte Plugins (`ContextIndex:Plugins:Directory` ändert den Speicherort); `plugin-native/` enthält ihre nativen Bibliotheken. |
| `plugin-data/` | Geschützte Plugin-Werte (zum Beispiel die Lizenzuhr), ein Ordner je Plugin. |
| `git-mirrors/` | Klone entfernter Git-Repositorys, aus denen Projekte lesen. |
| `locks/` | Eine Sperrdatei pro Projekt während der Indizierung, damit nie zwei Prozesse dasselbe Projekt gleichzeitig indizieren. Das Betriebssystem gibt die Sperre frei, wenn ein Prozess endet. |
| `backups/` | Verifizierte Sicherungen (`contextindex backup` und vor jedem Schema-Upgrade von SQLite). **Diese enthalten den Schlüsselbund.** `ContextIndex:Database:Migrations:BackupDirectory` ändert den Speicherort. |
| `updates/` | Verifizierte Downloads der Update-Prüfung (`ContextIndex:Updates:DownloadDirectory`). |
| `logs/` | Der [Protokollspeicher](./logs#the-log-store-on-disk): das Anwendungsprotokoll als `contextindex-yyyyMMdd-NNN.jsonl` (ältere Dateien werden zu `.jsonl.gz` komprimiert) und das Sicherheitsprotokoll in `logs/security/`. Wird unbegrenzt aufbewahrt, sofern keine Grenzwerte festgelegt sind; unter [Observability](./observability#local-log-store) kannst du einen anderen Ordner oder eine Freigabe wählen. |
| `setup-token.json` | Nur bis der erste Administrator existiert: der Hash und die Gültigkeit des einmaligen Einrichtungs-Tokens der [Ersteinrichtung](../getting-started/first-run-setup) (nie das Token selbst; nur für den Eigentümer lesbar). Wird nach Abschluss der Einrichtung gelöscht. |
| `contextindex.running` | Existiert, während der Webserver läuft. Ist die Datei beim nächsten Start noch vorhanden, wurde der vorherige Lauf nicht sauber beendet (Absturz, Stromausfall, beendeter Prozess), und Administratoren werden benachrichtigt. |

## Der Schlüsselbund {#the-key-ring}

Gespeicherte Geheimnisse (die PostgreSQL-Passwörter aus `database.json` und den Datenbankverbindungen, Geheimnisse der Benachrichtigungskanäle, Plugin-Geheimnisse,
die OAuth-Schlüssel) werden mit ASP.NET Core Data Protection verschlüsselt. Die zugehörigen Schlüssel liegen in `keys/`:

- **Windows**: Die Schlüssel selbst werden mit DPAPI für das Konto verschlüsselt, unter dem ContextIndex läuft. Nur dieses Windows-Konto kann
  sie lesen. Führe die CLI (`contextindex backup`, `migrate`, `index`) deshalb unter demselben Konto wie den Dienst aus.
- **Linux und macOS**: Ohne Zertifikat werden die Schlüssel unverschlüsselt gespeichert und durch die Berechtigungen des Ordners geschützt. Konfiguriere ein PFX-Zertifikat
  mit `ContextIndex:DataProtection:CertificatePath` und `…:CertificatePassword`, um sie zu verschlüsseln.
- **Mit einem Zertifikat** (auf jedem System): Die Schlüssel werden damit verschlüsselt; bewahre das Zertifikat und sein Passwort ausserhalb des
  Datenverzeichnisses auf.

Ohne den Schlüsselbund können die verschlüsselten Geheimnisse nicht gelesen werden: Nach der Wiederherstellung einer Datenbank müssten sämtliche PostgreSQL-Passwörter und
Kanalgeheimnisse erneut eingegeben werden. Sichere `keys/` zusammen mit den Datenbanken und kopiere den Ordner nie an einen Ort, an dem andere ihn lesen können.

## Berechtigungen {#permissions}

Auf anderen Betriebssystemen als Windows macht ContextIndex das Datenverzeichnis und `keys/` beim Erstellen oder
Öffnen ausschliesslich für ihren Eigentümer zugänglich (Modus `0700`); ein Ordner, der dem Prozess nicht gehört (ein eingebundenes Volume), behält die vom Betreiber vergebenen Berechtigungen. Unter Windows erbt der Standardordner
die Berechtigungen von `%LOCALAPPDATA%` (nur der Benutzer); ein Dienstkonto benötigt ein Datenverzeichnis, für das
dieses Konto Vollzugriff hat. `contextindex service install` erstellt `%ProgramData%\ContextIndex` mit Zugriff ausschliesslich für SYSTEM, Administratoren und das
Dienstkonto.

Quellordner von Projekten dürfen niemals innerhalb des Datenverzeichnisses liegen: Ein solcher Ordner wird abgelehnt.

## Das Datenverzeichnis verschieben {#moving-the-data-directory}

1. Beende ContextIndex (den Webserver und alle von einem KI-Client gestarteten MCP-Server).
2. Erstelle eine Sicherung: `contextindex backup` (oder kopiere den Ordner, während alles beendet ist).
3. Verschiebe den gesamten Ordner einschliesslich `keys/` an den neuen Speicherort.
4. Setze `ContextIndex__DataDirectory` (oder `CONTEXTINDEX_DATA`) für das Konto, unter dem ContextIndex läuft, und für die Benutzer,
   die die CLI ausführen, auf den neuen Pfad.
5. Starte ContextIndex und prüfe den Pfad unter [Diagnose](./diagnostics).

Unter Windows kann der mit DPAPI geschützte Schlüsselbund nur vom selben Windows-Konto gelesen werden: Verschiebe ihn innerhalb dieses Kontos oder konfiguriere
zuerst ein Zertifikat.

## Sicherungen {#backups}

`contextindex backup` schreibt eine konsistente, verifizierte Kopie der SQLite-Verwaltungsdatenbank, optional der SQLite-Projektdatenbanken
(ohne `--management-only`), des Schlüsselbunds und von `database.json` nach `backups/` (oder `--output <dir>`); `contextindex backup verify
<dir>` prüft eine Sicherung erneut. Eine Sicherung wird als `<name>.partial` geschrieben und erst nach der Verifizierung umbenannt, damit eine unterbrochene Sicherung nie
für eine vollständige gehalten wird. PostgreSQL-Datenbanken werden von ContextIndex nie kopiert (dies ist in der `manifest.json` der Sicherung vermerkt): Sichere diese Datenbanken
mit `pg_dump` oder den Sicherungen deines Datenbankdienstes. Modelle und Git-Spiegel benötigen keine Sicherung: Diese werden erneut heruntergeladen beziehungsweise geklont.
Die Protokolldateien (`logs/` oder der unter [Observability](./observability#local-log-store) festgelegte Ordner) sind nicht Teil von `contextindex backup`:
Nimm diesen Ordner in deine Dateisicherungen auf, wenn Protokolle aufbewahrt werden müssen, zum Beispiel das Sicherheitsprotokoll.
Siehe [Sicherung und Wiederherstellung](../installation/backup-and-restore).

## Speicherplatz {#disk-space}

Den meisten Speicherplatz benötigen die Projektdatenbanken (Index und Vektoren wachsen mit den indizierten Quellen), `chat-models/` (0.5 GB bis mehrere Dutzend GB pro
Modell) und `models/` (etwa 0.1 bis 2.3 GB pro Embedding-Modell). `logs/` wächst mit dem Protokollaufkommen und wird standardmässig nie bereinigt:
Behalte den Ordner unter [Observability](./observability#the-status-cards) im Blick; dort wird auch gewarnt, wenn der Speicherplatz auf dem zugehörigen Volume knapp wird. [Überwachungseinstellungen](./monitoring) schätzt das Wachstum der
Überwachungs- und Audit-Daten, und eine Warnung weist darauf hin, wenn dem Volume des Datenverzeichnisses der freie Speicherplatz ausgeht.

## Verwandte Seiten {#related-pages}

- [Konfigurationsreferenz](./configuration-reference): alle Schlüssel, die den Speicherort eines Teils des Datenverzeichnisses ändern.
- [Als Dienst ausführen](./running-as-a-service.md): das Datenverzeichnis eines Windows- oder systemd-Dienstes.
- [Sicherheitshärtung](./security-hardening).
- [Sicherung und Wiederherstellung](../installation/backup-and-restore).
