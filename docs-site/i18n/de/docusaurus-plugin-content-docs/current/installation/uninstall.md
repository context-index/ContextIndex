---
title: "Deinstallation"
description: "ContextIndex entfernen: Beende es, entferne das Programm und entscheide, was mit dem Datenverzeichnis, den Modellen, den Backups, den PostgreSQL-Datenbanken und den Docker-Volumes geschieht."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Die Deinstallation von ContextIndex besteht aus zwei unabhängigen Teilen: dem Entfernen des **Programms** (eines Ordners oder Containers) und, wenn du möchtest, dem Entfernen der
**Daten** (des Datenverzeichnisses, der PostgreSQL-Datenbanken, der Docker-Volumes). Du kannst das Programm jederzeit ohne Datenverlust entfernen: Eine
spätere Installation mit demselben Datenverzeichnis setzt dort fort, wo du aufgehört hast. **Deine Quellordner bleiben immer unverändert**: ContextIndex
hat sie lediglich gelesen.

:::tip[Erstelle zuerst ein Backup, falls du später zurückkehren möchtest]

`contextindex backup` sichert die Benutzer, Einstellungen, Projekte und den Schlüsselbund. Siehe [Sicherung und Wiederherstellung](./backup-and-restore).

:::

## 1. ContextIndex beenden {#1-stop-contextindex}

| Installation | Beenden und Autostart entfernen |
|---|---|
| Manuell gestartet | Schliesse das Konsolenfenster oder drücke <kbd>Ctrl</kbd>+<kbd>C</kbd>. |
| Geplante Windows-Aufgabe | `Stop-ScheduledTask ContextIndex; Unregister-ScheduledTask ContextIndex -Confirm:$false` (und `'ContextIndex backup'`, falls du diese Aufgabe erstellt hast) |
| Windows-Dienst | `contextindex service uninstall` in einem Terminal mit Administratorrechten (beendet und entfernt den Dienst; das Datenverzeichnis `C:\ProgramData\ContextIndex` bleibt erhalten). Einen mit einem Wrapper eingerichteten Dienst entfernst du mit den Tools des Wrappers. |
| Linux-Benutzerdienst | `systemctl --user disable --now contextindex; rm ~/.config/systemd/user/contextindex.service` |
| Linux-Systemdienst | `sudo contextindex service uninstall` oder manuell `sudo systemctl disable --now contextindex; sudo rm /etc/systemd/system/contextindex.service; sudo systemctl daemon-reload`. Der Dienstbenutzer `contextindex` und `/var/lib/contextindex` bleiben bestehen: Führe `sudo userdel contextindex` aus und lösche das Datenverzeichnis wie unten beschrieben. |
| macOS-Launch-Agent | `launchctl bootout gui/$(id -u)/org.contextindex.web; rm ~/Library/LaunchAgents/org.contextindex.web.plist` |
| macOS-launchd-Daemon | `sudo contextindex service uninstall` oder manuell `sudo launchctl bootout system/local.contextindex; sudo rm /Library/LaunchDaemons/local.contextindex.plist`. Der Dienstbenutzer `_contextindex`, `/Library/Application Support/ContextIndex` und `/Library/Logs/ContextIndex` bleiben bestehen: Führe `sudo dscl . -delete /Users/_contextindex; sudo dscl . -delete /Groups/_contextindex` aus und lösche das Datenverzeichnis wie unten beschrieben. |
| Docker | `docker compose -f compose.release.yaml down` (ergänze das PostgreSQL-Overlay, falls du es verwendest) |

Entferne ContextIndex auch aus der MCP-Konfiguration deiner Coding-Agenten (für Claude Code: `claude mcp remove contextindex`), sonst versuchen diese,
`contextindex mcp` zu starten.

## 2. Das Programm entfernen {#2-remove-the-program}

Lösche den Ordner, in den du das Archiv entpackt hast (alle Versionen):

| Plattform | Typischer Ordner |
|---|---|
| Windows | `%LOCALAPPDATA%\Programs\ContextIndex\` |
| Linux | `~/.local/opt/contextindex-<version>-<platform>/` oder `/opt/contextindex/` auf einem Server |
| macOS | `~/Applications/ContextIndex/` |

Entferne anschliessend alles, was du dafür hinzugefügt hast: den `PATH`-Eintrag des Ordners `cli` (Windows: *Umgebungsvariablen für dieses Konto bearbeiten*), den
symbolischen Link `~/.local/bin/contextindex`, die Umgebungsvariablen `ContextIndex__*`, `/etc/contextindex/` und auf einem Server den Dienstbenutzer
(`sudo userdel contextindex`).

ContextIndex schreibt keine Registry-Einträge, installiert keine Treiber und fügt selbst keine Systemdienste hinzu. Docker: Entferne das Image mit
`docker image rm ghcr.io/context-index/contextindex:<version>`.

## 3. Die Daten entfernen (optional) {#3-remove-the-data-optional}

:::danger[Dies kann nicht rückgängig gemacht werden]

Wenn du das Datenverzeichnis entfernst, löschst du alle Benutzer, API-Schlüssel, Einstellungen, Projekte, Indizes, heruntergeladenen Modelle und die darin gespeicherten **Backups**
sowie den Schlüsselbund, mit dem sie entschlüsselt werden. Backups an anderen Speicherorten lassen sich ohne eine Kopie dieses Schlüsselbunds nicht entschlüsseln.

:::

### Das Datenverzeichnis {#the-data-directory}

| Plattform | Standarddatenverzeichnis |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex` oder `~/.local/share/contextindex` (`/var/lib/contextindex` bei der Server-Verzeichnisstruktur) |
| Anderer Speicherort | Das Verzeichnis, auf das `ContextIndex__DataDirectory` oder `CONTEXTINDEX_DATA` verwiesen hat |

