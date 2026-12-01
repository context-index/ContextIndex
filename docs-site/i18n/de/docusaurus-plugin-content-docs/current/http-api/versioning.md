---
title: Versionierung und Limits
description: Die API-Version und die Kompatibilitätsregeln, Anfragelimits mit ihrer Konfiguration, Seitengrössen, Grössenlimits für Anfragen und lang laufende Vorgänge.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

## Versionen {#versions}

Die Version der API ist Teil des Pfads: **`/api/v1`**. Dies ist die einzige Version; das OpenAPI-Dokument ist `/openapi/v1.json`.

Die API wird zusammen mit dem Produkt versioniert. ContextIndex folgt [Semantischer Versionierung](https://semver.org): Eine Version beschreibt das
gesamte Produkt, und die Weboberfläche, die HTTP-API, beide MCP-Transporte, die CLI und das Container-Image eines Builds tragen dieselbe
Version. `GET /api/v1/health` (anonym) gibt an, welche Version auf einem Server läuft:

```json
{ "status": "ok", "product": "ContextIndex", "version": "0.9.0-beta.1" }
```

| Release | Mögliche Änderungen an der API |
|---|---|
| **MAJOR** (`2.0.0`) | Inkompatible Änderungen an der HTTP-API, den MCP-Tools, der Konfiguration oder der Plugin-API |
| **MINOR** (`1.3.0`) | Neue Funktionen: neue Endpunkte, neue optionale Parameter, neue Eigenschaften in Antworten |
| **PATCH** (`1.2.4`) | Nur Fehlerbehebungen |

:::warning[Öffentliche Beta: 0.x-Versionen]

Solange die Hauptversion `0` ist (`0.9.0`, `0.10.0`, …), ist ContextIndex eine öffentliche Beta: Inkompatible Änderungen sind auch in einem MINOR-Release
noch möglich. Diese werden im CHANGELOG aufgeführt (in der App: <span class="ci-ui" data-key="ChatOriginReleaseNotes">Versionshinweise</span>). Die obigen Regeln gelten ab
`1.0.0`.

:::

ContextIndex sendet keine Deprecation- oder Sunset-Header. So bleibst du kompatibel:

- Lies vor einem Upgrade die Versionshinweise und prüfe die Version mit `/api/v1/health`;
- generiere Clients aus der `/openapi/v1.json` der Version, die du ausführst (das Dokument wird aus dem Code dieser Version generiert);
- ignoriere Eigenschaften in Antworten, die dein Client nicht kennt: Neue Eigenschaften können in MINOR-Releases hinzukommen, und Eigenschaften mit dem Wert
  `null` werden in Antworten weggelassen.

## Anfragelimits {#rate-limits}

Anfragelimits schützen den Server vor unkontrolliert laufenden Skripten und vor dem Erraten von Passwörtern und Tokens. Eine abgelehnte Anfrage erhält `429` mit
`Retry-After` (Sekunden) und bei API-, MCP- und OAuth-Aufrufern eine [Problemantwort](./errors.md#too-many-requests).

| Richtlinie | Gilt für | Partition | Standard | Konfiguration (`ContextIndex:RateLimiting:…`) |
|---|---|---|---|---|
| API | Jeden `/api/v1`-Endpunkt ausser `/health` und der Plugin-Administration; den MCP-Endpunkt `/mcp` | API-Schlüssel, sonst Benutzer, sonst Clientadresse | Token-Bucket: fasst **240** Anfragen (`ApiBurst`, standardmässig eine ganze Minute), wird jede Minute mit **240** Tokens aufgefüllt (`ApiRequestsPerMinute`), jedoch nie über die Bucket-Grösse hinaus; bis zu **20** weitere Anfragen warten in einer Warteschlange (`ApiQueueLimit`) | `ApiRequestsPerMinute` (Standard: `ContextIndex:RemoteMcp:RequestsPerMinute`, also `240`), `ApiBurst` (Standard: gleich wie `ApiRequestsPerMinute`; ein expliziter Wert hat Vorrang), `ApiQueueLimit` (`20`) |
| Plugin-Administration | `/api/v1/admin/plugins…` | API-Schlüssel, sonst Benutzer, sonst Clientadresse | **30** Anfragen pro Minute (festes Zeitfenster, keine Warteschlange) | `PluginAdminRequestsPerMinute` |
| Anmeldung | Das Anmeldeformular, die Ersteinrichtung, die dynamische Clientregistrierung (`/connect/register`) | Clientadresse | **10** Versuche pro **5 Minuten** (festes Zeitfenster) | `AuthPermitLimit`, `AuthWindow` (`00:05:00`) |
| OAuth | `/connect/authorize`, `/connect/token`, `/connect/revoke` | Clientadresse | **60** Anfragen pro Minute (festes Zeitfenster) | – (fest) |

- **Partition.** Jeder API-Schlüssel hat sein eigenes Budget, unabhängig von den anderen Schlüsseln seines Besitzers und dessen Browsersitzung. Anfragen
  ohne Schlüssel werden pro Benutzer gezählt; anonyme Anfragen pro Clientadresse. Im Central-Modus hinter einem Reverse Proxy wird die Clientadresse
  nur bei vertrauenswürdigen Proxys aus `X-Forwarded-For` übernommen (`ContextIndex:TrustedProxies`, `ContextIndex:TrustedNetworks`).
- **Eine ganze Minute auf einmal.** Standardmässig kann ein Aufrufer alle 240 Anfragen einer Minute ohne Wartezeit senden. Frühere Versionen setzten die Bucket-Grösse
  auf die Hälfte des Minutenlimits, sodass ein Aufrufer nach 120 Anfragen abgewiesen wurde; setze `ApiBurst` explizit, wenn kurze Anfragespitzen
  kleiner als das Minutenlimit sein sollen.
- **Eingereihte Anfragen warten.** Wenn der Bucket leer ist, warten bis zu `ApiQueueLimit` Anfragen desselben Aufrufers (die ältesten zuerst) bis zum
  nächsten Auffüllen, was bis zu einer Minute dauern kann. Clients mit kurzen Zeitlimits sehen dabei Zeitüberschreitungen statt `429`.
- **Nicht begrenzt:** `GET /api/v1/health`, `/openapi/v1.json`, `/api/docs` und die Seiten der Weboberfläche. Suchen, Auswirkungsanalysen
  und Berichte in der Weboberfläche laufen innerhalb der Browserverbindung und haben ein eigenes Limit: höchstens 4 gleichzeitig pro Benutzer
  (`InteractiveConcurrency`); weitere werden eingereiht, und wenn auch die Warteschlange voll ist, zeigt die Oberfläche
  <span class="ci-msg">Too many operations are running for your account. Please wait and try again.</span>
- **Änderungen** dieser Einstellungen werden nach einem Neustart wirksam.
- Abgelehnte Anfragen werden in der Anfrageanalyse gezählt (`rateLimited`), siehe [API-Analyse](../user-guide/api-analytics.mdx).

:::tip[Viele Anfragen aus einem Skript]

Gib jedem Skript oder CI-Job einen eigenen API-Schlüssel: Damit erhält es ein eigenes Budget, und die Analyse zeigt, welches Skript oder welcher Job es genutzt hat. Lies `Retry-After` und warte
entsprechend lange; versuche es nicht sofort erneut. Wenn ein einzelner Job tatsächlich mehr benötigt, erhöhe `ApiRequestsPerMinute`; `ApiBurst` übernimmt diesen Wert, sofern du es nicht selbst setzt.

:::

Beispielkonfiguration (Umgebungsvariablen des Webhosts):

```bash
ContextIndex__RateLimiting__ApiRequestsPerMinute=600
ContextIndex__RateLimiting__ApiBurst=300      # optional: by default the bucket holds 600, a whole minute
ContextIndex__RateLimiting__ApiQueueLimit=50
```

Alle Konfigurationsschlüssel: [Konfigurationsreferenz](../administration/configuration-reference.mdx).

## Seitengrössen {#page-sizes}

Werte unterhalb des Minimums führen zu `400`; Werte oberhalb des Maximums werden ohne Fehler auf das Maximum reduziert.

| Endpunkt | Parameter | Standard | Maximum |
|---|---|---|---|
| `GET /api/v1/search` | `page` (ab 1), `pageSize` | 10 pro Seite (Systemeinstellung `SearchDefaultPageSize`) | 50 (Systemeinstellung `SearchMaxPageSize`) |
| `GET /api/v1/entities` | `page`, `pageSize` | 25 | 100 |
| `GET /api/v1/documents/{id}`, `GET /api/v1/projects/{projectId}/document` | `startLine`, `endLine`, `maxLines` | 400 Zeilen | 2,000 Zeilen |
| `GET /api/v1/projects/{projectId}/documents` | `offset`, `limit` | 100 | 500 |
| `GET /api/v1/projects/{projectId}/hierarchy` | `maxDepth`, `maxNodes` | 6 Ebenen, 500 Abschnitte | – |
| `GET /api/v1/entities/details` | `limit` (Beziehungen pro Richtung) | 50 | – |
| `GET /api/v1/graph/trace`, `/graph/impact`, `/graph/mermaid` | `depth`, `maxNodes` | 3 Ebenen (`GraphDefaultDepth`), 100 Knoten (`GraphDefaultNodeLimit`) | 8 Ebenen (`GraphMaxDepth`), 1,000 Knoten (`GraphMaxNodeLimit`) |
| `GET /api/v1/graph/explorer/…` | `maxNodes`, `maxEdges`, `depth`, `expand` | 1–2 Ebenen; vier Kanten pro Knoten | die Graphlimits der Systemeinstellungen; höchstens 40 `expand`-Werte |
| `GET /api/v1/indexing/status` | – | die 20 letzten Läufe | – |
| `GET /api/v1/manage/runs` | `limit` | 50 | – |
| `GET /api/v1/manage/runs/diagnostics` | `offset`, `limit` | 100 | – |
| `GET /api/v1/monitoring/indexing/runs` | `offset`, `limit` | 50 | – |
| `GET /api/v1/monitoring/indexing/runs/{runId}/log` | `offset`, `limit` | 200 | – |
| `GET /api/v1/monitoring/notifications` | `limit` | 100 | – |
| `GET /api/v1/admin/audit` | `limit` | 200 | 2,000 |
| `GET /api/v1/admin/notifications/deliveries` | `limit`, `before` | 100 | – |
| `GET /api/v1/admin/storage/jobs` | `limit` | 50 | – |
| `GET /api/v1/admin/monitoring/resources/live` | `seconds` | 300 | 900 |
| `GET /api/v1/reports/statistics` und die Berichte | `days` | 30 | 3,660 |

Die Systemeinstellungen änderst du unter [Einstellungen](../administration/settings.mdx). Die Parameter jedes Endpunkts mit ihren Standardwerten und
Limits sind auch in `/api/docs` aufgeführt.

## Grössenlimits für Anfragen {#request-size-limits}

| Was | Limit |
|---|---|
| Wiederholte Abfrageparameter (`project`, `kind`, `relationKind`, …) | 50 Werte pro Parameter |
| Suchtext `q` | 1,000 Zeichen |
| JSON-Anfragetexte der Plugin-Administration | 16,384 Bytes (16 KB) |
| Plugin-Lizenzdateien | 64 KB |
| Plugin-Pakete (`.cipkg`) | `ContextIndex:Plugins:MaxPackageSizeMegabytes`, standardmässig 64 MB (1–512) |
| Notizen des Chat-Gedächtnisses | 20,000 Zeichen |
| Jeder andere Anfragetext | Das Standardlimit des Webservers (30,000,000 Bytes, etwa 28.6 MB) |

Grössere Anfragen werden mit `413` beantwortet, siehe [Fehler](./errors.md#too-large).

## Lang laufende Vorgänge und Zeitüberschreitungen {#long-running-operations}

Die API legt kein eigenes Zeitlimit für Anfragen fest. Lang laufende Vorgänge halten die Anfrage nicht offen: Stattdessen starten diese einen Hintergrundjob und antworten
mit `202 Accepted` und dem Job, dessen Status du anschliessend regelmässig abfragst.

| Vorgang | Start | Nachverfolgung |
|---|---|---|
| Indizierungslauf | `POST /api/v1/manage/projects/{id}/index` | `GET /api/v1/indexing/status?projectId=…`, `GET /api/v1/manage/runs` |
| Verschieben eines Projekts in eine andere Datenbank | `POST /api/v1/manage/projects/{projectId}/storage/change` | `GET /api/v1/admin/storage/jobs/{id}` (der `Location`-Header) |
| Download eines Embedding-Modells | `POST /api/v1/admin/models/{id}/download` | `GET /api/v1/admin/models` |
| Download eines Chat-Modells | `POST /api/v1/admin/chat/downloads` | `GET /api/v1/admin/chat/downloads` |
| Download eines Updates | `POST /api/v1/admin/updates/download` | `GET /api/v1/admin/updates/download` |

Eine Chat-Antwort wird über die offene Anfrage gestreamt (`text/event-stream`); das Schliessen der Verbindung stoppt die Generierung und speichert die teilweise generierte
Antwort als gestoppt. Graphabfragen werden durch die obigen Knoten-, Kanten- und Tiefenlimits begrenzt, nicht durch die Zeit; wenn ein Ergebnis ein Limit erreicht hat, wird dies
in seinen Angaben zur Vollständigkeit ausgewiesen (`truncated`, `depthLimitReached`).

## Verwandte Seiten {#related-pages}

- [HTTP-API](./index.md), [Authentifizierung](./authentication.md), [Fehler](./errors.md).
- [Konfigurationsreferenz](../administration/configuration-reference.mdx) und [Einstellungen](../administration/settings.mdx).
- [API-Analyse](../user-guide/api-analytics.mdx): Anfragen, Fehler und durch Anfragelimits begrenzte Aufrufe.
