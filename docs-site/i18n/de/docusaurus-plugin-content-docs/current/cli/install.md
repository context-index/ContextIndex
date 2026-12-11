---
title: "Die CLI installieren"
description: "Den Befehl contextindex unter Windows, Linux und macOS in den PATH aufnehmen, ihn im Docker-Container ausführen, ihn aus dem Quellcode als .NET-Tool installieren und \"not recognized\" sowie \"command not found\" beheben."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Jede Installation von ContextIndex enthält das Befehlszeilentool `contextindex`, aber ein Terminal findet den einfachen Befehl nur, wenn
sein Ordner im **`PATH`** liegt. Die Release-Archive ändern den `PATH` nicht: Solange du die CLI nicht hinzufügst, schlägt `contextindex --help`
mit einer dieser Meldungen fehl:

- Windows PowerShell: <span class="ci-msg">The term 'contextindex' is not recognized as the name of a cmdlet, function, script file, or operable program.</span>
- Windows-Eingabeaufforderung: <span class="ci-msg">'contextindex' is not recognized as an internal or external command, operable program or batch file.</span>
- Linux und macOS: <span class="ci-msg">contextindex: command not found</span> (bash) oder <span class="ci-msg">zsh: command not found: contextindex</span>

Der `PATH` ist auch für Coding-Agenten wichtig: Die MCP-Konfigurationen auf **Integrationen & MCP** und in dieser Dokumentation starten
`contextindex mcp`, daher muss der Prozess des Agenten selbst `contextindex` finden (oder den vollständigen Pfad erhalten).

## Wo die CLI liegt {#where-the-cli-is}