`contextindex info` gibt das Datenverzeichnis aus, bevor du das Programm entfernst. Sein Inhalt:

| Ordner oder Datei | Inhalt | Grösse |
|---|---|---|
| `contextindex.db` (+ `-wal`, `-shm`) | Verwaltungsdatenbank (SQLite) | klein bis mittel |
| `projects/` | SQLite-Projektdatenbanken und ihre vor Upgrades erstellten Kopien | der grösste Teil: bis zu mehreren GB pro grossem Projekt |
| `models/`, `chat-models/` | Embedding-Modelle (jeweils 135 MB bis 2.4 GB) und Chat-Modelle (jeweils 0.5 bis 4.7 GB) | gross |
| `backups/` | Backups von `contextindex backup` und vor Upgrades erstellte Backups | jeweils eine Kopie der Datenbanken |
| `keys/`, `database.json` | Schlüsselbund und Datenbankauswahl | sehr klein |
| `logs/` | Der [Protokollspeicher](../administration/observability#local-log-store): Anwendungs- und Sicherheitsprotokoll | wächst, sofern keine Grenzen gesetzt sind |
| `git-mirrors/`, `plugins/`, `plugin-data/`, `plugin-native/`, `reports/`, `updates/`, `certificates/`, `locks/` | Spiegel entfernter Repositorys, Plugins, Berichte, heruntergeladene Update-Archive, Zertifikate, Sperrdateien | unterschiedlich |

Einige Speicherorte können ausserhalb des Datenverzeichnisses konfiguriert sein; prüfe deine Konfiguration auf `ContextIndex:Chat:ModelsDirectory`,
`ContextIndex:Storage:SqliteDirectory`, `ContextIndex:Database:Migrations:BackupDirectory`, `ContextIndex:Updates:DownloadDirectory` und
`ContextIndex:Plugins:Directory`.

```powershell
# Windows
Remove-Item -Recurse -Force "$env:LOCALAPPDATA\ContextIndex"
```

```bash
# Linux (personal installation) / macOS
rm -rf ~/.local/share/contextindex
rm -rf ~/Library/Application\ Support/ContextIndex
```

**Nur die Modelle:** Um Speicherplatz freizugeben und alles andere zu behalten, lösche die Modelle unter KI → Modelle & Embeddings und KI → Lokale KI-Modelle
(oder mit `contextindex models delete <model>`); du kannst sie erneut herunterladen.

### PostgreSQL-Datenbanken {#postgresql-databases}

Bei PostgreSQL liegen die Daten auf dem Server, nicht im Datenverzeichnis. Liste die Datenbanken dieser Installation auf:

```sql
SELECT datname FROM pg_database WHERE datname = 'contextindex' OR datname LIKE 'ci\_%';
```

`contextindex` ist der Standardname der Verwaltungsdatenbank (deiner kann abweichen); `ci_<project>_<hash>` sind die Projektdatenbanken,
einschliesslich der Datenbanken gelöschter Projekte, die ContextIndex behält, bis ein Administrator sie entfernt. Lösche sie als Superuser oder
als ihr Eigentümer und auch die Rollen, falls niemand sonst sie verwendet:

```sql
DROP DATABASE "ci_orders_3f2a9c1b07";     -- once per project database
DROP DATABASE contextindex;
DROP ROLE contextindex_runtime;           -- if you created a runtime role
DROP ROLE contextindex;
```

Prüfe zuerst, ob die `ci_`-Datenbanken zu dieser Installation gehören: Mehrere Installationen können denselben Server nutzen.

### Docker-Volumes {#docker-volumes}

```bash
docker compose -f compose.release.yaml down --volumes                                         # SQLite: data and models
docker compose -f compose.release.yaml -f compose.release.postgres.yaml down --volumes        # also the PostgreSQL volume
```

`--volumes` entfernt die benannten Volumes des Compose-Projekts (`contextindex-data`, `contextindex-models`, `contextindex-postgres`).
Ohne diese Option behält `down` die Volumes, und ein späteres `up` setzt mit denselben Daten fort.

## Weitere Spuren {#other-traces}

| Was | Wo | Entfernen |
|---|---|---|
| Cookies und gespeicherte Browsereinstellungen für `127.0.0.1:5184` | Dein Browser | Lösche die Websitedaten im Browser, wenn du möchtest. |
| MCP-Client-Konfiguration | `.mcp.json`, `.vscode/mcp.json`, `.cursor/mcp.json`, `claude_desktop_config.json`, Einstellungen von Claude Code | Entferne den Eintrag `contextindex`. |
| API-Schlüssel und OAuth-Token, die du Agenten auf anderen Rechnern gegeben hast | Deren Konfiguration | Entferne sie; nach dem Entfernen des Servers funktionieren sie ohnehin nicht mehr. |
| Protokolle | `<data>/logs/` (wird mit dem Datenverzeichnis entfernt, sofern kein anderer Ordner gewählt wurde), die Konsole, das systemd-Journal, `~/Library/Logs/ContextIndex.log` (falls du dies konfiguriert hast), das Docker-Protokoll | Lösche die Protokolldatei, falls du eine erstellt hast. |

## Verwandte Seiten {#related-pages}

- [Sicherung und Wiederherstellung](./backup-and-restore)
- [Das Datenverzeichnis](../administration/data-directory)
