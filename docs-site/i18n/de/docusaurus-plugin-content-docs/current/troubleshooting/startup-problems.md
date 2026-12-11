---
title: "ContextIndex startet nicht"
description: "Der Webhost beendet sich beim Start oder die Seite ist nicht erreichbar: Ports, Hostnamen, Datenbank-Upgrades, Konfigurationsfehler, das Datenverzeichnis und fehlende Systembibliotheken."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Wenn ContextIndex nicht startet, findest du den Grund im **Protokoll** des Webhosts: im Konsolenfenster (starte ContextIndex in einem Terminal, damit es sich
nicht schliesst), im systemd-Journal (`journalctl -u contextindex`), in der Protokolldatei des Launch-Agents oder mit `docker compose logs contextindex`.
Ein laufendes ContextIndex speichert sein Protokoll ausserdem in `<data>/logs` ([lokaler Protokollspeicher](../administration/observability#local-log-store)); ein Start, der
früh scheitert, hinterlässt dort aber möglicherweise nichts. Sieh dir deshalb zuerst die oben genannten Ausgaben an.

## Die ersten Zeilen eines erfolgreichen Starts {#the-first-lines-of-a-healthy-start}

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: <folder>; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
info: Microsoft.Hosting.Lifetime[0]
      Application started. Press Ctrl+C to shut down.
```

Prüfe das Datenverzeichnis und die Datenbank in der ersten Zeile: Bei vielen Meldungen über „verlorene Daten“ läuft der Prozess unter einem anderen Konto oder
mit einem anderen `ContextIndex__DataDirectory` und sieht deshalb eine andere (leere) Installation. `database:` nennt den Anbieter und die Quelle der
Auswahl: `default`, `database.json` (bei der Einrichtung gewählt) oder `configuration`.

## Meldungen beim Start {#messages-at-start}

| Meldung im Protokoll | Ursache | Lösung |
|---|---|---|
| *Failed to bind to address http://127.0.0.1:5184: address already in use.* | Ein anderes Programm oder eine zweite ContextIndex-Instanz verwendet den Port. | Beende es oder starte mit `--urls http://127.0.0.1:<port>` (oder `ASPNETCORE_URLS`). |
| `The PostgreSQL management database needs an upgrade to this ContextIndex version (…)` | Eine neue Version greift auf eine PostgreSQL-Datenbank zu: Der Webhost aktualisiert PostgreSQL nicht ohne Sicherung. | [Sichern und migrieren](../installation/upgrading#postgresql-direct-installation-or-server). |
| `The management database was upgraded by a newer ContextIndex version: …` | Eine ältere Version wurde mit einer neueren Datenbank gestartet. | Starte die neuere Version oder [kehre zur vorherigen Version zurück](../installation/upgrading#rollback). |
| `The database schema needs an upgrade (…), and automatic migrations are disabled (ContextIndex:Database:Migrations:AutomaticUpgrade=Never). Run 'contextindex migrate' first.` | `AutomaticUpgrade=Never`. | `contextindex migrate`. |
| `The configured database contains tables but no ContextIndex migration history. …` | Die Verbindungszeichenfolge verweist auf die Datenbank einer anderen Anwendung. | Verwende eine leere Datenbank. |
| Ein Upgrade-Fehler, der den fehlenden Speicherplatz angibt | Ein SQLite-Upgrade benötigt eine überprüfte Sicherung, und der Datenträger ist zu voll. | Gib Speicherplatz auf dem Laufwerk des Datenverzeichnisses (oder des Sicherungsordners) frei und starte erneut. |
| `ContextIndex:Oidc requires Authority and ClientId when enabled.` | Single Sign-on ist aktiviert, aber unvollständig konfiguriert. | Vervollständige `ContextIndex:Oidc` oder deaktiviere es. |
| `ContextIndex:TrustedProxies: '…' is not an IP address.` / `ContextIndex:TrustedNetworks: '…' is not a CIDR network (e.g. 10.0.0.0/8).` | Ein ungültiger Proxy-Eintrag. | Korrigiere ihn. |
| `Couldn't find a valid ICU package installed on the system.` | Linux ohne ICU. | Installiere das ICU-Paket der Distribution. |
| *Central mode is serving plain HTTP on a non-loopback address. Use HTTPS or a TLS-terminating reverse proxy (and set ContextIndex:AllowInsecureHttp=true only behind such a proxy).* (kritisch, der Start wird fortgesetzt) | Der Central-Modus lauscht über HTTP auf einer Netzwerkadresse. | Schalte einen TLS-Reverse-Proxy davor; die Anmeldung funktioniert im Central-Modus nicht über unverschlüsseltes HTTP. |
| Eine Warnung, dass der OAuth-Aussteller aus dem Host-Header der Anfrage übernommen würde (Central-Modus) | Weder `PublicBaseUrl` noch explizite `AllowedHosts` sind festgelegt. Die Remote-MCP-Anmeldung (OAuth) antwortet dann mit *503*. | Setze `ContextIndex:PublicBaseUrl` (oder `AllowedHosts`) und starte neu. |

Berechtigungsfehler für das Datenverzeichnis (*Access to the path … is denied*) bedeuten, dass das Konto, unter dem ContextIndex läuft, nicht
in sein Datenverzeichnis schreiben kann: Korrigiere den Eigentümer und die Berechtigungen oder setze `ContextIndex__DataDirectory` auf einen Ordner, der dem Konto gehört.

## ContextIndex läuft, aber die Seite öffnet sich nicht {#it-runs-but-the-page-does-not-open}

| Symptom | Ursache | Lösung |
|---|---|---|
| *This site can't be reached* von einem anderen Computer aus | Der Local-Modus lauscht nur auf `127.0.0.1`. | Verwende den Rechner selbst oder einen SSH-Tunnel (`ssh -L 5184:127.0.0.1:5184 server`) oder richte einen Server ein ([Betriebsmodi](../administration/deployment-modes)). |
| *400 Bad Request* | Der Local-Modus akzeptiert nur `localhost`, `127.0.0.1` und `[::1]` als Hostnamen. | Verwende `http://127.0.0.1:5184` oder setze `AllowedHosts`. |
| Docker: Die Seite ist nicht erreichbar | Der Port ist auf `127.0.0.1` des **Hosts** veröffentlicht; von einem anderen Computer aus ist er absichtlich nicht erreichbar. Oder der Container ist noch nicht betriebsbereit. | `docker compose ps` (Zustand), `docker compose logs contextindex`. |
| Die Seite lädt, reagiert hinter einem Proxy aber nicht auf Eingaben | Der Proxy leitet keine WebSocket-Verbindungen weiter. | Konfiguriere WebSocket-Upgrades (Header `Upgrade` und `Connection`). Siehe [Linux](../installation/linux#a-team-server-central-mode-behind-a-reverse-proxy). |
| Jede Seite zeigt die Einrichtung | In **diesem** Datenverzeichnis und der zugehörigen Datenbank ist kein Benutzer vorhanden. | Prüfe die erste Protokollzeile; siehe [Anmeldeprobleme → Die Ersteinrichtung](./sign-in-problems#the-first-run-setup). |

`/health` antwortet ohne Anmeldung und ist die richtige Adresse für die Überwachung und Zustandsprüfungen von Containern.

## Verwandte Seiten {#related-pages}

- [Upgrade](../installation/upgrading)
- [Installation unter Windows](../installation/windows), [Linux](../installation/linux), [macOS](../installation/macos), [Docker](../installation/docker)
- [Das Datenverzeichnis](../administration/data-directory)
