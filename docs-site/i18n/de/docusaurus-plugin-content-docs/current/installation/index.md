---
title: "Installation"
description: "Wähle, wie du ContextIndex installierst: Release-Archiv pro Plattform, Docker, SQLite oder PostgreSQL; was wo installiert wird."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex wird mit einem nativen Installationspaket (Windows, macOS, Debian, Ubuntu, Fedora, RHEL), durch Entpacken eines Archivs oder durch
Starten eines Containers installiert. Das Archiv braucht kein Installationsprogramm, keinen Registry-Eintrag und keine systemweite Änderung: Das Programm ist ein Ordner, und
alles, was es speichert, liegt im **Datenverzeichnis**.

## Wähle deine Installation {#choose-your-installation}

| Situation | Installation | Datenbank | Modus |
|---|---|---|---|
| Dein eigener Windows-PC | [Windows](./installation/windows) | [SQLite](./installation/sqlite) | Local |
| Dein eigener Linux-Arbeitsplatzrechner | [Linux](./installation/linux) | SQLite | Local |
| Ein Mac mit Apple Silicon | [macOS](./installation/macos) | SQLite | Local |
| Ein kurzer Test, oder Container sind bei dir Standard | [Docker](./installation/docker) | SQLite | Local |
| Ein Server für ein Team | [Linux](./installation/linux) mit einem systemd-Dienst oder [Docker](./installation/docker) mit dem PostgreSQL-Overlay | [PostgreSQL mit pgvector](./installation/postgresql) | [Central](./administration/deployment-modes) |

