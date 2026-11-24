---
title: "CLI-Referenz"
description: "Der Befehl contextindex: woher er stammt, wie er das Datenverzeichnis und die Datenbank findet, seine Optionen, seine Ausgabe und seine Exitcodes."
---

`contextindex` ist das Befehlszeilentool von ContextIndex. Es führt den lokalen MCP-Server für Coding-Agenten aus, indiziert und durchsucht
Projekte, erstellt den ersten Administrator, stellt Konten wieder her, verwaltet Embedding-Modelle und Plugins, migriert die Datenbanken und
erstellt verifizierte Backups.

Die CLI arbeitet **im selben Prozess direkt auf dem Datenverzeichnis und der Datenbank**. Sie kommuniziert nicht über HTTP mit einer laufenden Web-App und
benötigt weder einen API-Schlüssel noch eine Anmeldung: Wer sie mit Zugriff auf das Datenverzeichnis ausführen kann, handelt als lokaler Administrator. Eine Web-App, die
gleichzeitig mit demselben Datenverzeichnis läuft, sieht die Änderungen (Projekte, Modelle, Plugins), und die beiden indizieren nie dasselbe Projekt
gleichzeitig (siehe [Parallel zur Web-App ausführen](#running-next-to-the-web-app)).

## Befehle {#commands}

| Befehl | Funktion | Seite |
|---|---|---|
| `mcp` | Der lokale, schreibgeschützte MCP-Server auf stdin/stdout für Coding-Agenten | [contextindex mcp](./mcp.md) |
| `index [project ...] [--full]` | Projekte in diesem Prozess indizieren | [contextindex index](./index-command.md) |
| `search <query> [--project id] [--mode …] [--limit n]` | Den Index durchsuchen | [contextindex search](./search.md) |
| `projects list`, `projects add`, `projects remove` | Projekte auflisten, erstellen und entfernen | [contextindex projects](./projects.md) |
| `setup-admin`, `reset-password`, `unlock` | Den ersten Administrator erstellen, ein Passwort zurücksetzen, eine Anmeldesperre aufheben | [Benutzer](./users.md) |
| `models list`, `download`, `verify`, `delete` | Die lokalen Embedding-Modelle verwalten | [contextindex models](./models.md) |
| `plugins list`, `install`, `uninstall` | Plugin-Pakete verwalten | [contextindex plugins](./plugins.md) |
| `migrate [status]` | Schemamigrationen anzeigen oder anwenden | [contextindex migrate](./migrate.md) |
| `backup`, `backup verify` | Verifizierte Backups erstellen und prüfen | [contextindex backup](./backup.md) |
| `info`, `version`, `--version` | Installationsdetails und die Version | [info und version](./info.md) |
| `service install`, `uninstall`, `status` | Den Webhost als Windows-Dienst oder systemd-Dienst ausführen | [contextindex service](./service.md) |
| `help`, `--help`, `-h` | Den Hilfetext ausgeben | [unten](#usage-text) |

## Bezugsquellen {#where-to-get-it}

| Installation | Die CLI | Aufruf |
|---|---|---|
| Release-Archiv (Windows, Linux, macOS) | Der Ordner `cli/` im Archiv, neben `web/`. Eigenständig: keine .NET-Installation erforderlich. | `cli/contextindex` (Windows: `cli\contextindex.exe`) |
| .NET-Tool (`win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`) | Die Pakete `ContextIndex.Cli*.nupkg` des Releases, installiert mit `dotnet tool install` ([unten](#net-tool)). Frameworkabhängig: benötigt das .NET 11 SDK. | `contextindex` (nach einer globalen Installation im `PATH`) |
| Docker-Image | In `/app/cli` enthalten, mit einem `contextindex`-Wrapper im `PATH` des Containers | `docker compose exec contextindex contextindex <command>` |
| Aus dem Quellcode | Das Projekt `src/ContextIndex.Cli` (Assemblyname `contextindex`) | `dotnet run --project src/ContextIndex.Cli -- <command>` |
| Eigener Build | `dotnet publish src/ContextIndex.Cli -c Release -o <dir>` (frameworkabhängig: benötigt die ASP.NET Core 11-Laufzeit) | `<dir>/contextindex` |

### Als .NET-Tool {#net-tool}

Wo das .NET 11 SDK installiert ist (Entwicklungsrechner), lässt sich die CLI als .NET-Tool mit dem Befehl `contextindex` installieren. Es ist
dasselbe Programm wie in `cli/` der Archive, aber frameworkabhängig: Es läuft mit den .NET 11- und ASP.NET Core 11-Laufzeiten des SDK, und
`dotnet tool update` ersetzt es.

Jedes Release enthält fünf Pakete: `ContextIndex.Cli.<version>.nupkg` (das Paket, das du bei der Installation angibst) und ein Paket pro
Plattform, `ContextIndex.Cli.<rid>.<version>.nupkg` für `win-x64`, `linux-x64`, `linux-arm64` und `osx-arm64`, mit ausschliesslich den
nativen Bibliotheken dieser Plattform (ONNX Runtime, SQLite). `dotnet tool install` wählt das passende aus. Lade daher alle fünf (oder zumindest das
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
Plattformen (zum Beispiel `win-arm64` oder Alpine/musl) gibt es kein Tool-Paket; verwende die Archive oder erstelle einen Build aus dem Quellcode.

:::tip[Zum PATH hinzufügen]

Coding-Agenten starten `contextindex mcp` selbst. Gib ihnen entweder den vollständigen Pfad der ausführbaren Datei oder füge den Ordner `cli` der
Installation zum `PATH` hinzu, damit der einfache Befehl `contextindex` in jeder Shell funktioniert.

:::

Im Docker-Image führt der Wrapper `dotnet /app/cli/contextindex.dll` mit der Umgebung des Containers aus. Das Datenverzeichnis ist dort
`/data` (`ContextIndex__DataDirectory=/data`), sodass ein Befehl im Container mit denselben Daten wie die Web-App arbeitet:

```bash
docker compose exec contextindex contextindex info
docker compose exec contextindex contextindex models download
```

## Verwendung {#usage}

```text
contextindex <command> [arguments] [--data <data-directory>]
```

### Argumente und Optionen {#arguments-and-options}

Der Parser ist bewusst klein gehalten und hat keine Abhängigkeiten:

- Das **erste** Wort, das nicht mit `--` beginnt, ist der Befehl; jedes weitere solche Wort ist ein Positionsargument (zum Beispiel die
  Projekt-IDs von `index` oder die Wörter einer `search`-Abfrage).
- `--name value` und `--name=value` setzen eine Option. Eine Option ist nur dann ein **Flag** (ohne Wert), wenn sie eine der Optionen `--full`, `--help`,
  `--accept-license`, `--version`, `--status`, `--confirm-backup`, `--skip-backup`, `--management-only`, `--allow-unverified`,
  `--json` und `--no-start` ist. Jede andere Option übernimmt das nächste Wort als Wert, sofern dieses Wort nicht mit `--` beginnt.
- Bei einer zweimal angegebenen Option gilt der **letzte** Wert. `--folder` von `projects add` ist die Ausnahme: Diese Option darf wiederholt werden.
- **Unbekannte Optionen sind Fehler.** Jeder Befehl akzeptiert nur seine eigenen Optionen (sowie `--data` und `--help`). Jede andere Option und eine
  Option ohne ihren Wert (`--project` am Ende, `--data` ohne Verzeichnis) stoppen den Befehl, bevor er etwas ausführt, mit
  dem Hilfetext und Exitcode `2`:
  <span class="ci-msg">error: Unknown option '--projct' for 'search'. Its options: --project, --mode, --limit.</span>,
  <span class="ci-msg">error: Unknown option '--full': 'mcp' has no options.</span> oder
  <span class="ci-msg">error: The option '--project' needs a value.</span> Frühere Versionen ignorierten unbekannte Optionen, sodass
  `contextindex index --project shop` jedes Projekt indizierte.
- `--help` (oder `-h`) nach einem Befehl gibt ebenfalls den Hilfetext aus, mit Exitcode `0`.
- Optionen können überall stehen, vor oder nach dem Befehl und seinen Argumenten.

| Befehl | Seine Optionen |
|---|---|
| `mcp`, `reset-password`, `unlock`, `version` | keine |
| `index` | `--full` |
| `search` | `--project`, `--mode`, `--limit` |
| `projects` | `--name`, `--schedule`, `--folder` |
| `setup-admin` | `--display-name`, `--email` |
| `models` | `--accept-license` |
| `plugins` | `--allow-unverified` |
| `migrate` | `--status`, `--confirm-backup`, `--skip-backup` |
| `backup` | `--output`, `--management-only` |
| `info` | `--json` |
| `service` | `--web`, `--name`, `--account`, `--user`, `--no-start` |

:::warning[Pfade und Abfragen in Anführungszeichen setzen]

Setze Werte, die Leerzeichen, Semikolons oder Shell-Zeichen enthalten, in Anführungszeichen, zum Beispiel `--folder "docs=C:\My docs;kind=documentation"`. In
PowerShell und bash beendet ein `;` ausserhalb von Anführungszeichen den Befehl.

:::

### Globale Option {#global-option}

| Option | Wirkung |
|---|---|
| `--data <dir>` | Das Datenverzeichnis für diesen Aufruf. Es überschreibt `ContextIndex__DataDirectory` und `CONTEXTINDEX_DATA`. |

### Hilfetext {#usage-text}

`contextindex help`, `contextindex --help` und `contextindex -h` geben den folgenden Hilfetext aus und enden mit Exitcode `0`.
`contextindex` ohne Befehl gibt ihn ebenfalls aus, endet aber mit Exitcode `1`. Ein unbekannter Befehl gibt
<span class="ci-msg">error: Unknown command '&lt;command&gt;'.</span> gefolgt vom Hilfetext aus, Exitcode `2`.

```text
ContextIndex command-line tool

Usage: contextindex <command> [arguments] [--data <data-directory>]

Commands:
  mcp                                   Run the local read-only MCP server on stdio (for coding agents).
  index [project ...] [--full]          Index projects in-process (all enabled projects by default).
  search <query> [--project id] [--mode hybrid|keyword|semantic] [--limit n]
  projects list
  projects add <id> [--name N] [--schedule Manual|Interval|Watch|Inherit]
               --folder name=path[;kind=documentation|code|mixed][;ref=branch][;remote=url][;scope=local|approved][;git=mode]
                                        Repeat --folder for more folders. After name=path the parts may come in any
                                        order: ref= indexes a branch, tag or commit; remote= (with ref=) a mirror of a
                                        remote repository (path empty: name=); git= sets the Git mode explicitly
                                        (Auto|WorkingTree|Ref|RemoteMirror|None).
  projects remove <id>                  Remove a project and its index data (source files are never touched).
  setup-admin [user] [--display-name N] [--email E]   Create the first administrator (password via prompt
                                        or CONTEXTINDEX_ADMIN_PASSWORD).
  reset-password <user>                 Reset a user's password (also unlocks the account).
  unlock <user>                         Clear a sign-in lockout.
  models list|download|verify|delete [model] [--accept-license]
                                        Manage local embedding models (default: multilingual-e5-small). Models with
                                        license terms (EmbeddingGemma: Gemma Terms of Use) need --accept-license.
  plugins list                          List plugin packages with status and publisher verification.
  plugins install <package.cipkg> [--allow-unverified]
                                        Install or update a plugin package (validated and signature-checked like an
                                        upload in the UI; a running server picks it up without a restart). It runs
                                        only after an administrator approved it (Administration > Plugins).
  plugins uninstall <plugin-id>         Revoke, deactivate and remove an installed plugin package.
  migrate [status] [--confirm-backup] [--skip-backup]
                                        Show or apply pending schema migrations of the management database and the
                                        project databases (SQLite: verified backup first; PostgreSQL: back up with
                                        pg_dump, then confirm with --confirm-backup). See docs/UPGRADING.md.
  backup [--output dir] [--management-only]
                                        Verified backup of the SQLite databases, the key ring and database.json.
  backup verify <dir>                   Check a backup against its manifest (hashes, SQLite integrity).
  info [--json]                         Show version, build, runtime, data directory, database and model status as
                                        JSON (the only format; --json may be given explicitly).
  service install|uninstall|status      Run the web host as a Windows service or systemd service ('contextindex service'
                                        shows the options). See docs/DEPLOYMENT.md, "Running as a service".
  version | --version                   Show the version (--version prints only the version number).

Configuration: --data or ContextIndex__DataDirectory; database: ContextIndex__Database__Provider (Sqlite|PostgreSql)
and ContextIndex__Database__ConnectionString.

Exit codes: 0 success; 1 see the command (e.g. a project failed to index); 2 the command could not run (an "error:" line
says why); 3 a server could not be reached or did not answer in time (database server, model download host).
```

## Konfiguration {#configuration}

Die CLI liest ihre Konfiguration nur aus **Umgebungsvariablen** und `--data`. Sie liest `appsettings.json` **nicht** (weder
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
| `ContextIndex__Plugins__Enabled` | Muss für `plugins install` auf `true` gesetzt sein. |
| `ContextIndex__AllowedSourceRoots__0`, `__1`, … | Die zulässigen Quellstammverzeichnisse, anhand derer `projects add` die Ordner prüft. |
| `ContextIndex__Models__DownloadBaseUrl` | Ein Mirror für `models download`. |
| `CONTEXTINDEX_ADMIN_PASSWORD` | Das Passwort für `setup-admin` und `reset-password`, ohne Eingabeaufforderung. |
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

### Die Datenbank {#the-database}

Die CLI verwendet dieselbe Datenbank wie die Web-App, ausgewählt in dieser Reihenfolge:

1. **Konfiguration**: `ContextIndex__Database__Provider` und/oder `ContextIndex__Database__ConnectionString` sind gesetzt;
2. **`database.json`** im Datenverzeichnis: die bei der Ersteinrichtung oder unter *Administration → Datenbank* gespeicherte Auswahl. Ihre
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

- Ergebnisse gehen an die **Standardausgabe**: Klartext, ein Eintrag pro Zeile, und JSON für `info`.
- **Warnungen** (Zeilen, die mit `warning: ` beginnen), **Fehler** (`error: `), Fortschrittsanzeigen (`models download`), Eingabeaufforderungen und sämtliche Protokollausgaben gehen an die
  **Standardfehlerausgabe**. Wenn du die Standardausgabe umleitest, erfasst du daher nur die Ergebnisse.
- Protokollebene: standardmässig Warnungen und Fehler. Mehr Details: `Logging__LogLevel__ContextIndex=Information`.
- Die Texte sind auf Englisch; die CLI verwendet die Sprachen der Benutzeroberfläche nicht.

## Exitcodes {#exit-codes}

| Code | Bedeutung |
|---|---|
| `0` | Erfolg. Auch: `help`, `--help`, `-h`; eine Suche ohne Ergebnisse; `index`, wenn jedes Projekt mit *Succeeded* oder *CompletedWithErrors* abgeschlossen wurde. |
| `1` | Kein Befehl angegeben (der Hilfetext wird ausgegeben). `index`: Mindestens ein Projekt ist fehlgeschlagen, wurde abgebrochen oder wurde von einem anderen Prozess indiziert. `models verify`: Eine Datei fehlt oder hat die falsche Prüfsumme. `models delete`: Das Modell ist nicht installiert. `migrate`: Eine Projektdatenbank konnte nicht geprüft oder aktualisiert werden. |
| `2` | Der Befehl konnte nicht ausgeführt werden; eine Zeile mit `error: …` erklärt den Grund (unbekannter Befehl, unbekannte Option oder eine Option ohne ihren Wert, fehlendes Argument, Validierungsfehler, unbekannter Benutzer oder unbekanntes Modell, abgelehnte Migration, fehlgeschlagenes Backup, ein anderer Datenbankfehler, ein HTTP-Fehlerstatus eines Downloadhosts, …). `migrate status`: Die Datenbank stammt aus einer neueren Version. |
| `3` | Ein **Server konnte nicht erreicht werden** oder hat nicht rechtzeitig geantwortet: der PostgreSQL-Datenbankserver oder der Host für Modelldownloads. Eine Zeile mit `error:` nennt, was nicht erreicht werden konnte und was zu prüfen ist, zum Beispiel <span class="ci-msg">error: Cannot reach the database server: …. Check that the server is running and reachable and the connection settings (ContextIndex__Database__ConnectionString, or database.json in the data directory), then try again.</span> oder <span class="ci-msg">error: Network error: …. Check the network connection and the proxy settings (HTTPS_PROXY), then try again.</span> Ein späterer erneuter Versuch kann helfen. |
| `service status` | `3`: installiert, aber nicht ausgeführt; `4`: nicht installiert (siehe [contextindex service](./service.md#exit-codes)). |

Netzwerkfehler enden nicht mehr in einer unbehandelten Ausnahme mit einem Stacktrace. Skripte können sich bei Erfolg auf `0` verlassen, bei `3` einen erneuten Versuch starten und
bei jedem anderen Code die Ausgabe lesen.

## Parallel zur Web-App ausführen {#running-next-to-the-web-app}

- Die **Indizierung** verwendet dieselbe Sperre pro Projekt wie die Web-App (eine Datei in `<data>/locks`), sodass ein Projekt niemals von zwei
  Prozessen gleichzeitig indiziert wird. `contextindex index` überspringt ein Projekt, das die Web-App gerade indiziert, und gibt einen entsprechenden Hinweis aus.
- **Projekte, Modelle und Plugins**, die durch die CLI geändert werden, sind für die laufende Web-App sichtbar: Ein heruntergeladenes Modell wird bei ihrem nächsten
  Indizierungslauf verwendet, ein installiertes Plugin-Paket erscheint ohne Neustart unter *Administration → Plugins*.
- **Schemaänderungen** werden durch eine Sperre serialisiert (SQLite: `<database file>.schema.lock`; PostgreSQL: eine Advisory-Sperre).
- Mit **PostgreSQL** hat jeder CLI-Prozess seine eigenen Verbindungspools. Lass dafür Spielraum in `max_connections` des Servers.
- Kontoänderungen (`unlock`, `reset-password`), die Annahme von Modelllizenzbedingungen und Änderungen an Plugin-Paketen werden mit dem Akteur `cli` in das Audit-Protokoll
  geschrieben.

## Weiterführende Seiten {#related-pages}

- [ContextIndex aus Visual Studio ausführen](developer-guide/visual-studio#contextindexcli-and-the-mcp-stdio-server): die CLI
  aus der Projektmappe ausführen.
- [Einen Coding-Agenten verbinden](../mcp/connect-a-client.md): Clientkonfigurationen für `contextindex mcp`.
- [Konfigurationsreferenz](../administration/configuration-reference.mdx).
- [Upgrade](../installation/upgrading.md) und [Backup und Wiederherstellung](../installation/backup-and-restore.md).
