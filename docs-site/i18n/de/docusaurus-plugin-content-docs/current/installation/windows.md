---
title: "Installation unter Windows"
description: "ContextIndex aus dem Release-Archiv unter Windows x64 installieren: herunterladen, überprüfen, starten, die CLI zum PATH hinzufügen, bei der Anmeldung starten, als Dienst ausführen, Firewall, Konfiguration und GPU-Treiber."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Diese Seite beschreibt die Installation des Release-Archivs unter **Windows 10 oder 11 (x64 oder ARM64)** für deinen eigenen Gebrauch. Für einen Teamserver lies zusätzlich
[Betriebsmodi](../administration/deployment-modes).

## Voraussetzungen {#requirements}

- Windows x64 oder Windows auf ARM (ARM64). Unter Windows auf ARM nimmst du die `win-arm64`-Dateien statt `win-x64` (Archiv und MSI); alle
  Schritte sind gleich. Der lokale KI-Chat läuft dort auf der CPU ([Windows ARM64 und Intel-Macs](../getting-started/system-requirements#windows-arm64-and-intel-macs)).
- Keine .NET-Installation nötig: Das Archiv enthält die Laufzeitumgebung.
- Optional: [Git for Windows](https://git-scm.com/download/win) im `PATH` für die Indizierung mit Git-Unterstützung (Branches, Commits, nicht committete
  Änderungen, Git-Refs, Remote-Mirrors).
- Optional: ein aktueller GPU-Treiber für die GPU-Beschleunigung des lokalen KI-Chats (siehe [GPU-Treiber](#gpu-drivers)).

## Installationspaket (empfohlen für einen Dienst) {#installer-package}

Das **MSI** installiert ContextIndex für den ganzen Computer und führt es als Windows-Dienst aus. Es ist die richtige Wahl für einen PC, der
ContextIndex dauerhaft bereitstellt. Die Schritte 1 bis 5 weiter unten beschreiben das Archiv, das für die Nutzung unter deinem eigenen Konto die Wahl bleibt.

1. Lade `contextindex-0.9.0-beta.4-win-x64.msi` und `SHA256SUMS.txt` von der GitHub-Releases-Seite des Projekts herunter und vergleiche die
   Prüfsumme mit ihrer Zeile in `SHA256SUMS.txt` ([Download überprüfen](./verify-download)):

   ```powershell
   (Get-FileHash .\contextindex-0.9.0-beta.4-win-x64.msi -Algorithm SHA256).Hash.ToLower()
   ```

2. Installiere es in einer PowerShell **mit Administratorrechten** (oder doppelklicke die Datei und bestätige die Administratorabfrage):

   ```powershell
   msiexec /i contextindex-0.9.0-beta.4-win-x64.msi
   ```

   Das Paket ist nicht mit Authenticode signiert, deshalb kann SmartScreen beim Öffnen warnen ([SmartScreen](#smartscreen)).
3. Öffne ein **neues** Terminal (der `PATH` hat sich geändert) und prüfe den Dienst:

   ```powershell
   contextindex service status
   ```

4. Öffne **http://127.0.0.1:5184** und schliesse die [Ersteinrichtung](../getting-started/first-run-setup) ab. Dabei wird ein einmaliger Einrichtungs-Token abgefragt,
   den der Dienst ins Ereignisprotokoll schreibt (siehe unten).

| Was | Wo |
|---|---|
| Das Programm | `C:\Program Files\ContextIndex` (der Inhalt des Archivs) |
| Die CLI | Der Ordner `cli` wird dem systemweiten `PATH` hinzugefügt: `contextindex` funktioniert in jedem neuen Terminal |
| Der Dienst | `ContextIndex`, Start *Automatisch (Verzögerter Start)*, Konto *LocalService*; er wird am Ende der Installation gestartet |
| Das Datenverzeichnis | `C:\ProgramData\ContextIndex`, nicht dein `%LOCALAPPDATA%\ContextIndex` |
| Das Protokoll und der Einrichtungs-Token | Ereignisanzeige → *Windows-Protokolle → Anwendung*, Quelle `ContextIndex` (der Token steht in einer Warnung: `ContextIndex has no users yet. First-run setup token: …`) |

Der Dienst verhält sich wie unter [Als Windows-Dienst ausführen](#run-as-a-windows-service) beschrieben: eigenes Datenverzeichnis, Quellordner,
die sein Konto lesen können muss, und der KI-Chat auf der CPU. Der Installer bricht ab, wenn bereits ein Dienst `ContextIndex` existiert, den
er nicht installiert hat (zum Beispiel einer, der aus einem Archiv registriert wurde): Entferne diesen zuerst mit `contextindex service uninstall`
in einem Terminal mit Administratorrechten. Das Datenverzeichnis bleibt erhalten.

**Upgrade:** Führe das MSI der neuen Version aus; es entfernt die alte Version mit ihrem Dienst, installiert die neuen Dateien und startet den
Dienst wieder. Der Installer lehnt eine ältere Version ab. [Upgrade](./upgrading#installer-packages) beschreibt die Schritte, und der Updater
in der Anwendung zeigt nur den Befehl an ([Updates](../administration/updates)).

**Entfernen:** *Einstellungen → Apps → Installierte Apps → ContextIndex → Deinstallieren* oder in einem Terminal mit Administratorrechten:

```powershell
msiexec /x contextindex-0.9.0-beta.4-win-x64.msi
```

Das entfernt das Programm, den Dienst und den `PATH`-Eintrag. Das Datenverzeichnis `C:\ProgramData\ContextIndex` bleibt erhalten; lösche es
selbst, wenn du es nicht mehr brauchst ([Deinstallieren](./uninstall)).

**Nach einer interaktiven Installation** zeigt ein Fenster das Einrichtungs-Token und die Adresse der Einrichtungsseite, je mit einer Kopierschaltfläche. Hat der Dienst das Token nach 20 Sekunden noch nicht geschrieben, sagt das Fenster, wo du suchen kannst. Eine stille Installation (`/qn`, `/passive`) zeigt kein Fenster.

**Ein Symbol im Infobereich statt eines Dienstes** (für einen Computer, an dem du arbeitest): Gib `CONTEXTINDEX_MODE=tray` mit. Es wird kein Dienst registriert; das Installationsprogramm führt [`contextindex tray install`](#5-start-automatically-at-sign-in) für den installierenden Benutzer aus, mit dessen Datenverzeichnis. Upgrades behalten die Wahl. Die Deinstallation entfernt nur die Anmeldeaufgabe des deinstallierenden Benutzers; andere Benutzer führen vorher `contextindex tray uninstall` aus.

```powershell
msiexec /i contextindex-0.9.0-beta.4-win-x64.msi CONTEXTINDEX_MODE=tray
```

## 1. Herunterladen und überprüfen {#1-download-and-verify}

Lade `contextindex-<version>-win-x64.zip` und `SHA256SUMS.txt` von der GitHub-Releases-Seite des Projekts herunter. Vergleiche die Prüfsumme in
PowerShell:

```powershell
$expected = (Select-String -Path .\SHA256SUMS.txt -Pattern 'win-x64.zip').Line.Split(' ')[0]
$actual   = (Get-FileHash .\contextindex-<version>-win-x64.zip -Algorithm SHA256).Hash.ToLower()
$expected -eq $actual   # True
```

Empfohlen: Überprüfe die Signatur von `SHA256SUMS.txt` mit cosign und optional den Herkunftsnachweis des Builds mit der GitHub CLI
(`gh attestation verify .\contextindex-<version>-win-x64.zip --repo context-index/ContextIndex`); beide Befehle findest du unter
[Einen Download überprüfen](./verify-download#signature).

## 2. Entpacken {#2-extract}

Entpacke das Archiv in einen eigenen Ordner, zum Beispiel unter `%LOCALAPPDATA%\Programs`:

```powershell
$target = "$env:LOCALAPPDATA\Programs\ContextIndex"
New-Item -ItemType Directory -Force $target | Out-Null
Expand-Archive .\contextindex-<version>-win-x64.zip -DestinationPath $target
# result: %LOCALAPPDATA%\Programs\ContextIndex\contextindex-<version>-win-x64\web and \cli
```

Verwende für jede Version einen eigenen Ordner: Bei einem [Upgrade](./upgrading) wird die neue Version neben der alten entpackt und überschreibt nie die Dateien der laufenden Version.
Für die Installation in deinem eigenen Profil brauchst du keine Administratorrechte.

## 3. Starten {#3-start}

Starte den Webhost:

```powershell
& "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\web\ContextIndex.Web.exe"
```

oder doppelklicke im Explorer auf `web\ContextIndex.Web.exe`. Ein Konsolenfenster zeigt das Protokoll:

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: C:\Users\<you>\AppData\Local\ContextIndex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

Öffne **http://127.0.0.1:5184** und schliesse die [Ersteinrichtung](../getting-started/first-run-setup) ab. Wenn du das Konsolenfenster schliesst (oder
<kbd>Ctrl</kbd>+<kbd>C</kbd> drückst), wird ContextIndex beendet; laufende Indizierungsläufe werden als <span class="ci-ui" data-key="ChatStatusInterrupted">Unterbrochen</span> markiert und beim nächsten
Start inkrementell fortgesetzt.

### SmartScreen {#smartscreen}

Die Windows-Binärdateien sind nicht mit Authenticode signiert. Wenn du `ContextIndex.Web.exe` zum ersten Mal aus einem heruntergeladenen Archiv startest,
zeigt Microsoft Defender SmartScreen möglicherweise *Der Computer wurde durch Windows geschützt* an. Überprüfe den Download zuerst mit `SHA256SUMS.txt` und wähle dann
*Weitere Informationen* → *Trotzdem ausführen*. Alternativ kannst du vor dem Entpacken die Download-Markierung vom Archiv entfernen:
`Unblock-File .\contextindex-<version>-win-x64.zip`. Smart App Control und weitere Details:
[Einen Download überprüfen](./verify-download#windows-smartscreen).

## 4. Die CLI zum PATH hinzufügen {#4-put-the-cli-on-the-path}

Das Befehlszeilentool ist `cli\contextindex.exe`. Füge den Ordner zu deinem Benutzer-`PATH` hinzu, damit `contextindex` in jedem Terminal funktioniert und
Coding-Agenten `contextindex mcp` starten können:

```powershell
$cli = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\cli"
[Environment]::SetEnvironmentVariable('Path', [Environment]::GetEnvironmentVariable('Path', 'User') + ";$cli", 'User')
# open a new terminal, then:
contextindex info
```

`contextindex info` gibt die Version, das Datenverzeichnis, die Datenbank und die installierten Modelle als JSON aus. Ändere nach einem Upgrade
den `PATH`-Eintrag auf den neuen Ordner (oder verwende den absoluten Pfad in deiner MCP-Konfiguration). Den Einstellungsdialog statt
PowerShell und was zu tun ist, wenn `contextindex` *nicht erkannt* wird, findest du unter [Die CLI installieren](../cli/install.md#windows).

## 5. Bei der Anmeldung automatisch starten {#5-start-automatically-at-sign-in}

`contextindex tray install` startet ContextIndex bei jeder Anmeldung, mit einem Symbol im Infobereich. Dafür brauchst du keine Administratorrechte ([die CLI im PATH](#4-put-the-cli-on-the-path)):

```powershell
contextindex tray install --start
```

Der Webhost läuft unter deinem Konto ohne Konsolenfenster: Datenverzeichnis, Schlüsselring und GPU sind dieselben wie beim Start von Hand. Das Menü des Symbols zeigt Status und Zustand des Servers und bietet:

- **Server anhalten** / **Server starten**
- **Dashboard öffnen**
- **Einrichtungstoken anzeigen** (bei einer neuen Installation; das Fenster öffnet sich auch einmal von selbst)
- **Dieses Symbol ausblenden**: Der Server läuft weiter; `contextindex tray` zeigt das Symbol wieder an

`contextindex tray status` zeigt, ob er läuft und bei der Anmeldung startet, `contextindex tray uninstall` hält den Server an und entfernt die Anmeldeaufgabe. Nachdem du eine neue Version entpackt hast, führe `tray uninstall` mit der alten und `tray install` mit der neuen aus.

## Als Windows-Dienst ausführen {#run-as-a-windows-service}

Der Webhost läuft nativ als Windows-Dienst: Er meldet seinen Status an den Service Control Manager, verwendet den Ordner von
`ContextIndex.Web.exe` als Inhaltsstammverzeichnis und schreibt Warnungen und Fehler zusätzlich in das Ereignisprotokoll. Entpacke das Archiv in einen
systemweiten Ordner (zum Beispiel `C:\Program Files\ContextIndex`) und führe dann in einer PowerShell **mit Administratorrechten** Folgendes aus:

```powershell
& "C:\Program Files\ContextIndex\contextindex-<version>-win-x64\cli\contextindex.exe" service install
contextindex service status
```

[`contextindex service install`](../cli/service.md) registriert den Dienst `ContextIndex` (Starttyp *Automatisch (Verzögerter Start)*, Konto
*LocalService*, Neustart nach Fehlern), weist ihm das Datenverzeichnis `C:\ProgramData\ContextIndex` zu, registriert die Ereignisprotokollquelle und
startet ihn. Details, Optionen und Updates: [Als Dienst ausführen](../administration/running-as-a-service.md#windows-service).

| Punkt | Grund |
|---|---|
| Der Dienst hat ein **eigenes Datenverzeichnis** | Das standardmässige Datenverzeichnis gehört dem Konto, unter dem der Prozess läuft. Der Dienst verwendet `C:\ProgramData\ContextIndex`, nicht dein `%LOCALAPPDATA%\ContextIndex`: Sein erster Start ist eine neue Installation mit eigener Ersteinrichtung. Wie du deine bestehende Installation bereitstellst, erfährst du unter [Bestehende Installation](../administration/running-as-a-service.md#existing-installation). |
| Behalte dauerhaft dasselbe Konto bei | Unter Windows wird der Schlüsselbund mit DPAPI für das Konto geschützt, unter dem ContextIndex läuft. Ein anderes Konto kann ihn nicht entschlüsseln: Benutzer müssen sich erneut anmelden, und die gespeicherten Datenbankpasswörter sowie die PostgreSQL-Verbindung der Verwaltungsdatenbank können nicht gelesen werden. |
| Führe die CLI mit dem Datenverzeichnis des Dienstes aus | `contextindex --data C:\ProgramData\ContextIndex …`. Befehle, die gespeicherte Geheimnisse benötigen, brauchen den Schlüsselbund des Dienstkontos; verwende dafür die Weboberfläche. |
| Quellordner müssen für das Dienstkonto lesbar sein | *LocalService* kann dein Benutzerprofil nicht lesen und greift anonym auf Netzwerkfreigaben zu. Gewähre Lesezugriff (`icacls C:\repos /grant "NT AUTHORITY\LocalService:(OI)(CI)RX"`) oder verwende `--account NetworkService`. |
| Rechne damit, dass der KI-Chat auf der CPU läuft | Dienste laufen ohne Desktopsitzung; der Vulkan-Loader des GPU-Treibers kann dort oft nicht verwendet werden (*The Vulkan driver could not be initialized*). |
| Protokolle | Warnungen und Fehler (einschliesslich des einmaligen Einrichtungs-Tokens) findest du in der Ereignisanzeige unter *Windows-Protokolle → Anwendung*, Quelle `ContextIndex`. |

Für eine persönliche Installation ist die [geplante Aufgabe](#5-start-automatically-at-sign-in) einfacher; dabei bleiben dein Datenverzeichnis und die
GPU erhalten.

## Firewall und Netzwerk {#firewall-and-network}

Im Local-Modus lauscht ContextIndex nur auf `127.0.0.1:5184`. Von anderen Computern aus ist nichts erreichbar, und Windows fragt nicht nach einer
Firewallregel.

**Ein anderer Port.** Starte den Webhost mit `--urls`:

```powershell
.\ContextIndex.Web.exe --urls http://127.0.0.1:5185
```

oder setze die Umgebungsvariable `ASPNETCORE_URLS`. Wenn der Port belegt ist, schlägt der Start mit dem Fehler *address already in use* des
Webservers fehl; wähle einen anderen Port.

**Zugriff von anderen Computern.** Dadurch wird aus einer persönlichen Installation ein Server. Bevorzuge eine richtige Teameinrichtung (Central-Modus hinter einem
Reverse Proxy mit HTTPS, siehe [Betriebsmodi](../administration/deployment-modes)). Wenn du es trotzdem in einem vertrauenswürdigen
Netzwerk ausprobieren möchtest:

1. Lausche auf allen Schnittstellen: `--urls http://0.0.0.0:5184`.
2. Erlaube den Hostnamen, den die anderen verwenden: Im Local-Modus werden nur `localhost`, `127.0.0.1` und `[::1]` akzeptiert; jeder andere Hostname führt zu
   *400 Bad Request*. Setze `AllowedHosts`, zum Beispiel `$env:AllowedHosts = 'localhost;127.0.0.1;mypc.lan'`.
3. Erlaube den Port in der Firewall (als Administrator):
   `New-NetFirewallRule -DisplayName 'ContextIndex' -Direction Inbound -Protocol TCP -LocalPort 5184 -Action Allow -Profile Private`.
4. Die Ersteinrichtung benötigt das Einrichtungs-Token aus der Konsole oder dem Protokoll (von jedem Computer aus); eine Anmeldung von einem anderen Computer zählt
   für die Kontosperre mit (5 falsche Passwörter sperren das Konto für 15 Minuten).

## Konfiguration {#configuration}

Einstellungen, die nicht in der Weboberfläche verfügbar sind, werden über Konfigurationsschlüssel festgelegt (siehe die
[Konfigurationsreferenz](../administration/configuration-reference)). Setze sie unter Windows als **Benutzerumgebungsvariablen**, mit
`__` als Trennzeichen:

```powershell
[Environment]::SetEnvironmentVariable('ContextIndex__DataDirectory', 'C:\ContextIndex\data', 'User')
```

Umgebungsvariablen bleiben bei Upgrades erhalten und werden vom Webhost **und** von der CLI gelesen. `web\appsettings.json` funktioniert ebenfalls für den
Webhost, wird aber mit jeder neuen Version ersetzt und von der CLI nicht gelesen.

## GPU-Treiber {#gpu-drivers}

Der lokale KI-Chat verwendet eine GPU über **Vulkan**, das jeder aktuelle GPU-Treiber installiert (`C:\Windows\System32\vulkan-1.dll`). Installiere
den aktuellen Treiber deines GPU-Herstellers (NVIDIA, AMD oder Intel); CUDA oder ein anderes SDK ist nicht nötig. Die Seite **KI → Lokale KI-Modelle** zeigt,
ob die GPU verwendet wird und warum gegebenenfalls nicht. Bei Remote-Desktop-Sitzungen und Konten ohne GPU-Zugriff wird auf die CPU zurückgegriffen. Siehe
[Die GPU wird nicht verwendet](../troubleshooting/gpu-not-used).

Das Release-Archiv berechnet Embeddings auch auf einer GPU über **DirectML**, auf jeder DirectX-12-GPU, mit dem DirectML von Windows (Windows 11). Unter
Windows 10 ist das DirectML des Systems zu alt: **KI → Modelle & Embeddings → Hardware** bietet Microsofts DirectML-Redistributable an (etwa
193 MB werden einmalig von nuget.org oder deinem Mirror heruntergeladen, etwa 18 MB bleiben im Datenverzeichnis; ausgehendes HTTPS zu `api.nuget.org`, oder setze
`ContextIndex__Embeddings__DirectMlFeed` auf `off`). Siehe [DirectML unter Windows 10](../user-guide/models-and-embeddings#directml-on-windows-10).
Bei jedem GPU-Fehler wird auf die CPU zurückgegriffen.

## Dateien und Ordner {#files-and-folders}

| Pfad | Inhalt |
|---|---|
| `%LOCALAPPDATA%\Programs\ContextIndex\contextindex-<version>-win-x64\` | Das Programm (wo du es entpackt hast) |
| `%LOCALAPPDATA%\ContextIndex\` | Das [Datenverzeichnis](../administration/data-directory): Datenbanken, Schlüsselbund, Modelle, Backups |

ContextIndex schreibt keine Registrierungseinträge und nichts nach `Program Files`. Siehe [Deinstallation](./uninstall).

## Fehlerbehebung {#troubleshooting}

| Symptom | Ursache | Lösung |
|---|---|---|
| Das Konsolenfenster schliesst sich sofort | Ein Startfehler; die Meldung verschwindet mit dem Fenster. | Starte den Webhost aus einem PowerShell-Fenster, um den Fehler zu lesen. |
| *address already in use* | Ein anderes Programm (oder eine zweite ContextIndex-Instanz) verwendet Port 5184. | Beende den anderen Prozess oder verwende `--urls` mit einem anderen Port. |
| Der Browser zeigt *400 Bad Request* an | Die Seite wurde im Local-Modus unter einem anderen Hostnamen als `localhost` oder `127.0.0.1` geöffnet. | Verwende `http://127.0.0.1:5184` oder setze `AllowedHosts`. |
| `contextindex` wird nicht erkannt | Der Ordner `cli` ist nicht im `PATH`, oder das Terminal wurde vor der Änderung geöffnet. | Füge ihn hinzu (Schritt 4) und öffne ein neues Terminal. |
| Nach dem Wechsel zu einem anderen Konto müssen sich alle erneut anmelden, und gespeicherte PostgreSQL-Passwörter funktionieren nicht mehr | Der Schlüsselbund ist an das Windows-Konto gebunden (DPAPI). | Behalte das Konto bei oder gib die Passwörter erneut ein. Siehe [Sicherung und Wiederherstellung](./backup-and-restore#restore-on-another-machine). |

Mehr dazu: [Fehlerbehebung](../troubleshooting/).

## Verwandte Seiten {#related-pages}

- [Schnellstart](../getting-started/quick-start)
- [Upgrade](./upgrading), [Sicherung und Wiederherstellung](./backup-and-restore), [Deinstallation](./uninstall)
- [Das Datenverzeichnis](../administration/data-directory)
