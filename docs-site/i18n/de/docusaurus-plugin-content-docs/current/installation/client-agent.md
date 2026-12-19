---
title: "Client-Agent"
description: "Installiere den Client-Agent unter Windows, macOS oder Linux, verbinde ihn mit einem einmaligen Registrierungscode, füge Ordner hinzu, halte sie synchron und behebe die üblichen Probleme."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Der **Client-Agent** (`contextindex-agent`) läuft auf dem Computer eines Mitarbeiters und synchronisiert ausgewählte Ordner in
**persönliche Projekte** auf einem ContextIndex-Server. Nur der Besitzer kann ein persönliches Projekt durchsuchen; Administratoren sehen
Anzahlen und Speicherbelegung, nie Namen, Pfade oder Inhalte. Diese Seite installiert den Agent, verbindet ihn und fügt Ordner hinzu. Was
das Dashboard anzeigt, ist unter [Client-Agent](../user-guide/client-agent) beschrieben, jeder Befehl in der
[Client-Agent-Referenz](../cli/agent).

Bevor du anfängst:

- Der Server läuft im Modus **Central**, und ein Administrator hat **den Client-Agent eingeschaltet** und erlaubt dir, ihn zu verwenden
  ([Client-Agents](../administration/client-agents)). Standardmässig ist er ausgeschaltet. Ist er eingeschaltet, erscheint <span class="ci-ui" data-key="NavClientAgent">Client-Agent</span> in der
  Seitenleiste des Dashboards (Adresse `/account/agent`).
- Der Server ist von deinem Computer aus per **HTTPS** erreichbar. Unverschlüsseltes HTTP wird nur für einen Server auf demselben
  Computer (Loopback-Adresse) akzeptiert, für Tests.

## Download {#download}

