---
title: "Installation unter Linux"
description: "Installiere ContextIndex aus dem Release-Archiv unter Linux x64 oder ARM64: Pakete, Download und Überprüfung, ein systemd-Dienst mit eigenem Benutzer, ein Reverse Proxy, GPU-Treiber und das Datenverzeichnis."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Diese Seite beschreibt die Installation des Release-Archivs unter **Linux x64 oder ARM64**: zuerst für deinen eigenen Gebrauch, dann als **systemd-Dienst** für einen Server.
Die Befehle verwenden die Paketnamen von Debian und Ubuntu; andere Distributionen bieten dieselben Pakete unter ähnlichen Namen an.

## Voraussetzungen {#requirements}

| Paket | Benötigt für | Installation |
|---|---|---|
| ICU | .NET (immer) | Auf fast jeder Distribution vorhanden (`libicu*`) |
| `libgomp1` | Den lokalen KI-Chat (OpenMP-Laufzeit von llama.cpp) | `sudo apt install libgomp1` |
| `git` | Indizierung mit Git-Unterstützung (optional, empfohlen) | `sudo apt install git` |
| `libvulkan1` und ein GPU-Treiber | GPU-Beschleunigung des lokalen KI-Chats, **nur x64** (optional) | `sudo apt install libvulkan1 mesa-vulkan-drivers` (AMD, Intel) oder der NVIDIA-Treiber |

Die Archive werden für glibc-basierte Distributionen erstellt. Alpine und andere musl-basierte Distributionen werden von den Release-Archiven
nicht unterstützt (verwende dort das [Docker-Image](./docker)). Unter ARM64 läuft der lokale KI-Chat ausschliesslich auf der CPU.

```bash
sudo apt update
sudo apt install libgomp1 git
```

## Installationspaket (empfohlen für einen Dienst) {#installer-package}

Die Pakete **deb** (Debian, Ubuntu) und **rpm** (Fedora, RHEL und kompatible Distributionen) installieren ContextIndex in einem Schritt als systemd-Dienst.
Die Pakete sind die richtige Wahl für einen Rechner, der ContextIndex dauerhaft bereitstellt. Die Schritte 1 bis 3 weiter unten beschreiben das Archiv.

| Paket | Distributionen | Architekturen |
|---|---|---|
| `contextindex-0.9.0-beta.1-linux-x64.deb`, `contextindex-0.9.0-beta.1-linux-arm64.deb` | Debian 12 und Ubuntu (getestet) sowie kompatible | x86-64, ARM64 |
| `contextindex-0.9.0-beta.1-linux-x64.rpm`, `contextindex-0.9.0-beta.1-linux-arm64.rpm` | Fedora und AlmaLinux 9 (getestet), RHEL 9 und kompatible | x86-64, ARM64 |

Die Pakete brauchen systemd und deklarieren ihre Bibliotheken als Abhängigkeiten (die Paketverwaltung installiert sie); die GPU-Bibliotheken werden nur
empfohlen. **Einschränkung:** Auf `linux-arm64` braucht der lokale KI-Chat glibc 2.38 (die llama.cpp-Bibliotheken); bei einer älteren glibc, etwa unter
Debian 12 oder RHEL 9 und seinen Rebuilds, lassen sich nur die lokalen Chatmodelle nicht laden, alles andere funktioniert.

1. Lade das Paket für deine Distribution und Architektur und `SHA256SUMS.txt` von der GitHub-Releases-Seite des Projekts herunter und prüfe
   die Datei ([Download überprüfen](./verify-download)):

   ```bash
   sha256sum -c SHA256SUMS.txt --ignore-missing
   ```

2. Installiere es mit der Paketverwaltung. Debian und Ubuntu:

   ```bash
   sudo apt install ./contextindex-0.9.0-beta.1-linux-x64.deb      # linux-arm64.deb on ARM64
   ```

   Fedora, RHEL und kompatible Distributionen:

   ```bash
   sudo dnf install ./contextindex-0.9.0-beta.1-linux-x64.rpm      # linux-arm64.rpm on ARM64
   ```

3. Prüfe den Dienst und lies den einmaligen Einrichtungs-Token einer neuen Installation aus dem Journal:

   ```bash
   contextindex service status
   sudo journalctl -u contextindex -f
   ```

4. Öffne **http://127.0.0.1:5184** und schliesse die [Ersteinrichtung](../getting-started/first-run-setup) ab.

