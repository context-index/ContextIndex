---
title: "Upgrade"
description: "ContextIndex auf eine neue Version aktualisieren: aus der Anwendung oder manuell, die Migrationsrichtlinie, Backups, das Vorgehen für jede Installationsart, die Übertragung der PostgreSQL-Rolle in Docker, das Zurücksetzen, unterbrochene Upgrades und alle Ablehnungsmeldungen."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Ein Upgrade ersetzt das **Programm** und behält die **Daten** bei. Die neue Version aktualisiert bei Bedarf das Schema der Datenbanken,
aber nie ohne Backup: SQLite-Datenbanken werden automatisch gesichert und die Backups überprüft; PostgreSQL-Datenbanken musst du
zuerst selbst sichern. Ein Downgrade wird nie versucht: Eine ältere Version lehnt eine Datenbank ab, die eine neuere Version aktualisiert hat.

## Vor jedem Upgrade {#before-every-upgrade}

1. **Lies die Versionshinweise** (`CHANGELOG.md` im Archiv oder **Versionshinweise** in der Navigation der Oberfläche), um manuelle Schritte zu prüfen.
2. **Prüfe, was sich ändern wird:** mit der CLI der **neuen** Version:

   ```bash
   contextindex migrate status
   ```

   ```text
   ContextIndex <version>
   Management database (Sqlite): upgrade required
     applied migrations: <n>, latest known: <migration>
     pending: <migration>, <migration>
   ```

   Der Zustand ist einer von `up to date`, `upgrade required`, `new (not initialized)` oder `NEWER than this version` (dann lautet der Exitcode
   2: Die Datenbank gehört zu einer neueren Version). Wenn die Verwaltungsdatenbank auf dem aktuellen Stand ist, listet der Befehl auch die
   Projektdatenbanken mit einer alten Wissensschema-Version auf.
3. **Erstelle ein Backup**: `contextindex backup` für SQLite; `pg_dump` für PostgreSQL. Siehe [Sicherung und Wiederherstellung](./backup-and-restore).

## Die Migrationsrichtlinie {#the-migration-policy}

Nur zwei Prozesse ändern ein Schema: der **Webhost** beim Start und `contextindex migrate`. Jeder andere Befehl sowie der lokale MCP-Server
verweigert die Arbeit mit einer Datenbank mit altem Schema.

| Prozess | Neue, leere Datenbank | Bestehende Datenbank, älteres Schema | Datenbank einer neueren Version |
|---|---|---|---|
| Webhost, `AutomaticUpgrade=Safe` (Standard) | erstellt | SQLite: nach einem überprüften Backup aktualisiert. PostgreSQL: **abgelehnt** mit Anweisungen | abgelehnt |
| Webhost, `AutomaticUpgrade=Always` | erstellt | aktualisiert; PostgreSQL ohne Backup durch ContextIndex (deine Verantwortung, wird protokolliert) | abgelehnt |
| Webhost, `AutomaticUpgrade=Never` | abgelehnt (`migrate` ausführen) | abgelehnt (`migrate` ausführen) | abgelehnt |
| `contextindex migrate` | erstellt | SQLite: nach einem überprüften Backup aktualisiert (`--skip-backup` zum Überspringen). PostgreSQL: erfordert `--confirm-backup` | abgelehnt |
| Andere CLI-Befehle (`index`, `search`, `projects`, `setup-admin`, `models`, `info`, …) | erstellt | **abgelehnt** | abgelehnt |
| Lokaler MCP-Server (`contextindex mcp`) | **abgelehnt** | **abgelehnt** | abgelehnt |

Der Schlüssel lautet `ContextIndex:Database:Migrations:AutomaticUpgrade` (Umgebungsvariable
`ContextIndex__Database__Migrations__AutomaticUpgrade`). Zwei weitere Schlüssel desselben Abschnitts: `BackupDirectory` (Standard
`<data>/backups`) und `LockTimeoutSeconds` (Standard `120`, wie lange ein Prozess wartet, während ein anderer das Schema ändert).

**So läuft ein Upgrade ab:**

1. Der Schemazustand wird gelesen. Migrationen, die dieser Version unbekannt sind (von einer neueren Version geschrieben), stoppen jeden Prozess.
2. Eine Sperre wird gesetzt (SQLite: eine Sperrdatei `<database>.schema.lock`; PostgreSQL: eine Advisory-Sperre). Andere Prozesse warten.
3. SQLite: Eine konsistente Kopie der Datenbank, des Schlüsselbunds und von `database.json` wird nach
   `<backups>/<timestamp>-pre-upgrade-<version>/` geschrieben, zunächst als `.partial`, und nach der Überprüfung umbenannt (Integritätsprüfung und Migrationsverlauf).
   **Ohne überprüftes Backup wird das Upgrade nicht ausgeführt**, auch wenn der Datenträger zu voll ist; die Fehlermeldung gibt an, wie viel Speicherplatz
   benötigt wird.