Jedes ContextIndex-Release auf [GitHub](https://github.com/context-index/ContextIndex/releases) enthält pro Plattform ein Archiv des
Agents. Die Seite im Dashboard verlinkt auf die Archive der Version deines Servers und bietet zuerst das übliche Archiv für dein Betriebssystem an
(`win-x64`, `osx-arm64`, `linux-x64`); unter Windows auf ARM oder auf einem Intel-Mac wählst du das passende aus der Liste. Der Agent bietet auf allen
sechs Plattformen alle Funktionen. Auf einem Intel-Mac ist der Agent der einzige Teil von ContextIndex: Der Server läuft auf einem anderen Rechner
([Systemanforderungen](../getting-started/system-requirements#windows-arm64-and-intel-macs)).

| Plattform | Archiv |
|---|---|
| Windows (x64) | `contextindex-agent-<version>-win-x64.zip` |
| Windows auf ARM (ARM64) | `contextindex-agent-<version>-win-arm64.zip` |
| macOS (Apple Silicon) | `contextindex-agent-<version>-osx-arm64.tar.gz` |
| macOS (Intel) | `contextindex-agent-<version>-osx-x64.tar.gz` |
| Linux (x64) | `contextindex-agent-<version>-linux-x64.tar.gz` |
| Linux (ARM64) | `contextindex-agent-<version>-linux-arm64.tar.gz` |
| Windows-Installer (x64) | `contextindex-agent-<version>-win-x64.msi` |
| Windows-Installer (ARM64) | `contextindex-agent-<version>-win-arm64.msi` |

Für macOS und Linux gibt es zusätzlich Installationspakete (`.pkg`, `.deb`, `.rpm`), die den Agent für alle Benutzer des Computers
einrichten, ihn im Hintergrund ausführen und eine Maschinenkonfiguration von der IT oder einem MDM übernehmen:
[Client-Agent-Pakete für macOS und Linux](./client-agent-macos-linux).

Jedes Archiv enthält eine eigenständig ausführbare Datei (`contextindex-agent`, unter Windows `contextindex-agent.exe`; keine
.NET-Installation nötig), eine kurze `README.md`, die Lizenzdateien und `VERSION`. Die `SHA256SUMS.txt` des Releases führt die Prüfsumme
jedes Archivs auf; prüfe sie, bevor du den Agent ausführst ([Einen Download überprüfen](./verify-download)):

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing        # Linux; macOS: shasum -a 256 -c SHA256SUMS.txt --ignore-missing
```

```powershell
Get-FileHash .\contextindex-agent-<version>-win-x64.zip -Algorithm SHA256   # mit der Zeile der Datei in SHA256SUMS.txt vergleichen
```

### Von deinem Server {#download-from-server}

Wenn dein Administrator den Agent auf dem Server abgelegt hat, bietet die Dashboard-Seite dessen Installer (`.msi`, `.pkg`, `.deb`, `.rpm`)
und Archive vom Server an, mit derselben `SHA256SUMS.txt`. Daneben lädt **Einstellungsdatei für den Installer** die Datei
`contextindex-agent.json` mit der Serveradresse herunter (und, wenn du es wünschst, mit einem einmaligen Registrierungscode); lege sie neben
den Installer, bevor du ihn ausführst.

## Installieren {#install}

Der Agent läuft für den angemeldeten Betriebssystembenutzer; er braucht keine Administratorrechte.

**Windows, mit dem Installer**: Führe `contextindex-agent-<version>-win-x64.msi` (ARM64: `contextindex-agent-<version>-win-arm64.msi`) aus. Er installiert den Agent für dich (ohne
Administratorrechte) nach `%LOCALAPPDATA%\Programs\ContextIndex Agent`, trägt ihn in deinen `PATH` ein und startet ihn bei jeder
Anmeldung im Hintergrund ([Im Hintergrund ausführen](#background)). Das Paket ist nicht codesigniert: Fragt SmartScreen nach, prüfe die
Prüfsumme und wähle dann **Weitere Informationen → Trotzdem ausführen**. Für Administratoren, die ihn auf vielen Computern installieren:
[Den Client-Agent verteilen](./client-agent-rollout).

**Windows, aus dem Archiv** (PowerShell):

```powershell
Unblock-File .\contextindex-agent-<version>-win-x64.zip
Expand-Archive .\contextindex-agent-<version>-win-x64.zip "$env:LOCALAPPDATA\Programs"
$dir = "$env:LOCALAPPDATA\Programs\contextindex-agent-<version>-win-x64"
[Environment]::SetEnvironmentVariable("Path", [Environment]::GetEnvironmentVariable("Path", "User") + ";$dir", "User")
```

Öffne danach ein neues Terminal. `Unblock-File` entfernt die Markierung „aus dem Internet heruntergeladen“, sodass
[SmartScreen](./verify-download#windows-smartscreen) beim ersten Start nicht nachfragt.

**macOS** (auf einem Intel-Mac `osx-x64` statt `osx-arm64`):

```bash
tar -xzf contextindex-agent-<version>-osx-arm64.tar.gz
mkdir -p ~/.local/bin && cp contextindex-agent-<version>-osx-arm64/contextindex-agent ~/.local/bin/
xattr -d com.apple.quarantine ~/.local/bin/contextindex-agent 2>/dev/null || true
```

Die ausführbare Datei ist ad hoc signiert, aber nicht notarisiert; der Befehl `xattr` entfernt die Quarantänemarkierung, die ein
Browser-Download setzt ([macOS Gatekeeper](./verify-download#macos-gatekeeper)). Füge `~/.local/bin` zu deinem `PATH` hinzu, falls es
dort noch nicht steht.

**Linux**:

```bash
tar -xzf contextindex-agent-<version>-linux-x64.tar.gz
install -D -m 0755 contextindex-agent-<version>-linux-x64/contextindex-agent ~/.local/bin/contextindex-agent
```

Prüfe die Installation mit `contextindex-agent --version`.

### Als .NET-Tool {#net-tool}

Wo das .NET 11 SDK installiert ist (Entwicklungsrechner), lässt sich der Agent auch als .NET-Tool installieren, wie die
[CLI](../cli/index.md#net-tool). Jedes Release enthält `ContextIndex.Agent.<version>.nupkg` (das Paket, das du angibst) und ein Paket pro
Plattform, `ContextIndex.Agent.<rid>.<version>.nupkg` für `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-x64` und `osx-arm64`.
Lade das erste und das deiner Plattform in einen Ordner herunter, prüfe sie anhand der `SHA256SUMS.txt` und führe dann Folgendes aus:

```bash
dotnet tool install -g ContextIndex.Agent --source ./downloads --version <version>
contextindex-agent --version
```

Es ist dasselbe Programm wie in den Archiven, aber frameworkabhängig: Es läuft mit der .NET-11-Laufzeit aus dem SDK, und
`dotnet tool update -g ContextIndex.Agent --source ./downloads --version <newer version>` aktualisiert es. Registrierung, Ordner und
Einstellungen sind dieselben wie beim Archiv.

## Computer verbinden {#enroll}

1. Öffne im Dashboard <span class="ci-ui" data-key="NavClientAgent">Client-Agent</span> und wähle <span class="ci-ui" data-key="AgentCreateCode">Registrierungscode erstellen</span>. Der Code wird nur
   einmal angezeigt, funktioniert einmal und läuft nach wenigen Minuten ab (standardmässig 15).
2. Führe den Befehl aus, den die Seite anzeigt, mit der Adresse deines Servers:

   ```bash
   contextindex-agent enroll https://contextindex.example.org --code XXXX-XXXX-XXXX
   ```

   `--name` legt den Gerätenamen fest, der im Dashboard angezeigt wird (Standard: der Computername). Ohne `--code` fragt der Agent nach
   dem Code, sodass er nicht im Verlauf der Shell landet.

Der Agent speichert sein **Gerätetoken** im geschützten Speicher deines Betriebssystembenutzers (DPAPI unter Windows, unter macOS und
Linux eine Datei, die nur du lesen kannst) und speichert den Code nie. Du erhältst im Dashboard eine Benachrichtigung, wenn ein Gerät mit
deinem Konto verbunden wird; deine Geräte sind unter <span class="ci-ui" data-key="AgentDevicesTitle">Meine Geräte</span> aufgelistet, wo du sie umbenennen oder widerrufen kannst.

### Im Browser verbinden {#enroll-browser}

Ohne Code verbindet sich der Agent über deinen Browser:

```bash
contextindex-agent enroll https://contextindex.example.org
```

Er zeigt einen kurzen Code und öffnet die Dashboard-Seite **Computer bestätigen**; melde dich an, prüfe den Code und bestätige. Der Agent
erhält dann sein Geräte-Token und fährt fort. `--browser` verlangt dies ausdrücklich (zum Beispiel in einem Skript mit umgeleiteter
Eingabe), `--no-open` gibt nur die Adresse und den Code aus (für eine Remote-Shell).

## Ordner hinzufügen {#add-folders}

```bash
contextindex-agent add ~/src/my-app                      # ein neues persönliches Projekt mit dem Namen des Ordners
contextindex-agent add ~/notes --project "Team notes"    # ein neues persönliches Projekt mit diesem Namen
contextindex-agent add ~/src/api --project u-abcd2345ef  # ein weiterer Ordner eines deiner persönlichen Projekte
```

Nur der Name des Ordners, eine zufällige ID und das Git-Remote ohne Anmeldedaten gehen an den Server, nie der lokale Pfad. Der Server
entscheidet, welche Dateien indiziert werden (`.gitignore`, seine Ausschlüsse, Erweiterungen und Grössenlimit), und sendet diese Regeln
an den Agent, sodass Dateien, die der Server nicht indizieren würde, nie hochgeladen werden.

## Synchronisieren {#sync}

```bash
contextindex-agent sync     # lädt die Änderungen aller Ordner einmal hoch und endet
contextindex-agent run      # läuft weiter: überwacht die Ordner, synchronisiert einige Sekunden, nachdem Änderungen zur Ruhe gekommen sind, mit Strg+C beenden
```

Die erste Synchronisierung lädt jede ausgewählte Datei hoch; spätere Synchronisierungen senden nur, was geändert, umbenannt oder gelöscht
wurde. Inhalt, den der Server bereits hat, wird nie zweimal hochgeladen, und ein unterbrochener Upload wird fortgesetzt. Nach einer
Synchronisierung indiziert der Server den Ordner in seiner eigenen Spur für persönliche Projekte (standardmässig etwa eine Minute nach der
letzten Synchronisierung); danach findest du ihn in der Suche, im KI-Chat und über MCP.

**Git-bewusste Synchronisierung.** Ist ein Ordner eine Git-Arbeitskopie eines Repositorys, das auf dem Server auch ein Firmenprojekt
ist (indiziert aus der Kopie des Servers von diesem Repository), und darfst du dieses Projekt lesen, nennt der Agent die Commits, auf
denen deine Arbeitskopie beruht, und der Server nimmt jede Datei, die du unverändert hast, aus seiner eigenen Kopie, statt sie
anzufordern. Hochgeladen wird nur, was abweicht (deine Änderungen, neue Dateien); das spart den grössten Teil des ersten Uploads eines
grossen Repositorys. Dafür verlassen nur die Commit-IDs deinen Computer. Aus einem Projekt, das du nicht lesen darfst, oder für eine
Datei, die dieses Projekt nicht indiziert, wird nichts übernommen.

`contextindex-agent status` zeigt den Server, dein Konto, das Gerät, jeden Ordner mit seinen ausstehenden Änderungen, übersprungenen
Dateien und seinem Indexzustand sowie deinen Speicher. `contextindex-agent pause` und `resume` halten die Synchronisierung eines Ordners an
und setzen sie fort.

**Ohne Verbindung** (kein Netzwerk, das VPN nicht verbunden, der Server ausgefallen oder ausgelastet) überwacht `run` deine Ordner weiter:
Es merkt sich die geänderten Dateien auf deinem Computer (nur Pfade und Hashes, nie Inhalte), und `status` zeigt sie als
Warteschlange, zusammen mit dem Zeitpunkt, seit dem der Server nicht antwortet. Ein Ordner in diesem Zustand *wartet*, er hat keinen
Fehler. Wenn sich das Netzwerk ändert (zum Beispiel das VPN sich verbindet), versucht es der Agent sofort wieder; sonst nach immer
längeren Pausen von bis zu 15 Minuten. Bevor er wieder etwas hochlädt, holt er die aktuellen Regeln des Servers, damit
Ausschlüsse oder eine strengere Geheimnisprüfung, die inzwischen eingestellt wurden, auch für die wartenden Änderungen gelten.

Was der Agent nie hochlädt und stattdessen meldet:

- **Dateien, die Geheimnisse zu enthalten scheinen** (Schlüssel, Tokens, Passwörter in Konfigurationsdateien). Verschiebe das Geheimnis
  aus dem Ordner oder schliesse die Datei aus; nichts davon verlässt den Computer.
- **Cloud-Platzhalter** (unter Windows OneDrive- und Dropbox-Dateien, die nur online verfügbar sind), damit eine Synchronisierung sie
  nicht herunterlädt.
- **Gesperrte Dateien** (exklusiv in einem anderen Programm geöffnet); sie werden mit der nächsten Synchronisierung übernommen.
- **Dateien über dem Grössenlimit** und Dateien mit Namen, die der Server nicht speichern kann (zum Beispiel zwei Namen, die sich nur in
  ihrer Unicode-Normalisierung unterscheiden).

## Im Hintergrund ausführen {#background}

`run` arbeitet nur, solange sein Terminal geöffnet ist. Um ohne Terminal zu synchronisieren, lass den Agent bei jeder Anmeldung deines
Betriebssystembenutzers im Hintergrund starten:

```bash
contextindex-agent autostart install --start   # richtet den Hintergrundstart ein und startet den Agent sofort
contextindex-agent autostart status            # eingerichtet? läuft er? welche ausführbare Datei?
contextindex-agent autostart uninstall         # beendet den Agent und entfernt den Hintergrundstart
```

| | Hintergrundstart |
|---|---|
| Windows | eine geplante Aufgabe `ContextIndex Agent (<your user SID>)` bei der Anmeldung, ohne Fenster (der Windows-Installer richtet sie ein) |
| macOS | ein LaunchAgent `~/Library/LaunchAgents/local.contextindex.agent.plist` |
| Linux | eine systemd-Benutzer-Unit `~/.config/systemd/user/contextindex-agent.service` |

Der Hintergrund-Agent führt `contextindex-agent run --background` aus: Er schreibt nur in sein Protokoll, läuft mit niedriger Priorität
und endet nie von selbst. Solange der Computer nicht registriert ist, wartet er auf die Registrierung; hat der Server das Gerät
abgelehnt, wartet er auf eine neue Registrierung. Pro Betriebssystembenutzer läuft nur ein Agent, daher endet ein `run` in einem Terminal
sofort, solange der Hintergrund-Agent läuft. Richte den Hintergrundstart vom endgültigen Speicherort der ausführbaren Datei aus ein: Er
startet genau diese Datei. Unter Linux läuft die Benutzer-Unit, solange du angemeldet bist; `loginctl enable-linger` hält sie auch ohne
Sitzung am Laufen.

Administratoren können ihn mit `--all-users` für alle Benutzer des Computers einrichten (Eingabeaufforderung mit erhöhten Rechten oder
`sudo`): eine geplante Aufgabe für die Gruppe Benutzer, einen LaunchAgent in `/Library/LaunchAgents`, eine Unit in `/etc/systemd/user`.
Er startet bei der nächsten Anmeldung jedes Benutzers, als dieser Benutzer.

## Symbol im Infobereich {#tray-icon}

Auf einem Desktop zeigt der Agent im Hintergrund ein Symbol im Infobereich von Windows, in der Menüleiste von macOS oder in einer
Linux-Leiste. Sein Menü zeigt den Server, das Konto, die Zahl der synchronisierten Ordner, die wartenden Änderungen und die letzte
Synchronisierung und bietet **Diesen Computer verbinden…** (die [Bestätigung im Browser](#enroll-browser), wenn eine Serveradresse
eingestellt ist), **Synchronisierung anhalten**, **Synchronisierung fortsetzen**, **Dashboard öffnen** und **Dieses Symbol ausblenden**
(bis zur nächsten Anmeldung). Die Texte folgen der Anzeigesprache des Computers.

```bash
contextindex-agent tray   # zeigt das Symbol jetzt
```

- `run --background` startet das Symbol, wenn es einen Desktop gibt. Server und SSH-Sitzungen arbeiten wie bisher, ohne Symbol.
- Zum Ausschalten setze die Umgebungsvariable `CONTEXTINDEX_AGENT_TRAY` auf `0`.
- Das Symbol ist ein eigener Prozess: Es liest und schreibt den Zustand des Agents wie die Befehle, und ein Fehler des Desktops hält die
  Synchronisierung nie an.

## Deine KI-Tools einrichten {#ai-tools}

Der Agent kann den ContextIndex-MCP-Server deiner Firma in die KI-Tools auf deinem Computer eintragen, damit sie das Wissen des
Servers mit deinem Konto durchsuchen können. Er ändert nichts, bis du `tools setup` ausführst:

```bash
contextindex-agent tools list                    # die gefundenen Tools und ob sie den Eintrag haben
contextindex-agent tools setup all --dry-run     # zeigt die Dateien, die sich ändern würden, schreibt nichts
contextindex-agent tools setup all               # alle gefundenen Tools; oder eines: claude, vscode, cursor
contextindex-agent tools remove all              # entfernt den Eintrag wieder
```

| Tool | Datei |
|---|---|
| Claude Code | `~/.claude.json` (wenn `CLAUDE_CONFIG_DIR` gesetzt ist: `.claude.json` in diesem Ordner) |
| VS Code (Standardprofil) | Windows `%APPDATA%\Code\User\mcp.json`, macOS `~/Library/Application Support/Code/User/mcp.json`, Linux `~/.config/Code/User/mcp.json` |
| Cursor | `~/.cursor/mcp.json` |

Nur der Eintrag namens `contextindex` wird hinzugefügt, geändert oder entfernt; andere Server und Einstellungen bleiben, und die
bisherige Datei bleibt daneben als `<file>.contextindex-backup-<time>` erhalten. Eine Datei, die kein reines JSON ist (auch mit
Kommentaren), bleibt unverändert; trage den Server dann von Hand ein ([Einen Coding-Agenten verbinden](../mcp/connect-a-client)). Ein Server
namens `contextindex`, der woanders hinzeigt, bleibt unberührt, ausser du gibst `--replace` an.

Die Tools bekommen nicht das Gerätetoken des Agents; es kann nur synchronisieren. Die Anmeldung erledigen die Tools selbst. Ohne `--auth` fragt der
Agent den Server: OAuth, wenn sich Anwendungen selbst registrieren dürfen (oder mit `--client-id`), sonst ein API-Schlüssel.

- **OAuth** (`--auth oauth`): Der Eintrag enthält nur die Adresse. Das Tool öffnet beim ersten Verbinden den Browser (in Claude Code:
  `/mcp`), und du erlaubst den Lesezugriff. Der Server muss erlauben, dass sich Anwendungen selbst registrieren
  (`ContextIndex:RemoteMcp:AllowDynamicClientRegistration`), oder ein Administrator registriert einen Client und du übergibst dessen ID mit `--client-id`.
- **API-Schlüssel** (`--auth api-key`): In die Datei wird kein Schlüssel geschrieben. Erstelle einen Schlüssel mit dem Zugriff <span class="ci-ui" data-key="ApiKeyAccessRead">Nur lesen</span>
  unter <span class="ci-ui" data-key="NavDevelopers">Entwickler</span> → <span class="ci-ui" data-key="NavApiAccess">API-Zugriff</span>. VS Code fragt einmal danach und bewahrt ihn in seinem geheimen Speicher auf. Claude Code
  und Cursor lesen ihn aus der Umgebungsvariable `CONTEXTINDEX_API_KEY` deines Benutzers: setze sie und starte das Tool neu.

Administratoren, die unter [<span class="ci-ui" data-key="OAuthClients">OAuth-Clients</span>](../administration/oauth-clients) einen Client für alle drei Tools
registrieren, tragen diese Weiterleitungs-URIs ein: `http://localhost/callback`, `http://127.0.0.1/`,
`https://vscode.dev/redirect` und `http://localhost:8787/callback`.

`logout` rührt diese Dateien nicht an; dafür gibt es `tools remove`.

## Einen Ordner oder den Computer entfernen {#remove}

```bash
contextindex-agent remove ~/src/my-app                        # beendet die Synchronisierung; die Serverkopie bleibt erhalten und durchsuchbar
contextindex-agent remove ~/src/my-app --delete-server-copy   # löscht auch die Serverkopie und ihr persönliches Projekt
contextindex-agent logout                                     # widerruft dieses Gerät und löscht das Token und den lokalen Zustand
```

`logout` beendet zuerst einen laufenden Agent; der Hintergrundstart bleibt bestehen und wartet auf eine neue Registrierung.

Das Widerrufen des Geräts im Dashboard hat auf dem Server dieselbe Wirkung wie `logout`: Der Agent stoppt mit seiner nächsten Anfrage.

## Einstellungen, Proxys und Zertifikate {#settings}

`contextindex-agent configure` zeigt die wirksamen Einstellungen und woher jede stammt. Der Agent verwendet den System-Proxy (unter Windows
die WinHTTP- und PAC-Einstellungen, sonst `HTTPS_PROXY` und `NO_PROXY`) mit den Anmeldedaten des angemeldeten Benutzers. Für einen Proxy,
der TLS prüft, oder einen Server mit einem Zertifikat einer privaten Zertifizierungsstelle fügst du deren Stammzertifikat hinzu:

```bash
contextindex-agent configure --proxy http://proxy.example.org:8080
contextindex-agent configure --extra-root-certificate /path/to/company-root-ca.pem
```

Einstellungen stammen aus diesen Quellen, die höchste zuerst: die Windows-Richtlinie deiner Organisation (Gruppenrichtlinie oder Intune)
und eine gesperrte Maschinenkonfiguration, Befehlszeilenoptionen, Umgebungsvariablen `CONTEXTINDEX_AGENT_*`, deine
Benutzerkonfiguration, die Maschinenkonfiguration und die Werte des Windows-Installers. Wo die Dateien liegen:

| | Windows | macOS | Linux |
|---|---|---|---|
| Maschinenkonfiguration | `%ProgramData%\ContextIndex Agent\agent.json` | `/Library/Application Support/ContextIndex Agent/agent.json` | `/etc/contextindex-agent/agent.json` |
| Benutzerkonfiguration | `%APPDATA%\ContextIndex Agent\agent.json` | `~/Library/Application Support/ContextIndex Agent/agent.json` | `~/.config/contextindex-agent/agent.json` |
| Zustand und Gerätetoken | `%LOCALAPPDATA%\ContextIndex Agent` | `~/Library/Application Support/ContextIndex Agent` | `~/.local/state/contextindex-agent` |
| Protokolle | `%LOCALAPPDATA%\ContextIndex Agent\logs` | `~/Library/Logs/ContextIndex Agent` | `~/.local/state/contextindex-agent/logs` |

Der Zustand enthält Pfade, Grössen, Zeitpunkte und Hashes der synchronisierten Dateien, nie ihren Inhalt.

## Aktualisieren und deinstallieren {#update}

Zum Aktualisieren installierst du das neuere Paket des Windows-Installers oder ersetzt die ausführbare Datei durch die eines neueren
Archivs (läuft der Hintergrund-Agent, führe vorher `contextindex-agent autostart uninstall` und danach `autostart install --start` aus);
die Registrierung und die Ordner bleiben erhalten. Braucht der Server einen neueren Agent, meldet der Agent das und stoppt die
Synchronisierung, bis er aktualisiert ist.

Um das Paket des Windows-Installers zu deinstallieren, entferne **ContextIndex Agent** unter **Einstellungen → Apps**: Das entfernt den
Hintergrundstart, meldet dieses Gerät ab und entfernt das Programm. Andernfalls führst du `contextindex-agent autostart uninstall` und
`contextindex-agent logout` aus und löschst dann die ausführbare Datei und die Ordner aus der Tabelle oben.

## Fehlerbehebung {#troubleshooting}

Jeder Befehl endet mit einem Exitcode: `0` erledigt, `1` erledigt mit negativem Ergebnis (zum Beispiel konnte ein Ordner nicht
vollständig synchronisiert werden), `2` falsche Verwendung oder abgelehnt, `3` der Server war nicht erreichbar, `4` der Server hat das
Gerät abgelehnt.

| Meldung oder Symptom | Was zu tun ist |
|---|---|
| *Der Agent verbindet sich nur über HTTPS* | Verwende die `https://`-Adresse des Servers. Unverschlüsseltes HTTP funktioniert nur für einen Server auf demselben Computer. |
| *Der Registrierungscode ist ungültig, abgelaufen oder bereits verwendet* | Erstelle im Dashboard einen neuen Code; ein Code funktioniert einmal und nur für dein Konto. |
| *hat bereits 5 verbundene Geräte* | Widerrufe unter <span class="ci-ui" data-key="AgentDevicesTitle">Meine Geräte</span> ein Gerät, das du nicht mehr verwendest, und registriere dich dann erneut. |
| *Der Client-Agent ist ausgeschaltet* oder sofort Exitcode `4` | Der Administrator hat den Client-Agent ausgeschaltet oder lässt dein Konto nicht zu. Frage deinen Administrator. |
| Exitcode `4` später bei `run` oder `sync` | Das Gerät wurde widerrufen (im Dashboard, von einem Administrator oder weil ein kopiertes Token erkannt wurde), oder dein Konto wurde deaktiviert. Registriere dich erneut mit einem neuen Code. |
| Exitcode `3`, *konnte nicht erreicht werden* | Prüfe die Adresse, das Netzwerk und die Proxy-Einstellungen (oben). `run` behält deine Änderungen und versucht es selbst erneut. |
| TLS- oder Zertifikatsfehler | Ein Proxy prüft TLS oder der Server verwendet eine private Zertifizierungsstelle: Füge deren Stammzertifikat mit `configure --extra-root-certificate` hinzu. |
| *Kontingent überschritten* in `status` | Dein Speicher auf dem Server ist voll. Entferne Ordner, die du nicht mehr brauchst, mit `--delete-server-copy`, oder bitte um ein grösseres Kontingent. |
| Eine Datei wird in der Suche nicht gefunden | Führe `contextindex-agent status` aus: Der Befehl listet übersprungene Dateien mit dem Grund auf (Geheimnis, Platzhalter, gesperrt, zu gross, ausgeschlossen) und den Zustand des letzten Indexlaufs. |
| macOS: *Apple konnte „contextindex-agent“ nicht überprüfen* | Entferne die Quarantänemarkierung (siehe [Installieren](#install)). Ordner in Dokumente, Schreibtisch oder Downloads brauchen eventuell deine Erlaubnis für das Terminal unter **Systemeinstellungen → Datenschutz & Sicherheit**. |
| *Der Agent läuft bereits für diesen OS-Benutzer* | Der Hintergrund-Agent (oder ein `run` in einem anderen Terminal) läuft; `contextindex-agent autostart status` zeigt ihn an. Beende ihn mit `autostart uninstall`, bevor du `run` in einem Terminal ausführst. |
| Der Hintergrund-Agent synchronisiert nicht | `contextindex-agent autostart status` zeigt, ob er eingerichtet ist und läuft; sein Protokoll (unten) sagt, warum er wartet (nicht registriert, Gerät abgelehnt, Server nicht erreichbar). |
| Linux: `autostart install` schlägt mit *Failed to connect to bus* fehl | Es gibt keine systemd-Benutzersitzung (zum Beispiel über SSH ohne Anmeldesitzung): Melde dich am Desktop an, oder führe `loginctl enable-linger` aus und versuche es erneut. |
| Linux: `run` übernimmt Änderungen nur alle paar Minuten | Die Grenze für Dateiüberwachungen ist erreicht (`fs.inotify.max_user_watches`), und der Agent weicht auf erneute Scans aus; erhöhe die Grenze oder führe nach Änderungen `sync` aus. |

Der Agent schreibt eine Protokolldatei pro Tag (`agent-YYYYMMDD.log`, 7 Tage aufbewahrt, Ordner in der Tabelle oben). Diese Datei enthält nie
Dateiinhalte oder das Gerätetoken.
