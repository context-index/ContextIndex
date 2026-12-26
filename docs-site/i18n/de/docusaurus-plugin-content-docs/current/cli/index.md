---
title: "CLI-Referenz"
description: "Der Befehl contextindex: woher er stammt, wie er das Datenverzeichnis und die Datenbank findet, seine Optionen, seine Ausgabe und seine Exitcodes."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

`contextindex` ist das Befehlszeilentool von ContextIndex. Alles, was ein Administrator oder Benutzer in der Weboberfläche tun kann, lässt sich
auch damit erledigen: Projekte und ihre Ordner, Indizierungsläufe, die Suche und die Wissensansichten, Benutzer, Berechtigungen und API-Schlüssel, Embedding-
und Chat-Modelle mit ihrer Hardware, Überwachung, Protokolle, das Audit-Protokoll, Einstellungen, Benachrichtigungen, Updates und Plugins. Ausserdem führt es den lokalen
MCP-Server für Coding-Agenten aus, erstellt den ersten Administrator, stellt Konten wieder her, migriert die Datenbanken und erstellt verifizierte Backups.

Es arbeitet in zwei Modi:

- **Lokaler Modus** (der Standard): im selben Prozess, **direkt auf dem Datenverzeichnis und der Datenbank**. Er benötigt keinen Server, keinen API-Schlüssel und
  keine Anmeldung: Wer ihn mit Zugriff auf das Datenverzeichnis ausführen kann, handelt als lokaler Administrator. Eine Web-App, die gleichzeitig
  mit demselben Datenverzeichnis läuft, sieht die Änderungen (siehe [Parallel zur Web-App ausführen](#running-next-to-the-web-app)).
- **Remote-Modus**: Mit `--server <url>` (oder `CONTEXTINDEX_SERVER`) ruft der Befehl die HTTP-API eines laufenden Servers mit einem API-Schlüssel auf
  ([Remote-Modus](./remote-mode.md)). Befehle, die ändern, was ein laufender Server im Arbeitsspeicher hält (Geräte, geladene Modelle, Indizierungsläufe,
  Protokolle, die Anmelderichtlinie, Benachrichtigungskanäle, Überwachung), funktionieren nur auf diese Weise.

Jeder Befehl ist mit seinen Optionen, seinem Modus, seinem Endpunkt und seinen Audit-Einträgen in der [Befehlsreferenz](./reference.mdx) aufgeführt, die aus
dem Tool selbst generiert wird.

## Befehle {#commands}

Befehle haben die Form `contextindex <noun> <verb> [arguments] [options]`. Die Gruppen (alle Befehle: [Befehlsreferenz](./reference.mdx)):

| Gruppe | Umfang | Modus | Seite |
|---|---|---|---|
| `mcp` | Der lokale, schreibgeschützte MCP-Server auf stdin/stdout für Coding-Agenten | lokal | [contextindex mcp](./mcp.md) |
| `index`, `indexing status`, `runs …` | Projekte indizieren (in diesem Prozess oder als Läufe, die auf dem Server eingereiht werden); Laufstatus mit Live-Fortschritt, Protokoll, Diagnosen, Abbrechen, Wiederholen | beide / remote | [contextindex index](./index-command.md) |
| `search`, `documents …`, `entities …`, `tables show`, `graph …`, `reports …` | Die Suche und die Wissensansichten | beide / remote | [contextindex search](./search.md) |
| `projects …` | Projekte erstellen, anzeigen, ändern, aktivieren, deaktivieren und entfernen; Ordner, Dateiregeln, Verknüpfungen, Git, Struktur, Embedding-Modell, Datenbank | beide / remote | [contextindex projects](./projects.md) |
| `api-keys …` | API-Schlüssel erstellen (Benutzer, Scopes, Ablauf), auflisten und widerrufen | beide | [Remote-Modus](./remote-mode.md#api-keys) |
| `users …`, `permissions …`, `sign-in …`, `oauth-clients …` | Benutzer, Projektberechtigungen, die Anmelderichtlinie, OAuth-Clients; `setup-admin`, `reset-password`, `unlock`, `reset-sign-in-methods` | beide / remote | [Benutzer](./users.md) |
| `account …`, `alerts …` | Deine eigenen Benachrichtigungen, Sprache und Nutzung; die Benachrichtigungsglocke | remote | [Befehlsreferenz](./reference.mdx#account) |
| `models …`, `embedding …` | Embedding-Modelle (Katalog und Hugging Face), Profile, Hardware (Geräte, Gerätebindung, Entladen im Leerlauf, Laden und Entladen), DirectML | beide / remote | [contextindex models](./models.md) |
| `chat …` | Unterhaltungen und die Chat-Modelle (Download, Laden, Auswerfen, Geräte, Einstellungen, Geheimnisse) | remote | [Befehlsreferenz](./reference.mdx#chat) |
| `monitoring …`, `logs …`, `observability …`, `audit …` | Überwachung, der Protokollspeicher, Telemetrieexport, das Audit-Protokoll | remote (audit: beide) | [Befehlsreferenz](./reference.mdx#monitoring) |
| `settings …`, `notifications …`, `updates …`, `usage-statistics …`, `database …`, `connectors …`, `storage …`, `source-policy …`, `support` | Administration | beide / remote | [Befehlsreferenz](./reference.mdx#settings) |
| `plugins …` | Plugin-Pakete, Freigaben, Lizenzen, Herausgeberschlüssel | beide / remote | [contextindex plugins](./plugins.md) |
| `token-analytics …`, `diagnostics`, `extensions …`, `top-bar …`, `ui-contributions …`, `cloud …` | Token-Analyse, Diagnose, Erweiterungspunkte und Beschleunigung, die obere Leiste, Plugin-Seiten und -Aktionen, ContextIndex Cloud | siehe Referenz | [Befehlsreferenz](./reference.mdx#token-analytics) |
| `setup-token`, `migrate`, `backup`, `info`, `version`, `service …` | Einrichtung, Schemamigrationen, Backups, Installationsdetails, der Dienst | lokal | [contextindex migrate](./migrate.md), [backup](./backup.md), [info](./info.md), [service](./service.md) |
| `help`, `--help`, `-h` | Den Hilfetext ausgeben | – | [unten](#usage-text) |

## Bezugsquellen {#where-to-get-it}

| Installation | Die CLI | Aufruf |
|---|---|---|
| Release-Archiv (Windows, Linux, macOS) | Der Ordner `cli/` im Archiv, neben `web/`. Eigenständig: keine .NET-Installation erforderlich. | `cli/contextindex` (Windows: `cli\contextindex.exe`) |
| .NET-Tool (`win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-arm64`) | Die Pakete `ContextIndex.Cli*.nupkg` des Releases, installiert mit `dotnet tool install` ([unten](#net-tool)). Frameworkabhängig: benötigt das .NET 11 SDK. | `contextindex` (nach einer globalen Installation im `PATH`) |
| Docker-Image | In `/app/cli` enthalten, mit einem `contextindex`-Wrapper im `PATH` des Containers | `docker compose exec contextindex contextindex <command>` |
| Aus dem Quellcode | Das Projekt `src/ContextIndex.Cli` (Assemblyname `contextindex`) | `dotnet run --project src/ContextIndex.Cli -- <command>` |
| Eigener Build | `dotnet publish src/ContextIndex.Cli -c Release -o <dir>` (frameworkabhängig: benötigt die ASP.NET-Core-11-Laufzeit) | `<dir>/contextindex` |

### Als .NET-Tool {#net-tool}

Wo das .NET 11 SDK installiert ist (Entwicklungsrechner), lässt sich die CLI als .NET-Tool mit dem Befehl `contextindex` installieren. Es ist
dasselbe Programm wie in `cli/` der Archive, aber frameworkabhängig: Es läuft mit den Laufzeiten von .NET 11 und ASP.NET Core 11 aus dem SDK, und
`dotnet tool update` ersetzt es.

Jedes Release enthält sechs Pakete: `ContextIndex.Cli.<version>.nupkg` (das Paket, das du bei der Installation angibst) und ein Paket pro
Plattform, `ContextIndex.Cli.<rid>.<version>.nupkg` für `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64` und `osx-arm64`, mit ausschliesslich den
nativen Bibliotheken dieser Plattform (ONNX Runtime, SQLite). `dotnet tool install` wählt das passende aus. Lade daher alle sechs (oder zumindest das
erste und das deiner Plattform) in einen Ordner herunter und verifiziere sie (`sha256sum -c SHA256SUMS.txt --ignore-missing` und die Signatur von `SHA256SUMS.txt`,
[Download verifizieren](../installation/verify-download.md#net-tool)).

| Aufgabe | Befehl |
|---|---|
| Installieren | `dotnet tool install -g ContextIndex.Cli --version 0.9.0-beta.1 --source <folder>` (Vorabversionen benötigen die genaue `--version`) |
| Aktualisieren | `dotnet tool update -g ContextIndex.Cli --version 0.9.0-beta.2 --source <folder of the new release>` |
| Prüfen | `contextindex --version` |
| Deinstallieren | `dotnet tool uninstall -g ContextIndex.Cli` |

Verwende **`--source <folder>`**: Damit wird nur aus den heruntergeladenen Paketen installiert. Das funktioniert offline und kann kein gleichnamiges
Paket aus einem anderen Feed beziehen. `--add-source <folder>` funktioniert ebenfalls, fragt aber auch die konfigurierten Feeds wie nuget.org ab; dort sind
die Pakete nicht veröffentlicht. `--tool-path <dir>` statt `-g` installiert in einen Ordner deiner Wahl.

Das Tool verwendet dasselbe Datenverzeichnis wie der Webhost und die CLI aus dem Archiv (`--data`, `ContextIndex__DataDirectory` oder den
Plattformstandard). Halte das Tool und den Webhost auf **derselben Version**: Reguläre Befehle und der stdio-MCP-Server aktualisieren niemals ein
bestehendes Datenbankschema und lehnen ein neueres ab ([Schemaregeln](#schema-rules), [Upgrade](../installation/upgrading.md)). Für andere
Plattformen (zum Beispiel `osx-x64` oder Alpine/musl) gibt es kein Tool-Paket; verwende die Archive oder erstelle einen Build aus dem Quellcode.

:::tip[Zum PATH hinzufügen]

Coding-Agenten starten `contextindex mcp` selbst. Gib ihnen entweder den vollständigen Pfad der ausführbaren Datei oder füge den Ordner `cli` der
Installation zum `PATH` hinzu, damit der einfache Befehl `contextindex` in jeder Shell funktioniert. [Die CLI installieren](./install.md)
zeigt, wie das unter Windows, Linux, macOS und in Docker geht und was zu tun ist, wenn der Befehl *nicht erkannt* wird.

:::

Im Docker-Image führt der Wrapper `dotnet /app/cli/contextindex.dll` mit der Umgebung des Containers aus. Das Datenverzeichnis ist dort
`/data` (`ContextIndex__DataDirectory=/data`), sodass ein Befehl im Container mit denselben Daten wie die Web-App arbeitet:

```bash
docker compose exec contextindex contextindex info
docker compose exec contextindex contextindex models download
```

## Verwendung {#usage}

```text
contextindex <command> [arguments] [options]
```

### Argumente und Optionen {#arguments-and-options}

- Ein Befehl besteht aus einem bis drei Wörtern (`index`, `projects add`, `embedding hardware pin`); der längste Befehl, der zu den ersten Wörtern passt,
  gewinnt. Jedes weitere Wort, das nicht mit `--` beginnt, ist ein Positionsargument (zum Beispiel die Projekt-IDs von `index` oder die
  Wörter einer `search`-Abfrage).
- `--name value` und `--name=value` setzen eine Option. Jeder Befehl weiss, welche seiner Optionen **Flags** (ohne Wert) sind, sodass ein Flag niemals
  das nächste Wort übernimmt. `--flag=value` ist ein Fehler (<span class="ci-msg">error: The option '--json' takes no value.</span>).
- Bei einer zweimal angegebenen Option gilt der **letzte** Wert, ausser bei den Optionen, die in der Referenz als *wiederholbar* gekennzeichnet sind (zum Beispiel `--folder`).
- **Unbekannte Optionen sind Fehler.** Jeder Befehl akzeptiert nur seine eigenen Optionen sowie die globalen. Jede andere Option und eine Option
  ohne ihren Wert stoppen den Befehl, bevor er etwas ausführt, mit der Hilfe des Befehls und Exitcode `2`:
  <span class="ci-msg">error: Unknown option '--projct' for 'search'. Its options: --project, --mode, --limit, ….</span>,
  <span class="ci-msg">error: Unknown option '--full': 'mcp' has no options.</span> oder
  <span class="ci-msg">error: The option '--project' needs a value.</span>
- `contextindex <command> --help` gibt die Verwendung, den Modus, den Endpunkt, die Audit-Einträge und die Optionen des Befehls aus (Exitcode `0`);
  `contextindex <noun>` allein führt `<noun> list` aus, wo es einen solchen Befehl gibt (`projects`, `models`, `plugins`), andernfalls listet es die Befehle des Substantivs auf.
- Optionen können überall nach dem Befehl stehen; `--data`, `--server` und `--api-key-file` auch davor.
- Destruktive Befehle fragen vor dem Ausführen nach, wie die Bestätigungsdialoge der Weboberfläche. Ohne Terminal (Skripte, umgeleitete
  Eingabe) benötigen sie `--yes`; eingetippte Bestätigungen der Oberfläche (eine Projekt-ID, `DELETE`, `CHANGE ALL`, eine Plugin-ID) werden an der Eingabeaufforderung eingetippt
  oder durch `--yes` ersetzt.

:::warning[Pfade und Abfragen in Anführungszeichen setzen]

Setze Werte, die Leerzeichen, Semikolons oder Shell-Zeichen enthalten, in Anführungszeichen, zum Beispiel `--folder "docs=C:\My docs;kind=documentation"`. In
PowerShell und bash beendet ein `;` ausserhalb von Anführungszeichen den Befehl.

:::

### Globale Optionen {#global-option}

| Option | Wirkung |
|---|---|
| `--data <dir>` | Lokaler Modus: das Datenverzeichnis für diesen Aufruf. Es überschreibt `ContextIndex__DataDirectory` und `CONTEXTINDEX_DATA`. |
| `--server <url>` | Remote-Modus: die Adresse des Servers (Standard `CONTEXTINDEX_SERVER`). Nicht zusammen mit `--data`. |
| `--api-key-file <file>` | Remote-Modus: eine Datei mit dem API-Schlüssel (Standard `CONTEXTINDEX_API_KEY`). Der Schlüssel ist nie eine Option auf der Befehlszeile. |
| `--json` | Das Ergebnis als JSON ausgeben (im Remote-Modus das JSON der API). Jeder lesende Befehl hat diese Option. |
| `--yes` | Eine destruktive Aktion ohne Rückfrage bestätigen (Skripte). |
| `--help` | Die Hilfe des Befehls anzeigen. |

### Hilfetext {#usage-text}

`contextindex help`, `contextindex --help` und `contextindex -h` geben den Hilfetext aus und enden mit Exitcode `0`; `contextindex`
ohne Befehl gibt ihn ebenfalls aus, endet aber mit Exitcode `1`. Er listet jeden Befehl mit seinem Modus (`L` lokal, `R` remote, `LR` beide)
und seiner Zusammenfassung auf, generiert aus denselben Definitionen wie die [Befehlsreferenz](./reference.mdx). Ein unbekannter Befehl gibt
<span class="ci-msg">error: Unknown command '&lt;command&gt;'.</span> gefolgt vom Hilfetext aus, Exitcode `2`.

```text
ContextIndex command-line tool

Usage: contextindex <command> [arguments] [options]

Commands (contextindex <command> --help shows the options of a command; L = local, R = remote mode):

  mcp                                          L   Run the local read-only MCP server on stdio (for coding agents).

  index [project ...]                          LR  Index projects: in this process (local), or queue runs on the server (remote; --wait follows them).

  search <query>                               LR  Search the index (hybrid, keyword or semantic).
  …
```

## Konfiguration {#configuration}

Die CLI liest ihre Konfiguration nur aus **Umgebungsvariablen** und `--data`. `appsettings.json` liest sie **nicht** (weder
ihre eigene noch die der Web-App) und akzeptiert keine Überschreibungen mit `--Section:Key=value`. Einstellungen, die ein Administrator in der
`appsettings.json` der Web-App hinterlegt hat, müssen für die CLI als Umgebungsvariablen erneut angegeben werden; andernfalls verwendet die CLI ihre Standardwerte.

Umgebungsvariablen verwenden die übliche .NET-Form: `ContextIndex__Database__Provider` entspricht dem Schlüssel `ContextIndex:Database:Provider`. Jeder
Schlüssel der [Konfigurationsreferenz](../administration/configuration-reference.mdx) lässt sich auf diese Weise setzen. Die wichtigsten für
die CLI:

| Variable | Verwendungszweck |
|---|---|
| `ContextIndex__DataDirectory` | Das Datenverzeichnis (durch `--data` überschrieben). Darin enthaltene `%VARIABLES%` werden expandiert. |
| `CONTEXTINDEX_DATA` | Das Datenverzeichnis, wenn weder `--data` noch `ContextIndex__DataDirectory` gesetzt ist. |
| `ContextIndex__Database__Provider` | `Sqlite` oder `PostgreSql`. Wenn diese Variable (oder eine Verbindungszeichenfolge) gesetzt ist, gilt die Datenbank als „durch Konfiguration festgelegt“. |
| `ContextIndex__Database__ConnectionString` | Die Verwaltungsdatenbank. Für `PostgreSql` erforderlich; ohne diese Variable stoppt die CLI mit <span class="ci-msg">A connection string is required for PostgreSQL (ContextIndex__Database__ConnectionString).</span> |
| `ContextIndex__Database__Migrations__BackupDirectory` | Ziel für `backup` und die Backups von `migrate` vor einem Upgrade (Standard `<data>/backups`). |
| `ContextIndex__Database__Migrations__LockTimeoutSeconds` | Wie lange `migrate` auf einen anderen Prozess wartet, der das Schema ändert (Standard `120`). |
| `ContextIndex__DataProtection__CertificatePath`, `ContextIndex__DataProtection__CertificatePassword` | Das PFX-Zertifikat, das den Schlüsselbund im Ruhezustand verschlüsselt. Es muss dasselbe sein wie das der Web-App. |
| `ContextIndex__Plugins__Enabled` | Laden von Plugins, in der Standardeinstellung eingeschaltet; `plugins install` wird abgelehnt, solange der Wert `false` ist. |
| `ContextIndex__AllowedSourceRoots__0`, `__1`, … | Die zulässigen Quell-Stammordner, anhand derer `projects add` die Ordner prüft. |
| `ContextIndex__Models__DownloadBaseUrl` | Ein Mirror für `models download`. |
| `CONTEXTINDEX_ADMIN_PASSWORD` | Das Passwort für `setup-admin` und `reset-password`, ohne Eingabeaufforderung. |
| `CONTEXTINDEX_USER_PASSWORD` | Das Passwort für `users create`, ohne Eingabeaufforderung. |
| `CONTEXTINDEX_SECRET` | Der Wert für `sign-in secret-set`, `chat secrets set` und `notifications set --smtp-password`, ohne Eingabeaufforderung. |
| `CONTEXTINDEX_DB_CONNECTION_STRING` | Die Verbindungszeichenfolge von `database test` und `database select` mit `--connection-string`. |
| `CONTEXTINDEX_DB_PASSWORD`, `CONTEXTINDEX_DB_RUNTIME_PASSWORD` | Die Passwörter für `connectors save`, damit sie nicht in der Connector-Datei stehen. |
| `CONTEXTINDEX_SERVER`, `CONTEXTINDEX_API_KEY` | Remote-Modus: der Server und der API-Schlüssel ([Remote-Modus](./remote-mode.md)). |
| `Logging__LogLevel__ContextIndex` | Mehr Protokollausgabe, zum Beispiel `Information` oder `Debug` (Standard: nur Warnungen und Fehler). |

### Das Datenverzeichnis {#the-data-directory}

Die Auswahl erfolgt in dieser Reihenfolge:

1. `--data <dir>`;
2. `ContextIndex__DataDirectory`;
3. `CONTEXTINDEX_DATA`;
4. der Plattformstandard: Windows `%LOCALAPPDATA%\ContextIndex`, macOS `~/Library/Application Support/ContextIndex`, Linux
   `$XDG_DATA_HOME/contextindex`, andernfalls `~/.local/share/contextindex`.

Der Standard hängt vom **Benutzer** ab, der den Befehl ausführt. Wenn die Web-App als Dienst unter einem anderen Konto oder mit einem in ihrer Konfiguration
festgelegten Datenverzeichnis läuft, gib der CLI dasselbe Verzeichnis mit `--data` oder `ContextIndex__DataDirectory` an. Unter
[Das Datenverzeichnis](../administration/data-directory.md) erfährst du, was der Ordner enthält.

Jeder lokale Befehl schreibt das verwendete Verzeichnis auf die Standardfehlerausgabe (`Local mode, data directory: …`). Die CLI sucht
ausserdem nach einem ContextIndex-Dienst auf diesem Computer (Windows-Dienst, systemd-Unit oder launchd-Daemon). Verwendet der Dienst ein
anderes Verzeichnis, gilt:

- Ein Befehl, der Daten ändert, wird ohne `--data`, `ContextIndex__DataDirectory` oder `CONTEXTINDEX_DATA` **nicht ausgeführt**
  (Exit-Code `2`).
- Ein Befehl, der nur liest, und jeder Befehl mit einem von dir gewählten Verzeichnis läuft mit einer `warning:`, dass der Dienst dieses
  Verzeichnis nicht sieht.

Der Standard wechselt nicht auf das Verzeichnis des Dienstes, weil dessen Schlüsselring und Dateirechte dem Dienstkonto gehören. Um die
laufende Installation zu erreichen, verwende den [Remote-Modus](./remote-mode.md).

### Die Datenbank {#the-database}

Die CLI verwendet dieselbe Datenbank wie die Web-App, ausgewählt in dieser Reihenfolge:

1. **Konfiguration**: `ContextIndex__Database__Provider` und/oder `ContextIndex__Database__ConnectionString` sind gesetzt;
2. **`database.json`** im Datenverzeichnis: die bei der Ersteinrichtung oder unter *Administration → Datenbank* gespeicherte Auswahl. Deren
   Verbindungszeichenfolge ist mit dem Schlüsselbund in `<data>/keys` verschlüsselt;
3. **Standard**: SQLite in `<data>/contextindex.db`.

`contextindex info` zeigt an, welche der drei Quellen zutrifft (`databaseSource`: `configuration`, `database.json` oder `default`).

:::warning[Gleiches Konto, gleiche Schlüssel]

Die CLI entschlüsselt `database.json` mit dem Schlüsselbund der Installation. Unter Windows sind die Schlüssel mit DPAPI für das **Benutzerkonto**
geschützt, das sie erstellt hat (sofern kein Zertifikat konfiguriert ist): Führe die CLI unter dem Konto des Dienstes der Web-App aus, andernfalls
kann der Schlüsselbund nicht gelesen werden. Konfiguriere unter Linux und macOS denselben `ContextIndex__DataProtection__CertificatePath` wie für die
Web-App.

:::

### Schemaregeln {#schema-rules}

Die meisten Befehle dürfen eine neue, leere Datenbank **erstellen**, aber niemals eine bestehende **aktualisieren**. Wenn die Datenbank von einer älteren
Version geschrieben wurde, stoppen sie mit <span class="ci-msg">The database schema is older than this ContextIndex version (&lt;version&gt;; pending
migrations: &lt;list&gt;). Ordinary commands never upgrade an existing database: run 'contextindex migrate' (or start the web host)
first.</span> Eine Datenbank aus einer **neueren** Version wird von jedem Befehl abgelehnt. Nur `migrate` (und die Web-App) führt Upgrades durch;
`migrate status` und `backup` funktionieren mit alten, neuen und noch nicht initialisierten Datenbanken. `mcp` erstellt oder ändert niemals eine Datenbank. Details
unter [contextindex migrate](./migrate.md).

## Ausgabe {#output}

- Ergebnisse gehen an die **Standardausgabe**: Klartext (Tabellen und Zeilen der Form `name: value`) oder JSON mit `--json` (jeder lesende Befehl; im Remote-Modus
  das JSON der API). `info` gibt immer JSON aus.
- **Warnungen** (Zeilen, die mit `warning: ` beginnen), **Fehler** (`error: `), Hinweise (`note: `), Fortschrittsanzeigen, Eingabeaufforderungen und sämtliche Protokollausgaben gehen an die
  **Standardfehlerausgabe**. Wenn du die Standardausgabe umleitest, erfasst du daher nur die Ergebnisse; `api-keys create` gibt dort nur den geheimen Wert aus.
- Protokollebene: standardmässig Warnungen und Fehler. Mehr Details: `Logging__LogLevel__ContextIndex=Information`.
- Die Texte sind auf Englisch; die CLI verwendet die Sprachen der Benutzeroberfläche nicht.

## Exitcodes {#exit-codes}

| Code | Bedeutung |
|---|---|
| `0` | Erfolg. Auch: `help`, `--help`, `-h`; eine Suche ohne Ergebnisse; `index`, wenn jedes Projekt mit *Succeeded* oder *CompletedWithErrors* abgeschlossen wurde. |
| `1` | Kein Befehl angegeben (der Hilfetext wird ausgegeben). `index`: Mindestens ein Projekt ist fehlgeschlagen, wurde abgebrochen oder wurde von einem anderen Prozess indiziert. `runs show --watch`: Der Lauf war nicht erfolgreich. `models verify`: Eine Datei fehlt oder hat die falsche Prüfsumme. `models delete`: Das Modell ist nicht installiert. `migrate`: Eine Projektdatenbank konnte nicht geprüft oder aktualisiert werden. Eine Bestätigungsabfrage wurde mit Nein beantwortet. |
| `2` | Der Befehl konnte nicht ausgeführt werden; eine Zeile mit `error: …` erklärt den Grund (unbekannter Befehl, unbekannte Option oder eine Option ohne ihren Wert, fehlendes Argument, Validierungsfehler, nicht gefunden, Konflikt, abgelehnte Migration, fehlgeschlagenes Backup, ein anderer Datenbankfehler, ein fehlendes `--yes` ohne Terminal, …). `migrate status`: Die Datenbank stammt aus einer neueren Version. |
| `3` | Ein **Server konnte nicht erreicht werden** oder hat nicht rechtzeitig geantwortet: der PostgreSQL-Datenbankserver, der Host für Modelldownloads oder im Remote-Modus der ContextIndex-Server (auch bei seinen Antworten `5xx` und `429`). Eine Zeile mit `error:` nennt, was nicht erreicht werden konnte und was zu prüfen ist, zum Beispiel <span class="ci-msg">error: Cannot reach the database server: …. Check that the server is running and reachable and the connection settings (ContextIndex__Database__ConnectionString, or database.json in the data directory), then try again.</span> Ein späterer erneuter Versuch kann helfen. |
| `4` | Remote-Modus: Der Server hat den API-Schlüssel (`401`: unbekannter, abgelaufener oder widerrufener Schlüssel, deaktivierter Eigentümer) oder dessen Berechtigung (`403`: zum Beispiel ein Schlüssel ohne den Scope `write` oder `admin`) abgelehnt. |
| `service status` | `3`: installiert, aber nicht ausgeführt; `4`: nicht installiert (siehe [contextindex service](./service.md#exit-codes)). |

Skripte können sich bei Erfolg auf `0` verlassen, bei `3` einen erneuten Versuch starten, bei `4` den Schlüssel prüfen und bei jedem anderen Code die Ausgabe lesen.

## Parallel zur Web-App ausführen {#running-next-to-the-web-app}

- Die **Indizierung** verwendet dieselbe Sperre pro Projekt wie die Web-App (eine Datei in `<data>/locks`), sodass ein Projekt niemals von zwei
  Prozessen gleichzeitig indiziert wird. `contextindex index` überspringt ein Projekt, das die Web-App gerade indiziert, und gibt einen entsprechenden Hinweis aus;
  `contextindex index --server …` reiht den Lauf stattdessen auf dem Server ein.
- **Projekte und Einstellungen**, die im lokalen Modus geändert werden, werden einer Web-App auf demselben Datenverzeichnis **signalisiert**: Die CLI schreibt eine kleine Datei
  in `<data>/signals`, die Web-App liest sie innerhalb von zwei Sekunden und reagiert so, als wäre die Änderung in ihrer Oberfläche vorgenommen worden (sie aktualisiert ihre
  Ordnerüberwachung, reiht einen Lauf wegen Konfigurationsänderung ein, bricht die Läufe eines entfernten Projekts ab, lädt die Systemeinstellungen neu). Benutzer,
  Berechtigungen und API-Schlüssel werden bei jeder Anfrage aus der Datenbank gelesen (Berechtigungen werden etwa 20 Sekunden zwischengespeichert).
- **Modelle und Plugins**, die durch die CLI geändert werden, sind für die laufende Web-App sichtbar: Ein heruntergeladenes Modell wird bei ihrem nächsten Indizierungslauf verwendet, ein
  installiertes Plugin-Paket erscheint ohne Neustart unter *Administration → Plugins*.
- Was ein laufender Server **im Arbeitsspeicher** hält (Geräte geladener Modelle, die Chat-Laufzeit, laufende Indizierungen, den Protokollspeicher, die Anmelderichtlinie,
  Benachrichtigungskanäle, die Überwachung), kann nicht aus einem anderen Prozess geändert werden: Diese Befehle sind nur remote verfügbar und weisen
  ohne `--server` darauf hin.
- **Schemaänderungen** werden durch eine Sperre serialisiert (SQLite: `<database file>.schema.lock`; PostgreSQL: eine Advisory-Sperre).
- Mit **PostgreSQL** hat jeder CLI-Prozess seine eigenen Verbindungspools. Lass dafür Spielraum in `max_connections` des Servers.
- Jede Änderung im lokalen Modus wird mit dem Akteur `cli:<operating-system user>` auf dem Kanal `cli` in das Audit-Protokoll geschrieben; im Remote-Modus
  ist der Eigentümer des API-Schlüssels der Akteur auf dem Kanal `api`.

## Verwandte Seiten {#related-pages}

- [ContextIndex aus Visual Studio starten](developer-guide/visual-studio#contextindexcli-and-the-mcp-stdio-server): die CLI
  aus der Projektmappe ausführen.
- [Einen Coding-Agenten verbinden](../mcp/connect-a-client.md): Clientkonfigurationen für `contextindex mcp`.
- [Konfigurationsreferenz](../administration/configuration-reference.mdx).
- [Upgrade](../installation/upgrading.md) und [Sicherung und Wiederherstellung](../installation/backup-and-restore.md).