4. Eine Migrationssperre, die von einem zuvor abgebrochenen Upgrade zurückgelassen wurde, wird entfernt.
5. Die Migrationen werden angewendet, jede in einer eigenen Transaktion, und das Ergebnis wird überprüft.

**Projektdatenbanken** folgen beim Öffnen denselben Regeln: Ein älteres Wissensschema wird nur durch den Webhost oder
`contextindex migrate` aktualisiert (SQLite-Dateien nach dem Kopieren nach `<data>/projects/backups/`, PostgreSQL-Datenbanken nur mit `--confirm-backup` oder
`AutomaticUpgrade=Always`), jeweils in einer Transaktion. Eine Projektdatenbank einer neueren Version macht nur dieses Projekt nicht verfügbar; die Datenbank
wird nie verändert.

### Wissensschema-Version 5: Beziehungen zu verknüpften Projekten {#knowledge-schema-version-5}

Version 5 des Wissensschemas ist aktuell. Diese Version ergänzt die Spalte `target_project_id` in den Beziehungen jeder Projektdatenbank (und der
gemeinsamen Wissenstabellen der Verwaltungsdatenbank): Analyzer können das verknüpfte Projekt benennen, auf das eine Beziehung zeigt
(Plugin-API 1.7, [Analyzer](../developer-guide/analyzers#dropped-relations)). Bei vorhandenen Beziehungen bleibt die Spalte leer; sie bleiben unverändert.

SQLite-Projektdatenbanken werden ohne Sicherungskopie aktualisiert, PostgreSQL-Projektdatenbanken ohne `--confirm-backup`. Die Verwaltungsdatenbank
erhält eine Migration (`KnowledgeSchemaV5`), für die die [üblichen Regeln](#the-migration-policy) gelten.

### Wissensschema-Version 4: schnellere Suchen in grossen Projekten {#knowledge-schema-version-4}

Version 4 des Wissensschemas legt in jeder Projektdatenbank (und in den gemeinsamen Wissenstabellen der
Verwaltungsdatenbank) Indizes an, die grosse Projekte für schnelle Suchen brauchen:

- `ix_kn_entities_name_rank` (SQLite und PostgreSQL): Entitätssuchen nach Namen (`find_entities`, die Entitätssuche von API, CLI und
  Chat) gleichen ihre Kandidaten im Index ab, gewichten sie dort und lesen nur die Entitäten, die sie zurückgeben. Bei einem Projekt mit
  900,000 Entitäten liest eine Suche nicht mehr jede Entität.
- `ix_kn_chunks_document_hash` (SQLite): Eine semantische oder hybride Suche mit Dokumentfiltern (Arten, Pfadpräfix, Branch) findet die
  passenden Chunks, ohne deren Text zu lesen.
- `ix_kn_entities_name_trgm` (PostgreSQL, sofern die Erweiterung `pg_trgm` angelegt werden kann; sie gehört zu den Standard-contrib-Modulen
  von PostgreSQL): Teilstringsuchen in Entitätsnamen nutzen einen Trigramm-Index. Ohne die Erweiterung oder ohne das Recht, sie anzulegen,
  gelingt der Schritt trotzdem, und Namenssuchen durchsuchen die Namen wie bisher.

Der Schritt **legt nur Indizes an** und ändert keine Daten: SQLite-Datenbanken werden ohne Backup-Kopie aktualisiert,
PostgreSQL-Projektdatenbanken ohne `--confirm-backup` (auch mit der Voreinstellung `AutomaticUpgrade=Safe`). Die Indizes werden einmal
aufgebaut, wenn die neue Version eine Projektdatenbank öffnet: Sekunden bei kleinen Projekten, etwa eine Minute bei einem Projekt
mit 500,000 Chunks. Bis eine Datenbank aktualisiert ist (der stdio-MCP-Server aktualisiert nie), funktionieren Suchen wie bisher, nur
langsamer.

### Wissensschema-Version 3: schnellere Projektstatistiken {#knowledge-schema-version-3}

Version 3 des Wissensschemas legt in jeder Projektdatenbank (und in den gemeinsamen Wissenstabellen der
Verwaltungsdatenbank) zwei Indizes an, aus denen die Projektstatistiken (Dokumente je Art mit ihrer Grösse, Beziehungen je Gewissheit)
gelesen werden statt aus den Tabellenzeilen: Bei einem Projekt mit einer Million Beziehungen warten die Seite *Indizierung*, die
Übersicht und die Projektlisten nicht mehr Dutzende Sekunden auf diese Zahlen.

- Der Schritt **legt nur Indizes an** und ändert keine Daten: SQLite-Datenbanken werden ohne Backup-Kopie aktualisiert,
  PostgreSQL-Projektdatenbanken ohne `--confirm-backup` (auch mit der Voreinstellung `AutomaticUpgrade=Safe`).
- Die Indizes werden einmal aufgebaut, wenn die neue Version eine Projektdatenbank öffnet: Sekunden bei kleinen Projekten, etwa eine
  halbe Minute bei einem Projekt mit einer Million Beziehungen. Suchen und Statistiken dieses Projekts warten so lange.

### Wissensschema-Version 2: Stichwortsuche auf PostgreSQL {#knowledge-schema-version-2}

Version 2 des Wissensschemas ändert nur **PostgreSQL**-Projektdatenbanken (und die gemeinsamen Wissenstabellen einer
PostgreSQL-Verwaltungsdatenbank): Die Stichwortsuche tokenisiert und gewichtet dort jetzt genau wie SQLite (Tokens von FTS5 und BM25), siehe
[Stichwortsuche auf PostgreSQL](../administration/database#keyword-search-on-postgresql).

- **PostgreSQL** benötigt das übliche bestätigte Upgrade: Erstelle ein Backup, dann führe `contextindex migrate --confirm-backup` aus (oder
  verwende `AutomaticUpgrade=Always`), wie [unten](#postgresql-direct-installation-or-server) beschrieben. Bis dahin lehnt der Webhost die älteren
  Datenbanken ab und die bisherige Version funktioniert weiterhin.
- Der Schritt **fügt nur zwei Spalten hinzu**, ist daher schnell und hält keine lange Sperre. Anschliessend befüllt der Server die bestehenden Chunks im
  Hintergrund, 1,000 pro Transaktion, und erstellt den neuen Index nebenläufig. Die Suche funktioniert durchgehend: Die Stichwortsuche verwendet weiterhin die
  bisherige Spalte, bis das Nachbefüllen abgeschlossen ist. Ein unterbrochenes Nachbefüllen wird bei den noch leeren Chunks fortgesetzt.
- **SQLite**-Datenbanken vermerken Version 2 ohne Änderungen und ohne Backup-Kopie.
- Ausser pgvector wird keine Erweiterung benötigt.

### Analyzer-Änderungen: Tree-sitter {#tree-sitter-re-analysis}

Ein Upgrade mit einer neuen Analyzer-Version analysiert die Dateien dieses Analyzers beim nächsten Indizierungslauf eines Projekts erneut (die Analyzer-Version ist
Teil des Fingerabdrucks jedes Dokuments); manuell ist nichts zu tun, und die Entitätsschlüssel bleiben gleich, sodass Links, gespeicherte Suchen und MCP-Clients
weiterhin funktionieren.

- **Tree-sitter (erste Version):** TypeScript-, JavaScript-, Python-, Java- und Go-Dateien werden mit Syntaxbäumen analysiert und ihre Aufrufe
  dem Graphen hinzugefügt ([Analyzer: Tree-sitter](../developer-guide/analyzers#tree-sitter)). Der nächste Indizierungslauf analysiert diese Dateien noch einmal
  und erstellt den Aufrufgraphen jedes Quellordners; lokale Funktionen, die fälschlicherweise auf Dateiebene gemeldet wurden, verschwinden. Sonst wird nichts
  erneut analysiert.
- **Tree-sitter für alle Sprachen** (Analyzer `tree-sitter` und `tree-sitter-calls` 1.1.0, struktureller Analyzer `code` 1.1.0): Rust,
  PHP, Ruby, C, C++, Scala, Shell-Skripte und die Skripte von Vue- und Svelte-Komponenten werden ebenfalls mit Syntaxbäumen analysiert, und
  Haskell (`.hs`) und Julia (`.jl`) kommen als neue Sprachen hinzu. Der nächste Indizierungslauf eines Projekts analysiert jede Codedatei noch einmal, auch die der
  Sprachen, die weiterhin strukturell analysiert werden (Kotlin, Swift, PowerShell, Lua, ...: Korrekturen für verschachtelte Generics und Annotationen); Konfigurationsdateien,
  Dokumentation, C#, SQL und Dart behalten ihren Fingerabdruck. Deklarationen, die nur aufgrund fehlerhafter Zeilenmuster gefunden wurden (innerhalb von
  Zeichenfolgen, lokale Funktionen), verschwinden, und Methoden, die die Muster übersehen haben, erscheinen. Revision 5 der Standardwerte fügt `.hs` und `.jl` einmalig zu den gespeicherten
  Codedateiendungen hinzu (eine Liste, die ein Administrator mit dieser Version gespeichert hat, wird nicht erneut geändert), sodass der nächste Indizierungslauf eines Codeordners auch
  dessen Haskell- und Julia-Dateien indiziert. Release-Archive werden durch die neun neuen Grammatiken pro Plattform gepackt um etwa 4 bis 5 MB grösser.
- **Um die bisherige Analyse beizubehalten**, setze `CONTEXTINDEX_TREE_SITTER=0` für den Webhost und die CLI (der nächste Indizierungslauf analysiert diese
  Dateien dann noch einmal strukturell). *Administration → Plugins → Unterstützte Sprachen* zeigt die geltende Stufe
  ([Plugins](../administration/plugins#supported-languages)).

## Aus der Anwendung {#from-the-application}

Eine direkte Installation (ein entpacktes Release-Archiv, als Windows-Dienst, als systemd-Dienst, als launchd-Daemon oder -Agent oder in einer Konsole) kann
ein neueres Release selbst installieren: **Administration → Updates**, <span class="ci-ui" data-key="UpdInstButton">Update installieren</span>, dann
<span class="ci-ui" data-key="UpdInstRestart">Neu starten und installieren</span> (oder `contextindex updates install <version>` und `contextindex updates install-restart`).
Dabei gelten dieselben Regeln wie beim manuellen Vorgehen unten, nur automatisiert:

| Manueller Schritt | Installation aus der Anwendung |
|---|---|
| Den Download prüfen | SHA-256 gegen `SHA256SUMS.txt` und den Digest von GitHub, dann ein Probestart beider neuen Programme auf diesem Rechner. |
| Neben der alten Version installieren, nie darüber | Entpackt nach `<folder>.update-<version>` neben der Installation (Link-Aufbau unter Linux/macOS: `contextindex-<version>-<rid>` und der Link `current`). |
| Backup erstellen | Die neue Version sichert SQLite (geprüft), bevor sie aktualisiert; PostgreSQL braucht dein `pg_dump` und die Bestätigung <span class="ci-ui" data-key="UpdInstConfirmBackup">Ich habe jede PostgreSQL-Datenbank gesichert (pg_dump)</span>. |
| Stoppen, den Dienst auf den neuen Ordner umstellen, starten | Ein einziger Neustart: Die Ordner werden gewechselt, während kein ContextIndex-Prozess läuft (Windows: ein PowerShell-Hilfsskript, nachdem der Prozess beendet ist); die Dienstverwaltung (Exit-Code 75) oder ContextIndex startet die neue Version. |
| Den alten Ordner als Weg zurück behalten | Aufbewahrt als `<folder>.previous-<version>`; **automatisches Zurücksetzen**, wenn die neue Version nicht startet, einschliesslich der SQLite-Datenbank, die sie aktualisiert hat. |

Was dafür nötig ist und was ContextIndex nie von selbst tut: Das Konto des Servers muss neben der Installation Ordner erstellen und umbenennen
können, und die Dienstverwaltung muss den Prozess neu starten. Die standardmässig gehärtete systemd-Unit hält `/opt` schreibgeschützt, und ein
Windows-Dienst unter `C:\Program Files` kann dort nicht schreiben; deshalb erklärt die Seite, was fehlt, und zeigt die Befehle, die ein
Administrator ausführen kann, oder die manuellen Befehle unten. ContextIndex ändert Berechtigungen oder Dienste nie selbst. Details, alle Zustände
und Meldungen: [Updates: Ein Update installieren](../administration/updates#installing-an-update).

Container werden nie aus der Anwendung aktualisiert: siehe [Docker](#docker) unten.

## Installationspakete (MSI, pkg, deb, rpm) {#installer-packages}

Die Programmdateien einer Installation, die mit einem Installationspaket erfolgte, gehören der Paketverwaltung. Der Updater in der Anwendung
ersetzt sie nicht: **Administration → Updates** zeigt stattdessen den Befehl an ([Updates](../administration/updates)).

**1. Sichern.** Das Paket ändert das Datenverzeichnis des Dienstes nie, aber ein Backup ist dein Weg zurück
([Backup und Wiederherstellung](./backup-and-restore)).

**2. Herunterladen** des Pakets der neuen Version und überprüfen ([Download überprüfen](./verify-download)).

**3. Installieren** mit demselben Befehl wie bei der ersten Installation:

```powershell
# Windows (elevated PowerShell)
msiexec /i contextindex-0.9.0-beta.4-win-x64.msi
```

```bash
# macOS
sudo installer -pkg contextindex-0.9.0-beta.4-osx-arm64.pkg -target /
# Debian, Ubuntu
sudo apt install ./contextindex-0.9.0-beta.4-linux-x64.deb
# Fedora, RHEL and compatible
sudo dnf install ./contextindex-0.9.0-beta.4-linux-x64.rpm
```

Der Installer ersetzt das Programm und startet den Dienst wieder (ein Dienst, den du gestoppt hast, bleibt unter Debian, Ubuntu und RPM-Systemen
gestoppt). In der Paketversion von Debian- und RPM-Systemen wird ein Pre-Release wie `0.9.0-beta.4` als `0.9.0~beta.4` geschrieben; das
Windows-Paket bildet es auf `0.9.201` ab.

**4. Prüfen.** Der neue Webhost aktualisiert die Datenbanken beim Start ([die Migrationsrichtlinie](#the-migration-policy)); `contextindex migrate status`
zeigt den Stand vorher an.

Ein älteres Paket ist ein Downgrade: Das MSI lehnt es ab, und eine ältere Version lehnt eine Datenbank ab, die eine neuere Version aktualisiert hat
(stelle zuerst das Backup wieder her, siehe [Rollback](#rollback)).

## Direkte Installation mit SQLite {#direct-installation-with-sqlite}

Dies ist die standardmässige lokale Installation (Windows, Linux, macOS).

1. **Stoppe** ContextIndex: den Webhost und jeden `contextindex`-Befehl oder MCP-Server, der dasselbe Datenverzeichnis verwendet (schliesse die Sitzung
   deines Coding-Agenten).
2. **Erstelle ein Backup** (empfohlen; der Webhost erstellt vor dem Upgrade auch ein eigenes Backup): `contextindex backup`.
3. **Installiere die neue Version neben der alten**: Entpacke das Archiv in einen neuen Ordner. Entpacke es nie über die laufende
   Installation.
4. **Stelle alles auf den neuen Ordner um**: die geplante Aufgabe, den Windows-Dienst (`sc.exe config ContextIndex binPath= …`, siehe
   [Als Dienst ausführen](../administration/running-as-a-service.md#windows-service)), den `current`-Link der systemd-Unit oder den Launch-Agenten; den `PATH`-Eintrag oder symbolischen Link der
   CLI; den Befehl in deiner MCP-Client-Konfiguration. Wenn du die CLI als [.NET-Tool](../cli/index.md#net-tool) verwendest, aktualisiere sie auf dieselbe
   Version aus den Paketen des neuen Releases (in einen eigenen Ordner heruntergeladen):
   `dotnet tool update -g ContextIndex.Cli --version <new version> --source <folder>`. Tool und Webhost müssen dieselbe Version haben:
   Eine ältere oder neuere CLI lehnt die Datenbank ab.
5. **Starte den neuen Webhost.** Er sichert, überprüft und aktualisiert die Datenbanken und protokolliert dies:

   ```text
   info: ContextIndex.Infrastructure.Persistence.SchemaMigrator[0]
         Verified pre-upgrade backup: <data>/backups/<yyyyMMddTHHmmssZ>-pre-upgrade-<version>
   info: ContextIndex.Infrastructure.Persistence.SchemaMigrator[0]
         Applying <n> database migration(s): <migration>, …
   ```

   Oder führe zuerst `contextindex migrate` mit der neuen CLI aus und starte dann den Webhost.
6. Behalte den alten Ordner, bis du sicher bist; damit kannst du zurückkehren (siehe [Zurücksetzen](#rollback)).

Unter Linux mit der Verzeichnisstruktur der [Serverinstallation](./linux#3-install-as-a-server-systemd-system-service):

```bash
sudo tar -xzf contextindex-<new>-linux-x64.tar.gz -C /opt/contextindex
sudo systemctl stop contextindex
sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex backup
sudo ln -sfn /opt/contextindex/contextindex-<new>-linux-x64 /opt/contextindex/current
sudo systemctl start contextindex
sudo journalctl -u contextindex -f
```

## PostgreSQL: direkte Installation oder Server {#postgresql-direct-installation-or-server}

ContextIndex kann PostgreSQL nicht sichern. Deshalb aktualisiert der Webhost eine PostgreSQL-Datenbank standardmässig **nicht**; er verweigert den Start
und sagt dir, was zu tun ist, während die bisherige Version mit der unveränderten Datenbank weiter funktioniert.

1. **Stoppe alle ContextIndex-Prozesse**, die die Datenbank verwenden.
2. **Sichere** die Verwaltungsdatenbank und jede Projektdatenbank. Die Namen der Projektdatenbanken sind unter Administration → Datenbankverbindungen
   → Projektdatenbanken aufgeführt, oder:

   ```bash
   psql -U contextindex -d postgres -Atc "select datname from pg_database where datname like 'ci_%'"
   pg_dump -U contextindex -Fc -f contextindex.dump contextindex
   pg_dump -U contextindex -Fc -f ci_orders_3f2a9c1b07.dump ci_orders_3f2a9c1b07     # once per project database
   ```

   Sichere auch den Schlüsselbund und `database.json`: `contextindex backup --management-only` kopiert beides und vermerkt, dass die PostgreSQL-Daten
   nicht enthalten sind.
3. **Führe das Upgrade aus** mit der CLI der neuen Version:

   ```bash
   contextindex migrate --confirm-backup
   ```

4. **Starte** den neuen Webhost.

Bei verwalteten Datenbanken mit zeitpunktbezogener Wiederherstellung kann anstelle von Schritt 3 `ContextIndex__Database__Migrations__AutomaticUpgrade=Always` gesetzt werden.

### Mehrere Instanzen oder Orchestratoren {#several-instances-or-orchestrators}

- Führe die Migration **einmal** als separaten Schritt aus, bevor die neuen Webhosts ausgerollt werden (zum Beispiel als Kubernetes-Job oder Bereitstellungsschritt
  mit dem neuen Image, das `contextindex migrate --confirm-backup` ausführt), und setze auf den Webhosts `AutomaticUpgrade=Never`.
- Während eines rollierenden Updates verwenden alte und neue Instanzen kurzzeitig dieselbe Datenbank. Ein Release mit einer nicht abwärtskompatiblen Migration weist
  in seinen Versionshinweisen darauf hin; stoppe dann vor der Migration alle alten Instanzen.
- **Das Zurücksetzen eines Images setzt die Datenbank nicht zurück.** Stelle das Backup wieder her und starte dann die alte Version.

## Docker {#docker}

Das Image ist die Version: Aktualisiere, indem du den neuen Tag pullst und den Container neu erstellst (die Volumes bleiben erhalten). ContextIndex
ändert nie die Dateien in einem Container: Beim Neuerstellen des Containers gingen sie verloren, und unbemerkt liefe wieder das alte Image. Die
Seite **Updates** zeigt diese Befehle für deine Version mit einer Schaltfläche zum Kopieren. Erstelle den Container nach einem Upgrade nie mit
einem **älteren** Tag neu: Die ältere Version lehnt die aktualisierte Datenbank ab; stelle zuerst das vor dem Upgrade erstellte Backup wieder
her ([Zurücksetzen](#rollback)).

### SQLite (`compose.release.yaml`) {#sqlite-composereleaseyaml}

```bash
docker compose -f compose.release.yaml exec contextindex contextindex backup   # optional manual backup into the data volume
# set CONTEXTINDEX_VERSION in .env to the new version (an explicit version, never "latest")
docker compose -f compose.release.yaml pull
docker compose -f compose.release.yaml up -d                                   # recreates the container; the volumes are kept
docker compose -f compose.release.yaml logs contextindex                       # shows the backup and the applied migrations
```

### PostgreSQL (`compose.release.yaml` + `compose.release.postgres.yaml`) {#postgresql-composereleaseyaml--composereleasepostgresyaml}

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F stop contextindex
# back up every database (the superuser is postgres on volumes created with the current files, contextindex on older ones)
docker compose $F exec -T postgres psql -U postgres -d postgres -Atc "select datname from pg_database where datname = 'contextindex' or datname like 'ci_%'"
docker compose $F exec -T postgres pg_dump -U postgres -Fc contextindex > contextindex-pre-upgrade.dump   # repeat for every ci_* database
# set CONTEXTINDEX_VERSION in .env to the new version
docker compose $F pull
docker compose $F run --rm --entrypoint contextindex contextindex migrate --confirm-backup
docker compose $F up -d
```

Bewahre die Dumps ausserhalb der Docker-Volumes auf.

### Docker ohne Compose {#docker-run}

Ein mit `docker run` gestarteter Container ([Schnellstart](./docker#quick-start)) wird mit dem neuen Tag und **denselben** Optionen wie bisher neu erstellt (Ports, Volumes, Umgebung); nur der Tag ändert sich:

```bash
docker pull ghcr.io/context-index/contextindex:<version>
docker exec contextindex contextindex backup                # optional manual backup into the data volume
docker stop contextindex && docker rm contextindex          # the volumes are kept
# start it again with the SAME options as before (ports, volumes, environment), only the tag changes
docker run -d --name contextindex --restart unless-stopped -p 127.0.0.1:5184:8080 \
  -v contextindex-data:/data -v contextindex-models:/data/models --read-only --tmpfs /tmp \
  ghcr.io/context-index/contextindex:<version>
docker logs -f contextindex                                 # shows the backup and the applied migrations
```

### PostgreSQL in Docker: zu einer dedizierten Anwendungsrolle wechseln {#postgresql-in-docker-switch-to-a-dedicated-application-role}

Die aktuellen Compose-Overlays erstellen beim Initialisieren eines PostgreSQL-Volumes eine **dedizierte Anwendungsrolle** (siehe
[Docker](./docker#what-the-init-script-creates)): ContextIndex verbindet sich als `contextindex` mit `CREATEDB`, aber ohne Superuser-Rechte,
und der Superuser `postgres` hat ein eigenes Passwort (`CONTEXTINDEX_DB_SUPERUSER_PASSWORD`).

Volumes, die **vor** dieser Änderung erstellt wurden, funktionieren weiterhin, aber dort verbindet sich ContextIndex noch als Superuser `contextindex` (der
Bootstrap-Superuser des Images; PostgreSQL kann ihm das Superuser-Recht nicht entziehen, und Initialisierungsskripte werden auf einem bestehenden Volume nie ausgeführt). Die
Prüfung <span class="ci-ui" data-key="CheckCreateDatabase">Recht zum Anlegen von Datenbanken</span> der gespeicherten Verbindung zeigt dann
<span class="ci-ui">'contextindex' ist ein Superuser (eine Rolle mit nur CREATEDB genügt und ist sicherer).</span> Um ein solches Volume auf eine
separate Anwendungsrolle umzustellen, zum Beispiel `contextindex_app`:

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"     # from source: F="-f compose.yaml -f compose.postgres.yaml"
docker compose $F stop contextindex
# 1. Back up every database first (pg_dump as above, with -U contextindex).
# 2. The application role (a new, different password) and pgvector in template1, as the existing superuser:
docker compose $F exec -T -e APP_PASSWORD='<new application password>' postgres psql -U contextindex -d postgres -v ON_ERROR_STOP=1 <<'SQL'
\getenv app_password APP_PASSWORD
CREATE ROLE contextindex_app LOGIN CREATEDB NOSUPERUSER NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD :'app_password';
\connect template1
CREATE EXTENSION IF NOT EXISTS vector;
SQL
# 3. Hand the management database and every project database (ci_*) to it, with everything ContextIndex created in them.
#    With a runtime role in the saved PostgreSQL connection add: -v runtime_user=<runtime role>
for db in $(docker compose $F exec -T postgres psql -U contextindex -d postgres -Atc "SELECT datname FROM pg_database WHERE datname = 'contextindex' OR datname LIKE 'ci\_%'"); do
  docker compose $F exec -T postgres psql -U contextindex -d "$db" -v ON_ERROR_STOP=1 -v new_owner=contextindex_app < docker/postgres/transfer-ownership.sql
done
```

Danach:

1. Setze in `.env`: `CONTEXTINDEX_DB_USER=contextindex_app`, `CONTEXTINDEX_DB_PASSWORD=<new application password>` und
   `CONTEXTINDEX_DB_SUPERUSER_PASSWORD=<the previous CONTEXTINDEX_DB_PASSWORD>` (der Superuser `contextindex` behält sein Passwort; die
   Variable wird nur beim Initialisieren eines Volumes gelesen).
2. Starte erneut: `docker compose $F up -d`.
3. Bearbeite die gespeicherte PostgreSQL-Verbindung (**Administration → Datenbankverbindungen**): <span class="ci-ui" data-key="ProvisioningUser">Bereitstellungsbenutzer</span>
   `contextindex_app` mit dem neuen Passwort, dann <span class="ci-ui" data-key="RetestConnection">Gespeicherte Verbindung erneut testen</span>. Alle Prüfungen sind erfolgreich, und der
   Superuser-Hinweis verschwindet.
4. Ändere optional das Passwort des Superusers (`ALTER ROLE contextindex PASSWORD '…'`), da ContextIndex es bisher kannte.

`docker/postgres/transfer-ownership.sql` überträgt die Datenbank, ihre Tabellen, Views, Sequenzen, Funktionen, Typen und Schemas (nicht die
Objekte von Erweiterungen wie pgvector) und kann gefahrlos erneut ausgeführt werden.

## Zurücksetzen {#rollback}

Das Zurücksetzen stellt den Zustand vor dem Upgrade wieder her; Änderungen nach dem Upgrade gehen verloren. Die alte Version lehnt eine aktualisierte
Datenbank ab (<span class="ci-msg">The management database was upgraded by a newer ContextIndex version: …</span>), deshalb muss zuerst das Backup
wiederhergestellt werden.

**SQLite (direkt oder Docker):** Stoppe jeden Prozess und stelle dann aus dem Backup-Ordner wieder her
(`<data>/backups/<timestamp>-pre-upgrade-<version>`):

```bash
contextindex backup verify <backup-folder>          # hashes and SQLite integrity; works with the new or the old version
cp <backup-folder>/management/contextindex.db <data>/contextindex.db
rm -f <data>/contextindex.db-wal <data>/contextindex.db-shm
cp -r <backup-folder>/keys/. <data>/keys/            # only if the key ring changed or was lost
cp <backup-folder>/database.json <data>/             # if present
# project databases from a manual backup: cp <backup-folder>/projects/*.db <data>/projects/ (and remove their -wal/-shm files)
```

Später aktualisierte Projektdatenbanken haben eigene Kopien unter `<data>/projects/backups/<name>.v<version>.<timestamp>.db`. Starte dann die
alte Version (Docker: Setze `CONTEXTINDEX_VERSION` zurück und führe `docker compose up -d` aus).

**PostgreSQL:** Stoppe jeden Prozess, stelle die Dumps wieder her (`pg_restore --clean --if-exists -d contextindex contextindex.dump`, entsprechend für
jede Projektdatenbank), stelle bei Bedarf `keys/` und `database.json` wieder her und starte dann die alte Version.

## Unterbrochene Upgrades {#interrupted-upgrades}

| Unterbrechung | Zustand | Was zu tun ist |
|---|---|---|
| Während des Backups | Ein Ordner `<name>.partial` im Backup-Ordner; die Datenbank ist unverändert | Starte erneut; lösche den `.partial`-Ordner. |
| Nach dem Backup, während der Migration | Jede Migration ist eine Transaktion: Die Datenbank befindet sich auf dem Stand der letzten abgeschlossenen Migration | Starte erneut; die veraltete Migrationssperre wird automatisch entfernt und ein neues Backup wird erstellt. |
| Während des Upgrades einer Projektdatenbank | Die Transaktion wurde zurückgerollt: Die bisherige Version ist intakt | Starte erneut. |
| Der Prozess wurde beendet, während er die Schemasperre hielt | Das Betriebssystem oder der Server gibt die Sperre frei | Starte erneut. |

## Meldungen {#messages}

| Meldung | Wer sie anzeigt | Lösung |
|---|---|---|
| <span class="ci-msg">The PostgreSQL management database needs an upgrade to this ContextIndex version (…; pending migrations: …). ContextIndex cannot back up PostgreSQL itself: back up the database (pg_dump -Fc), then run 'contextindex migrate --confirm-backup' (Docker: docker compose run --rm --entrypoint contextindex contextindex migrate --confirm-backup), or set ContextIndex:Database:Migrations:AutomaticUpgrade=Always if backups are guaranteed otherwise. The previous version keeps working with the unchanged database.</span> | Webhost beim Start | [Vorgehen für PostgreSQL](#postgresql-direct-installation-or-server) |
| <span class="ci-msg">Pending migrations: …. ContextIndex cannot back up PostgreSQL databases. Back up the management database and the project databases (pg_dump -Fc), then repeat with --confirm-backup.</span> | `contextindex migrate` | Erstelle ein Backup und füge dann `--confirm-backup` hinzu. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). Ordinary commands never upgrade an existing database: run 'contextindex migrate' (or start the web host) first.</span> | Andere CLI-Befehle | Führe `contextindex migrate` aus oder starte den Webhost einmal. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | Lokaler MCP-Server | Meistens: Der Agent startet weiterhin die **neue** CLI, während der Webhost der alten Version läuft, oder umgekehrt. Starte den neuen Webhost einmal. |
| <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | Lokaler MCP-Server | Der MCP-Server verwendet ein anderes Datenverzeichnis als der Webhost (setze `ContextIndex__DataDirectory` in der MCP-Konfiguration), oder ContextIndex wurde noch nie gestartet. |
| <span class="ci-msg">The database schema needs an upgrade (pending migrations: …), and automatic migrations are disabled (ContextIndex:Database:Migrations:AutomaticUpgrade=Never). Run 'contextindex migrate' first.</span> | Webhost mit `AutomaticUpgrade=Never` | Führe `contextindex migrate` aus. |
| <span class="ci-msg">The management database was upgraded by a newer ContextIndex version: it contains migrations this version (…) does not know (…). Downgrading is not supported. Install the newer version again, or restore the backup made before the upgrade (see docs/UPGRADING.md, 'Rollback').</span> | Jeder Prozess einer älteren Version | Verwende die neuere Version oder [setze zurück](#rollback). |
| <span class="ci-msg">The configured database contains tables but no ContextIndex migration history. Use an empty database or the database of a ContextIndex installation.</span> | Jeder Prozess | Die Verbindung verweist auf eine Datenbank einer anderen Anwendung. Verwende eine leere Datenbank. |
| `error: project '…' (…): …` und `… project database(s) could not be checked or upgraded; the projects stay unavailable until this is fixed.` | `contextindex migrate` | Bei den genannten Projektdatenbanken ist ein Fehler aufgetreten (nicht erreichbar, neuer, ungültig): Beachte die jeweilige Meldung. |

## Versionshinweise zum Laufzeitwechsel {#release-notes-of-the-runtime-change}

ContextIndex läuft auf **.NET 11** (zuvor auf .NET 10). Die Release-Archive enthalten die Laufzeitumgebung, deshalb ändert sich auf deinem
Rechner nichts. Das Container-Image wechselte von Ubuntu 24.04 auf Ubuntu 26.04 (`mcr.microsoft.com/dotnet/aspnet:11.0`) und läuft weiterhin als UID
1654 auf Port 8080 mit `/data`; Volumes und `.env`-Dateien müssen nicht geändert werden. Builds aus dem Quellcode benötigen das .NET 11 SDK.

## Verwandte Seiten {#related-pages}

- [Sicherung und Wiederherstellung](./backup-and-restore)
- [contextindex migrate](../cli/migrate) und [contextindex backup](../cli/backup)
- [Updates](../administration/updates): die Update-Prüfung in der Oberfläche
