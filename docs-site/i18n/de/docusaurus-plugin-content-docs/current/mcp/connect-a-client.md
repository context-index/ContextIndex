---
title: Einen Coding-Agenten verbinden
description: Die Seite Integrationen & MCP und kopierfertige MCP-Konfigurationen für Claude Code, Claude Desktop, Codex CLI, VS Code mit GitHub Copilot, Cursor und andere Clients, lokal (stdio) und remote (HTTP), sowie das Testen der Verbindung.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Diese Seite zeigt, wie du einen MCP-Client mit ContextIndex verbindest. Die Weboberfläche erzeugt die Konfiguration für dich auf der
Seite **Integrationen & MCP**, ausgefüllt mit der Adresse und dem Datenverzeichnis deiner Installation; diese Dokumentationsseite erklärt die Seite
und stellt dieselben Beispiele für jeden Client bereit, ergänzt um Clients, die dort nicht aufgeführt sind.

Entscheide dich vor dem Start zwischen **lokal (stdio)** und **remote (HTTP)**; [MCP](./index.md#local-or-remote) vergleicht beide Varianten.

## Die Seite Integrationen & MCP {#the-integrations-mcp-page}

Öffne die Seite in der Seitennavigation unter <span class="ci-ui" data-key="NavDevelopers">Entwickler</span> → <span class="ci-ui" data-key="NavIntegrations">Integrationen &amp; MCP</span>
(Adresse `/developers`). Jeder angemeldete Benutzer kann sie öffnen. Die Überschrift der Seite lautet <span class="ci-ui" data-key="ConnectAgentsTitle">Coding-Agenten verbinden</span>.

| Bereich | Angezeigter Inhalt |
|---|---|
| Kennzeichnung <span class="ci-ui" data-key="AllToolsReadOnly">Alle Tools greifen nur lesend auf deine Repositorys zu</span> | Wird angezeigt, wenn jedes aufgeführte Tool die Annotation für Lesezugriff trägt: bei den eingebauten Tools immer; ausgeblendet, solange ein eingeschaltetes Plugin ein Tool anbietet, das Daten ändert. |
| Registerkarten <span class="ci-ui" data-key="LocalStdioTab">Lokal · stdio</span> und <span class="ci-ui" data-key="RemoteHttpTab">Remote · HTTP</span> | Die beiden Transportarten mit jeweils drei nummerierten Schritten. |
| <span class="ci-ui" data-key="Client">Client</span> | Wählt den Client aus, dessen Konfiguration die Schritte anzeigen. Lokal: <span class="ci-ui">Claude Code</span>, <span class="ci-ui">Codex CLI</span>, <span class="ci-ui" data-key="AnyMcpClientJson">Beliebiger MCP-Client (JSON)</span>, <span class="ci-ui" data-key="FromSource">Aus dem Quellcode (dotnet run)</span>. Remote: <span class="ci-ui">Claude Code</span>, <span class="ci-ui">Codex CLI</span>, <span class="ci-ui">VS Code</span>, <span class="ci-ui">Cursor</span>. |
| <span class="ci-ui" data-key="YourCredentials">Deine Zugangsdaten</span> | Deine aktiven API-Schlüssel (bis zu fünf, zuletzt verwendete zuerst) mit Name, öffentlichem Präfix, Projektgeltungsbereich und letzter Verwendung; Links zu <span class="ci-ui" data-key="ManageApiKeys">API-Schlüssel verwalten</span> und für Administratoren zu <span class="ci-ui" data-key="OAuthClients">OAuth-Clients</span>. Geheime Schlüsselwerte werden hier nie angezeigt. |
| <span class="ci-ui" data-key="AuditChannelApi">HTTP-API</span> | Die <span class="ci-ui" data-key="DevApiBaseUrl">Basis-URL</span> der REST-API (`…/api/v1`), die <span class="ci-ui" data-key="DevApiDocsUrl">Interaktive Dokumentation</span> (`…/api/docs`) und die Schaltflächen <span class="ci-ui" data-key="NavApiDocs">API-Dokumentation</span> und <span class="ci-ui">OpenAPI (JSON)</span>. |
| <span class="ci-ui" data-key="McpTools">MCP-Tools</span> | Jedes vom Server registrierte Tool mit einer Kurzbeschreibung und der Kennzeichnung <span class="ci-ui" data-key="ReadOnly">nur lesend</span>, gefolgt von den Serveranweisungen. Die Liste wird direkt vom Server gelesen und entspricht deshalb immer dem, was Agenten sehen. |
| <span class="ci-ui" data-key="HttpApiExamples">HTTP-API-Beispiele</span> | Beispiele in `curl` und C# für die Suche, ein Dokument und die Auswirkungsanalyse. |

Jedes Beispiel hat eine Kopierschaltfläche. Für Adressen wird `ContextIndex:PublicBaseUrl` verwendet, wenn der Wert gesetzt ist, andernfalls die Adresse, über die du die
Seite geöffnet hast: Öffne die Seite über die URL, die deine Agenten verwenden werden (auf einem Server nicht `localhost`).

### Lokal · stdio {#local-stdio-tab}

<span class="ci-ui" data-key="LocalMcpHint">Startet ContextIndex als stdio-MCP-Server auf diesem Rechner. Kein Netzwerkzugriff und kein API-Schlüssel erforderlich.</span>

1. **<span class="ci-ui" data-key="StepUseCli">ContextIndex-CLI verwenden</span>**: <span class="ci-ui" data-key="StepUseCliHint">Der MCP-Server läuft als Befehl „mcp“ der CLI auf dem Rechner,
   auf dem dein Agent läuft.</span> Der Codeblock <span class="ci-ui" data-key="CliLocation">ContextIndex-CLI auf diesem Server</span> zeigt den
   vollständigen Pfad von `contextindex(.exe)`, wenn die CLI zusammen mit dem Webhost installiert ist (daneben, in dessen Unterordner `cli/` oder im Ordner `cli/`
   neben `web/` des Release-Archivs), andernfalls nur `contextindex` (der Befehl im `PATH`, wie ihn das .NET-Tool und das
   Container-Image bereitstellen), ergänzt um einen Hinweis zur Installation der CLI.
2. **<span class="ci-ui" data-key="StepRegisterServer">Server im Client registrieren</span>**: die Konfiguration des ausgewählten Clients (siehe unten).
3. **<span class="ci-ui" data-key="AiVerify">Prüfen</span>**: <span class="ci-ui" data-key="StepVerifyHint">Bitte deinen Agenten, die ContextIndex-Projekte aufzulisten
   (get_project_information). Der Aufruf erscheint in der MCP-Anfragestatistik.</span>

Unter den Schritten: <span class="ci-ui">Der lokale Server liest den Index in &lt;Datenverzeichnis&gt; (schreibgeschützt, alle Projekte).</span> Die
Beispiele übergeben dieses Datenverzeichnis als `ContextIndex__DataDirectory` an den Server, damit der Agent denselben Index wie die Weboberfläche
liest.

### Remote · HTTP {#remote-http-tab}

<span class="ci-ui" data-key="RemoteMcpHint">Streamable-HTTP-Endpunkt für KI-Assistenten auf anderen Rechnern. Authentifizierung mit einem persönlichen API-Schlüssel.</span>

- <span class="ci-ui" data-key="Endpoint">Endpunkt</span>: die MCP-Adresse, `<base URL>/mcp`, mit <span class="ci-ui" data-key="CopyUrl">URL kopieren</span>.
- Wenn der Endpunkt ausgeschaltet ist, erscheint die Warnung <span class="ci-msg" data-key="RemoteMcpDisabled">Der Remote-MCP-Endpunkt ist deaktiviert
  (ContextIndex:RemoteMcp:Enabled = false).</span>

1. **<span class="ci-ui" data-key="CreateApiKey">API-Schlüssel erstellen</span>**: <span class="ci-ui" data-key="RemoteMcpKeyHint">Ersetze cix_YOUR_API_KEY durch einen Schlüssel von der Seite API-Schlüssel
   oder hinterlege ihn in einer Umgebungsvariablen.</span> Die Schaltfläche <span class="ci-ui" data-key="CreateApiKey">API-Schlüssel erstellen</span> öffnet
   [API-Zugriff](../user-guide/api-access.mdx). Wenn der OAuth-Server eingeschaltet ist (standardmässig der Fall), folgt der Hinweis
   <span class="ci-ui" data-key="OAuthAlternative">Clients mit OAuth-Unterstützung können sich stattdessen anmelden.</span> Ein Schlüssel mit dem Zugriff <span class="ci-ui" data-key="ApiKeyAccessRead">Nur lesen</span> genügt: Schreib- und Administrationszugriff haben über MCP keine Wirkung.
2. **<span class="ci-ui" data-key="StepRegisterServer">Server im Client registrieren</span>**: die Konfiguration des ausgewählten Clients (siehe unten).
3. **<span class="ci-ui" data-key="AiVerify">Prüfen</span>**: wie oben.

## Claude Code {#claude-code}

**Lokal.** Die Seite erzeugt diesen Befehl (`<data directory>` ist dein Datenverzeichnis; Pfade mit Leerzeichen werden in Anführungszeichen gesetzt):

```bash
claude mcp add --transport stdio contextindex --env ContextIndex__DataDirectory=<data directory> -- contextindex mcp
```

Wenn `contextindex` nicht im `PATH` liegt, verwende stattdessen den vollständigen Pfad der CLI (in den Release-Archiven:
`<install folder>/cli/contextindex`, unter Windows `cli\contextindex.exe`).

**Remote mit einem API-Schlüssel.** Die Seite erzeugt einen Befehl und die entsprechende Projektdatei:

```bash
claude mcp add --transport http contextindex https://contextindex.example.org/mcp --header "Authorization: Bearer cix_YOUR_API_KEY"
```

```json title=".mcp.json"
{
  "mcpServers": {
    "contextindex": {
      "type": "http",
      "url": "https://contextindex.example.org/mcp",
      "headers": {
        "Authorization": "Bearer ${CONTEXTINDEX_API_KEY}"
      }
    }
  }
}
```

Die Variante mit `.mcp.json` liest den Schlüssel aus der Umgebungsvariablen `CONTEXTINDEX_API_KEY`, sodass die Datei ohne den geheimen Schlüsselwert im
Repository eingecheckt werden kann.

**Remote mit OAuth.** Lass den Header weg:

```bash
claude mcp add --transport http contextindex https://contextindex.example.org/mcp
```

Führe danach `/mcp` in Claude Code aus und wähle die Authentifizierung: Im Browser öffnen sich die ContextIndex-Anmeldung und die
[Zustimmungsseite](./remote-mcp.md#consent). Dafür ist ein registrierter OAuth-Client oder die dynamische Clientregistrierung erforderlich; siehe
[Remote-MCP über HTTP](./remote-mcp.md#oauth).

## Claude Desktop und andere JSON-Clients {#json-clients}

Der lokale Client <span class="ci-ui" data-key="AnyMcpClientJson">Beliebiger MCP-Client (JSON)</span> erzeugt das Format `mcpServers`, das Claude Desktop
(`claude_desktop_config.json`), Claude Code (`.mcp.json`), Cursor (`.cursor/mcp.json`), Windsurf und die meisten anderen Clients lesen:

```json title=".mcp.json · claude_desktop_config.json"
{
  "mcpServers": {
    "contextindex": {
      "command": "contextindex",
      "args": [
        "mcp"
      ],
      "env": {
        "ContextIndex__DataDirectory": "<data directory>"
      }
    }
  }
}
```

In JSON werden die umgekehrten Schrägstriche von Windows-Pfaden verdoppelt: `"C:\\Users\\<you>\\AppData\\Local\\ContextIndex"`.

## Codex CLI {#codex-cli}

Codex CLI speichert seine MCP-Server in `~/.codex/config.toml` (in einem vertrauenswürdigen Projekt auch in `.codex/config.toml`; die Codex-Erweiterung für IDEs
liest dieselbe Datei). Die Seite Integrationen & MCP bietet auf beiden Registerkarten eine Voreinstellung **Codex CLI**: einen Block <span class="ci-ui" data-key="CodexCommand">Codex CLI (Kommandozeile)</span>
mit dem Befehl `codex mcp add`, der den Eintrag für dich schreibt, sowie denselben Eintrag als Tabelle für `~/.codex/config.toml`
zum Einfügen. <span class="ci-ui" data-key="CodexConfigHint">Codex liest ~/.codex/config.toml, in einem vertrauenswürdigen Projekt auch .codex/config.toml; die Codex-Erweiterung für IDEs
verwendet dieselbe Datei. Füge die Tabelle dort ein oder führe den Befehl oben aus, der sie für dich schreibt.</span>

**Lokal (stdio).** Als Befehl dient die mit dem Webhost installierte CLI (auch unter `cli/` neben `web/` im Release-Archiv) oder `contextindex` im `PATH` (aus dem Ordner `cli/` des Archivs oder dem
[.NET-Tool](../cli/index.md#net-tool)); das Datenverzeichnis ist das dieser Installation:

```bash
codex mcp add contextindex --env ContextIndex__DataDirectory=<data directory> -- contextindex mcp
```

```toml title="~/.codex/config.toml (local)"
[mcp_servers.contextindex]
command = "contextindex"
args = ["mcp"]

[mcp_servers.contextindex.env]
ContextIndex__DataDirectory = "<data directory>"
```

Windows-Pfade werden als literale TOML-Zeichenfolgen in einfachen Anführungszeichen geschrieben, wie sie auch `codex mcp add` schreibt:
`command = 'C:\ContextIndex\cli\contextindex.exe'`. Codex wartet 10 Sekunden auf den Start eines stdio-Servers; füge auf einem langsamen Rechner
`startup_timeout_sec = 30` zum Eintrag hinzu (siehe [MCP-Verbindungsprobleme](../troubleshooting/mcp-connection.md)).

**Remote (Streamable HTTP).** Codex liest den API-Schlüssel aus einer Umgebungsvariablen und sendet ihn als Bearer-Token:

```bash
codex mcp add contextindex --url https://contextindex.example.org/mcp --bearer-token-env-var CONTEXTINDEX_API_KEY
```

```toml title="~/.codex/config.toml (remote)"
[mcp_servers.contextindex]
url = "https://contextindex.example.org/mcp"
bearer_token_env_var = "CONTEXTINDEX_API_KEY"
```

<span class="ci-ui" data-key="CodexRemoteKeyHint">Codex liest den API-Schlüssel aus der Umgebungsvariablen CONTEXTINDEX_API_KEY und sendet ihn als Bearer-Token, der Schlüssel
steht also nie in config.toml. Setze die Variable in der Umgebung, die Codex startet.</span> Die Variable enthält einen Schlüssel der Form `cix_…` aus
[API-Zugriff](../user-guide/api-access.mdx).

Optionsnamen können sich zwischen Codex-Versionen ändern; `codex mcp --help` listet die Optionen deiner Version auf.

## VS Code und GitHub Copilot {#vs-code}

Der Agentenmodus von GitHub Copilot in VS Code liest MCP-Server aus `.vscode/mcp.json` (Format `servers`, nicht `mcpServers`).

**Remote.** Die Seite erzeugt eine Konfiguration, die einmal nach dem Schlüssel fragt und ihn im Geheimnisspeicher von VS Code ablegt:

```json title=".vscode/mcp.json"
{
  "inputs": [
    {
      "type": "promptString",
      "id": "contextindex-api-key",
      "description": "ContextIndex API key (cix_...)",
      "password": true
    }
  ],
  "servers": {
    "contextindex": {
      "type": "http",
      "url": "https://contextindex.example.org/mcp",
      "headers": {
        "Authorization": "Bearer ${input:contextindex-api-key}"
      }
    }
  }
}
```

Lass für OAuth `inputs` und `headers` weg; VS Code bietet dann die Anmeldung an.

**Lokal** (keine Voreinstellung auf der Seite; derselbe Server im Format von VS Code):

```json title=".vscode/mcp.json"
{
  "servers": {
    "contextindex": {
      "type": "stdio",
      "command": "contextindex",
      "args": ["mcp"],
      "env": { "ContextIndex__DataDirectory": "<data directory>" }
    }
  }
}
```

Starte den Server nach dem Speichern aus der Datei heraus (VS Code zeigt **Start** über dem Eintrag an) oder über die Tool-Liste des Copilot-Chats.

## Cursor {#cursor}

**Remote.** Von der Seite erzeugt:

```json title=".cursor/mcp.json"
{
  "mcpServers": {
    "contextindex": {
      "url": "https://contextindex.example.org/mcp",
      "headers": {
        "Authorization": "Bearer cix_YOUR_API_KEY"
      }
    }
  }
}
```

Ersetze `cix_YOUR_API_KEY` durch deinen Schlüssel. Checke die Datei nicht mit einem echten Schlüssel ein; verwende die globale Datei `~/.cursor/mcp.json` anstelle der
Projektdatei, wenn andere das Repository mitbenutzen.

**Lokal:** das obige [JSON-Format](#json-clients) in `.cursor/mcp.json`.

## Aus einem Quellcode-Checkout {#from-source}

Der lokale Client <span class="ci-ui" data-key="FromSource">Aus dem Quellcode (dotnet run)</span> führt die CLI aus einem Klon des Repositorys aus; die Seite
bezeichnet dies als <span class="ci-ui" data-key="McpJsonFromSource">Aus einem Quellcode-Checkout</span>. Der Pfad `src/ContextIndex.Cli` ist relativ: Starte den Agenten im
Stammverzeichnis des Repositorys oder ersetze ihn durch einen absoluten Pfad.

```json title=".mcp.json"
{
  "mcpServers": {
    "contextindex": {
      "command": "dotnet",
      "args": [
        "run",
        "--project",
        "src/ContextIndex.Cli",
        "--",
        "mcp"
      ],
      "env": {
        "ContextIndex__DataDirectory": "<data directory>"
      }
    }
  }
}
```

`dotnet run` erstellt zuerst die CLI, wodurch der erste Start langsam ist; Agenten mit einem kurzen Zeitlimit für den Start brechen möglicherweise ab. Veröffentliche die CLI stattdessen einmal
(`dotnet publish src/ContextIndex.Cli -c Release -o <dir>`) und verwende `<dir>/contextindex mcp`. Siehe auch
[ContextIndex aus Visual Studio starten](../developer-guide/visual-studio#contextindexcli-and-the-mcp-stdio-server).

## ContextIndex in Docker {#docker}

Das Container-Image enthält die CLI (`contextindex` im `PATH` innerhalb des Containers). Ein Agent auf dem Docker-Host hat zwei
Möglichkeiten:

- **Remote (empfohlen):** Verbinde dich wie oben mit einem API-Schlüssel mit `http://<host>:<port>/mcp`.
- **Lokal über den Container:** Lass den Agenten den stdio-Server innerhalb des laufenden Containers starten. `-T` schaltet das Terminal aus,
  das das Protokoll beschädigen würde; führe den Befehl im Ordner der Compose-Datei aus:

  ```json
  {
    "mcpServers": {
      "contextindex": {
        "command": "docker",
        "args": ["compose", "exec", "-T", "contextindex", "contextindex", "mcp"]
      }
    }
  }
  ```

## Welches Datenverzeichnis? {#data-directory}

Der lokale Server liest den Index in seinem Datenverzeichnis. Ohne `ContextIndex__DataDirectory` verwendet er die Variable
`CONTEXTINDEX_DATA` oder den Standardpfad der Plattform:

| Plattform | Standarddatenverzeichnis |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex`, andernfalls `~/.local/share/contextindex` |

Wenn der Webhost PostgreSQL verwendet, benötigt der lokale Server dieselben Datenbankeinstellungen (`ContextIndex__Database__Provider` und
`ContextIndex__Database__ConnectionString` oder die Datei `database.json` des Datenverzeichnisses). Siehe
[Das Datenverzeichnis](../administration/data-directory.md).

## Die Verbindung testen {#test-the-connection}

1. **Bitte den Agenten**, die ContextIndex-Projekte aufzulisten. Er ruft `get_project_information` auf und antwortet mit deinen Projekten. In
   Claude Code zeigt `/mcp` den Server mit seinen Tools als verbunden an (die [Tool-Referenz](./tools.md) führt sie auf); `claude mcp list` prüft jeden Server.
2. **Sieh dir die Statistik an.** Der Aufruf erscheint unter <span class="ci-ui" data-key="Monitoring">Überwachung</span> → <span class="ci-ui" data-key="NavMcpAnalytics">MCP-Analyse</span>
   (Administratoren) mit der Transportart `stdio` oder `http`; siehe [MCP-Analyse](../user-guide/mcp-analytics.mdx).
3. **Teste den lokalen Server manuell.** Er muss ohne Fehler starten und auf Eingaben warten:

   ```bash
   contextindex mcp
   ```

   Ein Fehler wird auf stderr ausgegeben und der Befehl beendet sich (siehe [Probleme und Lösungen](#problems-and-solutions)). Stoppe ihn mit Ctrl+C.
4. **Teste den Remote-Endpunkt mit curl.** Eine einzelne Anfrage ohne den Header `MCP-Protocol-Version` funktioniert ohne `initialize`. Ein Skript, das diesen Header sendet, muss zuerst `initialize` ausführen und seine `Mcp-Session-Id` behalten; siehe [Skriptbasierte HTTP-Clients](./remote-mcp.md#scripted-clients):

   ```bash
   curl -s https://contextindex.example.org/mcp \
     -H "Authorization: Bearer cix_YOUR_API_KEY" \
     -H "Content-Type: application/json" \
     -H "Accept: application/json, text/event-stream" \
     -d '{"jsonrpc":"2.0","id":1,"method":"tools/list"}'
   ```

   Die Antwort ist ein Ereignisstrom: `event: message`, danach `data: {"result":{"tools":[…]}, …}`.
5. **MCP Inspector**, das Test-Tool des Protokolls, funktioniert ebenfalls mit beiden Transportarten (`npx @modelcontextprotocol/inspector`): Wähle
   *Streamable HTTP* mit der URL und einem `Authorization`-Header oder *STDIO* mit dem Befehl `contextindex` und dem Argument `mcp`.

## Probleme und Lösungen {#problems-and-solutions}

| Problem | Ursache | Lösung |
|---|---|---|
| Der lokale Server beendet sich sofort mit <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | Das Datenverzeichnis oder die Datenbank ist leer, oder der Server sucht in einem anderen Datenverzeichnis. | Prüfe `ContextIndex__DataDirectory`. Starte den Webhost einmal oder führe `contextindex migrate` aus. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | Die CLI ist neuer als die Datenbank (zum Beispiel nach einem Update nur der CLI). | Starte den neuen Webhost einmal (er aktualisiert die Datenbank) oder führe `contextindex migrate` aus; siehe [contextindex migrate](../cli/migrate.md). |
| Der Agent listet keine Projekte auf | Projekte sind deaktiviert, noch nicht indiziert, oder der Server liest ein anderes Datenverzeichnis (zum Beispiel `%LOCALAPPDATA%` eines anderen Benutzers). | Vergleiche den Pfad in <span class="ci-ui">Der lokale Server liest den Index in …</span> mit `env` in deiner Konfiguration. |
| Der Agent meldet beim Start eine Zeitüberschreitung | `dotnet run` erstellt zuerst das Projekt. | Verwende eine veröffentlichte CLI (siehe [Aus einem Quellcode-Checkout](#from-source)). |
| `command not found` / `'contextindex' is not recognized` | Die CLI liegt nicht im `PATH` des Agenten. | Verwende den vollständigen Pfad von `contextindex(.exe)`. |
| Remote: `401 Unauthorized` | Fehlender, falscher, abgelaufener oder widerrufener API-Schlüssel oder ein abgelaufenes OAuth-Token. | Erstelle einen neuen Schlüssel; prüfe, ob der Header exakt `Authorization: Bearer cix_…` oder `X-Api-Key: cix_…` lautet. Siehe [Remote-MCP über HTTP](./remote-mcp.md#errors). |
| Remote: `429 Too Many Requests` | Das Anfragelimit des Schlüssels oder Benutzers ist ausgeschöpft. | Warte die in `Retry-After` angegebene Anzahl Sekunden; siehe [Anfragelimits](./remote-mcp.md#rate-limits). |
| Remote: `404` auf `/mcp` | Der Endpunkt ist ausgeschaltet (`ContextIndex:RemoteMcp:Enabled=false`), oder ein Proxy leitet den Pfad nicht weiter. | Schalte ihn ein oder korrigiere die Proxy-Route. |
| Remote: `406 Not Acceptable` | Der Client (oder ein Test-Tool) akzeptiert `text/event-stream` nicht. | Sende `Accept: application/json, text/event-stream`. |
| Die Beispiele enthalten auf einem Server `http://localhost:…` | Die Seite wurde über `localhost` geöffnet. | Setze `ContextIndex:PublicBaseUrl` oder öffne die Seite über die öffentliche Adresse. |

## Verwandte Seiten {#related-pages}

- [MCP](./index.md): lokal im Vergleich zu remote, was der Server nie tut.
- [Remote-MCP über HTTP](./remote-mcp.md): API-Schlüssel, OAuth, Limits und Fehler.
- [Tool-Referenz](./tools.md).
- [API-Zugriff](../user-guide/api-access.mdx): <span class="ci-ui" data-key="GsActionCreateApiKey">API-Schlüssel erstellen</span> und widerrufen.
- [contextindex mcp](../cli/mcp.md).
