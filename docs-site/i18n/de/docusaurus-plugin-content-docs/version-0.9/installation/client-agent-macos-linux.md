---
title: "Client-Agent-Pakete für macOS und Linux"
description: "Installiere den Client-Agent mit dem macOS-Paket oder den Debian- und RPM-Paketen, lass ihn für alle Benutzer im Hintergrund laufen und verteile ihn mit einem MDM (Jamf Pro, Intune) oder einem Konfigurationsmanagement-Tool (Ansible)."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Neben den Archiven, die unter [Client-Agent](./client-agent) beschrieben sind, enthält jedes Release Installationspakete des Client-Agents
für macOS und Linux. Diese Pakete installieren den Agent für alle Benutzer des Computers, starten ihn in der Sitzung jedes Benutzers im Hintergrund
und lesen eine **Maschinenkonfiguration**, die die IT einmal für alle Benutzer festlegt. Jeder Benutzer verbindet den Computer weiterhin
mit seinem eigenen Konto; nichts, was ein Paket installiert, kann die Ordner eines anderen Benutzers lesen.

| Plattform | Paket | Installiert |
|---|---|---|
| macOS (Apple Silicon; Intel: `osx-x64`) | `contextindex-agent-<version>-osx-arm64.pkg`, `…-osx-x64.pkg` | `/usr/local/contextindex-agent/`, den Befehl `/usr/local/bin/contextindex-agent`, den LaunchAgent `/Library/LaunchAgents/local.contextindex.agent.plist` |
| Debian, Ubuntu (x64, ARM64) | `contextindex-agent-<version>-linux-x64.deb`, `…-linux-arm64.deb` | `/usr/bin/contextindex-agent`, die systemd-Benutzereinheit `contextindex-agent.service`, `/etc/contextindex-agent/agent.json` |
| Fedora, RHEL, AlmaLinux, Rocky Linux (x64, ARM64) | `contextindex-agent-<version>-linux-x64.rpm`, `…-linux-arm64.rpm` | dasselbe wie das Debian-Paket |

Prüfe den Download zuerst anhand der `SHA256SUMS.txt` des Releases ([Einen Download überprüfen](./verify-download)). Zum Installieren
der Pakete brauchst du Administratorrechte; der Agent selbst läuft immer als der angemeldete Benutzer, nie als root.

## macOS {#macos}

Auf einem Intel-Mac nimmst du `contextindex-agent-<version>-osx-x64.pkg`; alles Weitere ist gleich.

```bash
sudo installer -pkg contextindex-agent-<version>-osx-arm64.pkg -target /
contextindex-agent --version
```

