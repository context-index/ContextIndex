---
title: "Der Coding-Agent kann ContextIndex nicht verwenden"
description: "Der MCP-Server startet nicht, der Agent sieht keine Tools, keine Projekte oder veraltete Daten, oder Remote-MCP wird abgewiesen: Ursachen und Lösungen für stdio und HTTP."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Coding-Agenten greifen auf zwei Arten auf ContextIndex zu: Entweder starten die Agenten den **lokalen MCP-Server** (`contextindex mcp`, stdio) selbst oder
verbinden sich mit dem **Remote-MCP-Endpunkt** eines laufenden Webhosts (`http(s)://<host>/mcp`). Die Einrichtung wird unter [Einen Client verbinden](../mcp/connect-a-client)
beschrieben.

## Lokal (stdio) {#local-stdio}

| Symptom oder Meldung | Ursache | Lösung |
|---|---|---|
| Der Agent meldet, dass der Server nicht gestartet werden konnte, *command not found* oder *ENOENT* | Der Befehl ist nicht im `PATH` des Agentenprozesses. In Release-Archiven liegt die CLI unter `cli/`, neben `web/`; die Ausschnitte unter **Integrationen & MCP** zeigen dann nur `contextindex`. | Verwende in der Konfiguration den **absoluten Pfad** zu `cli/contextindex` (`cli\contextindex.exe` unter Windows). |
| Codex CLI: Der Server startet nicht rechtzeitig (Zeitüberschreitung beim Start im Codex-Protokoll oder in der `/mcp`-Liste), obwohl der Befehl bei manueller Ausführung funktioniert | Codex wartet 10 Sekunden auf den Start eines stdio-Servers. Der erste Start der CLI auf einem langsamen Rechner, bei einem Kaltstart der Festplatte oder mit `dotnet run` aus einem Quellcode-Checkout kann länger dauern. | Füge `startup_timeout_sec = 30` zur Tabelle `[mcp_servers.contextindex]` in `~/.codex/config.toml` hinzu; erstelle oder veröffentliche die CLI bei einem Quellcode-Checkout zuvor einmal. |
| `contextindex` ist das .NET-Tool und weist die Datenbank ab (Schema älter oder neuer) | Das Tool wurde auf eine andere Version als der Webhost aktualisiert oder in einer anderen Version installiert. | `dotnet tool update -g ContextIndex.Cli --version <web host version> --source <folder>` ([.NET-Tool](../cli/index.md#net-tool)). |
| macOS: Der Server wird beim Start beendet | Quarantäneattribut der heruntergeladenen Dateien. | `xattr -dr com.apple.quarantine <folder>` ([macOS](../installation/macos#gatekeeper-and-quarantine)). |
| <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | Der MCP-Server greift auf ein Datenverzeichnis zu, in dem ContextIndex noch nie ausgeführt wurde, meist weil der Webhost ein anderes verwendet (anderes Konto, Dienst, `ContextIndex__DataDirectory`). | Übergib das Datenverzeichnis des Webhosts: `--env ContextIndex__DataDirectory=<folder>` (Claude Code) oder `"env": { "ContextIndex__DataDirectory": "<folder>" }`. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | Der Agent startet eine neuere CLI als der zuletzt ausgeführte Webhost. | Starte den neuen Webhost einmal (er aktualisiert die Datenbank) oder verweise den Agenten auf die CLI derselben Version. |
| <span class="ci-msg">The management database was upgraded by a newer ContextIndex version: …</span> | Der Agent startet eine ältere CLI. | Verweise ihn auf den Ordner `cli` der neuen Version. |
| Die Tools funktionieren, aber es werden keine Projekte aufgelistet | Ein anderes Datenverzeichnis (siehe oben), oder die Datenbank ist nur in der Konfiguration des Webhosts (`appsettings.json`) festgelegt, die von der CLI nicht gelesen wird. | Lege die Datenbank auch in der MCP-Konfiguration über Umgebungsvariablen (`ContextIndex__Database__Provider`, `ContextIndex__Database__ConnectionString`) fest. |
| Ergebnisse sind veraltet | Der MCP-Server liest nur; er indiziert nicht. | Lass den Webhost laufen (er indiziert nach seinem Zeitplan) oder führe `contextindex index` aus. |
| Die semantische Suche liefert keine Ergebnisse, die Stichwortsuche funktioniert | Es ist kein Embedding-Modell installiert, oder die Embeddings des Projekts stehen noch aus. | Lade das Modell herunter (KI → Modelle & Embeddings) und lass das Projekt indizieren. |

Teste den Befehl manuell in derselben Umgebung wie der Agent:

```bash
/path/to/cli/contextindex info          # shows the data directory, the database and the projects
```

## Remote (HTTP) {#remote-http}

| Antwort | Ursache | Lösung |
|---|---|---|
| `401` mit `WWW-Authenticate: Bearer resource_metadata="…"` | Keine Anmeldedaten. Clients mit OAuth-Unterstützung starten hier die Anmeldung. | Sende einen API-Schlüssel (`Authorization: Bearer cix_…`) oder lass den Client sich über OAuth anmelden. |
| `401` *Authentication is required: …* | Der API-Schlüssel ist falsch, abgelaufen oder widerrufen, oder sein Besitzer ist deaktiviert. | Erstelle einen neuen Schlüssel unter **Entwickler → API-Zugriff**. |
| `invalid_token`: *The access token is invalid, expired or revoked.* | Das OAuth-Token ist abgelaufen oder wurde widerrufen (Passwort, Rolle oder Konto geändert). | Melde dich im Client erneut an. |
| `400` *HTTPS is required.* | OAuth über unverschlüsseltes HTTP von einem anderen Computer aus. | Verwende HTTPS. |
| `503` *The OAuth authorization server is unavailable: in central mode its issuer and resource must not be taken from the request's Host header. …* | Central-Modus ohne `PublicBaseUrl` oder explizite `AllowedHosts`. | Setze `ContextIndex:PublicBaseUrl`. |
| `/mcp` antwortet nicht als MCP-Endpunkt (stattdessen eine Seite oder *not found*) | Remote-MCP ist ausgeschaltet (`ContextIndex:RemoteMcp:Enabled=false`). | Schalte es ein oder verwende den lokalen Server. |
| <span class="ci-msg">The tool '…' changes data: the API key or token needs the scope 'mcp:write'.</span> | Ein Plugin-MCP-Tool, das Daten ändert, wurde ohne diesen Scope aufgerufen; die Scopes `write` und `admin` zählen auf `/mcp` nicht. | Erstelle einen API-Schlüssel mit <span class="ci-ui" data-key="ApiKeyMcpWrite">MCP-Tools von Plugins dürfen Daten ändern (mcp:write)</span>, oder melde dich erneut über OAuth an und stimme zu. |
| `429` *Too many requests. Wait before retrying.* | Das Limit pro Schlüssel (standardmässig 240 Anfragen pro Minute). | Sende die Anfragen langsamer oder erhöhe `ContextIndex:RateLimiting:ApiRequestsPerMinute`. |
| Die Verbindung schlägt fehl, bevor eine Antwort eintrifft | Die Adresse ist falsch, der Server läuft im Local-Modus auf einem anderen Rechner, oder ein Proxy blockiert die Verbindung. | Prüfe die URL in einem Browser: `https://<host>/health`. |

Mehr zu Schlüsseln, Tokens und Anmeldung: [Anmeldeprobleme](./sign-in-problems#api-keys-and-mcp-clients-are-refused).

## Verwandte Seiten {#related-pages}

- [Einen Client verbinden](../mcp/connect-a-client), [Remote-MCP](../mcp/remote-mcp)
- [Schnellstart → Deinen Coding-Agenten verbinden](../getting-started/quick-start#7-connect-your-coding-agent-mcp)
