---
title: Als Dienst ausführen
description: "Den ContextIndex-Webhost als Windows-Dienst, systemd-Dienst oder launchd-Daemon ausführen: das Verhalten des Hosts unter einer Dienstverwaltung, das Datenverzeichnis eines Dienstes, die systemd-Unit mit ihrer Härtung und dem GPU-Zugriff, Updates und die CLI neben einem Dienst."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Der Webhost läuft nativ als **Windows-Dienst**, als **systemd-Dienst** und als **launchd-Daemon** (macOS). Der Host erkennt
Windows-Dienste und systemd; wird er über eine Konsole, in Docker, durch launchd oder durch Tests gestartet, behält er sein Konsolenverhalten bei, und genau das
braucht auch launchd (siehe unten).

| Plattform | Registrieren mit | Beispiel im Release-Archiv |
|---|---|---|
| Windows | [`contextindex service install`](../cli/service.md) in einem Terminal mit Administratorrechten | – |
| Linux (systemd) | [`contextindex service install`](../cli/service.md) als root oder manuell mit der Beispiel-Unit | `contrib/systemd/contextindex.service` |
| macOS (launchd) | [`contextindex service install`](../cli/service.md) als root (`sudo`) oder manuell mit dem Beispiel | `contrib/launchd/local.contextindex.plist` |
| Docker | der Container ist der Dienst: [Docker](../installation/docker.md) | – |

## Unter einer Dienstverwaltung {#under-a-service-manager}