Alle Installationen haben dieselben Funktionen. Die GPU-Beschleunigung des lokalen KI-Chats ist nur in den Release-Archiven für
Windows x64 und Linux x64 verfügbar (siehe [Systemanforderungen](./getting-started/system-requirements#gpu-optional)); unter Windows ARM64 läuft der
lokale KI-Chat auf der CPU. Intel-Macs erhalten nur den [Client-Agent](./installation/client-agent), nicht den Server
([Windows ARM64 und Intel-Macs](./getting-started/system-requirements#windows-arm64-and-intel-macs)).

## Was wo installiert wird {#what-is-installed-where}

| Bestandteil | Speicherort | Wird bei einem Upgrade ersetzt |
|---|---|---|
| Das Programm: `web/` (Webhost) und `cli/` (Befehlszeilen-Tool und lokaler MCP-Server) | Der Ordner, in den du das Archiv entpackst, oder das Container-Image | ja: ein neuer Ordner pro Version |
| Die Daten: Datenbanken, Schlüsselbund, Modelle, Git-Spiegel, Plugins, Backups | Das [Datenverzeichnis](./administration/data-directory) | nein: es bleibt bestehen und wird am selben Ort aktualisiert |
| PostgreSQL-Datenbanken (nur mit PostgreSQL) | Dein PostgreSQL-Server | nein: werden mit `contextindex migrate --confirm-backup` aktualisiert |

Das standardmässige Datenverzeichnis:

| Plattform | Datenverzeichnis |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex`, andernfalls `~/.local/share/contextindex` |
| Docker | `/data` im Container (das Volume `contextindex-data`) |

Der Standard hängt vom **Benutzerkonto** ab, unter dem ContextIndex ausgeführt wird. Um einen anderen Ordner zu verwenden, setze die Umgebungsvariable
`ContextIndex__DataDirectory` (oder `CONTEXTINDEX_DATA`) für den Webhost **und** für die CLI und den MCP-Server, oder übergib `--data <folder>`
an die CLI.

## Installationspakete {#installer-packages}

Für **einen Rechner, auf dem ContextIndex dauerhaft läuft**, ist das Installationspaket der einfachste Weg: Es installiert das Programm, legt
den Befehl `contextindex` in den `PATH` und registriert und startet den Dienst (`contextindex service install`). Jedes Release enthält neben den Archiven diese
Pakete:

| Datei | Für | Installiert nach |
|---|---|---|
| `contextindex-<version>-win-x64.msi`, `contextindex-<version>-win-arm64.msi` | Windows x64, Windows ARM64 | `C:\Program Files\ContextIndex` |
| `contextindex-<version>-osx-arm64.pkg` | macOS auf Apple Silicon | `/usr/local/contextindex` |
| `contextindex-<version>-linux-x64.deb`, `contextindex-<version>-linux-arm64.deb` | Debian und Ubuntu | `/opt/contextindex` |
| `contextindex-<version>-linux-x64.rpm`, `contextindex-<version>-linux-arm64.rpm` | Fedora, RHEL und kompatible Distributionen | `/opt/contextindex` |

Alle Pakete stehen in `SHA256SUMS.txt` ([Download überprüfen](./installation/verify-download)). Die Befehle und was jedes Paket
tut, stehen auf den Plattformseiten: [Windows](./installation/windows#installer-package), [macOS](./installation/macos#installer-package),
[Linux](./installation/linux#installer-package). Der Dienst hat ein **eigenes Datenverzeichnis**, nicht das deines Benutzerkontos, und
beim Entfernen eines Pakets wird es nie gelöscht. Für die persönliche Nutzung unter deinem eigenen Konto, bei der ContextIndex dein Datenverzeichnis (und unter
Windows die GPU) behält, ist das Archiv weiterhin die bessere Wahl. Paketinstallationen werden mit der Paketverwaltung oder einem neueren
Installer aktualisiert ([Upgrade](./installation/upgrading#installer-packages)); der Updater in der Anwendung ersetzt sie nicht.

## Das Release-Archiv {#the-release-archive}

Jedes Release enthält diese Dateien:

| Datei | Inhalt |
|---|---|
| `contextindex-<version>-win-x64.zip` | Windows x64 |
| `contextindex-<version>-win-arm64.zip` | Windows ARM64 |
| `contextindex-<version>-linux-x64.tar.gz` | Linux x64 (glibc) |
| `contextindex-<version>-linux-arm64.tar.gz` | Linux ARM64 |
| `contextindex-<version>-osx-arm64.tar.gz` | macOS auf Apple Silicon |
| `contextindex-<version>-docker.zip` | Die [Startdateien](./installation/docker#start-file) und Compose-Dateien für Docker mit PostgreSQL |
| `SHA256SUMS.txt` | Die SHA-256-Prüfsumme jeder Datei des Releases |
| `SHA256SUMS.txt.sigstore.json` | Die schlüssellose Sigstore-Signatur von `SHA256SUMS.txt` |
| `*.spdx.json` | Software-Stücklisten (SPDX 2.3) |
| `ContextIndex.Cli.<version>.nupkg`, `ContextIndex.Cli.<rid>.<version>.nupkg` | Die CLI als .NET-Tool: ein Verweispaket sowie ein Paket pro Plattform (`win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-arm64`). Optional, für Rechner mit dem .NET 11 SDK; siehe [CLI-Referenz](../cli/index.md#net-tool) |

Ein Archiv enthält einen Ordner:

```text
contextindex-<version>-<platform>/
├── web/                    the web host: ContextIndex.Web(.exe), appsettings.json, the native libraries
├── cli/                    the CLI and local MCP server: contextindex(.exe)
├── LICENSE.md
├── THIRD-PARTY-NOTICES.md
├── README.md
├── CHANGELOG.md
└── VERSION
```

Die Archive sind **eigenständig ausführbar** (sie enthalten die .NET-11-Laufzeit; es muss nichts zusätzlich installiert werden) und **bestehen aus mehreren Dateien**: Die
nativen Bibliotheken und Plugins werden aus dem Ordner geladen. Halte deshalb den Ordner zusammen.

### Überprüfe den Download {#verify-the-download}

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
```

`SHA256SUMS.txt` wird von der Release-Pipeline schlüssellos mit Sigstore signiert, und jede Datei hat eine Attestierung ihrer Build-Herkunft.
[Einen Download überprüfen](./installation/verify-download) enthält die Befehle für Windows, macOS und Linux sowie die Signaturprüfung mit cosign, das
.NET-Tool und das Docker-Image:

```bash
gh attestation verify contextindex-<version>-linux-x64.tar.gz --repo context-index/ContextIndex
```

:::note[Codesignierung]

Die macOS-Binärdateien sind ad hoc signiert, aber nicht notarisiert: macOS blockiert sie, bis du das Quarantäneattribut entfernst (siehe
[macOS](./installation/macos#gatekeeper-and-quarantine)). Die Windows-Binärdateien sind nicht mit Authenticode signiert: Windows SmartScreen kann eine Warnung anzeigen, wenn du
sie zum ersten Mal startest (siehe [Windows](./installation/windows#smartscreen)). Beide Warnungen werden unter
[Einen Download überprüfen](./installation/verify-download#windows-smartscreen) erklärt.

:::

## Die Schritte jeder Installation {#the-steps-of-every-installation}

1. Installiere das Programm (entpacke das Archiv oder lade das Image herunter).
2. Starte den Webhost und öffne `http://127.0.0.1:5184`.
3. Schliesse die [Ersteinrichtung](./getting-started/first-run-setup) ab: Wähle die Datenbank und erstelle den Administrator.
4. Optional: Lade das Embedding-Modell (KI → Modelle & Embeddings) für die semantische Suche herunter.
5. Füge Projekte hinzu, indiziere sie und verbinde deine Coding-Agenten ([Schnellstart](./getting-started/quick-start)).
6. Für den dauerhaften Einsatz: Führe ContextIndex [als Dienst](./administration/running-as-a-service) (`contextindex service install` unter
   Windows und Linux) oder bei der Anmeldung aus und plane [Backups](./installation/backup-and-restore).

## Seiten dieses Abschnitts {#pages-of-this-section}

- [Windows](./installation/windows), [Linux](./installation/linux), [macOS](./installation/macos): das Release-Archiv, Start, Ausführung im Hintergrund, Firewall,
  GPU-Treiber.
- [Docker und Docker Compose](./installation/docker): das Image, die Compose-Dateien, die `.env`-Variablen, das PostgreSQL-Overlay.
- [Einen Download überprüfen](./installation/verify-download): Prüfsummen, schlüssellose Signatur, Build-Herkunft, SmartScreen und Gatekeeper.
- [SQLite](./installation/sqlite) und [PostgreSQL mit pgvector](./installation/postgresql): die Datenbanken.
- [Upgrade](./installation/upgrading), [Sicherung und Wiederherstellung](./installation/backup-and-restore), [Deinstallation](./installation/uninstall).