Das Paket ist nicht mit einer Apple Developer ID signiert, und die ausführbare Datei ist ad hoc signiert. Mit `sudo installer`, über ein
MDM und nach einem Download mit `curl` wird es ohne Rückfrage installiert. Ein Paket, das du mit einem Browser herunterlädst und im Finder
öffnest, blockiert Gatekeeper beim ersten Mal: Öffne es per Rechtsklick > **Öffnen**, oder entferne zuerst die Quarantänemarkierung mit
`xattr -d com.apple.quarantine contextindex-agent-<version>-osx-arm64.pkg` ([macOS Gatekeeper](./verify-download#macos-gatekeeper)).

Nach der Installation läuft der Agent in der Sitzung jedes Benutzers (er startet bei der Anmeldung und sofort für die Benutzer, die während
der Installation angemeldet sind). Solange ein Benutzer den Computer nicht verbunden hat, wartet er auf die Registrierung. Jeder Benutzer
führt dann einmal aus:

```bash
contextindex-agent enroll https://contextindex.example.org     # fragt nach dem Registrierungscode aus dem Dashboard
contextindex-agent add ~/src/my-app
```

**Einstellungsdatei neben dem Paket.** Liegt eine Datei mit dem Namen `contextindex-agent.json` im selben Ordner wie das Paket, übernimmt
die Installation ihre Einstellungen in die Maschinenkonfiguration. Die Datei verwendet das Format von `agent.json` (siehe
[Einstellungen](#settings)); ein optionaler `enrollmentCode` verbindet den Computer für den Benutzer, der während der Installation am
Bildschirm angemeldet ist, und wird nie in eine Datei geschrieben. Ein Code funktioniert einmal und nur für das Konto, für das er erstellt
wurde; verwende ihn also für einen einzelnen Computer, nie in einer Datei, die du an mehrere Personen weitergibst:

```json
{ "server": "https://contextindex.example.org", "enrollmentCode": "XXXX-XXXX-XXXX" }
```

**Deinstallieren.** Führe zuerst als jeder Benutzer `contextindex-agent logout` aus, wenn das Gerät auch vom Server verschwinden soll (oder
widerrufe es später im Dashboard), dann:

```bash
sudo /usr/local/contextindex-agent/uninstall.sh                                  # behält die Maschinenkonfiguration
sudo /usr/local/contextindex-agent/uninstall.sh --remove-machine-configuration   # löscht sie auch
```

Das Deinstallationsskript löscht nie die Daten eines Benutzers: Die Registrierung, der Zustand und die Protokolle bleiben im jeweiligen
Benutzerordner (die Pfade stehen unter [Client-Agent](./client-agent#settings)).

## Debian und Ubuntu {#debian}

```bash
sudo apt install ./contextindex-agent-<version>-linux-x64.deb
contextindex-agent --version
```

## Fedora, RHEL und kompatible Distributionen {#rpm}

```bash
sudo dnf install ./contextindex-agent-<version>-linux-x64.rpm
contextindex-agent --version
```

### Was die Linux-Pakete tun {#linux-background}

- Die systemd-Benutzereinheit `contextindex-agent.service` (in `/usr/lib/systemd/user`) wird bei der ersten Installation **für alle
  Benutzer aktiviert** (`systemctl --global enable`). Die Einheit startet bei der nächsten Anmeldung jedes Benutzers und sofort für die Benutzer,
  die während der Installation angemeldet sind. Die Einheit läuft mit den Rechten des Benutzers und schreibt ihr Protokoll ins Journal und nach
  `~/.local/state/contextindex-agent/logs`.
- Damit der Agent nicht für alle startet, führst du `sudo systemctl --global disable contextindex-agent.service` aus; Upgrades behalten
  diese Entscheidung bei. Ein einzelner Benutzer schaltet ihn mit `systemctl --user disable --now contextindex-agent.service` aus.
- Nur mit Lingering (`sudo loginctl enable-linger <user>`) synchronisiert der Agent auch, während ein Benutzer abgemeldet ist.
- `/etc/contextindex-agent/agent.json` ist eine Konfigurationsdatei des Pakets: Upgrades überschreiben deine Änderungen nie.
- Upgrades starten die laufenden Agents mit der neuen ausführbaren Datei neu. Das Entfernen des Pakets (`apt remove`, `dnf remove`)
  stoppt sie und entfernt die ausführbare Datei und die Einheit; `apt purge` löscht auch `/etc/contextindex-agent`. Kein Paketschritt
  berührt die Daten eines Benutzers.

## Symbol unter Linux und macOS {#tray-icon}

Die Pakete legen den XDG-Autostart-Eintrag `/etc/xdg/autostart/contextindex-agent-tray.desktop` an, sodass das
[Symbol im Infobereich](./client-agent#tray-icon) bei der nächsten Desktop-Anmeldung erscheint; `autostart install` schreibt denselben
Eintrag für die installierte Programmdatei. Ein Benutzer schaltet es mit einer Datei dieses Namens in `~/.config/autostart/` ab, die
`Hidden=true` enthält. Das Symbol braucht GTK 3 und `libayatana-appindicator3` (oder `libappindicator3`); GNOME zeigt es nur mit
einer AppIndicator-Erweiterung. Ohne diese und auf Servern arbeitet der Agent wie bisher, und `contextindex-agent tray` sagt, warum es
kein Symbol gibt. Unter macOS zeigt der Hintergrundstart des Agents das Symbol in der Menüleiste.

## Einstellungen für alle Benutzer {#settings}

Die Maschinenkonfiguration enthält die Einstellungen, die die IT für alle Benutzer festlegt; das Format ist das von `agent.json`:

```json
{
  "server": "https://contextindex.example.org",
  "proxy": "http://proxy.example.org:8080",
  "tls": { "extraRootCertificate": "/etc/ssl/certs/company-root-ca.pem" },
  "extraExcludePatterns": ["*.log", "tmp/"],
  "locked": true
}
```

| Einstellung | Bedeutung |
|---|---|
| `server` | Die Serveradresse, die `enroll` verwendet, wenn der Benutzer keine angibt. |
| `deviceName` | Der Gerätename, der im Dashboard angezeigt wird (Standard: der Computername). |
| `proxy` | Ein expliziter Proxy anstelle des System-Proxys. |
| `tls.extraRootCertificate` | Ein Stammzertifikat, dem zusätzlich zu denen des Systems vertraut wird (ein Proxy, der TLS prüft, eine private Zertifizierungsstelle). |
| `extraExcludePatterns` | Muster, die zusätzlich zu den Regeln des Servers ausgeschlossen werden (der Agent kann nur strenger sein als der Server). |
| `debounceSeconds`, `rescanMinutes`, `heartbeatMinutes` | Zeitsteuerung der Synchronisierung im Hintergrund. |
| `locked` | `true`: Diese Einstellungen haben Vorrang vor den eigenen Einstellungen der Benutzer, der Umgebung und den Befehlszeilenoptionen. |

Die Datei ist `/Library/Application Support/ContextIndex Agent/agent.json` unter macOS und `/etc/contextindex-agent/agent.json` unter
Linux. Jeder Benutzer kann sie lesen, daher darf sie keine Geheimnisse enthalten (keine Registrierungscodes, keine Proxy-Passwörter).
Schreibe sie mit deinem Verteilungstool oder mit `sudo contextindex-agent configure --scope machine --server https://contextindex.example.org`.
`contextindex-agent configure` zeigt jedem Benutzer, welcher Wert gilt und woher er stammt.

## Mit einem MDM verteilen (macOS) {#mdm}

1. **Paket.** Lade `contextindex-agent-<version>-osx-arm64.pkg` als Installationspaket in dein MDM hoch: in Jamf Pro als Paket in einer
   Policy, in Microsoft Intune als macOS-App (PKG), in Kandji oder Mosyle als Custom App. Installationen über ein MDM werden von
   Gatekeeper nicht blockiert.
2. **Einstellungen.** Verteile ein Konfigurationsprofil für die Präferenzdomäne `com.contextindex.agent`. Das Repository enthält ein Beispiel:
   [`contrib/mdm/com.contextindex.agent.mobileconfig`](https://github.com/context-index/ContextIndex/blob/main/contrib/mdm/com.contextindex.agent.mobileconfig)
   (trage deine Serveradresse ein und setze neue `PayloadUUID`-Werte mit `uuidgen`). In Jamf Pro kannst du stattdessen nur die
   Einstellungen unter **Application & Custom Settings** hochladen, in Intune als **Preference file** für die Domäne
   `com.contextindex.agent`. Die Schlüssel sind die aus der Tabelle oben. Einstellungen aus einem Profil werden erzwungen und haben
   Vorrang vor jeder anderen Quelle, wie eine gesperrte Maschinenkonfiguration.
3. **Registrierung.** Jeder Benutzer verbindet den Computer einmal mit `contextindex-agent enroll` und einem Code aus dem Dashboard
   (<span class="ci-ui" data-key="NavClientAgent">Client-Agent</span>); die Serveradresse kommt aus dem Profil. Ein Registrierungscode
   gehört einem einzigen Benutzer und funktioniert einmal; lege also nie einen in ein Profil oder eine gemeinsam genutzte Einstellungsdatei.

**Datenschutzberechtigungen.** Ordner in Schreibtisch, Dokumente und Downloads sind von macOS geschützt: Der Agent braucht eventuell die
Erlaubnis des Benutzers, und weil er ad hoc signiert ist, kann ein Datenschutzprofil (PPPC) sie nicht im Voraus erteilen, und macOS fragt
nach einem Update möglicherweise erneut. Empfiehl, die synchronisierten Ordner woanders abzulegen, zum Beispiel in `~/src` oder
`~/Projects`.

## Mit einem Konfigurationsmanagement-Tool verteilen (Linux) {#fleet}

Installiere das Paket aus deinem eigenen Repository oder von einer Dateifreigabe, schreibe die Maschinenkonfiguration und überlass die
Registrierung jedem Benutzer. Ein Ansible-Beispiel:

```yaml
- name: ContextIndex Client-Agent
  hosts: workstations
  become: true
  tasks:
    - name: Paket (Debian und Ubuntu; für das RPM ansible.builtin.dnf verwenden)
      ansible.builtin.apt:
        deb: "https://files.example.org/contextindex/contextindex-agent-{{ version }}-linux-x64.deb"
    - name: Maschinenkonfiguration für alle Benutzer
      ansible.builtin.copy:
        dest: /etc/contextindex-agent/agent.json
        mode: "0644"
        content: |
          { "server": "https://contextindex.example.org", "locked": true }
```

Puppet, Salt oder Chef machen dasselbe: die Paketressource, dann die Datei `/etc/contextindex-agent/agent.json`. In Images, die ohne
laufendes systemd gebaut werden, wird die Einheit ebenfalls aktiviert; sie startet bei der ersten Anmeldung.

## Fehlerbehebung {#troubleshooting}

| Symptom | Was zu tun ist |
|---|---|
| macOS: *„contextindex-agent-….pkg“ kann nicht geöffnet werden* | Öffne das Paket per Rechtsklick > **Öffnen**, oder entferne die Quarantänemarkierung mit `xattr` (siehe [macOS](#macos)). |
| macOS: Die Einstellungsdatei wurde nicht übernommen | Die Datei muss genau `contextindex-agent.json` heissen und neben dem Paket liegen. Das Installationsprotokoll nennt den Grund: `grep contextindex-agent /var/log/install.log`. |
| Der Agent läuft nicht im Hintergrund | macOS: `launchctl print gui/$(id -u)/local.contextindex.agent`. Linux: `systemctl --user status contextindex-agent.service` und `systemctl --global is-enabled contextindex-agent.service`. |
| Eine Einstellung wirkt nicht | `contextindex-agent configure` zeigt jeden Wert mit seiner Quelle: Eine gesperrte Maschinenkonfiguration oder ein MDM-Profil hat Vorrang vor den eigenen Einstellungen des Benutzers. |
| Das Gerät ist nach der Deinstallation noch aufgeführt | Beim Entfernen des Pakets bleibt die Registrierung auf dem Server bestehen. Widerrufe das Gerät im Dashboard, oder führe vor der Deinstallation `contextindex-agent logout` aus. |