- **Windows-Dienst** (Dienstname `ContextIndex`): Der Host meldet Start und Stopp an den Service Control Manager. Sein Inhaltsstammverzeichnis
  ist der Ordner von `ContextIndex.Web.exe` (mit seiner `appsettings.json` und den statischen Dateien), nicht das Arbeitsverzeichnis des Dienstes
  `C:\Windows\System32`. Warnungen und Fehler werden auch ins Ereignisprotokoll geschrieben (*Windows-Protokolle → Anwendung*, Quelle `ContextIndex`, registriert durch
  `service install`), einschliesslich des einmaligen Einrichtungs-Tokens einer neuen Installation ([unten](#the-setup-token-of-a-new-service)).
- **systemd** (`Type=notify`): Der Host meldet seine Bereitschaft, sobald er Anfragen bedient, sodass `systemctl start` und `systemctl enable --now`
  darauf warten, und beim Herunterfahren meldet er `STOPPING`. Seine Protokolle werden mit den richtigen Prioritäten ins Journal geschrieben
  (`journalctl -u contextindex -p warning` zeigt nur Warnungen und Fehler).
- **launchd**: Der Host behält seine Konsolen-Lebensdauer. launchd beendet ihn mit `SIGTERM` (geordnet, innerhalb von `ExitTimeOut`, 45 Sekunden), seine
  Ausgabe geht in die Protokolldatei der Property-List, und der von der Ersteinrichtung angeforderte Neustart erfolgt innerhalb des Prozesses.
- **Das Beenden** (`sc.exe stop`, `systemctl stop`, `launchctl bootout`, Herunterfahren des Systems) erfolgt geordnet: Laufende Indizierungsläufe enden als *Unterbrochen*, und eingereihte
  Läufe bleiben für den nächsten Start eingereiht. Dies geschieht innerhalb des Zeitlimits von 30 Sekunden für das Herunterfahren des Hosts (`TimeoutStopSec=45` in der Unit lässt dafür genügend
  Zeit). Beim Herunterfahren kann Windows einen Dienst früher beenden; noch laufende Läufe werden beim nächsten Start als *Unterbrochen* markiert.
- **Ein von der Ersteinrichtung angeforderter Neustart** (nachdem du die Datenbank gewählt hast) beendet den Prozess mit dem Exitcode `75`, und die Dienstverwaltung
  startet ihn erneut: unter Windows über die Wiederherstellungsaktionen mit *Fehleraktionen bei Fehlern ohne Absturz*
  (`sc.exe failureflag ContextIndex 1`), unter systemd über `Restart=on-failure`. `service install` und die Beispiel-Unit richten dies jeweils ein. Ein
  Dienst, der ohne diese Einstellungen eingerichtet wurde, bleibt nach diesem Schritt beendet: Starte ihn erneut.

## Das Einrichtungs-Token eines neuen Dienstes {#the-setup-token-of-a-new-service}

Eine neue Installation fordert auf ihrer Einrichtungsseite ein einmaliges **Einrichtungs-Token** an, auch in einem Browser auf demselben Rechner
([Ersteinrichtung](../getting-started/first-run-setup#the-setup-token)). Ein Dienst hat keine Konsole, die du einsehen kannst. Lies das Token daher
aus seinem Protokoll:

| Dienstverwaltung | Wo du das Token findest |
|---|---|
| Windows-Dienst | Ereignisanzeige → *Windows-Protokolle → Anwendung*, Quelle `ContextIndex` (eine Warnung: `ContextIndex has no users yet. First-run setup token: …`) |
| systemd | `journalctl -u contextindex` |
| launchd | `sudo tail -f /Library/Logs/ContextIndex/contextindex.log` (die Datei, die die Property-List in `StandardOutPath` angibt) |
| Docker | `docker logs <container>` oder `docker compose logs contextindex` |

Das Token ist 30 Minuten gültig. Wähle für ein neues Token auf der Einrichtungsseite <span class="ci-ui" data-key="SetupTokenRequest">Neues Token anfordern</span> (es erscheint
im Protokoll), oder stelle eines auf dem Server **als Dienstkonto** mit dem Datenverzeichnis des Dienstes aus, damit es die richtige
Installation erreicht:

```bash
sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex   # Linux
sudo -u _contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data "/Library/Application Support/ContextIndex"   # macOS
docker compose exec contextindex contextindex setup-token --new                                                  # Docker
```

Führe unter Windows `contextindex setup-token --new` mit `ContextIndex__DataDirectory` auf das Datenverzeichnis des Dienstes gesetzt aus, und zwar als
Konto, das dieses Verzeichnis lesen darf. Oder erstelle den Administrator ohne Browser: `contextindex setup-admin <user>` (der Befehl gibt die
Wiederherstellungscodes des Administrators einmal aus). Details: [Passwortwiederherstellung → Das Einrichtungs-Token](./password-recovery#the-setup-token).

## Datenverzeichnis eines Dienstes {#data-directory-of-a-service}

Ohne Konfiguration ist das [Datenverzeichnis](./data-directory.md) ein Ordner des **Kontos**, unter dem der Prozess läuft:
`%LOCALAPPDATA%\ContextIndex` (Windows), `~/.local/share/contextindex` (Linux) oder `~/Library/Application Support/ContextIndex` (macOS).
Ein Dienst läuft unter einem anderen Konto (Windows: *LocalService*; Linux: der Systembenutzer `contextindex`; macOS: der Systembenutzer
`_contextindex`), sodass sein Standardverzeichnis ein anderer Ordner wäre (`C:\Windows\ServiceProfiles\LocalService\AppData\Local\ContextIndex`, das Home-Verzeichnis des Systembenutzers) mit einer **neuen, leeren
Installation**: ohne die Projekte, Benutzer und Einstellungen, die du interaktiv erstellt hast. Deshalb:

- `service install`, das systemd-Beispiel und das launchd-Beispiel setzen das Datenverzeichnis immer explizit (`ContextIndex__DataDirectory`):
  `%ProgramData%\ContextIndex` unter Windows, `/var/lib/contextindex` unter Linux, `/Library/Application Support/ContextIndex` unter macOS
  (`--data <dir>` wählt ein anderes).
- `service install` gibt an, ob dieses Verzeichnis bereits eine Installation enthält, und weist darauf hin, dass der Dienst deine Installation **nicht** verwendet,
  wenn dieses Verzeichnis keine Installation enthält, das Standarddatenverzeichnis deines Kontos jedoch schon.
- Ein Dienst, der ohne konfiguriertes Datenverzeichnis läuft, protokolliert bei jedem Start eine Warnung (Ereignisprotokoll oder Journal). Die Warnung nennt das
  verwendete Verzeichnis und gibt an, ob dort eine neue, leere Installation erstellt wurde.

### Bestehende Installation {#existing-installation}

Damit die interaktiv erstellte Installation weiterhin bereitgestellt wird, führe den Dienst entweder unter deinem eigenen Konto mit deinem Datenverzeichnis aus,
oder verschiebe die Installation in das Datenverzeichnis des Dienstes.

**Dein eigenes Konto:**

- **Windows:** `contextindex service install --data "$env:LOCALAPPDATA\ContextIndex" --no-start` (PowerShell, mit Administratorrechten). Lege anschliessend dein
  Konto auf der Registerkarte *Anmelden* des Dienstes in `services.msc` fest (dadurch wird auch das Recht *Anmelden als Dienst* gewährt) und starte ihn. Starte
  ihn nicht vorher: Der Schlüsselbund dieses Ordners kann nur von deinem Konto gelesen werden.
- **Linux:** `sudo contextindex service install --user <you> --data /home/<you>/.local/share/contextindex --web …`. Die Unit hält diesen
  Ordner trotz `ProtectHome=read-only` beschreibbar.
- **macOS:** `sudo contextindex service install --user <you> --data "/Users/<you>/Library/Application Support/ContextIndex" --web …`;
  der Daemon läuft dann unter deinem Konto, auch ohne Anmeldung. Oder verwende einen Launch-Agent, der unter deinem Konto läuft, während du angemeldet bist
  ([unten](#launch-agent)).

**Verschieben:** Beende den interaktiven Host und kopiere das gesamte Datenverzeichnis in dasjenige des Dienstes. Linux:

```bash
sudo cp -a ~/.local/share/contextindex/. /var/lib/contextindex/ && sudo chown -R contextindex: /var/lib/contextindex
```

macOS:

```bash
sudo cp -a ~/Library/Application\ Support/ContextIndex/. "/Library/Application Support/ContextIndex/" && sudo chown -R _contextindex:_contextindex "/Library/Application Support/ContextIndex"
```

Unter Windows ist der Schlüsselbund (`keys\`) mit DPAPI für das Konto verschlüsselt, das ihn erstellt hat. Nach dem Kopieren zu einem anderen Konto müssen sich Benutzer
daher erneut anmelden und gespeicherte Passwörter für Datenbankkonnektoren müssen erneut eingegeben werden. Mit einem Data-Protection-Zertifikat
(`ContextIndex__DataProtection__CertificatePath`) lässt sich der Schlüsselbund auf jeder Plattform zusammen mit dem Ordner verschieben.

### Die CLI neben einem Dienst {#the-cli-next-to-a-service}

CLI-Befehle für eine Dienstinstallation benötigen deren Datenverzeichnis: `contextindex --data <service data directory> …`. Führe sie unter Linux und macOS
als Dienstbenutzer aus, damit neue Dateien ihm gehören:

```bash
sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex info                                # Linux
sudo -u _contextindex /opt/contextindex/current/cli/contextindex --data "/Library/Application Support/ContextIndex" info      # macOS
```

Unter Windows gehört der Schlüsselbund dem Dienstkonto; verwende die Weboberfläche für alles, was gespeicherte Geheimnisse betrifft. Siehe
[CLI-Referenz](../cli/index.md#the-data-directory).

## Windows-Dienst {#windows-service}

In einem Terminal **mit Administratorrechten** (*Als Administrator ausführen*; ohne diese Rechte bricht der Befehl mit einem entsprechenden Hinweis ab), nachdem das Release-Archiv in einen
systemweiten Ordner entpackt wurde (das Dienstkonto kann Ordner innerhalb von Benutzerprofilen nicht lesen):

```powershell
& "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\cli\contextindex.exe" service install
contextindex service status       # state, start type, account, executable, data directory, Event Log source (exit code 0 = running)
contextindex service uninstall    # stops it (gracefully) and removes it; the data directory is kept
```

`service install` verwendet `web\ContextIndex.Web.exe` neben dem Ordner `cli\` (`--web <path>` für einen anderen Pfad) und:

1. erstellt das Datenverzeichnis (`--data`, standardmässig `C:\ProgramData\ContextIndex`) mit Zugriff ausschliesslich für SYSTEM, Administratoren und das
   Dienstkonto (ein bestehendes Verzeichnis behält seine Berechtigungen, und das Dienstkonto wird hinzugefügt);
2. registriert den Dienst mit `sc.exe create`: Starttyp *Automatisch (Verzögerter Start)*, Konto `NT AUTHORITY\LocalService` (`--account
   NetworkService` oder `LocalSystem`; ein Benutzerkonto lässt sich anschliessend in `services.msc` auf der Registerkarte *Anmelden* festlegen) und Wiederherstellungsaktionen: Neustart nach
   5 s, 30 s und anschliessend alle 60 s (`sc.exe failure ContextIndex reset= 86400 actions= restart/5000/restart/30000/restart/60000`,
   `sc.exe failureflag ContextIndex 1`);
3. setzt die Dienstumgebung `ContextIndex__DataDirectory=<data directory>` (den Registrierungswert `Environment` des Dienstes);
4. registriert die Ereignisprotokollquelle `ContextIndex` und startet den Dienst.

Weitere Einstellungen kommen in denselben Wert `Environment` (ein `NAME=value` pro Zeile, zum Beispiel `ASPNETCORE_URLS=http://127.0.0.1:5200`) oder
in `web\appsettings.json`.

- **Netzwerkfreigaben.** *LocalService* greift anonym auf das Netzwerk zu; Quellordner auf einer Netzwerkfreigabe benötigen `--account NetworkService`
  (das Computerkonto) oder ein Benutzerkonto.
- **Lokale Quellordner**, die nicht von allen Benutzern gelesen werden können, benötigen Lesezugriff für das Dienstkonto:
  `icacls C:\repos /grant "NT AUTHORITY\LocalService:(OI)(CI)RX"`.
- **Update:** Entpacke die neue Version in einen eigenen Ordner und führe dann Folgendes aus:

  ```powershell
  sc.exe stop ContextIndex
  sc.exe config ContextIndex binPath= "\"C:\Program Files\ContextIndex\contextindex-1.2.4-win-x64\web\ContextIndex.Web.exe\""
  sc.exe start ContextIndex
  ```

## Linux (systemd) {#linux-systemd}

Entpacke jedes Release in einen eigenen Ordner und lasse `/opt/contextindex/current` auf die verwendete Version zeigen. Führe dann als root Folgendes aus:

```bash
sudo ln -sfn /opt/contextindex/contextindex-1.2.3-linux-x64 /opt/contextindex/current
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status                 # or: systemctl status contextindex
journalctl -u contextindex -f               # the log, with the one-time setup token of a new installation
sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex   # a new setup token
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

`service install` erstellt den Systembenutzer `contextindex`, falls er fehlt (`--user` für einen anderen; `useradd --system`, keine Login-Shell),
fügt ihn der Gruppe `render` hinzu (GPU-Zugriff, siehe unten; `video` auf Systemen ohne `render`), erstellt das Datenverzeichnis
(`--data`, standardmässig `/var/lib/contextindex`, Modus `0700`), schreibt `/etc/systemd/system/contextindex.service` anhand der Beispiel-Unit mit
den Pfaden dieser Installation und führt `systemctl daemon-reload` sowie `systemctl enable --now contextindex.service` aus. Ohne root-Rechte schreibt der Befehl
die Unit in den aktuellen Ordner und gibt diese Befehle für `sudo` aus. Übergib `--web` wie oben mit der Verknüpfung `current`: Ohne diese Option
verweist die Unit auf den versionierten Ordner, aus dem die CLI ausgeführt wird.

**Update:** Entpacke die neue Version, ändere die Verknüpfung und führe `sudo systemctl restart contextindex` aus.

### Die Unit {#the-unit}

`contrib/systemd/contextindex.service` lässt sich auch manuell installieren; ihre Kommentare enthalten die Befehle. Die wichtigsten Einstellungen der Unit:

| Einstellung | Zweck |
|---|---|
| `Type=notify` | Der Host meldet seine Bereitschaft und das Herunterfahren. |
| `User=contextindex`, `Group=contextindex` | Ein eigener Systembenutzer ohne Login-Shell. |
| `WorkingDirectory=/opt/contextindex/current/web`, `ExecStart=/opt/contextindex/current/web/ContextIndex.Web` | Der Webhost der verwendeten Version. |
| `Environment=ContextIndex__DataDirectory=/var/lib/contextindex` | Immer explizit (siehe [oben](#data-directory-of-a-service)). |
| `StateDirectory=contextindex`, `StateDirectoryMode=0700` | systemd erstellt das Datenverzeichnis für den Dienstbenutzer. |
| `CacheDirectory=contextindex`, `Environment=XDG_CACHE_HOME=/var/cache/contextindex` | Caches nativer Bibliotheken, zum Beispiel der Vulkan-Shader-Cache des KI-Chats. |
| `Restart=on-failure`, `RestartSec=5` | Neustart nach einem Absturz und nach dem von der Ersteinrichtung angeforderten Neustart. |
| `TimeoutStopSec=45` | Genügend Zeit für das geordnete Herunterfahren innerhalb von 30 Sekunden. |

**Härtung:** `NoNewPrivileges`, `ProtectSystem=strict` mit dem Datenverzeichnis in `ReadWritePaths=`, `ProtectHome=read-only`,
`PrivateTmp`, `UMask=0077`, keine Capabilities (`CapabilityBoundingSet=`), `ProtectKernelTunables`, `ProtectKernelModules`,
`ProtectKernelLogs`, `ProtectControlGroups`, `ProtectHostname`, `RestrictNamespaces`, `RestrictRealtime`, `RestrictSUIDSGID`,
`LockPersonality` und `RestrictAddressFamilies=AF_UNIX AF_INET AF_INET6 AF_NETLINK`. `systemd-analyze security contextindex` bewertet die Unit mit
3.8, *OK*.

Weitere Einstellungen kommen in `Environment=`-Zeilen; Geheimnisse wie eine PostgreSQL-Verbindungszeichenfolge gehören in eine `EnvironmentFile=`, die
nur root lesen kann (die Unit enthält die auskommentierte Zeile `EnvironmentFile=-/etc/contextindex/contextindex.env`). Nach einer Änderung:
`sudo systemctl daemon-reload && sudo systemctl restart contextindex`.

- **Quellordner** müssen vom Dienstbenutzer gelesen werden können: `/srv/...` mit geeigneten Berechtigungen, oder gewähre ihm Zugriff
  (`setfacl -R -m u:contextindex:rX /srv/repos`). Home-Verzeichnisse bleiben für ihn schreibgeschützt und sind oft privat (Modus `0750`).
- **Port und Modus:** `Environment=ASPNETCORE_URLS=http://127.0.0.1:5200`, `Environment=ContextIndex__DeploymentMode=Central`, … (siehe
  [Betriebsmodi](./deployment-modes.mdx)).
- **PostgreSQL auf demselben Rechner:** Füge `After=postgresql.service` im Abschnitt `[Unit]` hinzu.

### GPU-Zugriff {#gpu-access}

Der KI-Chat führt lokale Modelle über Vulkan auf einer GPU aus ([Die GPU wird nicht verwendet](../troubleshooting/gpu-not-used.mdx)). Die Unit
verwendet bewusst **kein** `PrivateDevices=`, `ProtectClock=` (ältere systemd-Versionen setzen dies mit einer Geräteliste erlaubter Geräte um) oder
`DevicePolicy=`, wodurch `/dev/dri` und `/dev/nvidia*` ausgeblendet würden, und kein `MemoryDenyWriteExecute=` (der .NET-JIT-Compiler benötigt diese Einstellung deaktiviert).

- Der Dienstbenutzer benötigt die Gruppe, der die Render-Knoten gehören: normalerweise `render`, auf älteren Systemen `video` (`ls -l /dev/dri`;
  `sudo usermod -aG render contextindex` oder `SupplementaryGroups=render` in der Unit, falls die Gruppe existiert). `service install` erledigt dies.
- Der proprietäre Treiber von NVIDIA verwendet `/dev/nvidia*`, worauf normalerweise jeder Benutzer zugreifen kann.
- Falls du Geräte dennoch einschränkst (`DevicePolicy=closed`), erlaube die GPU explizit:

  ```ini
  DeviceAllow=char-drm rw
  DeviceAllow=/dev/nvidiactl rw
  DeviceAllow=/dev/nvidia0 rw
  DeviceAllow=/dev/nvidia-uvm rw
  ```

## macOS (launchd) {#macos-launchd}

Entpacke jedes Release in einen eigenen Ordner und lasse `/opt/contextindex/current` auf die verwendete Version zeigen. Führe dann Folgendes aus:

```bash
sudo ln -sfn /opt/contextindex/contextindex-1.2.3-osx-arm64 /opt/contextindex/current
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status                                   # or: launchctl print system/local.contextindex
sudo tail -f /Library/Logs/ContextIndex/contextindex.log      # the log, with the one-time setup token of a new installation
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

`service install` benötigt root-Rechte (ohne sie bricht der Befehl mit einem entsprechenden Hinweis ab). Er erstellt den versteckten Systembenutzer `_contextindex`
mit `dscl`, falls er fehlt (`--user` für einen anderen; eine Gruppe mit demselben Namen, keine Login-Shell, kein Passwort), erstellt das Datenverzeichnis
(`--data`, standardmässig `/Library/Application Support/ContextIndex`, Modus `0700`) und die Protokolldatei `/Library/Logs/ContextIndex/contextindex.log`
(nur für den Dienstbenutzer lesbar, in einem Ordner, der root gehört), schreibt `/Library/LaunchDaemons/local.contextindex.plist` anhand des Beispiels mit
den Pfaden dieser Installation und führt `launchctl enable` und `launchctl bootstrap system …` aus. Der Daemon startet mit dem Rechner, ohne Anmeldung.
Übergib `--web` wie oben mit der Verknüpfung `current`: Ohne diese Option verweist die Property-List auf den versionierten Ordner, aus dem die CLI ausgeführt
wird.

**Update:** Entpacke die neue Version, ändere die Verknüpfung und führe `sudo launchctl kickstart -k system/local.contextindex` aus.

### Die Property-List {#the-property-list}

`contrib/launchd/local.contextindex.plist` lässt sich auch manuell installieren; ihre Kommentare enthalten die Befehle (der Benutzer muss existieren). Die
wichtigsten Schlüssel:

| Schlüssel | Zweck |
|---|---|
| `Label` `local.contextindex` | Der Name des Daemons für `launchctl` (`--name` ändert ihn in `local.<name>`). |
| `ProgramArguments`, `WorkingDirectory` | Der Webhost der verwendeten Version (`/opt/contextindex/current/web`). |
| `UserName`, `GroupName` `_contextindex` | Ein versteckter Systembenutzer ohne Login-Shell. |
| `EnvironmentVariables`: `ContextIndex__DataDirectory` | Immer explizit (siehe [oben](#data-directory-of-a-service)). |
| `EnvironmentVariables`: `PATH` | Der eigene `PATH` von launchd enthält keine Homebrew-Ordner; mit diesem wird ein mit Homebrew installiertes Git gefunden. |
| `Umask` `63` (`0077`) | Neue Dateien sind nur für den Dienstbenutzer lesbar. |
| `RunAtLoad`, `KeepAlive` mit `SuccessfulExit` `false` | Startet mit dem Rechner und startet nach einem Absturz oder einem Exitcode ungleich null neu (auch nach Exitcode `75` nach einem Update aus der Anwendung), nicht nach einem regulären Beenden. |
| `ExitTimeOut` `45` | Genügend Zeit für das geordnete Herunterfahren innerhalb von 30 Sekunden. |
| `StandardOutPath`, `StandardErrorPath` | Die Protokolldatei. |

Weitere Einstellungen kommen in `EnvironmentVariables` (zum Beispiel `ASPNETCORE_URLS`). Nach einer Änderung:
`sudo launchctl bootout system/local.contextindex`, dann `sudo launchctl bootstrap system /Library/LaunchDaemons/local.contextindex.plist`.

- **Quellordner** müssen vom Dienstbenutzer gelesen werden können (zum Beispiel `sudo chmod -R +a "_contextindex allow read,list,search,readattr,file_inherit,directory_inherit" /path/to/repos`).
  macOS schützt zudem Schreibtisch, Dokumente, Downloads, iCloud Drive und externe Volumes: Ein Daemon kann sie ohne *Festplattenvollzugriff*
  für `ContextIndex.Web` (*Systemeinstellungen → Datenschutz & Sicherheit*) nicht lesen. Lege Repositorys, die der Daemon indiziert, an einem anderen Ort ab,
  zum Beispiel unter `/Users/Shared` oder `/opt`.
- **GPU:** Der KI-Chat verwendet auf Apple Silicon Metal; eine Gruppenmitgliedschaft ist nicht nötig.

### Launch-Agent {#launch-agent}

Um ContextIndex unter **deinem** Benutzer auszuführen, während du angemeldet bist (dein Datenverzeichnis, deine Repositorys, kein separater Benutzer), erstelle
stattdessen einen Launch-Agent: [Bei der Anmeldung starten (launchd)](../installation/macos.md#4-start-at-login-launchd). `contextindex service` verwaltet nur
den Daemon.

## Statt eines Dienstes: das Symbol im Infobereich (Windows) {#tray-icon}

Ein Windows-Dienst kann kein Symbol anzeigen: Er läuft in einer Sitzung ohne Desktop. Auf einem Computer, an dem jemand arbeitet, ist [`contextindex tray`](../cli/reference.mdx#tray) die Alternative: Der Webhost läuft als normaler Prozess des angemeldeten Benutzers, startet bei der Anmeldung und wird über sein Symbol im Infobereich angehalten und gestartet ([so richtest du es ein](../installation/windows.md#5-start-automatically-at-sign-in)). Er läuft nur, solange du angemeldet bist, und nutzt dein eigenes Datenverzeichnis. Für einen Server ohne Desktopsitzung installiere den Dienst.

## Verwandte Seiten {#related-pages}

- [contextindex service](../cli/service.md): der Befehl, seine Optionen, Ausgabe und Exitcodes.
- [Das Datenverzeichnis](./data-directory.md) und [Betriebsmodi](./deployment-modes.mdx).
- Installation unter [Windows](../installation/windows.md), [Linux](../installation/linux.md) und [macOS](../installation/macos.md).
- [Upgrade](../installation/upgrading.md).
