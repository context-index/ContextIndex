---
title: "Installation unter macOS"
description: "Installiere ContextIndex aus dem Release-Archiv auf einem Mac mit Apple Silicon: Download, Überprüfung, Gatekeeper und Quarantäne, Start bei der Anmeldung mit launchd und das Datenverzeichnis."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Diese Seite beschreibt die Installation aus dem Release-Archiv auf einem **Mac mit Apple Silicon** (M1 oder neuer; `uname -m` gibt `arm64` aus). Für
**Intel-Macs** (`uname -m` gibt `x86_64` aus) gibt es keinen Server: ONNX Runtime hat nach 1.23.2 keinen Build für Intel-Macs mehr. Ein Intel-Mac
kann den [Client-Agent](./client-agent) mit einem Server auf einem anderen Rechner verwenden
([Systemanforderungen](../getting-started/system-requirements#windows-arm64-and-intel-macs)).

## Voraussetzungen {#requirements}

- macOS auf Apple Silicon (`osx-arm64`).
- Keine .NET-Installation erforderlich: Das Archiv enthält die Laufzeitumgebung.
- Optional: Git für eine Indizierung mit Git-Unterstützung. macOS bietet beim ersten Aufruf von `git` an, die Command Line Tools zu installieren
  (`xcode-select --install`), oder du verwendest Homebrew (`brew install git`).

Der lokale KI-Chat läuft unter macOS auf der CPU (die CPU von Apple Silicon ist schnell; ContextIndex lagert Berechnungen nur über Vulkan auf GPUs aus, nicht über Metal). Siehe
[Systemanforderungen](../getting-started/system-requirements#gpu-optional). Embedding-Modelle können auf Apple Silicon CoreML
(*Apple-GPU / Neural Engine*) verwenden, wenn ein Administrator dies unter
[Modelle & Embeddings → Hardware](../user-guide/models-and-embeddings#hardware) auswählt; dies wurde noch nicht auf echter Hardware überprüft, und bei jedem
Fehler wird auf die CPU zurückgegriffen.

## Installationspaket {#installer-package}

Das **pkg** installiert ContextIndex für alle Benutzer und führt es als launchd-Daemon aus, der mit dem Computer startet. Es ist die richtige Wahl
für einen Mac, der ContextIndex dauerhaft bereitstellt. Die Schritte 1 bis 4 weiter unten beschreiben das Archiv, das für die Nutzung unter deinem
eigenen Konto die Wahl bleibt.

1. Lade `contextindex-0.9.0-beta.4-osx-arm64.pkg` und `SHA256SUMS.txt` von der GitHub-Releases-Seite des Projekts herunter und prüfe die Datei
   ([Download überprüfen](./verify-download)):

   ```bash
   grep '  contextindex-0.9.0-beta.4-osx-arm64.pkg$' SHA256SUMS.txt | shasum -a 256 -c
   ```

2. Installiere es im Terminal (oder öffne die Datei im Finder und folge dem Installer):

   ```bash
   sudo installer -pkg contextindex-0.9.0-beta.4-osx-arm64.pkg -target /
   ```

3. Öffne **http://127.0.0.1:5184** und schliesse die [Ersteinrichtung](../getting-started/first-run-setup) ab. Dabei wird ein einmaliger Einrichtungs-Token abgefragt,
   den der Dienst in seine Protokolldatei schreibt:

   ```bash
   sudo tail -f /Library/Logs/ContextIndex/contextindex.log
   ```

**Gatekeeper.** Das Paket ist noch **nicht mit einer Developer ID signiert** (und nicht notarisiert). Wurde es mit einem Browser heruntergeladen, blockiert macOS
es beim Öffnen im Finder mit einer Meldung wie *„contextindex-… .pkg“ wurde nicht geöffnet*. Nachdem du den Download mit
`SHA256SUMS.txt` überprüft hast, erlaube es unter *Systemeinstellungen → Datenschutz & Sicherheit → Trotzdem öffnen* oder entferne zuvor die Quarantäne-Markierung:

```bash
xattr -d com.apple.quarantine contextindex-0.9.0-beta.4-osx-arm64.pkg
```

Dateien, die mit `curl` oder `gh release download` heruntergeladen wurden, tragen keine Quarantäne-Markierung. Mehr: [Download überprüfen](./verify-download#macos-gatekeeper).

| Was | Wo |
|---|---|
| Das Programm | `/usr/local/contextindex` (der Inhalt des Archivs) |
| Die CLI | Der Link `/usr/local/bin/contextindex` |
| Der Dienst | Der launchd-Daemon `local.contextindex` (`/Library/LaunchDaemons/local.contextindex.plist`), ausgeführt von einem versteckten Systembenutzer; gestartet am Ende der Installation und bei jedem Systemstart |
| Das Datenverzeichnis | `/Library/Application Support/ContextIndex`, nicht dein `~/Library/Application Support/ContextIndex` |
| Das Protokoll und der Einrichtungs-Token | `/Library/Logs/ContextIndex/contextindex.log` |
| Die Paketquittung | `ch.contextindex.contextindex` (`pkgutil --pkg-info ch.contextindex.contextindex`) |

Die Einzelheiten des Daemons stehen unter [Als Dienst ausführen](../administration/running-as-a-service.md#macos-launchd).

**Upgrade:** Installiere das pkg der neuen Version. Sein preinstall-Schritt entfernt zuerst die alte Version mit ihrem Dienst, sodass keine alte Datei
neben den neuen bleibt; das Datenverzeichnis wird nie angetastet. [Upgrade](./upgrading#installer-packages) beschreibt die Schritte.

**Entfernen:** macOS-Pakete haben kein Deinstallationsprogramm, deshalb bringt das Paket eines mit:

```bash
sudo /usr/local/contextindex/uninstall.sh
```

Es entfernt den Dienst, `/usr/local/contextindex`, den Link und die Paketquittung. Das Datenverzeichnis bleibt erhalten.

## 1. Herunterladen und überprüfen {#1-download-and-verify}

Lade `contextindex-<version>-osx-arm64.tar.gz` und `SHA256SUMS.txt` von der GitHub-Releases-Seite des Projekts herunter und führe dann Folgendes aus:

```bash
grep '  contextindex-<version>-osx-arm64.tar.gz$' SHA256SUMS.txt | shasum -a 256 -c
# contextindex-<version>-osx-arm64.tar.gz: OK
```

Empfohlen: Prüfe die Signatur von `SHA256SUMS.txt` mit cosign ([Einen Download überprüfen](./verify-download#signature)).

## 2. Entpacken {#2-extract}

```bash
mkdir -p ~/Applications/ContextIndex
tar -xzf contextindex-<version>-osx-arm64.tar.gz -C ~/Applications/ContextIndex
```

### Gatekeeper und Quarantäne {#gatekeeper-and-quarantine}

Die Binärdateien sind ad hoc signiert, aber **nicht notarisiert**. Mit einem Browser heruntergeladene Dateien tragen das Quarantäneattribut, und Gatekeeper
verweigert ihre Ausführung (*"ContextIndex.Web" cannot be opened because the developer cannot be verified*, oder die nativen Bibliotheken lassen sich nicht
laden). Entferne nach der Überprüfung des Downloads mit `SHA256SUMS.txt` das Attribut aus dem gesamten Ordner:

```bash
xattr -dr com.apple.quarantine ~/Applications/ContextIndex/contextindex-<version>-osx-arm64
```

Entferne es aus dem Ordner, nicht nur aus der ausführbaren Datei: Die nativen Bibliotheken (ONNX Runtime, llama.cpp) werden ebenfalls daraus geladen.
Mit `curl` oder `gh release download` heruntergeladene Archive tragen kein Quarantäneattribut.

## 3. Starten {#3-start}

```bash
~/Applications/ContextIndex/contextindex-<version>-osx-arm64/web/ContextIndex.Web
```

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: /Users/<you>/Library/Application Support/ContextIndex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

Öffne **http://127.0.0.1:5184** und schliesse die [Ersteinrichtung](../getting-started/first-run-setup) ab. <kbd>Ctrl</kbd>+<kbd>C</kbd>
im Terminal beendet ContextIndex.

Nimm die CLI für das Terminal und deine Coding-Agenten in deinen `PATH` auf:

```bash
mkdir -p ~/.local/bin
ln -sf ~/Applications/ContextIndex/contextindex-<version>-osx-arm64/cli/contextindex ~/.local/bin/contextindex
# add ~/.local/bin to PATH in ~/.zshrc if it is not there: export PATH="$HOME/.local/bin:$PATH"
contextindex info
```

Mehr dazu, auch für Apps, die aus dem Dock gestartet werden, und bei *command not found*: [Die CLI installieren](../cli/install.md#macos).

## 4. Bei der Anmeldung starten (launchd) {#4-start-at-login-launchd}

ContextIndex hat keinen Menüleisteneintrag und kein eigenes Anmeldeobjekt. Ein Launch-Agent startet es bei deiner Anmeldung und startet es neu, wenn es beendet wird.
(Das Beispiel `contrib/launchd/local.contextindex.plist` aus dem Archiv ist ein systemweiter Daemon, beschrieben unter
[Als Dienst ausführen](../administration/running-as-a-service.md#macos-launchd).) Für den auf dieser Seite verwendeten Ordner erstellst du
den Agenten so:

```xml title="~/Library/LaunchAgents/org.contextindex.web.plist"
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>Label</key><string>org.contextindex.web</string>
  <key>ProgramArguments</key>
  <array>
    <string>/Users/YOU/Applications/ContextIndex/contextindex-VERSION-osx-arm64/web/ContextIndex.Web</string>
  </array>
  <key>WorkingDirectory</key><string>/Users/YOU/Applications/ContextIndex/contextindex-VERSION-osx-arm64/web</string>
  <key>RunAtLoad</key><true/>
  <key>KeepAlive</key><dict><key>SuccessfulExit</key><false/></dict>
  <key>StandardOutPath</key><string>/Users/YOU/Library/Logs/ContextIndex.log</string>
  <key>StandardErrorPath</key><string>/Users/YOU/Library/Logs/ContextIndex.log</string>
</dict>
</plist>
```

Ersetze `YOU` und `VERSION` und führe dann Folgendes aus:

```bash
launchctl bootstrap gui/$(id -u) ~/Library/LaunchAgents/org.contextindex.web.plist
launchctl kickstart -k gui/$(id -u)/org.contextindex.web     # restart
launchctl bootout gui/$(id -u)/org.contextindex.web          # stop and unload
tail -f ~/Library/Logs/ContextIndex.log                       # the log
```

Der Agent läuft unter deinem Benutzerkonto, verwendet daher dein Datenverzeichnis und kann deine Repositorys lesen. launchd beendet ihn mit `SIGTERM`, und der Host
fährt geordnet herunter (laufende Indizierungsläufe enden mit dem Status *Unterbrochen*); füge `<key>ExitTimeOut</key><integer>45</integer>` hinzu, um ihm die
vollen 30 Sekunden zu geben. Um ContextIndex mit dem Rechner zu starten, ohne Anmeldung und als eigener Systembenutzer, installiere es stattdessen als
launchd-Daemon: `sudo contextindex service install` ([Als Dienst ausführen](../administration/running-as-a-service.md#macos-launchd)).

launchd startet Programme mit einem minimalen `PATH`. Wenn Git mit Homebrew installiert wurde, füge der plist einen `EnvironmentVariables`-Eintrag mit
`PATH` = `/opt/homebrew/bin:/usr/bin:/bin` hinzu, sonst greift die Indizierung mit Git-Unterstützung auf einfache Ordner zurück. Konfigurationsschlüssel gehören
in dasselbe `EnvironmentVariables`-Dictionary, zum Beispiel `ContextIndex__DataDirectory`.

## Ordner und Berechtigungen {#folders-and-permissions}

| Pfad | Inhalt |
|---|---|
| `~/Applications/ContextIndex/contextindex-<version>-osx-arm64/` | Das Programm |
| `~/Library/Application Support/ContextIndex/` | Das [Datenverzeichnis](../administration/data-directory) |

macOS schützt einige Ordner (Schreibtisch, Dokumente, Downloads, iCloud Drive, externe Volumes). Wenn ContextIndex dort Quellen indiziert,
fordert macOS möglicherweise beim ersten Mal eine Zugriffsberechtigung für das Terminal an (oder bei einem Launch-Agenten für ContextIndex); ohne Zugriff kann der Ordner nicht gelesen werden,
und der Indizierungslauf meldet dies. Repositorys in einem anderen Ordner, etwa `~/src`, sind nicht betroffen.

Unter macOS wird der Schlüsselbund im Datenverzeichnis unverschlüsselt gespeichert, sofern kein Zertifikat konfiguriert ist
(`ContextIndex__DataProtection__CertificatePath`); ContextIndex beschränkt den Zugriff auf das Datenverzeichnis auf deinen Benutzer (`0700`).

## Fehlerbehebung {#troubleshooting}

| Symptom | Ursache | Lösung |
|---|---|---|
| *cannot be opened because the developer cannot be verified*, oder *library load disallowed by system policy* | Quarantäneattribut | `xattr -dr com.apple.quarantine <folder>` ([oben](#gatekeeper-and-quarantine)) |
| *address already in use* | Port 5184 ist belegt. | Beende den anderen Prozess oder starte mit `--urls http://127.0.0.1:5185`. |
| Ein Ordner in Dokumente oder Schreibtisch wird nicht indiziert | macOS-Datenschutz | Erlaube den Zugriff unter Systemeinstellungen → Datenschutz & Sicherheit → Dateien und Ordner (oder Festplattenvollzugriff), oder verschiebe die Quellen. |
| Der lokale KI-Chat ist langsamer als auf einem PC mit GPU | Keine GPU-Beschleunigung unter macOS | Das ist zu erwarten; wähle ein kleineres Modell. |

Mehr dazu: [Fehlerbehebung](../troubleshooting/).

## Verwandte Seiten {#related-pages}

- [Schnellstart](../getting-started/quick-start)
- [Upgrade](./upgrading), [Sicherung und Wiederherstellung](./backup-and-restore), [Deinstallation](./uninstall)