| Installation | Die CLI | Im `PATH`? |
|---|---|---|
| Release-Archiv für Windows (`contextindex-<version>-win-x64.zip`) | `cli\contextindex.exe`, neben `web\` | Nein: [Ordner hinzufügen](#windows) |
| Release-Archiv für Linux (`contextindex-<version>-linux-x64.tar.gz`, `linux-arm64`) | `cli/contextindex`, neben `web/` | Nein: [Link anlegen](#linux) |
| Release-Archiv für macOS (`contextindex-<version>-osx-arm64.tar.gz`) | `cli/contextindex`, neben `web/` | Nein: [Link anlegen](#macos) |
| Docker-Image | `/usr/local/bin/contextindex` im Container | Im Container: ja ([Docker](#docker)) |
| .NET-Tool (`dotnet tool install -g`) | `~/.dotnet/tools` (Windows `%USERPROFILE%\.dotnet\tools`) | Ja, sofern das .NET SDK diesen Ordner in den `PATH` aufgenommen hat ([.NET-Tool](#net-tool)) |
| Quellcode-Checkout | Das Projekt `src/ContextIndex.Cli` | Nein: [als .NET-Tool installieren](#from-source) oder `dotnet run` verwenden |

Der Ordner `cli` eines Archivs ist **eigenständig**: Er bringt seine eigene .NET-Laufzeit mit, eine .NET-Installation ist also nicht nötig. Er ist
aber keine einzelne Datei: Die Laufzeit, die Datenbanktreiber und die nativen Bibliotheken (ONNX Runtime, SQLite) liegen neben der ausführbaren Datei.
Nimm den **Ordner** in den `PATH` auf oder lege einen Link auf die ausführbare Datei an; kopiere nicht die ausführbare Datei allein an einen anderen Ort.

Öffne nach jeder Änderung am `PATH` ein **neues** Terminal. Terminals, Editoren und Coding-Agenten, die bereits liefen, behalten den alten
`PATH`, bis du sie neu startest. Prüfe dann:

```bash
contextindex --version   # the version, for example 0.9.0
contextindex --help      # the usage text with every command
contextindex info        # the version, the data directory and the database as JSON
```

## Windows {#windows}

Die [Installation unter Windows](../installation/windows.md) entpackt das Archiv nach
`%LOCALAPPDATA%\Programs\ContextIndex\contextindex-<version>-win-x64`; die CLI liegt dort im Ordner `cli`. Füge diesen Ordner zu deinem
**Benutzer**-`PATH` hinzu (dafür brauchst du keine Administratorrechte).

**In den Einstellungen:**

1. Öffne *Start*, tippe *Umgebungsvariablen* ein und wähle **Umgebungsvariablen für dieses Konto bearbeiten**. (Derselbe Dialog:
   *Einstellungen → System → Info → Erweiterte Systemeinstellungen → Umgebungsvariablen…*; dieser Weg fragt möglicherweise nach Administratorrechten.)
2. Wähle unter *Benutzervariablen* den Eintrag **Path** aus und klicke auf **Bearbeiten…** (gibt es noch keinen Eintrag `Path`: **Neu…** mit dem
   Namen `Path`).
3. Klicke auf **Neu**, füge den vollständigen Pfad des Ordners `cli` ein, zum Beispiel
   `C:\Users\<you>\AppData\Local\Programs\ContextIndex\contextindex-<version>-win-x64\cli`, und bestätige jeden Dialog mit **OK**.
4. Öffne ein neues Terminal und führe `contextindex --help` aus.

**In PowerShell** (dieselbe Änderung ohne Dialog; ein bestehender Eintrag desselben Ordners wird nicht doppelt hinzugefügt):

```powershell
$cli = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\cli"
$path = [Environment]::GetEnvironmentVariable('Path', 'User')
$entries = @("$path".Split(';') | Where-Object { $_ -and $_ -ne $cli }) + $cli
[Environment]::SetEnvironmentVariable('Path', ($entries -join ';'), 'User')
$env:Path += ";$cli"   # this terminal too; every new terminal reads the user PATH
contextindex --help
```

`Get-Command contextindex` (PowerShell) oder `where.exe contextindex` (Eingabeaufforderung) zeigt, welche Datei ausgeführt wird. Hinweise:

- **Upgrades:** Der Ordnername enthält die Version. Ändere den Eintrag nach einem [Upgrade](../installation/upgrading.md) auf den neuen
  Ordner, sonst läuft weiterhin die alte CLI (`contextindex --version` verrät es).
- **Blockierte Dateien:** Entferne die Download-Markierung vom Archiv, **bevor** du es entpackst (`Unblock-File .\contextindex-<version>-win-x64.zip`),
  sonst blockiert SmartScreen möglicherweise auch `contextindex.exe` ([SmartScreen](../installation/windows.md#smartscreen)).
- **winget, Scoop, Chocolatey:** Dort gibt es kein Paket von ContextIndex. Verwende das Release-Archiv oder, wo das .NET 11 SDK installiert ist,
  das [.NET-Tool](#net-tool).
- **Windows-Dienst:** Der Dienst braucht den `PATH` nicht (er startet `web\ContextIndex.Web.exe` über den vollständigen Pfad). Sein
  Datenverzeichnis ist `C:\ProgramData\ContextIndex`, nicht deines: Führe die CLI dafür in einem Terminal mit Administratorrechten aus, mit
  `contextindex --data C:\ProgramData\ContextIndex info` ([contextindex service](./service.md)).

## Linux {#linux}

Für dein eigenes Konto (die [Installation unter Linux](../installation/linux.md) entpackt nach `~/.local/opt`) legst du in `~/.local/bin`
einen Link auf die ausführbare Datei an:

```bash
mkdir -p ~/.local/bin
ln -sf ~/.local/opt/contextindex-<version>-linux-x64/cli/contextindex ~/.local/bin/contextindex
contextindex --help
```

Die meisten Distributionen nehmen `~/.local/bin` bei der Anmeldung in den `PATH` auf, wenn der Ordner existiert (Debian und Ubuntu über
`~/.profile`). Wird `contextindex` trotzdem nicht gefunden, füge den Ordner selbst hinzu und lade die Datei neu (zsh: `~/.zprofile`):

```bash
echo 'export PATH="$HOME/.local/bin:$PATH"' >> ~/.profile
. ~/.profile
```

Für alle Konten und für einen als [systemd-Dienst](../installation/linux.md#3-install-as-a-server-systemd-system-service) installierten Server
legst du den Link in `/usr/local/bin` an. Über den Link `current` dieser Ordnerstruktur folgt der Befehl jedem Upgrade:

```bash
sudo ln -sf /opt/contextindex/current/cli/contextindex /usr/local/bin/contextindex
sudo -u contextindex contextindex --data /var/lib/contextindex info
```

Hinweise:

- **Ausführbar machen:** Das Archiv bewahrt das Ausführungsrecht. Hat die Datei es verloren (zum Beispiel nach dem Kopieren über Windows),
  meldet die Shell <span class="ci-msg">Permission denied</span>: `chmod +x <folder>/cli/contextindex`.
- **Verlinken, nicht kopieren:** Die ausführbare Datei lädt die Laufzeit und die Bibliotheken aus ihrem eigenen Ordner.
- **Der Dienstbenutzer:** Der systemd-Dienst läuft als Benutzer `contextindex` mit dem Datenverzeichnis `/var/lib/contextindex`. Die Unit
  startet den Webhost über den vollständigen Pfad und braucht keinen `PATH`. Die CLI liest nur Umgebungsvariablen und `--data`: Führe sie wie oben
  als Dienstbenutzer mit `--data /var/lib/contextindex` aus ([Führe die CLI als Dienstbenutzer aus](../installation/linux.md#3-install-as-a-server-systemd-system-service)).
- `ls -l "$(command -v contextindex)"` zeigt, wohin der Link zeigt; lege nach einem Upgrade ohne den Link `current` einen Link auf den neuen Ordner an.

## macOS {#macos}

Das macOS-Archiv ist für **Apple Silicon** (`osx-arm64`, M1 und neuer; `uname -m` gibt `arm64` aus). Für Intel-Macs gibt es weder ein Archiv
noch ein .NET-Tool-Paket: ONNX Runtime hat nach 1.23.2 keinen Build für Intel-Macs mehr, daher werden der Server und seine CLI für sie
nicht gebaut. Ein Intel-Mac kann den [Client-Agent](../installation/client-agent.md) mit einem Server auf einem anderen Rechner verwenden
([Systemanforderungen](../getting-started/system-requirements.md#windows-arm64-and-intel-macs)).

1. **Die Quarantäne entfernen.** Ein Browser markiert heruntergeladene Dateien, und Gatekeeper verweigert dann die Ausführung der CLI und ihrer
   nativen Bibliotheken (die Binärdateien sind ad hoc signiert, nicht notarisiert). Entferne nach dem [Überprüfen des Downloads](../installation/verify-download.md)
   die Markierung aus dem gesamten Ordner:

   ```bash
   xattr -dr com.apple.quarantine ~/Applications/ContextIndex/contextindex-<version>-osx-arm64
   ```

   Mit `curl` oder `gh release download` heruntergeladene Archive tragen keine Markierung ([Gatekeeper und Quarantäne](../installation/macos.md#gatekeeper-and-quarantine)).
2. **Einen Link auf die ausführbare Datei anlegen**, in einem Ordner, der im `PATH` liegt:

   ```bash
   mkdir -p ~/.local/bin
   ln -sf ~/Applications/ContextIndex/contextindex-<version>-osx-arm64/cli/contextindex ~/.local/bin/contextindex
   ```

3. **`~/.local/bin` in den `PATH` aufnehmen**, falls der Ordner dort noch fehlt (zsh ist die Standardshell von macOS), ein neues Terminal öffnen
   und prüfen:

   ```bash
   echo 'export PATH="$HOME/.local/bin:$PATH"' >> ~/.zprofile
   contextindex --help
   ```

   Für alle Konten legst du den Link stattdessen in `/usr/local/bin` an (`sudo mkdir -p /usr/local/bin`, dann `sudo ln -sf … /usr/local/bin/contextindex`);
   dieser Ordner liegt im `PATH` jedes Terminals.

Apps, die aus dem Dock oder dem Finder gestartet werden (Claude Desktop, Editoren), lesen `~/.zprofile` nicht. Findet eine solche App
`contextindex` nicht, gib in ihrer MCP-Konfiguration den vollständigen Pfad der ausführbaren Datei an.

## Docker {#docker}

Das Container-Image hat die CLI in seinem `PATH`: `/usr/local/bin/contextindex` führt `dotnet /app/cli/contextindex.dll` mit der Umgebung des
Containers aus und verwendet daher dasselbe Datenverzeichnis (`/data`) und dieselbe Datenbank wie die Web-App. Führe sie im Container aus, nicht
auf dem Host:

```bash
# in the folder of the Compose file (service name contextindex)
docker compose exec contextindex contextindex --help
docker compose exec contextindex contextindex info

