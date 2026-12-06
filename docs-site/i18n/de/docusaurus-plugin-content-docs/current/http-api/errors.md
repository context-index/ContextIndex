---
title: Fehler
description: Das Problemdetailformat (RFC 9457) aller HTTP-API-Fehler, die Problemcodes, Validierungsfehler, Anfrageratenbegrenzung, Grössenbeschränkungen sowie Ursache und Lösung für jeden Fehler.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Jeder Fehler von `/api/...` ist ein **Problemdetailobjekt** (RFC 9457, früher RFC 7807) mit dem Inhaltstyp
`application/problem+json`, in jeder Umgebung, einschliesslich Development. Antworten enthalten niemals Stacktraces, SQL, interne Details zum Dateisystem
des Servers, Anfrageheader oder Cookies: Unerwartete Fehler werden auf dem Server protokolliert und mit einer allgemeinen Meldung beantwortet.

## Das Format {#the-format}

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Not found",
  "status": 404,
  "detail": "The document was not found or you do not have access to it.",
  "traceId": "00-af04fd4b3ac6e222689bbb080e2995f4-f07eb072d99f86e4-02"
}
```

| Feld | Bedeutung |
|---|---|
| `type` | Ein Link zum HTTP-Status in RFC 9110 (für `429`: RFC 6585, `https://tools.ietf.org/html/rfc6585#section-4`; `about:blank` für einen Status ohne solchen Link). Beschreibt den Status, nicht das ContextIndex-Problem. |
| `title` | Eine kurze, feste Zusammenfassung der Problemart, zum Beispiel `Invalid request`, `Forbidden`, `Conflict`; andernfalls die Statusbeschreibung. |
| `status` | Der HTTP-Statuscode, nochmals angegeben. |
| `detail` | Was genau schiefgegangen ist, auf Englisch. Zeige diesen Text dem Benutzer an. Ein Problem ohne eigene Meldung erhält einen Satz zu seinem Status, zum Beispiel <span class="ci-msg">The request conflicts with the current state of the resource.</span> |
| `traceId` | Die W3C-Trace-ID der Anfrage. Gib sie an, wenn du ein Problem meldest: Der Protokolleintrag der Anfrage auf dem Server enthält dieselbe ID. |
| `errors` | Nur bei Validierungsproblemen: ein Objekt mit einem Eintrag pro fehlerhaftem Feld, jeweils als Liste von Meldungen. |
| `code` | Nur bei Problemen, die ein Client im Code behandeln sollte: eine stabile Kennung, siehe [Problemcodes](#problem-codes). |
| Weitere Felder | Einige Probleme enthalten zusätzliche Daten: `candidates`, `reasons`, `role`, `fix`, `fallbackProvider`, `projectId`, `releasesUrl`. |

Jedes Problem, das der Server ausgibt, enthält `type`, `title`, `status` und `detail` sowie `traceId`: Der Server ergänzt fehlende Felder
vor dem Senden. Richte Clients nach `status` und, falls vorhanden, `code` aus. `title` und `detail` sind für Menschen bestimmt: `detail` kann sich zwischen Versionen ändern.

:::note[Englische Meldungen]

API- und MCP-Fehlermeldungen sind in jeder UI-Sprache und bei jedem `Accept-Language` auf Englisch. Die Weboberfläche zeigt dieselben
Dienstmeldungen übersetzt an.

:::

## Validierungsfehler (400) {#validation-errors}

Parameter werden validiert, bevor der Endpunkt ausgeführt wird. Ein Validierungsproblem nennt jedes fehlerhafte Feld in `errors`, und `detail` wiederholt den
ersten Fehler als `field: message`:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Invalid request", "status": 400,
  "detail": "mode: 'fuzzy' is not allowed. Allowed values: hybrid, keyword, semantic.",
  "errors": { "mode": ["'fuzzy' is not allowed. Allowed values: hybrid, keyword, semantic."] },
  "traceId": "00-…"
}
```

| Meldung (in `errors`) | Ursache | Lösung |
|---|---|---|
| Die eigene Meldung des Parameters, zum Beispiel <span class="ci-msg">The search text is required.</span> (`q`); andernfalls <span class="ci-msg">This parameter is required.</span> | Ein erforderlicher Parameter fehlt oder ist leer (`q`, `key`, `path`, `repository`, …) | Sende den Parameter. |
| <span class="ci-msg">'\{value}' is not allowed. Allowed values: \{list}.</span> | Ein Wert ausserhalb einer festgelegten Wertemenge (`mode`, `direction`, `minimumCertainty`, `storage`, `format`, `range`, `groupBy`, …), verglichen ohne Berücksichtigung der Gross-/Kleinschreibung | Verwende einen der aufgeführten Werte. |
| <span class="ci-msg">Must be at least \{n}.</span> | Eine Zahl unterhalb ihres Mindestwerts (`page=0`, `offset=-1`, `pageSize=0`) | Verwende eine Zahl, die mindestens dem Mindestwert entspricht. Werte **oberhalb** eines Höchstwerts sind kein Fehler: Diese werden auf den Grenzwert reduziert. |
| <span class="ci-msg">At most \{n} characters are allowed.</span> | Ein Text, der seine maximale Länge überschreitet (zum Beispiel `q` mit mehr als 1,000 Zeichen) | Kürze den Text. |
| <span class="ci-msg">'\{value}' is not valid here: expected \{what}.</span> | Ein Wert, der nicht als Typ des Parameters gelesen werden kann: `page=abc` (<span class="ci-msg">expected a whole number</span>), `sourceId=not-a-guid` (<span class="ci-msg">expected a GUID such as 3f9c2a7e-5b1d-4c8e-9a6f-2d7b8e1c4a90</span>), ein Datum (<span class="ci-msg">expected a date and time such as 2026-11-22T08:30:00Z</span>), `true`/`false` | Sende den Wert in der erwarteten Form. Bei festgelegten Wertemengen führt die Meldung die erlaubten Werte auf. |

Ein anderer `400` ohne `errors`, mit dem Titel `Invalid request`:

| Detail | Ursache | Lösung |
|---|---|---|
| <span class="ci-msg">At most 50 values are allowed for '\{name}'.</span> | Ein wiederholter Parameter (`project`, `kind`, `relationKind`, …) wurde mehr als 50 Mal gesendet | Sende höchstens 50 Werte oder lasse den Filter weg, um alle zu verwenden. |

### Anfrageinhalte {#request-bodies}

| Status | Meldung | Ursache | Lösung |
|---|---|---|---|
| 400 | <span class="ci-msg">body: The request body is not valid JSON (line 1, position 14).</span> | JSON-Syntaxfehler; die Positionsangabe verweist darauf | Korrigiere das JSON. |
| 400 | <span class="ci-msg">expiresInDays: Expected a whole number (line 1, position 32).</span> | Ein Wert des falschen Typs; das Feld wird genannt (verschachtelte Felder als `options.temperature`, Listenelemente als `folders[0].path`). Der erwartete Typ ist einer der folgenden: eine ganze Zahl, eine Zahl, true oder false, ein Textwert (JSON-Zeichenfolge), eine GUID, ein Datum mit Uhrzeit, eine Liste (JSON-Array), ein Objekt oder ein Aufzählungswert (<span class="ci-msg">one of: …</span>). | Sende den Wert mit dem richtigen JSON-Typ. |
| 400 | <span class="ci-msg">This property is required.</span> (pro fehlender Eigenschaft) | Erforderliche Eigenschaften des Bodys fehlen | Ergänze diese. |
| 400 | <span class="ci-msg">body: A JSON request body is required.</span> | Der Endpunkt benötigt einen Body, es wurde jedoch keiner gesendet | Sende einen JSON-Body (`{}`, wenn alles optional ist). |
| 415 | <span class="ci-msg">Send the request body as JSON with the header Content-Type: application/json.</span> (Titel `Unsupported media type`) | Der Body wurde mit einem anderen Inhaltstyp gesendet | Setze `Content-Type: application/json`. |

### Von den Diensten geprüfte Regeln {#service-validation}

Regeln, die von mehr als einem Wert oder von gespeicherten Daten abhängen (ein Projektordner ausserhalb der erlaubten Stammverzeichnisse, ein unbekanntes Embedding-Profil,
ungültige Systemeinstellungen, ein API-Schlüsselname), werden vom Dienst geprüft. Diese ergeben einen `400` mit dem Titel `Validation failed` und `errors`,
dessen Schlüssel die Eigenschaften sind, zum Beispiel `Folders[docs].Path` für einen Ordner eines Projekts oder `SearchDefaultPageSize` für eine Systemeinstellung. Eine Regel
zwischen zwei Werten wird beim Wert gemeldet, der sie verletzt. Wie bei den anderen Validierungsproblemen wiederholt `detail` den ersten Fehler als
`field: message`; `errors` enthält alle Fehler.

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed", "status": 400,
  "detail": "Folders[docs].Path: An absolute folder path is required.",
  "errors": { "Folders[docs].Path": ["An absolute folder path is required."] },
  "traceId": "00-…"
}
```

