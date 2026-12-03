---
title: HTTP-API
description: Die versionierte HTTP-API unter /api/v1, ihre interaktive Referenz unter /api/docs, das OpenAPI-Dokument, die Endpunktgruppen, Konventionen und gängige Beispiele.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

ContextIndex bietet eine JSON-HTTP-API unter **`/api/v1`**. Die Weboberfläche, Skripte, CI-Jobs und andere Tools verwenden dieselbe API: Suche,
Dokumente, Wissensgraph, Auswirkungsanalyse, Projektinformationen und Indizierungsstatus für alle mit Lesezugriff; Projektverwaltung,
Chat, Überwachung, Benachrichtigungen und Administration für angemeldete Benutzer.

Dieser Abschnitt erklärt, wie du die API verwendest. Die Referenz aller Endpunkte, Parameter und Antworten findest du an zwei Stellen: in der
[API-Referenz](./http-api/reference) dieser Website, generiert aus dem OpenAPI-Dokument dieser Version, und in der interaktiven
Referenz auf **deiner eigenen Instanz** unter `/api/docs`, generiert aus dem Code genau der Version, die du ausführst.

| Seite | Inhalt |
|---|---|
| Diese Seite | Wo du die Referenz findest, Endpunktgruppen, Konventionen, Beispiele |
| [Authentifizierung](./authentication.md) | Browsersitzung, API-Schlüssel, OAuth-Zugriffstoken, CSRF-Header, welche Endpunkte welche Rolle erfordern |
| [Fehler](./errors.md) | Das Problemdetailformat und jedes Problem, jeder Status und jeder Code mit Ursache und Lösung |
| [Versionierung und Limits](./versioning.md) | Versionsrichtlinie, Ratenbegrenzungen, Seitengrössen und Grenzen für Anfragegrössen |
| [API-Referenz](./http-api/reference) | Jeder Endpunkt mit Zugriff, Parametern, Anfrage- und Antwortinhalten, Statuscodes und einem `curl`-Beispiel |

## Die interaktive Referenz: /api/docs {#the-interactive-reference-apidocs}

Öffne **`http(s)://<your host>/api/docs`** im Browser, zum Beispiel `http://127.0.0.1:5184/api/docs` bei einer lokalen Installation. In der
Weboberfläche öffnen der Eintrag <span class="ci-ui" data-key="NavApiDocs">API-Dokumentation</span> in der Seitennavigation und die gleichnamige Schaltfläche auf der
Seite <span class="ci-ui" data-key="NavDevelopers">Entwickler</span> die Referenz in einem neuen Tab.