| Was | Wo |
|---|---|
| Das Programm | `/opt/contextindex` (der Inhalt des Archivs) |
| Die CLI | `/usr/bin/contextindex` |
| Der Dienst | `contextindex.service`, ausgeführt vom Systembenutzer `contextindex`, angelegt und gestartet von `contextindex service install`; er startet beim Systemstart |
| Das Datenverzeichnis | `/var/lib/contextindex` (Modus `0700`), nicht `~/.local/share/contextindex` |
| Das Protokoll und der Einrichtungs-Token | `journalctl -u contextindex` |

Ohne laufendes systemd (zum Beispiel beim Bau eines Container-Images) installiert das Paket nur die Dateien und gibt aus, wie du den
Webhost startest oder später `sudo contextindex service install` ausführst. Die Unit, ihre Härtung und der GPU-Zugriff sind dieselben wie unter
[Als Server installieren](#3-install-as-a-server-systemd-system-service) und unter
[Als Dienst ausführen](../administration/running-as-a-service.md#linux-systemd).

**Upgrade:** Installiere das Paket der neuen Version mit demselben Befehl; die Dateien werden ersetzt und der Dienst startet neu (ein Dienst,
den du gestoppt oder deaktiviert hast, bleibt unter Debian und Ubuntu so). [Upgrade](./upgrading#installer-packages) beschreibt die Schritte.

**Entfernen:**

```bash
sudo apt remove contextindex      # Debian, Ubuntu
sudo dnf remove contextindex      # Fedora, RHEL and compatible
```

Das stoppt und entfernt den Dienst und das Programm. Der Systembenutzer `contextindex` und das Datenverzeichnis `/var/lib/contextindex` bleiben
immer erhalten, auch bei `apt purge`: Lösche sie selbst, wenn du sie nicht mehr brauchst ([Deinstallieren](./uninstall)).

## 1. Herunterladen und überprüfen {#1-download-and-verify}

Lade `contextindex-<version>-linux-x64.tar.gz` (oder `linux-arm64`) und `SHA256SUMS.txt` von der GitHub-Releases-Seite des Projekts herunter und führe dann Folgendes aus:

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
# contextindex-<version>-linux-x64.tar.gz: OK
gh attestation verify contextindex-<version>-linux-x64.tar.gz --repo context-index/ContextIndex   # optional: build provenance
```

Empfohlen: Prüfe die Signatur von `SHA256SUMS.txt` mit cosign ([Einen Download überprüfen](./verify-download#signature)).

## 2. Für den eigenen Gebrauch installieren {#2-install-for-your-own-use}

```bash
mkdir -p ~/.local/opt
tar -xzf contextindex-<version>-linux-x64.tar.gz -C ~/.local/opt
~/.local/opt/contextindex-<version>-linux-x64/web/ContextIndex.Web
```

Das Protokoll zeigt das Datenverzeichnis und die Adresse an:

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: /home/<you>/.local/share/contextindex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

Öffne **http://127.0.0.1:5184** und schliesse die [Ersteinrichtung](../getting-started/first-run-setup) ab. <kbd>Ctrl</kbd>+<kbd>C</kbd>
beendet ContextIndex.

Nimm die CLI für Coding-Agenten und das Terminal in deinen `PATH` auf:

```bash
ln -sf ~/.local/opt/contextindex-<version>-linux-x64/cli/contextindex ~/.local/bin/contextindex
contextindex info
```

`~/.local/bin` fehlt im `PATH`, ein Link für alle Konten, *command not found*: [Die CLI installieren](../cli/install.md#linux).

### Bei der Anmeldung starten (systemd-Benutzerdienst) {#start-at-sign-in-systemd-user-service}

```ini title="~/.config/systemd/user/contextindex.service"
[Unit]
Description=ContextIndex (personal)

[Service]
ExecStart=%h/.local/opt/contextindex-<version>-linux-x64/web/ContextIndex.Web
WorkingDirectory=%h/.local/opt/contextindex-<version>-linux-x64/web
Restart=on-failure
TimeoutStopSec=30

[Install]
WantedBy=default.target
```

```bash
systemctl --user daemon-reload
systemctl --user enable --now contextindex
journalctl --user -u contextindex -f        # the log
```

Der Benutzerdienst läuft unter deinem Konto mit deinem Datenverzeichnis (`~/.local/share/contextindex`) und wird beim Abmelden beendet, sofern
Lingering nicht aktiviert ist (`loginctl enable-linger $USER`).

## 3. Als Server installieren (systemd-Systemdienst) {#3-install-as-a-server-systemd-system-service}

Der Webhost integriert sich in systemd (`Type=notify`: Er meldet Betriebsbereitschaft und Herunterfahren und schreibt Protokolle mit Prioritäten ins Journal).
[`contextindex service install`](../cli/service.md) richtet den Dienst anhand der gehärteten Beispiel-Unit aus dem Archiv
(`contrib/systemd/contextindex.service`) ein. Diese Verzeichnisstruktur hält Programm, Daten und Konfiguration getrennt:

| Pfad | Inhalt |
|---|---|
| `/opt/contextindex/contextindex-<version>-linux-x64/` | Das Programm, ein Ordner pro Version |
| `/opt/contextindex/current` | Ein symbolischer Link auf die verwendete Version |
| `/var/lib/contextindex/` | Das Datenverzeichnis, das dem Dienstbenutzer gehört (Modus `0700`) |
| `/etc/systemd/system/contextindex.service` | Die Unit |
| `/etc/contextindex/contextindex.env` | Optional: Einstellungen mit Geheimnissen (Umgebungsvariablen), nur für root lesbar |

```bash
# the program
sudo mkdir -p /opt/contextindex
sudo tar -xzf contextindex-<version>-linux-x64.tar.gz -C /opt/contextindex
sudo ln -sfn /opt/contextindex/contextindex-<version>-linux-x64 /opt/contextindex/current

# the service: user, GPU group, data directory, unit, enable and start
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status
sudo journalctl -u contextindex -f
```

`service install` erstellt den Systembenutzer `contextindex` (ohne Anmeldeshell), fügt ihn für den GPU-Zugriff zur Gruppe `render` hinzu, erstellt
`/var/lib/contextindex`, schreibt die Unit mit diesen Pfaden und führt `systemctl enable --now` aus. Ohne `sudo` schreibt der Befehl die Unit in den
aktuellen Ordner und gibt die auszuführenden Befehle aus. Die Unit legt das Datenverzeichnis explizit fest
(`Environment=ContextIndex__DataDirectory=/var/lib/contextindex`), startet den Host nach einem Fehler neu und härtet ihn
(`ProtectSystem=strict`, `ProtectHome=read-only`, keine Capabilities, …), ohne die GPU auszublenden. Alles zur Unit, ihrer Härtung,
zum GPU-Zugriff und zu Updates: [Als Dienst ausführen](../administration/running-as-a-service.md#linux-systemd).

:::warning[Der Dienst hat ein eigenes Datenverzeichnis]

Der Dienst verwendet `/var/lib/contextindex`, nicht das Verzeichnis `~/.local/share/contextindex` deines Kontos: Sein erster Start ist eine **neue
Installation** mit eigener Ersteinrichtung. Wie du eine bereits erstellte Installation bereitstellst, erfährst du unter
[Bestehende Installation](../administration/running-as-a-service.md#existing-installation).

:::

Weitere Einstellungen kommen als `Environment=`-Zeilen in die Unit (`sudo systemctl edit contextindex`), Geheimnisse in eine Umgebungsdatei,
die nur root lesen kann:

```bash
sudo install -d -m 0700 /etc/contextindex
sudo install -m 0600 /dev/null /etc/contextindex/contextindex.env
sudoedit /etc/contextindex/contextindex.env      # NAME=value lines, for example the PostgreSQL connection string
sudo systemctl edit contextindex                 # add: [Service] EnvironmentFile=/etc/contextindex/contextindex.env
sudo systemctl restart contextindex
```

Der Dienst lauscht auf `127.0.0.1:5184`; verwende von einem anderen Computer aus einen SSH-Tunnel (`ssh -L 5184:127.0.0.1:5184 server`) und
`http://127.0.0.1:5184` in deinem Browser. Das Einrichtungs-Token für die Ersteinrichtung steht im Journal
(`sudo journalctl -u contextindex | grep 'setup token'`); ein neues erstellst du mit:
`sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex`. Alternativ
erstellst du den Administrator ohne Browser:

```bash
sudo -u contextindex env CONTEXTINDEX_ADMIN_PASSWORD='<password>' \
  /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex setup-admin admin
```

:::warning[Führe die CLI als Dienstbenutzer aus]

Die CLI muss dasselbe Datenverzeichnis, dieselbe Datenbank und denselben Schlüsselbund wie der Dienst verwenden. Die CLI liest **nur Umgebungsvariablen**
(und `--data`), weder `appsettings.json` noch die Unit. Führe die CLI als Dienstbenutzer mit dem Datenverzeichnis des Dienstes aus (und
den Variablen aus `contextindex.env`, falls du eine solche Datei verwendest), zum Beispiel
`sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex info`.

:::

### Den Schlüsselbund schützen {#protect-the-key-ring}

Unter Linux wird der Schlüsselbund in `<data>/keys` (er verschlüsselt die gespeicherten Datenbankpasswörter, die PostgreSQL-Verbindung in `database.json`, OAuth-Schlüssel
und Anmeldecookies) **unverschlüsselt** gespeichert, sofern du ContextIndex kein Zertifikat bereitstellst. ContextIndex setzt die Berechtigungen des
Datenverzeichnisses und von `keys/` auf `0700`. Füge auf einem Server ein PFX-Zertifikat hinzu:

```bash
ContextIndex__DataProtection__CertificatePath=/etc/contextindex/dataprotection.pfx
ContextIndex__DataProtection__CertificatePassword=<password>
```

Bewahre das Zertifikat zusammen mit deinen Sicherungen auf: Ohne das Zertifikat lässt sich ein wiederhergestellter Schlüsselbund nicht lesen.

### Ein Teamserver: Central-Modus hinter einem Reverse Proxy {#a-team-server-central-mode-behind-a-reverse-proxy}

Für ein Team läuft ContextIndex im **Central-Modus** hinter einem Reverse Proxy, der HTTPS terminiert. Ergänze in `contextindex.env` (oder als
`Environment=`-Zeilen in der Unit):

```bash
ContextIndex__DeploymentMode=Central
ContextIndex__PublicBaseUrl=https://contextindex.example.org
ContextIndex__AllowedSourceRoots__0=/srv/sources
ContextIndex__TrustedProxies__0=127.0.0.1
ContextIndex__AllowInsecureHttp=true          # only because the proxy talks plain HTTP to ContextIndex on the same machine
AllowedHosts=contextindex.example.org
ASPNETCORE_URLS=http://127.0.0.1:5184
```

- Der **Central-Modus** indiziert nur Ordner unter `AllowedSourceRoots` und weist jeden lokalen Pfad zurück, bis Stammverzeichnisse konfiguriert sind. Lege die
  Repositorys dort ab, sodass der Benutzer `contextindex` sie lesen kann.
- **Der Proxy** muss WebSocket-Verbindungen durchleiten (die Weboberfläche hält eine dauerhafte Verbindung offen). Ein nginx-Beispiel:

```nginx
server {
    listen 443 ssl;
    server_name contextindex.example.org;
    # ssl_certificate ... ; ssl_certificate_key ... ;

    location / {
        proxy_pass http://127.0.0.1:5184;
        proxy_http_version 1.1;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection "upgrade";
        proxy_read_timeout 300s;
    }
}
```

Wähle anschliessend PostgreSQL ([PostgreSQL mit pgvector](./postgresql)) und konfiguriere Single Sign-on sowie Projektberechtigungen. Einzelheiten zum
Central-Modus findest du unter [Betriebsmodi](../administration/deployment-modes) und [Sicherheitshärtung](../administration/security-hardening).

## Git-Repositorys anderer Benutzer {#git-repositories-of-other-users}

Git verweigert die Arbeit in einem Repository, das einem anderen Betriebssystembenutzer gehört (*dubious ownership*). Wenn der Dienstbenutzer
Repositorys indiziert, die ihm nicht gehören, funktioniert die Indizierung mit Git-Unterstützung für diese nicht: Ein Arbeitsverzeichnis wird dann als gewöhnliche Dateien gelesen (kein Branch,
kein Commit, keine Kennzeichnungen für nicht committete Änderungen), und bei einem Ordner mit dem Git-Modus <span class="ci-ui" data-key="GitModeRef">Branch / Tag / Commit</span> schlägt die Indizierung fehl. Entweder
überträgst du dem Dienstbenutzer die Eigentümerschaft der Repositorys (oder lässt ihn diese klonen), oder du setzt **nur für vertrauenswürdige Repositorys**
`CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true` für den Dienst (dadurch wird die Eigentümerprüfung von Git für ContextIndex deaktiviert).

## GPU-Beschleunigung {#gpu-acceleration}

Das NVIDIA Container Toolkit verwendet standardmässig `compute,utility`. Damit kann `nvidia-smi` die GPU anzeigen, auch wenn der NVIDIA-Vulkan-Treiber und sein Manifest (ICD) fehlen. Der lokale Chat und WebGPU-Embeddings benötigen diesen Treiber. Ergänze beim Erstellen des Containers den Befehl `docker run` um `--gpus all -e NVIDIA_DRIVER_CAPABILITIES=compute,utility,graphics`. Verwende auf Kaggle oder in einem Kubernetes-Cluster mit fest vorgegebenen Treiberfunktionen das NVIDIA-Beschleunigungspaket (CUDA), sofern es verfügbar ist.

Unter **Linux x64** kann der lokale KI-Chat NVIDIA-, AMD- und Intel-GPUs über Vulkan verwenden:

```bash
sudo apt install libvulkan1 mesa-vulkan-drivers vulkan-tools   # AMD and Intel (Mesa)
# NVIDIA: install the proprietary driver of your distribution (it includes its Vulkan driver), plus libvulkan1
vulkaninfo --summary                                            # lists the devices Vulkan sees
```

Eine GPU mit Unterstützung für Vulkan 1.2 oder neuer ist erforderlich; Software-Renderer wie llvmpipe werden nicht verwendet. Ein Systemdienst benötigt Zugriff auf die
GPU-Gerätedateien: Der Dienstbenutzer muss Mitglied der Gruppe sein, der diese gehören, in der Regel `render` (ältere Systeme: `video`); `service install` fügt ihn hinzu.
Die Unit verwendet keine Einstellungen, die die GPU ausblenden würden (`PrivateDevices=`, `ProtectClock=`, `DevicePolicy=`), siehe
[GPU-Zugriff](../administration/running-as-a-service.md#gpu-access). Unter ARM64
läuft der Chat auf der CPU. Siehe [Die GPU wird nicht verwendet](../troubleshooting/gpu-not-used).

## Dateien und Ordner {#files-and-folders}

| Pfad | Inhalt |
|---|---|
| Dort, wo du das Archiv entpackt hast | Das Programm |
| `~/.local/share/contextindex` (oder `$XDG_DATA_HOME/contextindex`, oder `ContextIndex__DataDirectory`) | Das [Datenverzeichnis](../administration/data-directory) |
| Das Journal (`journalctl`) oder dein Terminal | Das Protokoll: ContextIndex schreibt es ausschliesslich auf die Konsole |

## Fehlerbehebung {#troubleshooting}

| Symptom | Ursache | Lösung |
|---|---|---|
| `Couldn't find a valid ICU package installed on the system.` | ICU fehlt. | Installiere das ICU-Paket deiner Distribution (`libicu*`). |
| Der KI-Chat kann ein Modell nicht laden: *the native llama.cpp runtime could not be loaded on this platform* | `libgomp1` fehlt. | `sudo apt install libgomp1`, starte ContextIndex neu. |
| *address already in use* | Port 5184 ist belegt. | Beende den anderen Prozess oder setze `ASPNETCORE_URLS=http://127.0.0.1:<port>`. |
| Der Dienstbenutzer kann einen Quellordner nicht lesen | Dateiberechtigungen. | Gib dem Benutzer `contextindex` Lesezugriff (und Ausführungsrechte für die Ordner) oder füge ihn zur Eigentümergruppe hinzu. |
| Der Überwachungsmodus reagiert bei grossen Repositorys nicht auf Änderungen | Die inotify-Limits des Kernels sind erreicht. Die Projektseite zeigt eine Warnung an, Administratoren erhalten die Benachrichtigung `indexing.watch_failed`, und die Meldung nennt `fs.inotify.max_user_watches` und `fs.inotify.max_user_instances`. | Erhöhe die beiden Limits (`sysctl`, siehe [Überwachungsmodus gestoppt](../troubleshooting/indexing-problems#watch-failed)) oder verwende den Modus *Intervall*. |
| Der Dienst startet mit einer leeren Installation | Der Dienst verwendet sein eigenes Datenverzeichnis, `/var/lib/contextindex`, nicht das deines Kontos. | Siehe [Bestehende Installation](../administration/running-as-a-service.md#existing-installation). |
| Nach einer Wiederherstellung oder einem Umzug müssen sich alle erneut anmelden | Der Schlüsselbund fehlt oder wurde ersetzt. | Stelle `keys/` zusammen mit den Datenbanken wieder her (und dem Zertifikat, falls du eines verwendest). |

Mehr dazu: [Fehlerbehebung](../troubleshooting/).

## Verwandte Seiten {#related-pages}

- [Docker und Docker Compose](./docker)
- [Upgrade](./upgrading), [Sicherung und Wiederherstellung](./backup-and-restore), [Deinstallation](./uninstall)
- [Betriebsmodi](../administration/deployment-modes)