# any container (docker ps shows its name)
docker exec -it <container> contextindex info
```

Mit `compose.release.yaml` ergänzt du `-f compose.release.yaml` nach `docker compose`. Für den stdio-MCP-Server eines Coding-Agenten auf dem
Host schaltest du das Terminal mit `-T` aus (`docker compose exec -T contextindex contextindex mcp`), oder du verbindest den Agenten remote
([ContextIndex in Docker](../mcp/connect-a-client.md#docker)). Für einen kurzen Befehl auf dem Host definierst du einen Alias:

```bash
alias contextindex='docker compose -f /path/to/compose.yaml exec contextindex contextindex'
```

## Als .NET-Tool {#net-tool}

Wo das .NET 11 SDK installiert ist, lässt sich die CLI aus den Paketen `ContextIndex.Cli*.nupkg` des Releases als .NET-Tool installieren
([CLI-Referenz: Als .NET-Tool](./index.md#net-tool)):

```bash
dotnet tool install -g ContextIndex.Cli --version <version> --source <folder with the packages>
```

Die globalen Tools liegen in `~/.dotnet/tools` (Windows `%USERPROFILE%\.dotnet\tools`). Das Installationsprogramm des .NET SDK für Windows nimmt
diesen Ordner in den `PATH` auf; unter Linux und macOS gibt `dotnet tool install -g` aus, wie du ihn hinzufügst, wenn er fehlt. Füge ihn bei
Bedarf hinzu (`export PATH="$PATH:$HOME/.dotnet/tools"` in `~/.profile` oder `~/.zprofile`) und öffne ein neues Terminal.

## Für Entwickler: Build aus dem Quellcode {#from-source}

In einem Quellcode-Checkout führt `dotnet run --project src/ContextIndex.Cli -- <command>` die CLI aus, ohne sie zu installieren. Für den einfachen
Befehl `contextindex` (und für Coding-Agenten, die aufgeben, wenn `dotnet run` zuerst einen Build erstellt) packst du das Projekt und installierst
es als globales .NET-Tool. Ein Build aus dem Quellcode hat die Entwicklungsversion `<next version>-dev` (zum Beispiel `0.9.0-dev`; `contextindex
--version` ergänzt den Commit: `0.9.0-dev+<commit>`).

**Windows:**

```powershell
dotnet pack src/ContextIndex.Cli -c Release -o artifacts/cli-tool
dotnet tool install -g ContextIndex.Cli.win-x64 --source artifacts/cli-tool --version 0.9.0-dev
contextindex --help
```

Unter Windows verwendet der Build die DirectML-Variante von ONNX Runtime (GPU-Embeddings), die es nur für Windows gibt. `dotnet pack` schreibt
daher nur `ContextIndex.Cli.win-x64.<version>.nupkg` und meldet Fehler für die anderen Plattformen (`win-arm64`, `linux-x64`,
`linux-arm64`, `osx-arm64`); das Paket ist trotzdem verwendbar. Installiere es unter seinem eigenen Namen, `ContextIndex.Cli.win-x64`. Mit
`-p:ContextIndexDirectML=false` schreibt `dotnet pack` alle sechs Pakete (mit der CPU-Variante von ONNX Runtime), und
`dotnet tool install -g ContextIndex.Cli …` funktioniert wie bei einem Release.

**Linux und macOS:**

```bash
dotnet pack src/ContextIndex.Cli -c Release -o artifacts/cli-tool
dotnet tool install -g ContextIndex.Cli --source artifacts/cli-tool --version 0.9.0-dev
contextindex --help
```

Hier verwendet der Build die CPU-Variante von ONNX Runtime, und `dotnet pack` schreibt das Verweispaket `ContextIndex.Cli.<version>.nupkg`
sowie ein Paket pro Plattform; `dotnet tool install` wählt das Paket dieses Computers aus.

**Nach einem erneuten Build:** `dotnet tool update` installiert nur eine andere Version; bei derselben `-dev`-Version antwortet es mit
<span class="ci-msg">Tool 'contextindex.cli.win-x64' (version '0.9.0-dev') is already installed.</span> Deinstalliere das Tool und installiere es erneut:

```bash
dotnet tool uninstall -g ContextIndex.Cli.win-x64     # Linux and macOS: ContextIndex.Cli
dotnet tool install -g ContextIndex.Cli.win-x64 --source artifacts/cli-tool --version 0.9.0-dev
```

Ändert sich die Version (ein Release oder ein neues Versionspräfix), ersetzt `dotnet tool update -g <package> --source <folder> --version <version>`
das Tool. Nur ein Paket kann den Befehl bereitstellen: Die Installation von `ContextIndex.Cli`, während `ContextIndex.Cli.win-x64` installiert
ist, schlägt mit <span class="ci-msg">Command 'contextindex' conflicts with an existing command from another tool.</span> fehl.
`dotnet tool list -g` zeigt, was installiert ist. Halte das Tool auf der Version des Webhosts, mit dem du es verwendest
([Schemaregeln](./index.md#schema-rules)).

## Fehlerbehebung {#troubleshooting}

| Problem | Ursache | Lösung |
|---|---|---|
| <span class="ci-msg">'contextindex' is not recognized …</span> oder <span class="ci-msg">command not found</span> | Die CLI ist nicht im `PATH`, oder das Terminal wurde vor der Änderung geöffnet. | Füge sie hinzu ([Windows](#windows), [Linux](#linux), [macOS](#macos)) und öffne ein neues Terminal. Oder rufe sie über ihren vollständigen Pfad auf. |
| Das Terminal findet sie, der Coding-Agent nicht (*command not found*, *ENOENT*, *failed to start*) | Der Agent (oder die App, in der er läuft) wurde vor der Änderung gestartet, oder er liest als Desktop-App das Profil der Shell nicht. | Starte den Agenten neu. Andernfalls trage den vollständigen Pfad von `contextindex(.exe)` in seine MCP-Konfiguration ein ([Einen Coding-Agenten verbinden](../mcp/connect-a-client.md)). |
| Eine alte Version läuft | Ein alter `PATH`-Eintrag oder Link, oder zwei Installationen (Archiv und .NET-Tool): Die erste im `PATH` gewinnt. | `contextindex --version`; `Get-Command contextindex -All` (PowerShell), `where.exe contextindex` oder `type -a contextindex` zeigen alle Treffer. Entferne die alte. |
| <span class="ci-msg">Permission denied</span> (Linux, macOS) | Das Ausführungsrecht fehlt. | `chmod +x <folder>/cli/contextindex` |
| macOS verweigert das Öffnen der CLI, oder ihre Bibliotheken lassen sich nicht laden | Die Quarantänemarkierung des Downloads. | `xattr -dr com.apple.quarantine <folder>` ([macOS](#macos)) |
| Die CLI sieht andere Projekte als die Web-App oder gar keine | Die CLI verwendet ein anderes Datenverzeichnis oder eine andere Datenbank. | `contextindex info` zeigt `dataDirectory` und `database`; siehe [Welchen Datenordner die CLI verwendet](#data-directory). |

### Welchen Datenordner die CLI verwendet {#data-directory}

Die CLI arbeitet mit **demselben Datenverzeichnis** wie der Server und wählt es in derselben Reihenfolge: `--data <dir>`, dann
`ContextIndex__DataDirectory`, dann `CONTEXTINDEX_DATA`, dann der Plattformstandard (Windows `%LOCALAPPDATA%\ContextIndex`, macOS
`~/Library/Application Support/ContextIndex`, Linux `~/.local/share/contextindex`). Die CLI liest nur Umgebungsvariablen und `--data`,
nicht `appsettings.json`. Ein Server mit einem anderen Datenverzeichnis (ein Dienst, ein konfigurierter Ordner, PostgreSQL) braucht für die CLI
dieselben Werte: `--data` oder die Variablen ([Das Datenverzeichnis](./index.md#the-data-directory), [Konfiguration](./index.md#configuration)).

### Lokaler Modus oder Remote-Modus {#local-or-remote}

Ohne weitere Optionen läuft die CLI im **lokalen Modus**, direkt auf dem Datenverzeichnis dieses Computers. Um mit einem Server auf einem anderen
Computer zu arbeiten (oder mit dem, was ein laufender Server im Arbeitsspeicher hält), verwende den **Remote-Modus**: `--server <url>` (oder
`CONTEXTINDEX_SERVER`) und einen API-Schlüssel in `CONTEXTINDEX_API_KEY` oder in einer Datei, die du mit `--api-key-file` angibst:

```bash
export CONTEXTINDEX_API_KEY=cix_…        # PowerShell: $env:CONTEXTINDEX_API_KEY = 'cix_…'
contextindex --server https://contextindex.example.com projects list
```

Details: [Remote-Modus und API-Schlüssel](./remote-mode.md).

### Coding-Agenten {#coding-agents}

Die MCP-Konfigurationen, die **Integrationen & MCP** anzeigt, und die unter [Einen Coding-Agenten verbinden](../mcp/connect-a-client.md) starten
`contextindex mcp`: entweder über den vollständigen Pfad der CLI, die neben dem Server gefunden wurde, oder als einfachen Befehl `contextindex`.
Der einfache Befehl funktioniert nur, wenn die CLI im `PATH` des Prozesses **des Agenten** liegt. Starte den Agenten (und den Editor oder die App,
in der er läuft) neu, nachdem du sie hinzugefügt hast. Siehe [contextindex mcp](./mcp.md).

## Verwandte Seiten {#related-pages}

- [CLI-Referenz](./index.md) und die [Befehlsreferenz](./reference.mdx)
- [Installation unter Windows](../installation/windows.md), [Linux](../installation/linux.md), [macOS](../installation/macos.md), [Docker](../installation/docker.md)
- [Einen Coding-Agenten verbinden](../mcp/connect-a-client.md)
- [Deinstallation](../installation/uninstall.md): den `PATH`-Eintrag oder den Link entfernen