Eine Dienstregel, die einen Abfrageparameter nennt (zum Beispiel <span class="ci-msg">'from' must be before 'to'.</span>), ist ein Validierungsproblem
für diesen Parameter (Titel `Invalid request`).

## Authentifizierung und Autorisierung {#authentication-and-authorization}

| Status | Titel | Detail | Ursache | Lösung |
|---|---|---|---|---|
| 401 | `Unauthorized` | <span class="ci-msg">Authentication is required: sign in to the web UI (browser session) or send an API key as 'Authorization: Bearer cix_...'.</span> | Keine Anmeldedaten, ein unbekannter, abgelaufener oder widerrufener API-Schlüssel, ein deaktivierter Besitzer des Schlüssels oder ein ungültiges OAuth-Token | Sende einen gültigen Schlüssel; erstelle einen neuen, wenn er abgelaufen ist. |
| 403 | `Forbidden` | <span class="ci-msg">You are authenticated but not allowed to do this: the endpoint needs another role or project permission, an API key with the write or admin scope (beyond knowledge reads), or a browser session.</span> | Ein API-Schlüssel ohne den nötigen Scope oder ein OAuth-Token an einem Verwaltungs-, Chat-, Überwachungs- oder Administrationsendpunkt, oder eine fehlende Rolle | Verwende einen Schlüssel mit dem nötigen [Scope](./authentication.md#key-scopes) oder eine Browsersitzung mit der erforderlichen Rolle, siehe [Wer was aufrufen darf](./authentication.md#who-may-call-what). |
| 403 | `Forbidden` | <span class="ci-msg" data-key="AdministratorRequired">Administratorrechte sind erforderlich.</span> | Ein Administrationsendpunkt, der von einem Benutzer ohne Administratorrechte aufgerufen wird (bei jeder Anfrage erneut in der Datenbank geprüft) | Frage einen Administrator. |
| 403 | `Forbidden` | <span class="ci-msg" data-key="CannotManageProject">Du darfst dieses Projekt nicht verwalten.</span> oder <span class="ci-msg">You cannot manage project '\{0}'.</span> | Ändern oder Indizieren eines Projekts oder Abbrechen seiner Indizierungsläufe ohne die Berechtigung zum Verwalten | Bitte um die Berechtigung Verwalten für das Projekt. |
| 403 | `Forbidden` | <span class="ci-msg" data-key="Svc_ProjectCreateAdminOnly">Nur Administratoren können Projekte anlegen.</span> | Erstellen eines Projekts ohne die Administratorrolle | Frage einen Administrator. |
| 403 | `CSRF check failed` | <span class="ci-msg">Missing X-Requested-With: ContextIndex header.</span> | Eine zustandsändernde Anfrage mit dem Sitzungscookie, aber ohne den CSRF-Header | Ergänze `X-Requested-With: ContextIndex`, siehe [der CSRF-Header](./authentication.md#the-csrf-header). |

Andere `403`-Meldungen stammen von den Diensten, zum Beispiel die API-Schlüsselmeldungen unter [Authentifizierung](./authentication.md#creating-a-key).

## Nicht gefunden und Methode nicht erlaubt {#not-found}

| Status | Detail | Ursache | Lösung |
|---|---|---|---|
| 404 | <span class="ci-msg">No API endpoint matches \{METHOD} \{path}. See /api/docs for the available endpoints.</span> | Der Pfad existiert nicht (ein Tippfehler, ein fehlendes `/v1` oder ein Endpunkt einer anderen Version) | Prüfe den Pfad in `/api/docs`. |
| 404 | <span class="ci-msg">The resource does not exist or is not accessible.</span> oder eine spezifische Meldung wie <span class="ci-msg" data-key="DocumentNotFound">Das Dokument wurde nicht gefunden oder du hast keinen Zugriff darauf.</span>, <span class="ci-msg">Project '\{id}' was not found.</span>, <span class="ci-msg">No indexed entity matches '\{key}'.</span> | Das Objekt existiert nicht, **oder** du darfst es nicht lesen (die beiden Fälle sind absichtlich nicht unterscheidbar) | Prüfe die ID oder den Schlüssel; bitte um Lesezugriff auf das Projekt. Dokument-IDs ändern sich, wenn ein Projekt in eine andere Datenbank verschoben wird. |
| 405 | <span class="ci-msg">\{METHOD} is not supported by \{path}. Allowed: \{methods}.</span> (Titel `Method not allowed`) | Falsche HTTP-Methode | Verwende eine der erlaubten Methoden. |
| 405 | <span class="ci-msg">\{METHOD} is not supported: this MCP endpoint uses Streamable HTTP without sessions (no Mcp-Session-Id), so there is no server-initiated stream to open and no session to terminate. Send JSON-RPC messages with POST.</span> (Titel `Method not allowed`, Header `Allow: POST`) | `GET /mcp` oder `DELETE /mcp` (siehe [MCP](../mcp/index.md#protocol-versions)) | Sende JSON-RPC-Nachrichten mit `POST`. |

## Konflikte (409) {#conflicts}

Ein `409` bedeutet, dass die Anfrage gültig ist, der aktuelle Zustand sie jedoch nicht zulässt. Die meisten haben den Titel `Conflict` und ein `detail`, das angibt, was zu
tun ist, zum Beispiel <span class="ci-msg" data-key="RunNotPausable">Der Lauf läuft nicht und ist nicht eingereiht.</span>, <span class="ci-msg" data-key="Svc_UpdateDownloadRunning">Ein Download läuft bereits.</span>,
<span class="ci-msg">No download is running.</span>, <span class="ci-msg" data-key="AlertsDisabledByConfiguration">Warnungen sind per Konfiguration deaktiviert.</span>, ein Modell, das
gerade antwortet, ein vorhandenes Verbindungsprofil
(<span class="ci-msg">A postgresql connection profile already exists. Edit or replace it; a second profile is not allowed.</span>) oder ein
Server, der noch von Projekten verwendet wird. Warte oder ändere zuerst den Zustand, wie in der Meldung angegeben.

### Mehrdeutige Entität {#ambiguous-entity}

`title`: `Ambiguous entity`. Ein als `key` oder `focus` angegebener Name (Graph-Trace, Auswirkungsanalyse, Entitätsdetails, Explorer) passt zu mehreren Entitäten.
Das Problem enthält `candidates`, die passenden Entitäten mit ihren Schlüsseln:

```json
{ "title": "Ambiguous entity", "status": 409, "detail": "…", "candidates": [ { "key": "table:sales.orders", "…": "…" }, { "key": "class:Shop.Orders", "…": "…" } ] }
```

Wiederhole die Anfrage mit dem vollständigen `key` des Kandidaten, den du meinst.

## Problemcodes {#problem-codes}

Probleme, auf die ein Client im Code reagieren sollte, enthalten einen `code`. Dies ist die vollständige Liste:

| Code | Status | Titel | Wo | Bedeutung und zusätzliche Felder | Lösung |
|---|---|---|---|---|---|
| `storage-unavailable` | 409 | `Project database unavailable` | `POST /api/v1/manage/projects` | Die gewählte Datenbank (PostgreSQL) kann die Datenbank des neuen Projekts nicht bereitstellen. Es wurde nichts erstellt. `reasons`: die Gründe; `fallbackProvider`: `"sqlite"`, wenn stattdessen SQLite verwendet werden kann. | Korrigiere die PostgreSQL-Verbindung ([Datenbankverbindungen](../administration/database-connections.mdx)) oder wiederhole die Anfrage mit `storage=sqlite&fallbackConfirmed=true&fallbackReason=…`, um das Projekt auf SQLite zu erstellen (wird im Audit-Protokoll erfasst). |
| `project-database-unavailable` | 503 | `Project database unavailable` | Jeder Endpunkt, der die Datenbank eines Projekts benötigt | Die Datenbank des Projekts ist derzeit nicht erreichbar. `projectId`: das Projekt. | Prüfe den Datenbankserver und die Datenbank des Projekts unter [Datenbank](../administration/database.mdx); versuche es erneut. Eine föderierte Suche schlägt nicht fehl: Diese meldet das Projekt in `failedProjects`. |
| `create-database-privilege-missing` | 409 | `Database creation privilege missing` | Speichern eines PostgreSQL-Verbindungsprofils, Festlegen von PostgreSQL als Standard für neue Projekte, Auswählen einer PostgreSQL-Verwaltungsdatenbank | Die PostgreSQL-Rolle kann keine Datenbanken erstellen (CREATEDB), was für jede Projektdatenbank erforderlich ist. `role`: die Rolle; `fix`: die auszuführende Anweisung, zum Beispiel `ALTER ROLE "contextindex" CREATEDB;`; `reasons`: die blockierenden Probleme. Der Detailtext lautet <span class="ci-msg">'\{role}' cannot create databases. Each project can get its own PostgreSQL database, so this role needs CREATEDB. Grant it with: ALTER ROLE "\{role}" CREATEDB;</span> nach <span class="ci-msg">The PostgreSQL connection was not saved.</span> oder <span class="ci-msg">PostgreSQL cannot be the default for new projects.</span> | Ein Datenbankadministrator führt die Anweisung aus `fix` aus; wiederhole anschliessend den Vorgang. Siehe [pgvector ist nicht verfügbar](../troubleshooting/pgvector-not-available) zur Vorbereitung des Servers. |
| `plugin-install-unavailable` | 409 | `Plugin installation not available` | `POST /api/v1/admin/plugins/packages` | <span class="ci-msg">Installing plugin packages is turned off on this server (ContextIndex:Plugins:PackageInstallAvailable).</span> `releasesUrl`: die Versionsseite, sofern Support-Links nicht deaktiviert sind. | Ein Administrator hat die Installation ausgeschaltet; schalte sie mit `ContextIndex:Plugins:PackageInstallAvailable = true` wieder ein ([Plugins](../administration/plugins.mdx#installing-a-plugin)). |
| `usage-statistics-disabled` | 409 | `Usage statistics cannot be sent` | `POST /api/v1/admin/usage-statistics/send` | <span class="ci-msg">Usage statistics are turned off.</span> | Aktiviere zuerst die Nutzungsstatistik oder verzichte auf das Senden. |
| `usage-statistics-no-endpoint` | 409 | `Usage statistics cannot be sent` | `POST /api/v1/admin/usage-statistics/send` | <span class="ci-msg">No usage statistics receiver is configured (ContextIndex:UsageStatistics:Endpoint).</span> | Konfiguriere den Empfänger, siehe [Konfigurationsreferenz](../administration/configuration-reference.mdx). |

### Fehlercodes im Chat-Stream {#chat-stream-codes}

Die Chat-Antwort (`POST /api/v1/chat/conversations/{id}/messages`) wird als `text/event-stream` gestreamt. Fehler **vor** dem Start des Streams
(eine leere Frage, eine unbekannte Unterhaltung, ein deaktivierter Chat, ein nicht verfügbares Modell, eine bereits laufende Antwort) sind
normale Problemantworten (`400`, `404`, `409`). Fehler **während** der Antwort treffen als `error`-Ereignis mit einem `code` ein:

| Code | Bedeutung |
|---|---|
| `busy` | Zu viele Antworten laufen oder warten. |
| `timeout` | Die Antwort hat zu lange gedauert. |
| `model-unavailable` | Das Modell der Unterhaltung kann nicht verwendet werden. |
| `model-not-loaded` | Das Modell ist nicht geladen und das automatische Laden ist deaktiviert. |
| `model-no-room` | Das Modell passt nicht in das Speicherbudget oder überschreitet die erlaubte Anzahl geladener Modelle. |
| `model-load-failed` | Das Laden des Modells ist fehlgeschlagen (mit Begründung). |
| `model-ejected` | Ein Administrator hat das Modell entladen. |
| `failed` | Jeder andere Fehler (die Meldung ist allgemein; Details stehen im Serverprotokoll). |

Bei `model-not-loaded`, `model-no-room` und `model-load-failed` führt das Ereignis auch `alternatives` auf: Modelle, die jetzt antworten können. Siehe
[KI-Chat](../user-guide/ai-chat.mdx).

## Zu gross (413) {#too-large}

| Detail | Wo | Lösung |
|---|---|---|
| <span class="ci-msg">The request body must not exceed 16384 bytes.</span> (Titel `Request too large`) | Plugin-Administration (`/api/v1/admin/plugins`, JSON-Bodys) | Sende einen kleineren Body. |
| <span class="ci-msg">The request body must not exceed 64 KB.</span> | Plugin-Lizenzdateien (`PUT /api/v1/admin/plugins/licenses/{pluginId}`) | Prüfe, ob du die Lizenzdatei hochlädst. |
| <span class="ci-msg">The package must not exceed \{n} MB.</span> | Plugin-Pakete (`ContextIndex:Plugins:MaxPackageSizeMegabytes`, Standardwert 64) | Verwende ein kleineres Paket oder erhöhe den Grenzwert. |
| <span class="ci-msg">The request body is too large.</span> (Titel `Payload too large`) | Jeder andere Endpunkt, wenn die allgemeine Grössenbeschränkung des Servers für Anfragen überschritten wird | Sende weniger Daten pro Anfrage. |

Alle Grenzwerte: [Versionierung und Limits](./versioning.md#request-size-limits).

## Zu viele Anfragen (429) {#too-many-requests}

```text
HTTP/1.1 429 Too Many Requests
Retry-After: 60
Content-Type: application/problem+json

{"type":"https://tools.ietf.org/html/rfc6585#section-4","title":"Too many requests","status":429,"detail":"Too many requests. Wait before retrying.","traceId":"00-…"}
```

Der Aufrufer hat sein Anfragelimit ausgeschöpft. `Retry-After` gibt die Wartezeit in Sekunden an. Warte so lange und versuche es dann erneut; wiederhole die Anfrage nicht in einer Schleife.
API-, MCP- und OAuth-Aufrufer erhalten diesen Problembody; bei einem abgewiesenen Anmeldeformular erscheint die Fehlerseite. Die Grenzwerte und ihre Anpassung:
[Anfragelimits](./versioning.md#rate-limits).

## Serverfehler (500, 503) {#server-errors}

| Status | Detail | Ursache | Lösung |
|---|---|---|---|
| 500 | <span class="ci-msg">The request could not be completed. The error has been logged.</span> (Titel `Unexpected error`) | Ein unerwarteter Fehler auf dem Server. Seine Details stehen nur im Serverprotokoll. | Versuche es einmal erneut. Falls der Fehler wieder auftritt, suche die `traceId` im Serverprotokoll oder im [Diagnose](../administration/diagnostics.mdx)-Paket und melde das Problem. |
| 503 | siehe `project-database-unavailable` | Die Datenbank eines Projekts ist nicht erreichbar | Siehe [Problemcodes](#problem-codes). |

## Fehler ausserhalb des Problemformats {#other-errors}

- **`400 Bad Request` bei einem unbekannten Hostnamen.** Im Local-Modus beantwortet der Server nur Anfragen an `localhost`, `127.0.0.1`
  oder `[::1]` (Schutz gegen DNS-Rebinding). Eine Anfrage an einen anderen Namen (zum Beispiel den Rechnernamen) erhält einen einfachen `400`. Konfiguriere
  `AllowedHosts` mit den von dir verwendeten Namen oder verwende den Central-Modus: siehe [Betriebsmodi](../administration/deployment-modes.mdx).
- **Die OAuth-Endpunkte** (`/connect/token`, `/connect/authorize`) antworten mit OAuth-Fehlerantworten (`error`, `error_description`), wie
  es die OAuth-Spezifikationen verlangen.

## Verwandte Seiten {#related-pages}

- [HTTP-API](./index.md), [Authentifizierung](./authentication.md), [Versionierung und Limits](./versioning.md).
- [Diagnose](../administration/diagnostics.mdx): das Diagnosepaket für Problemmeldungen.