| Eigenschaft | Verhalten |
|---|---|
| Wer sie öffnen kann | Nur angemeldete Browsersitzungen. Eine Anfrage mit einem API-Schlüssel oder einem OAuth-Token erhält `403`. |
| Was sie zeigt | Jede Operation von `/api/v1`, nach Tag gruppiert, mit Beschreibungen, Standardwerten, zulässigen Werten, Grenzen, Problemantworten und realistischen benannten Beispielen für Parameter und JSON-Inhalte (die Beispielauswahl füllt die Anfrage aus). |
| Anfragen ausprobieren | Anfragen werden direkt von der Seite gesendet. Solange du angemeldet bist, fügt der Browser dein Sitzungscookie automatisch hinzu: Das Schema *Cookie* erfordert keine Eingabe. Um eine Anfrage mit einem API-Schlüssel auszuprobieren, wähle **Bearer** im Authentifizierungsbereich (bereits vorausgewählt) und füge `cix_…` ein; bleibt das Bearer-Feld leer, verwendet die Anfrage deine Sitzung. Deine Eingaben werden nicht im Browser gespeichert. |
| Zustandsändernde Operationen | Der erforderliche Header `X-Requested-With: ContextIndex` ist aufgeführt und bereits ausgefüllt (siehe [CSRF-Header](./authentication.md#the-csrf-header)). |
| Offline | Die Seite lädt nichts von ausserhalb deines Servers: keine Telemetrie, keinen KI-Agenten, keine MCP-Integration und keine Webschriften. |

### Sprache der Referenz {#language-of-the-reference}

Die Referenz verwendet die **UI-Sprache**, die du in ContextIndex gewählt hast (die Sprachauswahl speichert sie im Kultur-Cookie):

- die Oberfläche der Referenz selbst (Schaltflächen, Bereiche) wird in dieser Sprache angezeigt, für Arabisch von rechts nach links;
- die Beschreibungen der API (Einleitung, Gruppennamen, Zusammenfassungen, Parameter- und Schemabeschreibungen, Beispieltitel) sind übersetzt:
  Die Seite lädt das Dokument als `/openapi/v1.json?lang=<code>` (`de`, `fr`, `es`, `it`, `pt`, `tr`, `el`, `ar`).

Maschinenrelevante Teile werden nie übersetzt: Pfade, Operations-IDs, Tag-Namen, Schemanamen, Enum-Werte, Parameternamen und JSON-Beispiele
sind in jeder Sprache gleich. Ohne `lang` (oder mit `lang=en` oder einem unbekannten Code) ist das Dokument auf Englisch, damit
Codegeneratoren immer dieselbe Datei erhalten.

:::note[Fehlermeldungen sind auf Englisch]

Die Meldungen in API- und MCP-Fehlerantworten sind in jeder Sprache auf Englisch; diese hängen nicht von `Accept-Language` ab. Die Weboberfläche
zeigt dieselben Dienstmeldungen übersetzt an.

:::

## Das OpenAPI-Dokument {#the-openapi-document}

| | |
|---|---|
| URL | `/openapi/v1.json` (optional `?lang=<code>` für übersetzte Beschreibungen) |
| Format | OpenAPI **3.1** |
| Zugriff | Jeder authentifizierte Aufrufer: Browsersitzung, API-Schlüssel oder OAuth-Zugriffstoken. Anonyme Anfragen erhalten `401`. |
| Umfang | Nur die HTTP-API unter `/api/v1`. Die Browserformular-Endpunkte unter `/account` und `/culture`, der MCP-Endpunkt `/mcp` und die OAuth-Endpunkte unter `/connect` gehören nicht dazu. |

Auf der Seite <span class="ci-ui" data-key="NavDevelopers">Entwickler</span> öffnet die Schaltfläche <span class="ci-ui">OpenAPI (JSON)</span> das Dokument im Browser. Lade
es für einen Clientgenerator herunter:

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" -o contextindex-openapi.json http://127.0.0.1:5184/openapi/v1.json
```

Das Dokument deklariert drei Sicherheitsschemas, und jede Operation führt die Schemas auf, die sie akzeptiert:

| Schema | Typ | Akzeptiert von |
|---|---|---|
| `ApiKey` | Header `X-Api-Key` | Wissens- und Graph-Explorer-Endpunkten; Verwaltungs- und Administrationsendpunkten mit einem Schlüssel, der den Scope `write` oder `admin` hat |
| `Bearer` | `Authorization: Bearer cix_…` (OAuth-Zugriffstoken verwenden denselben Header) | Wissens- und Graph-Explorer-Endpunkten; Verwaltungs- und Administrationsendpunkten mit einem Schlüssel, der den Scope `write` oder `admin` hat |
| `Cookie` | dem Browsersitzungscookie `ContextIndex.Auth` | Jedem geschützten Endpunkt; das einzige Schema der Endpunkte, die eine interaktive Sitzung verlangen |

`GET /api/v1/health` hat keine Sicherheitsanforderung. Jede Operation nennt ausserdem in den Erweiterungen
`x-contextindex-access` und `x-contextindex-rate-limit`, wer sie aufrufen darf und welche Ratenbegrenzung gilt (siehe [Zugriff im OpenAPI-Dokument](./http-api/reference#openapi-extensions)).

## Endpunktgruppen {#endpoint-groups}

Die Gruppen sind die Tags der Referenz. „Lesen“ bedeutet jeder authentifizierte Aufrufer mit Lesezugriff auf das Projekt (Browsersitzung, API-Schlüssel
oder OAuth-Token); „Sitzung“ bedeutet eine angemeldete Browsersitzung oder einen API-Schlüssel mit dem Scope `write`. Details pro Rolle: [Authentifizierung](./authentication.md#who-may-call-what).

| Gruppe (Tag) | Pfade | Zugriff | Zweck |
|---|---|---|---|
| [System](./http-api/reference/system) | `GET /api/v1/health` | Anonym | Liveness-Prüfung: `{"status": "ok", "product": "ContextIndex", "version": "…"}` |
| [Wissen](./http-api/reference/knowledge) | `/api/v1/search`, `/documents/{id}`, `/projects`, `/projects/{projectId}`, `/projects/{projectId}/document`, `/projects/{projectId}/documents`, `/projects/{projectId}/hierarchy`, `/entities`, `/entities/details`, `/tables/{name}`, `/graph/trace`, `/graph/impact`, `/graph/mermaid`, `/indexing/status` | Lesen | Suchen, Dokumente lesen, Entitäten finden, Tabellendetails, Abhängigkeits-Traces, Auswirkungsanalyse, Mermaid-Diagramme, Projektstatistiken und Indizierungsstatus |
| [Graph-Explorer](./http-api/reference/graph-explorer) | `/api/v1/graph/explorer/files`, `/architecture`, `/knowledge`, `/cross-project`, `/{view}/mermaid` | Lesen | Die begrenzten Graphen des [Graph-Explorers](../user-guide/graph-explorer.mdx) |
| [Projektverwaltung](./http-api/reference/project-management) | `/api/v1/manage/projects…` | Sitzung | Projekte erstellen, ändern und löschen, Indizierungsläufe einreihen, Git-Status der Ordner |
| [Indizierung](./http-api/reference/indexing) | `/api/v1/manage/runs…` | Sitzung | Letzte Läufe, einen Lauf abbrechen, Indizierungsdiagnose |
| [Projektdatenbanken](./http-api/reference/project-databases) | `/api/v1/manage/projects/{projectId}/storage…`, `/api/v1/admin/storage…` | Sitzung | Die Datenbank eines Projekts: Status, Verbindungsprüfung, Verschieben in eine andere Datenbank |
| [API-Schlüssel](./http-api/reference/api-keys) | `/api/v1/account/api-keys` | Sitzung | Eigene API-Schlüssel erstellen, auflisten und widerrufen |
| [Berichte](./http-api/reference/reports) | `/api/v1/reports/statistics`, `/summary.html`, `/summary.pdf` | Sitzung | Statistiken und der zusammenfassende Bericht |
| [Chat](./http-api/reference/chat) | `/api/v1/chat…` | Sitzung | KI-Chat-Unterhaltungen (Antworten werden als `text/event-stream` gestreamt), Gedächtnis, eigene Chat-Nutzung |
| [Überwachung](./http-api/reference/monitoring) | `/api/v1/monitoring…` | Sitzung | Warnungen, Indizierungsanalyse, Wissensqualität, Laufprotokolle |
| [Meine Benachrichtigungen](./http-api/reference/my-notifications) | `/api/v1/account/notifications…` | Sitzung | Eigene Benachrichtigungseinstellungen, Telegram und persönlicher Webhook |
| [Administration](./http-api/reference/administration) | `/api/v1/admin/settings`, `/users`, `/permissions`, `/audit`, `/source-policy`, `/models`, `/embedding-profiles`, `/project-embeddings`, `/plugins`, `/updates`, `/usage-statistics`, `/oauth-clients` | Administratorsitzung | Systemeinstellungen, Benutzer und Berechtigungen, Audit-Protokoll, Embedding-Modelle, Plugins, Updates, Nutzungsstatistik, OAuth-Clients |
| [Chat-Administration](./http-api/reference/chat-administration) | `/api/v1/admin/chat…` | Administratorsitzung | Chat-Modelle, Downloads, Laufzeit, Einstellungen, Analysen |
| [Überwachungsadministration](./http-api/reference/monitoring-administration) | `/api/v1/admin/monitoring…` | Administratorsitzung | Dashboard, Ressourcen, Anfrage- und MCP-Analyse, Suchqualität, Diagnosepaket, Aufbewahrung |
| [Benachrichtigungsadministration](./http-api/reference/notification-administration) | `/api/v1/admin/notifications…` | Administratorsitzung | Kanäle, Webhooks, Zustellungen |
| [Datenbankkonnektoren](./http-api/reference/database-connectors) | `/api/v1/admin/database-connectors…` | Administratorsitzung | Die PostgreSQL-Verbindung für Projektdatenbanken |
| [Verwaltungsdatenbank](./http-api/reference/management-database) | `/api/v1/admin/database…` | Administratorsitzung | Die Datenbank für Benutzer, Einstellungen und Projekte |
| [Plugins](./http-api/reference/plugins) | `/api/v1/ui-contributions…` | Lesen, Sitzung | Seiten, Abschnitte, Karten, Elemente der oberen Leiste, Einstellungen und Designs von Plugins: Inhalt, Schaltflächen und Einstellungen |

Die OAuth 2.1-Endpunkte (`/.well-known/…`, `/connect/authorize`, `/connect/token`, `/connect/revoke`, `/connect/register`) dienen MCP-Clients;
diese sind unter [Remote-MCP über HTTP](../mcp/remote-mcp.md) beschrieben.

## Konventionen {#conventions}

- **JSON.** Anfragen und Antworten sind JSON mit Namen in `camelCase`; Enums sind Zeichenfolgen (`"Queued"`, `"keyword"`); Eigenschaften, deren Wert
  `null` ist, werden in Antworten ausgelassen. Sende Anfrageinhalte mit `Content-Type: application/json` (sonst `415`).
- **Andere Formate:** `/api/v1/graph/mermaid` und `/graph/explorer/{view}/mermaid` antworten mit `text/plain`, `/reports/summary.html` mit HTML,
  `/reports/summary.pdf` mit einem PDF, die `*.csv`-Endpunkte mit CSV und die Chat-Antwort mit `text/event-stream`.
- **Fehler** sind in jeder Umgebung Problemdetails gemäss RFC 9457 (`application/problem+json`): siehe [Fehler](./errors.md).
- **Kein Caching.** Antworten von `/api`, `/mcp` und `/connect` enthalten `Cache-Control: no-store`.
- **Autorisierung pro Projekt.** Jedes Projekt wird einzeln autorisiert und aus seiner eigenen Datenbank gelesen. Ein Projekt, das du nicht lesen kannst,
  verhält sich wie ein nicht vorhandenes Projekt (`404`), und eine Suche über mehrere Projekte liefert nur Ergebnisse aus lesbaren Projekten.
- **Lange Operationen** (Indizierung, Datenbankverschiebungen, Modelldownloads) starten einen Hintergrundjob und antworten mit `202 Accepted`; verfolge den Job
  über seinen Statusendpunkt.
- **Wiederholte Parameter.** Parameter wie `project` und `kind` können wiederholt werden (`project=shop&project=erp`), mit jeweils höchstens 50 Werten.

### Paginierung {#pagination}

Es werden drei Arten der Paginierung verwendet. Alle werden validiert: Werte unter dem Minimum ergeben `400`, Werte über dem dokumentierten Maximum werden
darauf **reduziert** (kein Fehler).

| Art | Parameter | Verwendet von | Antwort |
|---|---|---|---|
| Seiten | `page` (ab 1) und `pageSize` | `/search` (10 pro Seite, höchstens die Systemeinstellung `SearchMaxPageSize`, standardmässig 50), `/entities` (25, höchstens 100) | `page`, `pageSize`, `totalResults`, `hasMore` (Suche); `items`, `hasMore` (Entitäten) |
| Offset | `offset` (ab 0) und `limit` | `/projects/{projectId}/documents` (100, höchstens 500), `/manage/runs/diagnostics` (100), die Lauflisten und Protokolle der Überwachung | die Elemente, mit `total`, sofern der Endpunkt dieses Feld hat |
| Zeilen | `startLine`, `endLine`, `maxLines` | `/documents/{id}` und `/projects/{projectId}/document` (400 Zeilen, höchstens 2,000) | `startLine`, `endLine`, `totalLines`, `truncated`, `nextStartLine` |

Alle Standard- und Höchstwerte: [Versionierung und Limits](./versioning.md#page-sizes).

## Beispiele {#examples}

Die Beispiele verwenden einen API-Schlüssel in der Umgebungsvariablen `CONTEXTINDEX_KEY` und eine lokale Instanz unter `http://127.0.0.1:5184`. Erstelle den
Schlüssel unter <span class="ci-ui" data-key="NavApiAccess">API-Zugriff</span> in der Weboberfläche (siehe [API-Zugriff](../user-guide/api-access.mdx)); das Geheimnis wird
einmal angezeigt.

### Suche {#example-search}

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" \
  "http://127.0.0.1:5184/api/v1/search?q=orders%20cancelled&project=shop-docs&pageSize=5"
```

```powershell
$headers = @{ "X-Api-Key" = $env:CONTEXTINDEX_KEY }
$r = Invoke-RestMethod -Headers $headers "http://127.0.0.1:5184/api/v1/search?q=orders%20cancelled&project=shop-docs&pageSize=5"
$r.results | Select-Object citation, excerpt
```

Die Antwort (gekürzt):

```json
{
  "query": "orders cancelled", "modeRequested": "hybrid", "modeUsed": "keyword", "page": 1, "pageSize": 5,
  "totalResults": 2, "hasMore": false, "projectsSearched": ["shop-docs"],
  "results": [
    { "documentId": 1099511627777, "projectId": "shop-docs", "projectName": "Shop documentation", "storage": "sqlite",
      "source": "docs", "path": "orders.md", "title": "Orders", "kind": "markdown", "headingPath": "Orders > Cancellation",
      "startLine": 5, "endLine": 7, "excerpt": "An order can be cancelled until it is shipped.", "score": 0.6811,
      "matchedBy": "keyword", "citation": "shop-docs/docs/orders.md:5-7", "alsoFoundIn": [] }
  ],
  "relatedEntities": [ { "key": "table:sales.orders", "kind": "table", "name": "orders", "projectId": "shop-docs" } ],
  "warnings": [], "projects": [ { "id": "shop-docs", "name": "Shop documentation", "storage": "sqlite", "status": "searched" } ],
  "failedProjects": [], "partial": false
}
```

- `mode` ist `hybrid` (Standard), `keyword` oder `semantic`. `modeUsed` gibt an, was tatsächlich verwendet wurde: Ohne Embedding-Modell greift die hybride
  Suche auf die Stichwortsuche zurück.
- Ohne `project` werden alle lesbaren Projekte durchsucht, jedes in seiner eigenen Datenbank. Wenn die Datenbank eines Projekts nicht gelesen werden kann,
  liefert die Suche trotzdem eine Antwort: Dieses Projekt wird in `failedProjects` aufgeführt, sein Eintrag in `projects` hat `"status": "failed"` und `partial` ist
  `true`.
- Weitere Filter: `kind` (Dokumentarten, wiederholbar), `branch`, `pathPrefix`, `approvedOnly`, `committedOnly`, `includeLinked`,
  `collapseDuplicates`.
- Solange für die Projekte ein Such-Reranker-Plugin ausgewählt ist, meldet `reranking`, ob es die vorderen Ergebnisse neu geordnet hat (`status`
  `applied`, `fallback` oder `skipped`, mit `reranker`, `name`, `candidates`, `durationMs` und `reason`); neu geordnete Ergebnisse tragen
  `reranked` und `rerankScore`. Siehe [Neuordnung](./user-guide/search#reranking).

### Ein Dokument lesen {#example-document}

Über die ID (aus einem Suchergebnis) oder über Projekt und Pfad:

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/documents/1099511627777?startLine=1&maxLines=200"
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/projects/shop-docs/document?path=docs/orders.md"
```

`path` ist `<source folder name>/<relative path>` oder nur der relative Pfad. Die Antwort enthält `document` (Metadaten), `content` und die
Paginierungsfelder; wenn `truncated` den Wert `true` hat, fordere den nächsten Teil mit `startLine=<nextStartLine>` an. `outline=true` liefert die Gliederung
des Dokuments.

### Auswirkungsanalyse {#example-impact}

```bash
curl -H "X-Api-Key: $CONTEXTINDEX_KEY" "http://127.0.0.1:5184/api/v1/graph/impact?key=table:sales.orders&diagram=true"
```

```powershell
Invoke-RestMethod -Headers $headers "http://127.0.0.1:5184/api/v1/graph/impact?key=table:sales.orders&depth=3"
```

`key` ist ein Entitätsschlüssel (`table:sales.orders`) oder ein Name; finde Schlüssel mit `GET /api/v1/entities?name=orders`. Ein Name, der auf mehrere
Entitäten zutrifft, ergibt `409` mit den `candidates` zur Auswahl (siehe [Fehler](./errors.md#ambiguous-entity)). Standardmässig werden verifizierte und dokumentierte
Beziehungen verwendet; `minimumCertainty=inferred` (oder `includeInferred=true`) fügt abgeleitete Beziehungen hinzu. `diagram=true` fügt ein Mermaid-Diagramm
hinzu.

### Indizierung auslösen {#example-indexing}

Das Einreihen eines Indizierungslaufs ist eine **Verwaltungsoperation**: Dafür brauchst du die Verwaltungsberechtigung für das Projekt, mit einer angemeldeten Browsersitzung
und dem CSRF-Header oder mit einem API-Schlüssel mit dem Scope `write` (ein nur lesender Schlüssel erhält `403`). Verwende für eine unbeaufsichtigte Indizierung einen solchen Schlüssel, den Indizierungszeitplan des Projekts oder die Befehlszeile
([contextindex index](../cli/index-command.md)).

Ein Skript kann sich wie der Browser anmelden (mit einem lokalen Konto; mit Single Sign-on nicht möglich):

```powershell
$base = "http://127.0.0.1:5184"
$login = Invoke-WebRequest "$base/account/login" -SessionVariable session
$token = ($login.InputFields | Where-Object name -eq "__RequestVerificationToken").value
Invoke-WebRequest "$base/account/login" -WebSession $session -Method Post -Body @{
  "__RequestVerificationToken" = $token; userName = "admin"; password = $env:CONTEXTINDEX_PASSWORD } | Out-Null

$run = Invoke-RestMethod "$base/api/v1/manage/projects/shop-docs/index" -WebSession $session -Method Post `
  -Headers @{ "X-Requested-With" = "ContextIndex" } -ContentType "application/json" -Body '{"fullRebuild": false}'
$run.status   # Queued
```

Die Antwort ist `202 Accepted` mit dem Lauf (`id`, `status` `Queued`, `trigger` `Api`). `{"fullRebuild": true}` baut den gesamten
Index neu auf. Verfolge den Lauf mit `GET /api/v1/indexing/status?projectId=shop-docs` (auch mit einem API-Schlüssel) oder
`GET /api/v1/manage/runs?projectId=shop-docs`.

Der `Location`-Header der Antwort verweist auf `GET /api/v1/monitoring/indexing/runs/{runId}`: Status, Zeitmessungen und Live-Fortschritt
des Laufs, mit einer Browsersitzung oder einem Schlüssel mit dem Scope `write` (wie *Fehlgeschlagene Dateien wiederholen*). Ein erstelltes Projekt (`POST /api/v1/manage/projects`) antwortet mit
`Location` `GET /api/v1/manage/projects/{id}`, eine Referenzanfrage mit `GET /api/v1/admin/monitoring/reference-queries/{id}` und ein System-Webhook
mit `GET /api/v1/admin/notifications/webhooks/{id}`; alle diese Endpunkte antworten.

### C# {#example-csharp}

```csharp
using var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:5184") };
http.DefaultRequestHeaders.Add("X-Api-Key", Environment.GetEnvironmentVariable("CONTEXTINDEX_KEY"));
var search = await http.GetFromJsonAsync<JsonElement>("/api/v1/search?q=Orders&mode=hybrid&pageSize=5");
foreach (var hit in search.GetProperty("results").EnumerateArray())
    Console.WriteLine($"{hit.GetProperty("citation")}  {hit.GetProperty("excerpt")}");
```

## Verwandte Seiten {#related-pages}

- [Authentifizierung](./authentication.md), [Fehler](./errors.md), [Versionierung und Limits](./versioning.md).
- [API-Zugriff](../user-guide/api-access.mdx): API-Schlüssel in der Weboberfläche erstellen.
- [MCP](../mcp/index.md): dasselbe Wissen für Coding-Agenten über das Model Context Protocol.
- [CLI-Referenz](../cli/index.md): Indizieren und Suchen über die Befehlszeile.
