---
title: "contextindex service"
description: "Den Webhost als Windows-Dienst oder systemd-Dienst registrieren, entfernen und seinen Status anzeigen: Optionen, die einzelnen Schritte, die Ausgabe, Hinweise zum Datenverzeichnis und die Exitcodes."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

`contextindex service` registriert den **Webhost** eines Release-Archivs als Betriebssystemdienst, entfernt ihn wieder und zeigt seinen
Status an. Der Befehl unterstützt **Windows-Dienste** und **systemd** (Linux). Unter macOS gibt es keinen `service`-Befehl: Verwende die launchd-Vorlage aus dem
Release-Archiv ([macOS (launchd)](../administration/running-as-a-service.md#macos-launchd)).

```text
contextindex service install [--web <path>] [--data <dir>] [--name <name>] [--account LocalService|NetworkService|LocalSystem]
                             [--user <user>] [--no-start]
contextindex service uninstall [--name <name>]
contextindex service status [--name <name>]
```

Anders als die übrigen Befehle öffnet `service` keine Datenbank und benötigt kein eigenes Datenverzeichnis. Der Befehl verwendet die Werkzeuge des Betriebssystems
(`sc.exe`, die Registrierung, `useradd`, `systemctl`). Was der Dienst nach dem Start tut und welche Regeln für das Datenverzeichnis hinter den
Standardwerten stehen, erfährst du unter [Als Dienst ausführen](../administration/running-as-a-service.md).

## Optionen {#options}

| Option | Wirkung | Standardwert |
|---|---|---|
| `--web <path>` | Die ausführbare Datei des Webhosts, die der Dienst startet. | `web/ContextIndex.Web[.exe]` neben dem Ordner `cli/` des Release-Archivs, zu dem diese CLI gehört |
| `--data <dir>` | Das Datenverzeichnis des Dienstes, explizit in dessen Umgebung festgelegt (`ContextIndex__DataDirectory`). | Windows `%ProgramData%\ContextIndex` (`C:\ProgramData\ContextIndex`); Linux `/var/lib/contextindex` |
| `--name <name>` | Der Dienstname. Die systemd-Unit verwendet diesen Namen in Kleinbuchstaben. | `ContextIndex` (Unit `contextindex.service`) |
| `--account <account>` | Windows: das Dienstkonto, `LocalService`, `NetworkService` oder `LocalSystem`. | `LocalService` |
| `--user <user>` | Linux: der dedizierte Systembenutzer (wird erstellt, wenn er fehlt). | `contextindex` |
| `--no-start` | Den Dienst registrieren (und aktivieren), ohne ihn zu starten, beispielsweise um zuerst sein Konto zu ändern. | Der Dienst wird gestartet |

`--data` ist die globale Option aller Befehle; bei `service install` bezeichnet sie das Datenverzeichnis **des Dienstes**, nicht dasjenige, mit dem dieser CLI-Aufruf
arbeitet. Jede andere Option führt zu einem Fehler (siehe [Argumente und Optionen](./index.md#arguments-and-options)). `contextindex service`
ohne `install`, `uninstall` oder `status` gibt die obige Verwendung aus und endet mit Exitcode `2`.

## Windows {#windows}

Führe den Befehl in einem Terminal mit **erhöhten Rechten** aus (*Als Administrator ausführen*). Ohne Administratorrechte brechen `install` und `uninstall` mit
<span class="ci-msg">error: Installing a Windows service requires administrator rights. Run this command in an elevated terminal (Run as
administrator).</span> ab (oder mit <span class="ci-msg">Removing a Windows service …</span>). Entpacke das Release-Archiv in einen systemweiten
Ordner wie `C:\Program Files\ContextIndex`: Das Dienstkonto kann Ordner innerhalb eines Benutzerprofils normalerweise nicht lesen. Der Befehl
warnt, wenn der Webhost unter `C:\Users\` liegt.

```powershell
& "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\cli\contextindex.exe" service install
contextindex service status
contextindex service uninstall
```

### install {#windows-install}

1. **Das Datenverzeichnis** (`--data`, standardmässig `C:\ProgramData\ContextIndex`) wird so erstellt, dass nur SYSTEM, Administratoren und das
   Dienstkonto Zugriff haben. Ein vorhandenes Verzeichnis behält seine Berechtigungen, und das Dienstkonto wird hinzugefügt. Ein Datenverzeichnis innerhalb eines
   Benutzerprofils bleibt unverändert: Der Befehl weist darauf hin, dass der Dienst vor dem Start für die Ausführung unter diesem Benutzer eingerichtet werden muss (`services.msc`, Registerkarte *Anmelden*).
2. **Der Dienst** wird mit `sc.exe create` registriert: Starttyp *Automatisch (Verzögerter Start)*, Konto `NT AUTHORITY\LocalService`
   (oder das mit `--account` angegebene Konto) und **Wiederherstellungsaktionen**: Neustart nach 5 Sekunden, 30 Sekunden und danach alle 60 Sekunden; der Fehlerzähler
   wird nach einem Tag zurückgesetzt. Dies gilt auch bei einem Fehler-Exitcode (`sc.exe failure … reset= 86400 actions= restart/5000/restart/30000/restart/60000`
   und `sc.exe failureflag … 1`).
3. **Die Umgebung** des Dienstes erhält `ContextIndex__DataDirectory=<data directory>` (Registrierungswert `Environment` des
   Dienstes).
4. **Die Ereignisprotokollquelle** `ContextIndex` (Protokoll *Anwendung*) wird registriert, damit Warnungen und Fehler in der Ereignisanzeige erscheinen.
5. **Der Dienst wird gestartet**, sofern `--no-start` nicht angegeben wurde.

```text
Installed the Windows service 'ContextIndex': C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\web\ContextIndex.Web.exe
  account NT AUTHORITY\LocalService, start automatic (delayed), restarts after failures, data directory C:\ProgramData\ContextIndex
  logs: Event Viewer > Windows Logs > Application, source ContextIndex (warnings and errors)
Started. Open http://127.0.0.1:5184 (default address) to complete the first-run setup of a new installation.
```

Wenn bereits ein Dienst mit demselben Namen existiert: <span class="ci-msg">error: A service named 'ContextIndex' already exists. Remove it first:
contextindex service uninstall</span>. Wenn ein Dienst registriert wurde, aber nicht gestartet werden konnte, erscheint
<span class="ci-msg">error: the service was installed but did not start: …</span> mit dem Hinweis, das Protokoll *Anwendung* (Quellen
`ContextIndex` und `.NET Runtime`) zu prüfen und den Dienst mit `sc.exe start ContextIndex` zu starten.

### uninstall {#windows-uninstall}

Stoppt den Dienst (geordnet: laufende Indizierungsläufe enden als *Unterbrochen*), löscht ihn mit `sc.exe delete` und entfernt die Ereignisprotokollquelle,
wenn kein anderer ContextIndex-Dienst sie verwendet. Bereits protokollierte Ereignisse bleiben im Protokoll *Anwendung*, und **das Datenverzeichnis bleibt
erhalten**: <span class="ci-msg">The data directory C:\ProgramData\ContextIndex was kept; delete it yourself if it is no longer needed.</span>

### status {#windows-status}

```text
Service 'ContextIndex': Running
  start:          automatic (delayed)
  account:        NT AUTHORITY\LocalService
  executable:     "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\web\ContextIndex.Web.exe"
  data directory: C:\ProgramData\ContextIndex
  Event Log:      source ContextIndex (Application)
```

`status` benötigt keine erhöhten Rechte. Bei einem Dienst, der ohne die Variable registriert wurde, erscheint `data directory: not configured (the service account's
default)`.

## Linux (systemd) {#linux}

Als **root** installiert und startet der Befehl den Dienst. Ohne root-Rechte schreibt er die Unit-Datei in den aktuellen Ordner und gibt die
Befehle aus, die du mit `sudo` ausführen musst:

```text
Wrote /home/ada/contextindex.service. Installing a systemd service needs root; run:
  sudo useradd --system --user-group --home-dir /var/lib/contextindex --no-create-home --shell /usr/sbin/nologin contextindex
  sudo usermod --append --groups render contextindex
  sudo install -d -m 0700 -o contextindex -g contextindex /var/lib/contextindex
  sudo install -m 0644 /home/ada/contextindex.service /etc/systemd/system/contextindex.service
  sudo systemctl daemon-reload
  sudo systemctl enable --now contextindex.service
Then: systemctl status contextindex.service; journalctl -u contextindex.service -f (the log shows the one-time setup token of a new installation).
```

Gib mit `--web` einen stabilen Pfad an, beispielsweise den Link `current` aus der [empfohlenen Verzeichnisstruktur](../administration/running-as-a-service.md#linux-systemd):
Ohne diese Angabe verweist die Unit auf den versionierten Ordner, aus dem die CLI ausgeführt wird, und bei einem Update wäre eine neue Unit erforderlich.

```bash
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

### install {#linux-install}

1. **Der Dienstbenutzer** `contextindex` (oder der mit `--user` angegebene Benutzer) wird erstellt, wenn er fehlt: ein Systembenutzer mit eigener Gruppe, ohne Login-Shell
   und mit dem Datenverzeichnis als Home-Verzeichnis (`useradd --system`).
2. **GPU-Zugriff:** Der Benutzer wird der Gruppe `render` hinzugefügt (auf Systemen ohne diese Gruppe: `video`), der die GPU-Render-Nodes gehören, die das
   Vulkan-Backend des KI-Chats verwendet.
3. **Das Datenverzeichnis** (`--data`, standardmässig `/var/lib/contextindex`) wird mit dem Modus `0700` für den Dienstbenutzer erstellt. Übergeordnete Ordner
   eines Datenverzeichnisses innerhalb des Home-Verzeichnisses eines vorhandenen Benutzers werden für diesen Benutzer erstellt.
4. **Die Unit** `/etc/systemd/system/contextindex.service` wird aus der Unit-Vorlage des Release-Archivs
   (`contrib/systemd/contextindex.service`) erstellt, mit dem Webhost, Benutzer, der Gruppe und dem Datenverzeichnis dieser Installation. Bei einem anderen Datenverzeichnis
   als `/var/lib/contextindex` wird dieses in `ReadWritePaths=` der Unit eingetragen, damit es trotz `ProtectHome=read-only` beschreibbar bleibt.
5. `systemctl daemon-reload` und `systemctl enable --now contextindex.service` (mit `--no-start`: nur `enable`). Jeder Befehl wird
   mit einem vorangestellten `+` ausgegeben.

```text
Installed and started contextindex.service as user 'contextindex' with the data directory /var/lib/contextindex.
Log: journalctl -u contextindex.service -f. Open http://127.0.0.1:5184 (default address) to complete the first-run setup of a new installation.
```

Der Befehl bricht ab, wenn systemd nicht läuft (<span class="ci-msg">error: systemd is not running on this machine. Run the web host
directly or under your init system (docs/DEPLOYMENT.md).</span>), wenn die Unit bereits existiert (<span class="ci-msg">error:
/etc/systemd/system/contextindex.service already exists. Remove the service first: contextindex service uninstall</span>) und wenn ein
`systemctl`-Schritt fehlschlägt (er nennt den Schritt und dessen Exitcode und schlägt `systemctl status` und `journalctl -xeu` vor). Er warnt, wenn der
Webhost unter `/home` oder `/root` liegt, wo der Dienstbenutzer ihn möglicherweise nicht lesen kann.

### uninstall {#linux-uninstall}

Als root: `systemctl disable --now contextindex.service`, `rm -f /etc/systemd/system/contextindex.service` und
`systemctl daemon-reload`. **Der Dienstbenutzer und das Datenverzeichnis
bleiben erhalten** (entferne sie mit `userdel` und `rm -r`, wenn du sie nicht mehr benötigst). Ohne root-Rechte gibt der Befehl die Befehle für
`sudo` aus.

### status {#linux-status}

```text
Service contextindex.service: active (running)
  enabled:        enabled
  unit file:      /etc/systemd/system/contextindex.service
  user:           contextindex
  main process:   48213 (last exit status 0, restarts 0)
  data directory: /var/lib/contextindex
  log:            journalctl -u contextindex.service
```

`status` benötigt keine root-Rechte.

## Welche Installation der Dienst bereitstellt {#which-installation}

Der Dienst verwendet nie das Datenverzeichnis **deines** Benutzerkontos. `install` gibt an, was der Dienst in seinem Datenverzeichnis vorfinden wird:

- <span class="ci-msg">The data directory … already contains a ContextIndex installation; the service serves it.</span> Unter Windows ergänzt der Befehl,
  dass der Schlüsselbund dieses Ordners mit DPAPI für das Konto verschlüsselt ist, das ihn erstellt hat: Wenn dies nicht das Dienstkonto ist,
  müssen sich Benutzer erneut anmelden und gespeicherte Passwörter für Datenbankkonnektoren erneut eingeben.
- <span class="ci-msg">The service uses the data directory …. It contains no installation yet: the first start creates a new one with
  its own first-run setup.</span> Wenn dein eigenes Konto eine Installation in seinem Standarddatenverzeichnis hat, weist die nächste Zeile darauf hin:
  <span class="ci-msg">Your user account's installation in … is NOT used by the service.</span>

Um die Installation bereitzustellen, die du interaktiv erstellt hast, führe den Dienst unter deinem eigenen Konto mit deinem Datenverzeichnis aus oder verschiebe die
Installation: [Bestehende Installation](../administration/running-as-a-service.md#existing-installation).

## Exitcodes {#exit-codes}

| Code | `install`, `uninstall` | `status` |
|---|---|---|
| `0` | Erledigt (auch: nichts zu entfernen) | Der Dienst läuft (systemd: `active`) |
| `2` | Eine Zeile mit `error:` nennt den Grund: keine Administratorrechte, der Dienst existiert bereits, der Webhost wurde nicht gefunden, systemd läuft nicht, ein Schritt ist fehlgeschlagen | Der Status konnte nicht gelesen werden |
| `3` | – | Installiert, aber läuft nicht |
| `4` | – | Nicht installiert |

Die Codes von `status` folgen `systemctl status` und der LSB-Konvention, sodass Skripte sie direkt prüfen können.

## Verwandte Seiten {#related-pages}

- [Als Dienst ausführen](../administration/running-as-a-service.md): die Integration in die Dienstverwaltung, die Regeln für das Datenverzeichnis, die
  systemd-Unit und ihre Härtung, GPU-Zugriff und die launchd-Vorlage.
- [Das Datenverzeichnis](../administration/data-directory.md).
- Installation unter [Windows](../installation/windows.md), [Linux](../installation/linux.md) und [macOS](../installation/macos.md).
- [CLI-Referenz](./index.md).
